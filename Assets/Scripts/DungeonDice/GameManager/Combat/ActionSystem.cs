using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 유닛 행동 넘기기, 태세(방어/휴식/매복), 턴 종료 확인, 행동 요약, 카드 예약, 처치 보상.
    /// </summary>
    public class ActionSystem
    {
        readonly GameManager gm;
        public ActionSystem(GameManager gm) { this.gm = gm; }

        // ── 행동 넘기기 / 태세 ─────────────────────────────
        internal bool CanCommand(Unit u) => gm.CanControl && Orderable(u);

        /// <summary>명령할 수 있는 유닛인가 (조작 가능 여부 제외). PlayerAction 코루틴 안에서는 Busy라 CanCommand가 항상 거짓이므로 이것을 쓴다.</summary>
        internal static bool Orderable(Unit u) => u != null && !u.Dead && u.Controllable && !u.StunnedThisTurn && !u.Locked;

        /// <summary>남은 AP를 모두 버리고 이 유닛의 행동을 끝낸다. (주사위를 안 굴렸어도 가능). 그룹 선택이면 모두.</summary>
        public void SkipSelected()
        {
            if (gm.OrderSystem.Group.Count > 1)
            {
                foreach (var g in gm.OrderSystem.Group.ToArray()) SkipUnit(g, false);
                SelectNextIdle(null);
                return;
            }
            SkipUnit(gm.Selected, true);
        }

        internal void SkipUnit(Unit u, bool selectNext)
        {
            if (!CanCommand(u)) return;
            if (u.Rolled && u.Ap <= 0) { gm.AddLog($"{u.Def.Name}은(는) 이미 행동을 마쳤습니다."); return; }
            if (!CanAct(u)) { gm.AddLog($"{u.Def.Name}은(는) {StanceName(u.Stance)} 중입니다."); return; }
            gm.InputController.ClearModes();
            u.Rolled = true;
            u.Ap = 0;
            gm.AddPopup(u, "대기", new Color(0.75f, 0.75f, 0.75f));
            gm.AddLog($"{u.Def.Name}: 행동 종료 — {u.TurnSummary()}");
            if (selectNext) SelectNextIdle(u);
        }

        // ── 태세 ──────────────────────────────────────────
        // 일반/방어/휴식/매복은 자기 턴에 언제든 바꿀 수 있다. (AP는 그대로 보존 → 일반으로 돌아오면 다시 행동 가능)
        // 태세는 다음 자기 턴 시작 때 풀린다. 휴식 회복은 상대 턴까지 다 지난 뒤, 다음 자기 턴이 시작될 때 들어온다.

        public static string StanceName(Stance s) => s switch
        {
            Stance.Guard => "방어", Stance.Rest => "휴식", Stance.Ambush => "매복", _ => "일반"
        };

        public static string StanceDesc(UnitDef d, Stance s) => s switch
        {
            Stance.Guard => (d.GuardCounter > 0 ? $"받는 피해 -{d.GuardReduce}%, 근접 반격 {d.GuardCounter}, 밀쳐내기 무시" : $"받는 피해 -{d.GuardReduce}%, 밀쳐내기 무시") + " · 남은 AP를 모두 써서 AP 3 기준 (많을수록 최대 1.6배)",
            Stance.Rest => $"다음 내 턴 시작에 체력 +{d.RestHp}" + (d.MaxMp > 0 && d.RestMp > 0 ? $", MP +{d.RestMp}" : "") + " · 남은 AP를 모두 써서 AP 3 기준 (많을수록 최대 1.6배, 공격하지 않은 턴에만)",
            Stance.Ambush => d.CanAmbush ? $"적이 사거리에 들어오면 기습 (피해 +{d.AmbushDmg}). 적이 노리지 않음" : "매복 불가",
            _ => "이동/공격 가능"
        };

        public bool CanSetStance(Unit u, Stance s, out string why)
        {
            why = null;
            if (u != null && u.Locked) { why = "잠긴 유닛 (먼저 잠금 해제)"; return false; }
            if (u != null && u.SummonSick) { why = "소환된 턴에는 행동할 수 없음"; return false; }
            if (!CanCommand(u)) { why = "지금은 명령할 수 없음"; return false; }
            if (u.Stance == s) { why = "이미 그 태세"; return false; }
            if (s == Stance.Ambush && !u.Def.CanAmbush) { why = $"{u.Def.Name}은(는) 매복할 수 없음"; return false; }
            if (s == Stance.Guard && !u.HoldsShield) { why = "방패를 들어야 방어할 수 있음"; return false; }
            // 이동한 뒤에도 방어/휴식/매복 가능. 공격·스킬 등 다른 행동을 했으면 불가
            if ((s == Stance.Rest || s == Stance.Guard) && (u.AttackedThisTurn || HasNonMoveAction(u)))
            { why = "이번 턴에 이미 공격/스킬 등 행동을 함 (이동만 했으면 가능)"; return false; }
            if (s == Stance.Ambush && SpottedByEnemy(u, out var spotter))
            { why = $"적의 시야 안에 있음 ({spotter.Def.Name}) — 들킨 상태로는 매복할 수 없음"; return false; }
            return true;
        }

        /// <summary>무기 전환 (한 손 ↔ 두 손). 이번 턴에 공격했거나 공격받았으면 불가. AP는 들지 않는다.</summary>
        public bool CanSwitchWeapon(Unit u, bool oneHand, out string why)
        {
            why = null;
            if (u == null || !u.Def.CanSwitchWeapon) { why = "무기를 바꿀 수 없는 유닛"; return false; }
            if (u.Locked) { why = "잠긴 유닛 (먼저 잠금 해제)"; return false; }
            if (u.SummonSick) { why = "소환된 턴에는 행동할 수 없음"; return false; }
            if (!CanCommand(u)) { why = "지금은 명령할 수 없음"; return false; }
            if (u.OneHanded == oneHand) { why = "이미 그 무기"; return false; }
            if (u.Stance != Stance.None) { why = "태세 중 (일반 태세로 돌아간 뒤)"; return false; }
            if (u.AttackedThisTurn || HasNonMoveAction(u)) { why = "이번 턴에 이미 공격/스킬 등 행동을 함 (이동만 했으면 가능)"; return false; }
            if (u.ChangedThisTurn) { why = "이번 턴에 공격받았거나 능력치가 바뀜"; return false; }
            return true;
        }

        /// <summary>손 칸 우클릭: 그 유닛을 고르고 무기 전환.</summary>
        public void SwitchWeaponOf(Unit u, bool oneHand)
        {
            if (u == null) return;
            if (gm.Selected != u) gm.InputController.Select(u);
            SwitchWeapon(oneHand);
        }

        public void SwitchWeapon(bool oneHand)
        {
            var u = gm.Selected;
            if (!CanSwitchWeapon(u, oneHand, out var why)) { if (u != null) gm.AddLog($"무기 전환 불가: {why}"); return; }
            u.UsingAlt = !u.UsingAlt;
            if (u.Def.StartHands != null)   // 기사 · 성기사: 두손 검을 들면 손 장비를 넣어 두고, 돌아오면 다시 든다
            {
                if (u.UsingAlt) { u.StashedHands = new[] { u.Hand1, u.Hand2 }; u.Hand1 = u.Hand2 = null; }
                else if (u.StashedHands != null) { u.Hand1 = u.StashedHands[0]; u.Hand2 = u.StashedHands[1]; u.StashedHands = null; }
            }
            // 손이 줄면(두 손 무기 · 한 손 무기로 바꿈) 넘치는 장비(횃불 · 방패 …)는 아이템 카드로
            var back = new List<string>();
            if (u.FreeHands < 2 && u.Hand2 != null) { back.Add(u.Hand2); u.Hand2 = null; }
            if (u.FreeHands < 1 && u.Hand1 != null) { back.Add(u.Hand1); u.Hand1 = null; }
            if (u.FreeHands == 1 && ItemDb.Get(u.Hand1)?.Kind == ItemKind.TwoHand) { back.Add(u.Hand1); u.Hand1 = null; }
            foreach (var b in back) { var bd = ItemDb.Get(b); if (bd != null) gm.ItemSystem.ItemHand.Add(bd); }
            if (back.Count > 0) gm.AddLog($"{u.Def.Name}: 손이 모자라 {string.Join(", ", back.ConvertAll(b => ItemDb.Get(b)?.Name))}을(를) 내려놓음 → 아이템 카드");
            u.LastAbility = -1;
            gm.InputController.SelectedAbility = -1;
            u.ApplyWeaponVisual();
            gm.ItemSystem.SyncHeldTorch(u);
            string w = u.WeaponName;
            gm.AddPopup(u, $"무기 전환: {w}", new Color(0.85f, 0.85f, 0.95f));
            gm.AddLog($"{u.Def.Name}: {w}(으)로 무기 전환");
            AudioManager.Sfx(Sounds.Click, 0.7f);
            gm.OrderSystem.RadialPage = "combat";
        }

        /// <summary>선택 유닛의 태세 변경. 같은 태세를 다시 누르면 일반으로 돌아간다.</summary>
        public void SetStance(Stance s)
        {
            if (gm.OrderSystem.Group.Count > 1)
            {
                // 그룹: 각자 가능한 경우에만 같은 태세로
                foreach (var g in gm.OrderSystem.Group.ToArray())
                    if (g.Stance != s && CanSetStance(g, s, out _)) { ApplyStance(g, s); }
                gm.AddLog($"그룹 {gm.OrderSystem.Group.Count}명: {StanceName(s)}");
                gm.InputController.ClearModes();
                return;
            }
            var u = gm.Selected;
            if (u == null || !u.Controllable) return;
            if (u.Stance == s && s != Stance.None) s = Stance.None;
            if (!CanSetStance(u, s, out var why)) { gm.AddLog($"{StanceName(s)} 불가: {why}"); return; }
            gm.InputController.ClearModes();
            ApplyStance(u, s);
            gm.AddLog(s == Stance.None ? $"{u.Def.Name}: 일반 상태 (남은 AP {u.Ap})" : $"{u.Def.Name}: {StanceName(s)} — {StanceDesc(u.Def, s)}" +
                (s == Stance.Guard ? $"\n<color=#9fd0ff>AP {u.StanceAp} 사용 → 이번 방어: 받는 피해 -{GuardPct(u)}%</color>" : s == Stance.Rest ? $"\n<color=#9fffb0>AP {u.StanceAp} 사용 → 다음 턴 체력 +{RestHpOf(u)}</color>" : ""));
        }

        public void Defend() => SetStance(Stance.Guard);
        public void Rest() => SetStance(Stance.Rest);
        public void Ambush() => SetStance(Stance.Ambush);
        public void NormalStance() => SetStance(Stance.None);

        /// <summary>방어 · 휴식 세기: 남은 AP를 모두 쏟는다. AP 1 = 0.65배, 3 = 0.95배, 5 = 1.25배, 8 이상 = 1.6배.</summary>
        internal static float StanceMult(Unit u) => Mathf.Clamp(0.5f + u.StanceAp * 0.15f, 0.5f, 1.6f);
        internal static int GuardPct(Unit u) => Mathf.Min(80, Mathf.RoundToInt(u.Def.GuardReduce * StanceMult(u)));
        internal static int RestHpOf(Unit u) => u.Def.RestHp <= 0 ? 0 : Mathf.Max(1, Mathf.RoundToInt(u.Def.RestHp * StanceMult(u)));

        internal void ApplyStance(Unit u, Stance s)
        {
            bool wasPool = u.Stance == Stance.Guard || u.Stance == Stance.Rest, isPool = s == Stance.Guard || s == Stance.Rest;
            if (isPool && !wasPool) { u.StanceAp = u.Ap; u.Ap = 0; }                 // 남은 AP를 태세에 쏟는다
            else if (!isPool && wasPool) { u.Ap += u.StanceAp; u.StanceAp = 0; }     // 같은 턴에 풀면 돌려받는다
            u.Stance = s;
            u.StanceThisTurn = s == Stance.None ? null : StanceName(s);
            var col = s switch
            {
                Stance.Guard => new Color(0.6f, 0.8f, 1f),
                Stance.Rest => new Color(0.6f, 1f, 0.7f),
                Stance.Ambush => new Color(0.75f, 0.75f, 0.75f),
                _ => Color.white
            };
            if (s == Stance.Guard) u.Flash(new Color(0.5f, 0.75f, 1f));
            if (gm.FogSystem.Seen(u)) gm.AddPopup(u, StanceName(s), col);
            gm.FogSystem.ApplyFogToUnits();   // 적 매복은 보이지 않게
        }

        /// <summary>자기 턴 시작: 태세 해제.</summary>
        internal void ClearStances(Team side)
        {
            foreach (var u in gm.Units)
                if (u.Team == side) { u.Stance = Stance.None; u.StanceAp = 0; }
            gm.FogSystem.ApplyFogToUnits();
        }

        /// <summary>다음 자기 턴 시작 (태세가 풀리기 직전): 휴식 중이던 유닛 회복.</summary>
        internal void ResolveRest(Team side)
        {
            foreach (var u in gm.Units.ToArray())
            {
                if (u.Team != side || u.Dead || u.Stance != Stance.Rest) continue;
                if (u.Def.RestHp > 0) gm.AbilitySystem.HealUnit(u, RestHpOf(u));
                if (u.MaxMp > 0 && u.Def.RestMp > 0 && u.Mp < u.MaxMp)
                {
                    int before = u.Mp;
                    u.Mp = Mathf.Min(u.MaxMp, u.Mp + u.Def.RestMp);
                    if (gm.FogSystem.Seen(u)) gm.AddPopup(u, $"MP +{u.Mp - before}", new Color(0.45f, 0.65f, 1f));
                }
                if (gm.FogSystem.Seen(u)) Art.Vfx("vfx_heal", u.transform.position + Vector3.up * 0.2f, 0.3f, 1.5f, gm.root);
            }
        }

        public bool CanAct(Unit u) => u != null && u.Stance == Stance.None;

        /// <summary>이동(걷기 · 계단 · 순간이동)을 뺀 행동을 이번 턴에 했는가.</summary>
        internal static bool HasNonMoveAction(Unit u)
        {
            foreach (var a in u.ActionsThisTurn)
                if (a != "올라가기" && a != "내려가기" && a != "순간이동") return true;
            return false;
        }

        /// <summary>이 유닛이 적(상대 팀)의 시야 안에 있는가: 시야 거리 안 + 시선이 트여 있음. 매복 조건.</summary>
        public bool SpottedByEnemy(Unit u, out Unit by)
        {
            by = null;
            if (u == null) return false;
            int best = int.MaxValue;
            foreach (var e in gm.Units)
            {
                if (e.Dead || e.IsBuilding || e.Def.IsObstacle || e.IsNpc || !CombatSystem.Hostile(e.Team, u.Team)) continue;
                if (e.Def.Boss && gm.BossSystem.BossState == BossPhase.Dormant) continue;   // 잠든 보스는 보지 못함
                int d = GameManager.Manhattan(e.Pos, u.Pos);
                if (d > gm.FogSystem.SightOf(e) || d >= best || !gm.FogSystem.LineOfSight(e.Pos, u.Pos)) continue;
                if (d > 1 && BehindOf(e, u)) continue;   // 등 뒤는 못 본다 (바로 옆은 기척으로 알아챔)
                best = d; by = e;
            }
            return by != null;
        }

        /// <summary>target이 viewer의 등 뒤(바라보는 방향에서 110° 넘게 벗어남)에 있는가.</summary>
        internal static bool BehindOf(Unit viewer, Unit target)
        {
            if (viewer.Visual == null) return false;
            var f = viewer.Visual.forward; f.y = 0f;
            var to = target.transform.position - viewer.transform.position; to.y = 0f;
            if (f.sqrMagnitude < 1e-4f || to.sqrMagnitude < 1e-4f) return false;
            return Vector3.Dot(f.normalized, to.normalized) < -0.34f;
        }

        internal void SelectNextIdle(Unit from)
        {
            var next = gm.FirstPlayerUnit(x => x != from && (!x.Rolled || x.Ap > 0) && !x.StunnedThisTurn && x.Stance == Stance.None && x.Order == null);
            if (next != null) gm.InputController.Select(next);
        }

        internal static bool IsAmbushing(Unit u) => u != null && u.Stance == Stance.Ambush;

        /// <summary>유닛이 한 칸 움직일 때마다: 상대편 매복 유닛이 사거리 안이면 기습한다 (AP 소모 없음, 매복은 풀림).</summary>
        /// <summary>지금 실행 중인 공격이 매복 기습인가 (기절 확률 · 상태 이상 지속 가산).</summary>
        internal bool ambushStrike;

        internal IEnumerator CheckAmbush(Unit mover)
        {
            foreach (var a in gm.Units.ToArray())
            {
                if (mover.Dead || gm.IsOver) yield break;
                if (a.Dead || !CombatSystem.Hostile(a.Team, mover.Team) || !IsAmbushing(a) || mover.IsBuilding) continue;
                var basic = gm.InputController.BasicOf(a);
                if (basic != null && GameManager.RangeDist(a.Pos, mover.Pos) < basic.MinRange) basic = OrderSystem.MeleeFallback(a, basic);   // 원거리 매복: 바로 옆이면 단검
                if (basic == null || GameManager.Manhattan(a.Pos, mover.Pos) > basic.Range) continue;
                a.Stance = Stance.None;
                gm.FogSystem.ApplyFogToUnits();
                if (a.Team == Team.Enemy) gm.FogSystem.LookAtTile(a.Pos);
                gm.AddPopup(a, "기습!", new Color(1f, 0.85f, 0.3f));
                gm.AddLog(a.IsPlayer ? $"{a.Def.Name}의 매복 기습!" : $"<color=#ff8a5a>매복해 있던 {a.Def.Name}의 기습!</color>");
                AudioManager.Sfx(Sounds.Curse, 0.6f);
                var bonus = new Status { Kind = StatusKind.AtkBuff, Amount = a.Def.AmbushDmg, Turns = 1, Label = "기습" };
                a.Statuses.Add(bonus);
                a.Ap += gm.CombatSystem.ApCostOf(basic, a);   // 기습은 AP를 쓰지 않음
                ambushStrike = true;          // 기습: 기절 확률 · 상태 이상 지속 가산
                try { yield return gm.AbilitySystem.Cast(basic, a, a.Team, mover.Pos, mover); }
                finally { ambushStrike = false; }
                a.Statuses.Remove(bonus);
            }
        }

        // ── 적 태세 AI ────────────────────────────────────
        /// <summary>
        /// 행동 전: 적이 플레이어보다 먼저 상대를 발견했다면(플레이어는 이 적을 못 보는데, 적 시야 안에 아군이 있음)
        /// 지금 당장 칠 수 없을 때 매복해서 다가오기를 기다린다.
        /// </summary>
        internal bool EnemyTryAmbush(Unit e)
        {
            if (!e.Def.CanAmbush || e.Def.Boss || gm.FogSystem.IsVisible(e.Pos)) return false;
            var basic = gm.InputController.BasicOf(e);
            if (basic == null) return false;
            int sight = gm.FogSystem.SightOf(e);
            Unit spotted = null;
            int best = int.MaxValue;
            foreach (var u in gm.Units)
            {
                if (!CombatSystem.Hostile(u.Team, e.Team) || u.Dead || u.IsBuilding) continue;
                int d = GameManager.Manhattan(e.Pos, u.Pos);
                if (d > sight || !gm.FogSystem.LineOfSight(e.Pos, u.Pos)) continue;
                if (d < best) { best = d; spotted = u; }
            }
            if (spotted == null) return false;
            // 이미 칠 수 있거나 확실히 닿는 거리면 매복보다 공격이 낫다
            int sureAp = e.Def.DiceCount;   // 최소 눈
            if (best <= basic.Range + Mathf.Max(0, sureAp - basic.ApCost)) return false;
            e.Aggro = true;
            ApplyStance(e, Stance.Ambush);
            return true;
        }

        /// <summary>
        /// 행동 후: 위협받는 위치면 방어, 안전하고 다쳤거나 MP가 모자라면 휴식.
        /// 위협 = 다음 턴 상대가 닿을 만한 거리(5칸) 안의 상대 유닛 수.
        /// </summary>
        internal void EnemyPostStance(Unit e)
        {
            if (e.Dead || e.Def.Boss || e.Stance != Stance.None) return;
            int threat = 0;
            foreach (var u in gm.Units)
                if (CombatSystem.Hostile(u.Team, e.Team) && !u.Dead && !u.IsBuilding && !TacticsSystem.HiddenFromFoes(u) && GameManager.Manhattan(e.Pos, u.Pos) <= 5) threat++;
            float hpf = e.Hp / (float)Mathf.Max(1, e.MaxHp);

            if (threat > 0)
            {
                // 아군과 같은 규칙: 이번 턴에 공격 · 스킬을 했으면 방어 태세를 잡지 않는다 (공격하고 방어까지 하던 문제)
                if (e.AttackedThisTurn || HasNonMoveAction(e)) return;
                // 방어 가치: 감소율 × 예상 피격 + 반격 + 체력이 낮을수록 가중
                float value = e.Def.GuardReduce / 100f * threat * 2f + e.Def.GuardCounter * threat + (1f - hpf) * 2f;
                if (value >= 1f) ApplyStance(e, Stance.Guard);
                return;
            }
            bool needHp = e.Hp < e.MaxHp && e.Def.RestHp > 0;
            bool needMp = e.MaxMp > 0 && e.Mp < e.MaxMp && e.Def.RestMp > 0;
            if (!e.AttackedThisTurn && (needHp || needMp)) { ApplyStance(e, Stance.Rest); return; }
            // 할 일이 없으면 다시 숨어서 기다린다
            if (e.Def.CanAmbush && !gm.FogSystem.IsVisible(e.Pos) && e.Aggro) ApplyStance(e, Stance.Ambush);
        }

        // ── 턴 종료 확인 ──────────────────────────────────
        /// <summary>설정: 턴 종료 확인 창에 "행동했지만 AP가 남은" 유닛도 띄울지. (한 번도 행동하지 않은 유닛은 항상 띄움)</summary>
        public static bool ConfirmLeftoverAp = true;

        /// <summary>이번 턴에 무엇이든 했는가 (이동 · 공격/스킬 · 계단 등 · 태세).</summary>
        public static bool ActedThisTurn(Unit u) =>
            u.MovedThisTurn > 0 || u.AttackedThisTurn || u.ActionsThisTurn.Count > 0 || u.Stance != Stance.None;

        /// <summary>
        /// 턴 종료 전에 확인할 아군 유닛: 한 번도 행동하지 않은 유닛 (잠금 · 경계 · 예약 · 기절 · 소환된 턴 제외)
        /// + 설정이 켜져 있으면 행동했지만 AP가 남은 유닛.
        /// </summary>
        public List<Unit> IdleUnits()
        {
            var list = new List<Unit>();
            foreach (var u in gm.Units)
            {
                if (!u.Controllable || u.Dead || u.Locked || u.Vigil || u.Order != null || u.StunnedThisTurn || u.SummonSick || u.Stance != Stance.None) continue;
                bool acted = ActedThisTurn(u);
                if (!acted && (!u.Rolled || u.Ap > 0)) list.Add(u);                       // 한 번도 행동 안 함
                else if (acted && ConfirmLeftoverAp && u.Rolled && u.Ap > 0) list.Add(u);  // 행동했지만 AP 남음
            }
            // 한 번도 행동하지 않은 유닛을 먼저
            list.Sort((a, b) => ActedThisTurn(a).CompareTo(ActedThisTurn(b)));
            return list;
        }

        public bool EndTurnConfirmOpen { get; internal set; }

        /// <summary>턴 종료 요청. AP가 남은 유닛이 있으면 먼저 확인 창을 띄운다.</summary>
        public void RequestEndTurn()
        {
            if (!gm.CanControl) return;
            if (EndTurnConfirmOpen) { ConfirmEndTurn(); return; }
            if (IdleUnits().Count > 0) { EndTurnConfirmOpen = true; return; }
            gm.EndTurn();
        }

        public void ConfirmEndTurn()
        {
            EndTurnConfirmOpen = false;
            gm.EndTurn();
        }

        public void CancelEndTurn() => EndTurnConfirmOpen = false;

        /// <summary>확인 창에서 유닛을 눌렀을 때: 그 유닛을 선택하고 카메라를 옮긴다.</summary>
        public void FocusUnit(Unit u)
        {
            EndTurnConfirmOpen = false;
            if (u == null || u.Dead) return;
            gm.InputController.Select(u);
            gm.FogSystem.LookAtTile(u.Pos);
        }

        internal void LogTurnSummary()
        {
            var parts = new List<string>();
            foreach (var u in gm.Units)
                if (u.IsPlayer && !u.IsBuilding && !u.Dead) parts.Add($"{u.Def.Name}: {u.TurnSummary()}");
            if (parts.Count > 0) gm.AddLog("<color=#aaaaaa>턴 요약 — " + string.Join(" / ", parts) + "</color>");
        }

        public readonly List<Reservation> Reservations = new List<Reservation>();

        public Reservation ReservationAt(int handIndex)
        {
            foreach (var r in Reservations) if (r.Index == handIndex) return r;
            return null;
        }

        internal void Reserve(int index, Vector2Int target)
        {
            var c = gm.Hand[index];
            Reservations.RemoveAll(r => r.Index == index);
            Reservations.Add(new Reservation { Index = index, Target = target, Card = c });
            gm.InputController.SelectedCard = -1;
            AudioManager.Sfx(Sounds.Click, 0.6f);
            gm.AddLog($"<color=#c9a0ff>예약</color>: {c.Name} → 다음 턴 시작 시 자동 사용 (카드를 다시 누르면 취소)");
        }

        internal void CancelReservation(int index)
        {
            var r = ReservationAt(index);
            if (r == null) return;
            Reservations.Remove(r);
            gm.AddLog($"예약 취소: {r.Card.Name}");
        }

        /// <summary>손패에서 index 카드가 빠졌을 때 예약 위치를 맞춘다.</summary>
        internal void OnHandRemoved(int index, bool log)
        {
            for (int i = Reservations.Count - 1; i >= 0; i--)
            {
                var r = Reservations[i];
                if (r.Index == index)
                {
                    Reservations.RemoveAt(i);
                    if (log) gm.AddLog($"예약된 카드 {r.Card.Name}이(가) 사라져 예약이 취소되었습니다.");
                }
                else if (r.Index > index) r.Index--;
            }
        }

        /// <summary>턴 시작: 예약 순서대로 카드를 쓴다. 대상이 무효면 취소.</summary>
        internal IEnumerator RunReservations()
        {
            foreach (var r in Reservations.ToArray())
            {
                if (gm.IsOver) yield break;
                if (!Reservations.Contains(r)) continue;
                if (r.Index < 0 || r.Index >= gm.Hand.Count || gm.Hand[r.Index] != r.Card) { Reservations.Remove(r); continue; }
                var c = r.Card;
                if (!CardTargetValid(c, r.Target))
                {
                    Reservations.Remove(r);
                    gm.AddLog($"예약 취소: {c.Name} — 대상 칸을 더 이상 쓸 수 없습니다.");
                    continue;
                }
                Reservations.Remove(r);
                gm.AddLog($"<color=#c9a0ff>예약 실행</color>: {c.Name}");
                if (c.Type == CardType.Skill)
                {
                    var ab = Database.Ability(c.Ref);
                    gm.CardSystem.PayCard(r.Index);
                    yield return gm.AbilitySystem.Cast(ab, null, Team.Player, r.Target);
                }
                else
                {
                    gm.CardSystem.TryPlayCard(r.Index, r.Target, false);
                    yield return new WaitForSeconds(0.35f);
                }
            }
        }

        internal bool CardTargetValid(CardDef c, Vector2Int p)
        {
            switch (c.Type)
            {
                case CardType.Unit: return gm.CardSystem.IsSummonTile(p, CardSystem.CardFlying(c));
                case CardType.Building: return gm.CardSystem.IsBuildTile(p, Database.Unit(c.Ref));
                default:
                {
                    var ab = Database.Ability(c.Ref);
                    return ab.Target == TargetKind.None || gm.AbilitySystem.IsValidTarget(ab, null, Team.Player, p);
                }
            }
        }

        // ── 처치 보상 (RewardTable) ───────────────────────
        internal Unit lastAttacker;

        /// <summary>경험치를 얻고, 다 차면 레벨 업 (최대 체력 +1 · 새 기술 하나를 무작위로 배움).</summary>
        internal void GainXp(Unit u, int xp, string why)
        {
            if (u == null || u.Dead || !u.UsesLevels || u.Level >= Leveling.MaxLevel || xp <= 0) return;
            u.Xp += Mathf.Max(1, Mathf.RoundToInt(xp * RunConfig.Current.XpMult));
            while (u.Level < Leveling.MaxLevel && u.Xp >= Leveling.XpToNext(u.Level))
            {
                u.Xp -= Leveling.XpToNext(u.Level);
                u.Level++;
                int hpUp = Leveling.LevelHp(u.Level, u.Def.MaxHp) - Leveling.LevelHp(u.Level - 1, u.Def.MaxHp);
                u.Hp = Mathf.Min(u.MaxHp, u.Hp + hpUp);
                var locked = new List<string>();
                foreach (var id in u.Def.Abilities) if (u.SkillLocked(id)) locked.Add(id);
                string learned = null;
                if (locked.Count > 0) { learned = locked[Random.Range(0, locked.Count)]; u.Learned.Add(learned); u.LastAbility = u.StickyAbility = -1; }   // 기술 번호가 바뀐다
                var ab = Database.Ability(learned);
                gm.AddPopup(u, $"레벨 업! Lv.{u.Level}" + (ab != null ? $" · {ab.Name}" : ""), new Color(1f, 0.85f, 0.35f), true);
                gm.AddLog($"<color=#ffd34d>{u.Def.Name} 레벨 업! Lv.{u.Level}</color>" + (why != null ? $" ({why})" : "") +
                          (ab != null ? $" — 새 기술: <b>{ab.Name}</b>" : "") + (hpUp > 0 ? $" · 최대 체력 +{hpUp}" : "") + (Leveling.LevelAtk(u.Level, u.Def.Atk) > Leveling.LevelAtk(u.Level - 1, u.Def.Atk) ? " · 공격력 +1" : ""));
                Art.Vfx("vfx_buff", u.transform.position, 0.3f, 1.5f, gm.root);
                AudioManager.SfxAny(Sounds.Heal, 0.6f);
            }
            if (u.Level >= Leveling.MaxLevel) u.Xp = 0;
        }

        internal void GiveKillReward(Unit dead)
        {
            gm.RunEventSystem.GainKillRes(dead);
            gm.TacticsSystem.GainGems(dead, gm.TacticsSystem.KillGems(dead));
            var e = RewardTable.Current.For(dead.Def.Id);
            if (e == null) return;
            var killer = lastAttacker != null && !lastAttacker.Dead && lastAttacker.IsPlayer ? lastAttacker : null;

            int gold = Random.Range(Mathf.Min(e.goldMin, e.goldMax), Mathf.Max(e.goldMin, e.goldMax) + 1);
            // 본진에서 먼 곳의 몬스터일수록(둥지 새끼 포함), 등급이 높을수록 더 준다
            // (강해지는 비율보다는 덜: 체력 +100%일 때 골드 +50%)
            float full = gold * (1f + gm.WorldSystem.TierAt(dead) * Database.DistRewardScale) + dead.Def.BountyGold + dead.Grade;
            gold = Mathf.FloorToInt(full * Database.KillGoldScale + Random.value);   // 소수점은 확률로
            if (gold > 0)
            {
                gm.Gold += gold;
                gm.AddPopup(dead, $"+{gold} 골드", new Color(1f, 0.85f, 0.3f));
            }

            if (Random.value < e.cardChance)
                for (int i = 0; i < Mathf.Max(1, e.cardCount); i++)
                {
                    CardDef card = null;
                    if (e.cards != null && e.cards.Count > 0)
                        Database.Cards.TryGetValue(e.cards[Random.Range(0, e.cards.Count)], out card);
                    if (e.ignoreCardLimit)
                    {
                        if (card != null && gm.CardSystem.UniqueBlocked(card)) card = null;
                        if (card == null && gm.ItemSystem.TryItemInstead("처치 보상")) continue;
                        card = card == null ? gm.CardSystem.RandomCard() : gm.CardSystem.WithGrade(card);
                        gm.CardSystem.AddToHand(card);
                        gm.AddLog($"처치 보상 카드: {card.Name}");
                    }
                    else if (!gm.CardSystem.GrantBonusCard("처치 보상", card)) break;
                }

            if (killer != null && e.mpToKiller > 0 && killer.MaxMp > 0)
            {
                int before = killer.Mp;
                killer.Mp = Mathf.Min(killer.MaxMp, killer.Mp + e.mpToKiller);
                if (killer.Mp > before) gm.AddPopup(killer, $"MP +{killer.Mp - before}", new Color(0.45f, 0.65f, 1f));
            }

            if (e.chestChance > 0f && Random.value < e.chestChance)
            {
                var p = dead.Pos;
                if (gm.Map.IsGround(p) && !gm.Map.Items.ContainsKey(p) && !gm.Map.Traps.ContainsKey(p) && p != gm.Map.Treasure && gm.BoardBuilder.cells[p.x, p.y] != null)
                {
                    gm.Map.Items[p] = ItemType.Chest;
                    gm.BoardBuilder.BuildItem(p, ItemType.Chest);
                    gm.FogSystem.minimapDirty = true;
                    gm.AddLog($"{dead.Def.Name}이(가) 보물 상자를 떨어뜨렸습니다!");
                }
            }
        }

        // ── MP ────────────────────────────────────────────
        internal void RegenMp(Team side)
        {
            foreach (var u in gm.Units)
                if (u.Team == side && u.MaxMp > 0 && !u.Dead) u.Mp = Mathf.Min(u.MaxMp, u.Mp + Database.MpRegen + gm.CombatSystem.SynergyOf(u).MpRegen + (side == Team.Player ? RunConfig.Current.MpRegenBonus : 0));
        }
    }

    // ── 카드 예약 ─────────────────────────────────────
    public class Reservation
    {
        public int Index;            // 손패 위치 (카드가 빠지면 갱신됨)
        public Vector2Int Target;
        public CardDef Card;
    }
}
