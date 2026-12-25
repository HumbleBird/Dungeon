using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DungeonDice
{
    /// <summary>
    /// 명령 편의 기능.
    /// - 마지막 공격 반복: 적을 클릭하면 그 유닛이 마지막으로 적에게 쓴 스킬을 그대로 다시 쓴다.
    ///   사거리 밖이면 쓸 수 있는 칸으로 다가가서 쓴다. AP/MP가 모자라거나 대상이 아니면 알림 (설정에서 "일반 공격으로 대체"를 켜면 일반 공격).
    /// - 연속 지정: 스킬을 더블클릭(키 두 번)하면 이번 턴 동안 쓰고 나서도 그 스킬이 선택된 채로 남는다.
    /// - 경계 [K]: 풀기 전까지 매 턴 행동 완료. 공격을 받으면 그 적을 공격 예약하고, 다음 내 턴 시작에 자동으로
    ///   굴려서 반격한다 (사거리 밖이면 다가가고, 사이에 다른 적이 있으면 앞의 적을 때린다).
    /// - 숫자 단축키: Ctrl+숫자로 유닛 지정, Alt+숫자를 누르면 그 유닛 선택 + 카메라 이동. 숫자만 누르면 손패 카드.
    /// - 잠금/경계 중인 유닛에게 이동·공격 명령을 내리면 풀고 그대로 실행(또는 예약).
    /// - 그룹 명령: 지금 할 수 있는 유닛은 바로 하고, 행동을 마친 유닛은 예약.
    /// </summary>
    public class CommandSystem
    {
        readonly GameManager gm;
        public CommandSystem(GameManager gm) { this.gm = gm; }

        internal static readonly Color VigilColor = new Color(1f, 0.75f, 0.45f);

        // ── 설정 ──────────────────────────────────────────
        /// <summary>적 클릭 = 마지막으로 쓴 공격 스킬 (끄면 항상 일반 공격).</summary>
        public static bool RepeatLastAttack = true;
        /// <summary>반복할 스킬을 쓸 수 없을 때(AP 부족 등) 알림 대신 일반 공격으로 대체.</summary>
        public static bool RepeatFallbackBasic = false;

        // ── 마지막 공격 반복 ──────────────────────────────
        /// <summary>시전 기록: 적에게 쓴 대상 지정 스킬이면 다음 클릭 공격에 그대로 쓴다.</summary>
        internal void RememberAttack(Unit caster, AbilityDef ab)
        {
            if (caster == null || !caster.Controllable || ab == null || ab.IsInstant || !AbilitySystem.IsHarmful(ab)) return;
            int i = System.Array.IndexOf(caster.Abilities, ab.Id);
            if (i >= 0) caster.LastAbility = i;
        }

        /// <summary>
        /// 적을 클릭했을 때 쓸 공격. 반복할 스킬을 못 쓰면 why에 이유를 넣고,
        /// 대체 설정이 꺼져 있으면 null (알림만), 켜져 있으면 일반 공격.
        /// </summary>
        internal AbilityDef ClickAttackFor(Unit sel, Unit target, out string why)
        {
            why = null;
            var basic = gm.InputController.BasicOf(sel);
            if (!RepeatLastAttack || sel == null || sel.LastAbility <= 0 || sel.LastAbility >= sel.Abilities.Length) return basic;
            var ab = Database.Ability(sel.Abilities[sel.LastAbility]);
            if (sel.Ap < gm.CombatSystem.ApCostOf(ab, sel)) why = $"AP 부족 ({ab.Name}: AP {gm.CombatSystem.ApCostOf(ab, sel)}, 남은 AP {sel.Ap})";
            else if (sel.Mp < ab.MpCost) why = $"MP 부족 ({ab.Name}: MP {ab.MpCost}, 보유 {sel.Mp})";
            else if (!gm.AbilitySystem.IsValidTarget(ab, sel, Team.Player, target.Pos) && !CanApproach(ab, sel, target)) why = $"{ab.Name}: 사거리 밖이거나 대상이 아님";
            if (why == null) return ab;
            return RepeatFallbackBasic ? basic : null;
        }

        /// <summary>다가가서 쓸 수 있는 공격인가: 대상이나 칸을 찍는 해로운 기술, 보이는 적, 아직 이동할 수 있음, 가는 길이 있음.</summary>
        internal bool CanApproach(AbilityDef ab, Unit u, Unit target)
        {
            if (!IsApproachSkill(ab) || u == null || target == null || target.Dead || target.Team != Team.Enemy || !gm.FogSystem.Seen(target) || !CanMoveNow(u)) return false;
            // 마우스를 올려 둔 동안 매 프레임 묻기 때문에 잠깐 기억해 둔다 (맵 전체 길찾기)
            var key = (ab, u, target, u.Pos, target.Pos, u.Ap);
            if (key.Equals(approachKey) && Time.unscaledTime - approachAt < 0.3f) return approachOk;
            approachKey = key; approachAt = Time.unscaledTime;
            var path = gm.OrderSystem.PathIntoRange(u, ab, target, out _);
            bool tooClose = GameManager.RangeDist(u.Pos, target.Pos) < ab.MinRange;   // 붙어 있을 때는 물러선 뒤 쏠 AP까지 있어야 한다
            return approachOk = path != null && path.Count > 0 &&
                (!tooClose || u.Ap - gm.TacticsSystem.MoveApExtra(u) - path.Count >= gm.CombatSystem.ApCostOf(ab, u));
        }
        (AbilityDef, Unit, Unit, Vector2Int, Vector2Int, int) approachKey;
        float approachAt = -10f;
        bool approachOk;

        internal static bool IsApproachSkill(AbilityDef ab) => ab != null && !ab.IsInstant && ab.Target is TargetKind.Enemy or TargetKind.Tile && AbilitySystem.IsHarmful(ab);

        /// <summary>고른 기술의 사거리 밖: 쓸 수 있는 가장 가까운 칸으로 다가간 뒤 쓴다. 이번 턴 AP로 모자라면 갈 수 있는 데까지만 간다.</summary>
        internal IEnumerator ApproachCast(AbilityDef ab, Unit u, Unit target, int index)
        {
            if (!gm.AbilitySystem.IsValidTarget(ab, u, Team.Player, target.Pos))
            {
                var path = gm.OrderSystem.PathIntoRange(u, ab, target, out _);
                if (path != null && path.Count > 0) yield return gm.OrderSystem.WalkPartOf(u, path);
            }
            if (u.Dead || target.Dead || gm.IsOver) yield break;
            if (!gm.AbilitySystem.IsValidTarget(ab, u, Team.Player, target.Pos) || !gm.ActionSystem.CanAct(u) || u.Ap < gm.CombatSystem.ApCostOf(ab, u) || u.Mp < ab.MpCost)
            {
                gm.AddLog($"{u.Def.Name}: {target.Def.Name} 쪽으로 다가갔지만 이번 턴에는 {ab.Name}을(를) 쓸 수 없습니다.");
                yield break;
            }
            yield return CastKeep(ab, u, target.Pos, target, index);
        }

        /// <summary>적 클릭 공격 (마지막 공격 반복 포함). 처리했으면 true.</summary>
        internal bool ClickAttack(Unit sel, Unit u)
        {
            var ab = ClickAttackFor(sel, u, out var why);
            var basic = gm.InputController.BasicOf(sel);
            if (ab == null)
            {
                gm.AddLog($"<color=#ff9a7a>{sel.Def.Name}: {why}</color> — 일반 공격은 [Q] (설정에서 '일반 공격으로 대체'를 켤 수 있음)");
                AudioManager.Sfx(Sounds.Click, 0.3f);
                return true;
            }
            if (ab != basic)
            {
                gm.OrderSystem.CancelOrder(sel, OrderKind.Attack);
                gm.StartCoroutine(gm.InputController.PlayerAction(ApproachCast(ab, sel, u, sel.LastAbility)));
                return true;
            }
            if (why != null) gm.AddLog($"<color=#aaaaaa>{why} → 일반 공격</color>");
            return false;   // 일반 공격은 기존 검사(사거리/장애물/AP)를 거친다
        }

        // ── 연속 지정 (더블클릭) ──────────────────────────
        internal int lastAbilityTap = -1;
        internal float lastAbilityTapTime = -10f;
        internal Unit lastAbilityTapUnit;

        /// <summary>같은 스킬을 빠르게 두 번 고르면 이번 턴 동안 고정. 처리했으면 true.</summary>
        internal bool TryStickyAbility(int i, AbilityDef ab)
        {
            bool dbl = lastAbilityTap == i && lastAbilityTapUnit == gm.Selected && Time.unscaledTime - lastAbilityTapTime < 0.4f;
            lastAbilityTap = i;
            lastAbilityTapTime = Time.unscaledTime;
            lastAbilityTapUnit = gm.Selected;
            if (!dbl || ab.IsInstant) return false;
            gm.Selected.StickyAbility = i;
            gm.Selected.StickyTurn = gm.Turn;
            gm.InputController.SelectedCard = -1;
            gm.InputController.SelectedAbility = i;
            lastAbilityTap = -1;
            gm.AddPopup(gm.Selected, $"연속: {ab.Name}", new Color(1f, 0.85f, 0.4f));
            gm.AddLog($"<color=#ffb855>{gm.Selected.Def.Name}: {ab.Name} 연속 지정</color> — 이번 턴 동안 쓰고 나서도 선택 유지 (우클릭으로 해제)");
            return true;
        }

        internal bool IsSticky(Unit u, int i) => u != null && u.StickyAbility == i && u.StickyTurn == gm.Turn;

        /// <summary>스킬 시전 후, 연속 지정이면 다시 그 스킬을 고른 상태로.</summary>
        internal IEnumerator CastKeep(AbilityDef ab, Unit caster, Vector2Int p, Unit focus, int index)
        {
            yield return gm.AbilitySystem.Cast(ab, caster, Team.Player, p, focus);
            if (!IsSticky(caster, index) || caster.Dead || gm.IsOver || gm.Phase != GamePhase.Player) yield break;
            if (caster.Ap < gm.CombatSystem.ApCostOf(ab, caster) || caster.Mp < ab.MpCost || !gm.ActionSystem.CanAct(caster)) { caster.StickyAbility = -1; yield break; }
            if (gm.AbilitySystem.ValidTargets(ab, caster, Team.Player).Count == 0) yield break;
            gm.Selected = caster;
            gm.OrderSystem.Group.Clear();
            gm.InputController.SelectedAbility = index;
        }

        internal void ClearSticky()
        {
            if (gm.Selected != null && gm.InputController.SelectedAbility >= 0) gm.Selected.StickyAbility = -1;
        }

        // ── 경계 (공격받으면 반격) ─────────────────────────
        public void ToggleVigil()
        {
            if (!gm.CanControl) return;
            var list = gm.OrderSystem.CommandTargets();
            bool anyOff = false;
            foreach (var u in list) if (u != null && u.Controllable && !u.Vigil) anyOff = true;
            foreach (var u in list)
            {
                if (u == null || !u.Controllable || u.Dead) continue;
                if (anyOff) SetVigil(u);
                else ClearVigil(u);
            }
            gm.InputController.ClearModes();
        }

        internal void SetVigil(Unit u)
        {
            if (u.Vigil) return;
            if (u.Locked) { u.Locked = false; u.VigilAp = 0; }
            else u.VigilAp = u.Rolled && !u.StunnedThisTurn ? u.Ap + 1 : 0;   // 풀면 거는 순간의 상태로 되돌린다
            u.Vigil = true;
            u.Rolled = true;
            u.Ap = 0;
            u.Order = null;
            gm.AddPopup(u, "경계", VigilColor);
            gm.AddLog($"{u.Def.Name}: 경계 — 풀기 전까지 매 턴 대기, 공격받으면 그 적에게 자동 반격 (K로 해제)");
        }

        internal void ClearVigil(Unit u)
        {
            if (!u.Vigil) return;
            u.Vigil = false;
            // 방어/휴식 태세처럼: 풀면 경계를 걸기 전 상태로 (굴리기 전이었으면 다시 굴림, 굴렸으면 남은 AP 그대로)
            bool restore = gm.Phase == GamePhase.Player && !u.StunnedThisTurn;
            if (restore)
            {
                u.Rolled = u.VigilAp > 0;
                u.Ap = Mathf.Max(0, u.VigilAp - 1);
            }
            u.VigilAp = 0;
            if (u.Order != null && u.Order.Kind == OrderKind.Attack) u.Order = null;
            gm.AddPopup(u, "경계 해제", VigilColor);
            gm.AddLog($"{u.Def.Name}: 경계 해제" + (restore ? (u.Rolled ? $" (남은 AP {u.Ap})" : "") : " (다음 턴부터 행동)"));
        }

        /// <summary>경계 중인 유닛이 공격받음: 공격한 적을 공격 예약 (이미 노리는 적이 살아 있으면 그대로).</summary>
        internal void OnVigilHit(Unit t, Unit atk)
        {
            if (t == null || !t.Vigil || t.Dead || atk == null || atk.Dead || atk.IsBuilding) return;
            if (t.Order != null && t.Order.Kind == OrderKind.Attack && t.Order.Target != null && !t.Order.Target.Dead) return;
            t.Order = new UnitOrder { Kind = OrderKind.Attack, Target = atk, Dest = atk.Pos };
            gm.AddPopup(t, $"반격 목표: {atk.Def.Name}", VigilColor);
        }

        /// <summary>내 턴 시작: 반격 목표가 있는 경계 유닛을 한 번에 굴려 반격한다 (남은 AP는 버림).</summary>
        internal IEnumerator RunVigils()
        {
            var list = gm.Units.FindAll(u => u.Controllable && !u.Dead && u.Vigil && !u.StunnedThisTurn &&
                                          u.Order != null && u.Order.Kind == OrderKind.Attack);
            list.RemoveAll(u => { if (u.Order.Target == null || u.Order.Target.Dead) { u.Order = null; return true; } return false; });
            if (list.Count == 0) yield break;
            gm.AddLog($"<color=#ffc080>경계 반격</color> ({list.Count}명)");
            foreach (var u in list) { u.Rolled = false; u.Stance = Stance.None; }
            yield return gm.RollDiceMany(list);
            foreach (var u in list)
            {
                if (u == null || u.Dead || gm.IsOver) continue;
                yield return ExecuteVigil(u);
                if (!u.Dead) { u.Ap = 0; u.Rolled = true; }
                yield return new WaitForSeconds(0.12f);
            }
        }

        internal IEnumerator ExecuteVigil(Unit u)
        {
            var basic = gm.InputController.BasicOf(u);
            var tg = u.Order?.Target;
            if (basic == null || tg == null || tg.Dead) { u.Order = null; yield break; }
            bool attacked = false;
            if (!gm.OrderSystem.InAttackRange(u, basic, tg))
            {
                var path = gm.OrderSystem.PathIntoRange(u, basic, tg, out _);
                // 원거리 유닛이 붙어 있으면 물러선 뒤 쏠 AP가 남을 때만 물러선다 (아니면 제자리에서 단검 찌르기)
                if (path != null && path.Count > 0 && (gm.OrderSystem.HitWith(u, tg) == null || u.Ap - gm.TacticsSystem.MoveApExtra(u) - path.Count >= gm.CombatSystem.ApCostOf(basic, u)))
                    yield return gm.OrderSystem.WalkPartOf(u, path);
            }
            int guard = 6;
            AbilityDef hit;
            while (guard-- > 0 && !u.Dead && !gm.IsOver && !tg.Dead && (hit = gm.OrderSystem.HitWith(u, tg)) != null && u.Ap >= gm.CombatSystem.ApCostOf(hit, u))
            {
                attacked = true;
                yield return gm.AbilitySystem.Cast(hit, u, Team.Player, tg.Pos, tg);
            }
            // 목표에 닿지 못함: 사이를 막고 있는 앞의 적을 때린다
            if (!tg.Dead && !attacked)
            {
                guard = 6;
                while (guard-- > 0 && !u.Dead && !gm.IsOver && u.Ap >= gm.CombatSystem.ApCostOf(basic, u))
                {
                    var front = FrontEnemy(u, tg);
                    if (front == null) break;
                    attacked = true;
                    yield return gm.AbilitySystem.Cast(gm.OrderSystem.HitWith(u, front), u, Team.Player, front.Pos, front);
                }
            }
            if (tg.Dead || attacked) u.Order = null;   // 닿지도 못했으면 목표를 기억해 다음 턴에 다시
        }

        /// <summary>u와 목표 사이에서 지금 때릴 수 있는 적 (목표에 가장 가까운 것).</summary>
        internal Unit FrontEnemy(Unit u, Unit tg)
        {
            Unit best = null;
            int bd = int.MaxValue, mine = gm.Map.FloorDist(u.Pos, tg.Pos);
            foreach (var e in gm.Units)
            {
                if (e == tg || e.Dead || e.Team != Team.Enemy || !gm.FogSystem.Seen(e) || gm.OrderSystem.HitWith(u, e) == null) continue;
                int d = gm.Map.FloorDist(e.Pos, tg.Pos);
                if (d >= mine || d >= bd) continue;
                bd = d;
                best = e;
            }
            return best;
        }

        // ── 숫자 단축키 ───────────────────────────────────
        /// <summary>
        /// 숫자키 부대 지정: Ctrl+숫자 = 지금 선택한 유닛(여러 명 선택이면 모두)을 그 번호 부대로 지정,
        /// Alt+숫자 = 그 부대를 다시 선택 + 카메라 이동 (턴이 지나도 유지, 저장에 포함). 숫자만 = 손패 카드 선택.
        /// </summary>
        // 적 더블클릭 판정
        internal Unit lastEnemyClick;
        internal float lastEnemyClickTime = -10f;
        internal const float DoubleClickTime = 0.4f;

        /// <summary>
        /// 부대 단축키 (조작 불가 중에도 즉시): Ctrl+숫자 = 지정, Alt+숫자 = 그 부대로 카메라를 바로 옮기고 (조작할 수 있으면) 선택.
        /// </summary>
        internal void HandleSquadKeys(Keyboard kb)
        {
            bool ctrl = kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed;
            if (!ctrl && !AltHeld(kb)) return;
            for (int n = 1; n <= 10; n++)
            {
                var key = n == 10 ? Key.Digit0 : Key.Digit1 + (n - 1);
                if (!kb[key].wasPressedThisFrame) continue;
                if (ctrl) { AssignHotkey(n); continue; }
                var squad = gm.Units.FindAll(x => x.Hotkey == n && !x.Dead && x.IsPlayer);
                if (squad.Count == 0) continue;
                if (gm.DayNightSystem.cinematic) continue;
                if (gm.CanControl) { if (squad.Count == 1) gm.InputController.Select(squad[0]); else SelectSquad(squad); }
                gm.FloorSystem.JumpCamera(SquadCenter(squad, gm.Selected != null && squad.Contains(gm.Selected) ? gm.Selected : squad[0]));
            }
        }

        static bool AltHeld(Keyboard kb) => kb.leftAltKey.isPressed || kb.rightAltKey.isPressed;

        /// <summary>숫자 = 손패 카드 선택 (Ctrl · Alt와 함께 누르면 부대, HandleSquadKeys에서).</summary>
        internal void HandleNumberKeys(Keyboard kb)
        {
            if (kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed || AltHeld(kb)) return;
            for (int n = 1; n <= 9 && n <= Database.MaxHand; n++)
                if (kb[Key.Digit1 + (n - 1)].wasPressedThisFrame) gm.CardSystem.SelectCard(n - 1);
        }

        /// <summary>대표 유닛이 있는 층에서 그 층 부대원들의 가운데 칸.</summary>
        internal Vector2Int SquadCenter(List<Unit> squad, Unit lead)
        {
            int f = gm.Map.FloorOf(lead.Pos);
            Vector2 sum = Vector2.zero; int c = 0;
            foreach (var u in squad) if (gm.Map.FloorOf(u.Pos) == f) { sum += (Vector2)u.Pos; c++; }
            var mid = new Vector2Int(Mathf.RoundToInt(sum.x / c), Mathf.RoundToInt(sum.y / c));
            return gm.Map.FloorOf(mid) == f ? mid : lead.Pos;
        }

        /// <summary>번호 부대를 그룹으로 선택하고 카메라를 그 중심으로.</summary>
        internal void SelectSquad(List<Unit> squad)
        {
            gm.ActionSystem.EndTurnConfirmOpen = false;
            gm.InputController.ClearModes();
            gm.OrderSystem.Group.Clear();
            gm.OrderSystem.Group.AddRange(squad);
            var lead = gm.Selected != null && squad.Contains(gm.Selected) ? gm.Selected : squad[0];
            gm.Selected = lead;
        }

        internal void AssignHotkey(int n)
        {
            var list = gm.OrderSystem.CommandTargets().FindAll(x => x != null && !x.Dead && x.IsPlayer);
            if (list.Count == 0) { gm.AddLog("단축키를 지정할 아군 유닛을 먼저 선택하세요 (Shift+클릭 · 드래그로 여러 명)."); return; }
            string k = n == 10 ? "0" : n.ToString();
            foreach (var x in gm.Units) if (x.Hotkey == n) x.Hotkey = 0;
            foreach (var x in list) { x.Hotkey = n; gm.AddPopup(x, $"[{k}]", new Color(0.8f, 0.9f, 1f)); }
            gm.AddLog(list.Count == 1
                ? $"{list[0].Def.Name}: 단축키 {k} — Alt+{k}를 누르면 선택하고 카메라를 옮김"
                : $"부대 {k}: {list.Count}명 지정 — Alt+{k}를 누르면 한 번에 선택 (턴이 지나도 유지)");
            AudioManager.Sfx(Sounds.Click, 0.5f);
        }

        public static string HotkeyLabel(Unit u) => u == null || u.Hotkey <= 0 ? null : u.Hotkey == 10 ? "0" : u.Hotkey.ToString();

        // ── 잠금/경계 해제 후 명령 ────────────────────────
        /// <summary>잠금/경계 중인 유닛에게 이동·공격 명령: 풀고 진행.</summary>
        internal void ReleaseForCommand(Unit u)
        {
            if (u == null) return;
            if (u.Locked) gm.OrderSystem.UnlockUnit(u);
            if (u.Vigil) ClearVigil(u);
        }

        // ── 그룹 명령 ─────────────────────────────────────
        internal bool CanMoveNow(Unit g) => g.Rolled && !g.SummonSick && !g.StunnedThisTurn && !g.Locked && !g.Vigil && !g.MoveSpent &&
                                   g.Stance == Stance.None && g.Ap - gm.TacticsSystem.MoveApExtra(g) > 0;

        internal bool CanAttackNow(Unit g)
        {
            var b = gm.InputController.BasicOf(g);
            return b != null && g.Rolled && !g.SummonSick && !g.StunnedThisTurn && !g.Locked && !g.Vigil && gm.ActionSystem.CanAct(g) && g.Ap >= gm.CombatSystem.ApCostOf(b, g);
        }

        /// <summary>그룹 선택 중 클릭: 지금 할 수 있는 유닛은 바로, 못 하는 유닛(행동 완료/굴리기 전)은 예약.</summary>
        internal void GroupClick(Vector2Int p, Unit u, bool dblEnemy = false)
        {
            if (u != null && u.IsPlayer) { if (u.Controllable) gm.InputController.Select(u); return; }
            // 적 또는 방해물(임시 벽 · 상자)을 클릭하면 공격 (망가진 건물은 선택해서 재건/철거하므로 제외)
            bool enemy = u != null && (u.Team == Team.Enemy || (u.IsNeutral && u.Def.IsObstacle && !u.IsNpc)) && gm.FogSystem.Seen(u);
            if (u != null && !enemy) return;
            if (!enemy && !gm.Map.IsPassable(p, false) && !gm.Map.IsPassable(p, true)) return;

            var members = gm.OrderSystem.Group.FindAll(g => g != null && !g.Dead && g.Controllable && !g.StunnedThisTurn);
            foreach (var g in members) ReleaseForCommand(g);

            if (enemy)
            {
                var now = new List<Unit>();
                int reserved = 0;
                foreach (var g in members)
                {
                    if (CanAttackNow(g)) now.Add(g);
                    else { gm.OrderSystem.SetAttackOrder(g, u, true); if (g.Order != null) reserved++; }
                }
                // 더블클릭: 굴리지 않은 유닛은 자동으로 굴리고 바로 공격 (예약 실행)
                bool roll = dblEnemy && members.Exists(g => !g.Rolled && !g.SummonSick);
                if (reserved > 0 && !roll) gm.AddLog($"<color=#ff9a8a>공격 예약</color>: {reserved}명 → {u.Def.Name}" +
                    (members.Exists(g => !g.Rolled) ? " <color=#aaaaaa>(적을 한 번 더 클릭하면 바로 굴려서 공격)</color>" : ""));
                if (now.Count > 0 || roll) gm.StartCoroutine(gm.InputController.PlayerAction(GroupAttackThenRoll(u, now, roll)));
                return;
            }

            // 바닥: 지금 움직일 수 있는 유닛은 이동, 나머지는 목적지 주변의 서로 다른 칸으로 이동 예약
            var taken = new HashSet<Vector2Int>();
            int n = 0;
            var pending = members.FindAll(g => !CanMoveNow(g));
            pending.Sort((a, b) => gm.Map.FloorDist(a.Pos, p).CompareTo(gm.Map.FloorDist(b.Pos, p)));
            foreach (var g in pending)
            {
                var dest = gm.InputController.NearestOpenTile(p, g.Flying, taken);
                if (!dest.HasValue) continue;
                taken.Add(dest.Value);
                gm.OrderSystem.SetMoveOrder(g, dest.Value, true);
                if (g.Order != null) n++;
            }
            // 굴리기 전인 유닛은 바로 굴리고 예약한 이동을 실행
            bool rollMove = members.Exists(g => !g.Rolled && !g.SummonSick && g.Order != null);
            if (n > 0 && !rollMove) gm.AddLog($"<color=#c9a0ff>이동 예약</color>: {n}명 — 행동을 마쳤으면 다음 턴을 끝낼 때 자동 실행");
            bool moveNow = members.Exists(CanMoveNow);
            if (moveNow || rollMove) gm.StartCoroutine(gm.InputController.PlayerAction(GroupMoveThenRoll(p, moveNow, rollMove)));
        }

        internal IEnumerator GroupMoveThenRoll(Vector2Int p, bool moveNow, bool roll)
        {
            if (moveNow) yield return gm.OrderSystem.GroupMove(p);
            if (roll && !gm.IsOver) yield return gm.OrderSystem.GroupRoll();
        }

        internal IEnumerator GroupAttackThenRoll(Unit target, List<Unit> now, bool roll)
        {
            if (now.Count > 0) yield return GroupAttack(target, now);
            if (roll && !gm.IsOver) yield return gm.OrderSystem.GroupRoll();
        }

        /// <summary>그룹 공격: 사거리 안이면 공격, 밖이면 다가가서 공격. 닿지 못한 유닛은 공격 예약.</summary>
        internal IEnumerator GroupAttack(Unit target, List<Unit> list)
        {
            int n = 0, reserved = 0;
            foreach (var g in list)
            {
                if (target == null || target.Dead || gm.IsOver) break;
                if (g == null || g.Dead || !CanAttackNow(g)) continue;
                var basic = gm.InputController.BasicOf(g);
                // 사거리 밖이면 다가가고, 원거리 유닛이 붙어 있으면 쏠 수 있는 칸으로 물러선다 (AP가 남을 때만)
                if (!gm.OrderSystem.InAttackRange(g, basic, target) && !g.MoveSpent)
                {
                    var path = gm.OrderSystem.PathIntoRange(g, basic, target, out _);
                    bool enough = path != null && g.Ap - gm.TacticsSystem.MoveApExtra(g) - path.Count >= gm.CombatSystem.ApCostOf(basic, g);
                    // 한 명만 명령했으면 이번 턴에 닿지 못해도 갈 수 있는 데까지 다가간다
                    bool closeIn = !gm.OrderSystem.IsGrouped && GameManager.RangeDist(g.Pos, target.Pos) > basic.Range;
                    if (path != null && path.Count > 0 && (enough || closeIn))
                        yield return gm.OrderSystem.WalkPartOf(g, path);
                }
                var hit = g.Dead ? null : gm.OrderSystem.HitWith(g, target);   // 물러서지 못했으면 단검 찌르기
                if (hit != null && g.Ap >= gm.CombatSystem.ApCostOf(hit, g))
                {
                    gm.OrderSystem.CancelOrder(g, OrderKind.Attack);
                    n++;
                    yield return gm.AbilitySystem.Cast(hit, g, Team.Player, target.Pos, target);
                }
                else if (!g.Dead) { gm.OrderSystem.SetAttackOrder(g, target, true); if (g.Order != null) reserved++; }
            }
            if (reserved > 0) gm.AddLog($"<color=#ff9a8a>공격 예약</color>: 닿지 못한 {reserved}명");
            if (n == 0 && reserved == 0) gm.AddLog("그룹 공격: 공격할 수 있는 유닛이 없습니다.");
        }
    }
}
