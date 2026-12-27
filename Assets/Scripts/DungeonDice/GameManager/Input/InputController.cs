using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DungeonDice
{
    /// <summary>입력, 선택 모드(스킬/카드 대상 지정), 타일 하이라이트, 툴팁.</summary>
    public class InputController
    {
        readonly GameManager gm;
        public InputController(GameManager gm) { this.gm = gm; }

        public int SelectedCard { get; internal set; } = -1;
        public int SelectedAbility { get; internal set; } = -1;
        public string HoverInfo { get; internal set; }
        public Unit HoverUnit => hoverUnit;

        internal static readonly Color SpawnBaseCol = new Color(0.3f, 0.55f, 1f, 0.16f);
        internal static readonly Color SummonCol = new Color(0.3f, 0.6f, 1f, 0.5f);
        internal static readonly Color BuildCol = new Color(1f, 0.7f, 0.25f, 0.45f);
        internal static readonly Color MoveCol = new Color(0.55f, 0.55f, 0.55f, 0.45f);   // 이동 가능: 회색 + 흰 테두리
        internal static readonly Color MoveTrapCol = new Color(0.75f, 0.4f, 0.35f, 0.5f); // 이동 가능하지만 함정
        internal static readonly Color AttackCol = new Color(1f, 0.2f, 0.15f, 0.5f);
        internal static readonly Color TargetCol = new Color(1f, 0.6f, 0.2f, 0.32f);
        internal static readonly Color AreaHarmCol = new Color(1f, 0.15f, 0.1f, 0.6f);
        internal static readonly Color AreaHelpCol = new Color(0.4f, 1f, 0.5f, 0.55f);
        internal static readonly Color SelectedCol = new Color(1f, 0.9f, 0.3f, 0.35f);

        internal Vector2Int? hoverTile;
        internal Unit hoverUnit;
        internal readonly Dictionary<Vector2Int, int> reachDist = new Dictionary<Vector2Int, int>();
        internal readonly Dictionary<Vector2Int, Vector2Int> reachParent = new Dictionary<Vector2Int, Vector2Int>();
        internal readonly HashSet<Vector2Int> validTargets = new HashSet<Vector2Int>();
        internal readonly HashSet<Vector2Int> areaPreview = new HashSet<Vector2Int>();

        internal void ClearModes()
        {
            SelectedCard = -1;
            SelectedAbility = -1;
            gm.OrderSystem.DisarmMode = false;
            gm.DevTools.DevKillMode = false;
            gm.InteractSystem.PushMode = false;
            gm.InteractSystem.DevSpawnDef = null;
            gm.DevTools.DevTeleportMode = false;
            gm.DevTools.DevTeleportUnit = null;
            gm.DevTools.DevPlace = DevPlaceKind.None;
        }

        public void Select(Unit u)
        {
            gm.Selected = u;
            gm.OrderSystem.Group.Clear();
            ClearModes();
            gm.OrderSystem.radialSuppressed = false;
            gm.OrderSystem.radialFor = null;   // 원형 메뉴는 처음 단계부터
        }

        public bool UiBlocksKeys => gm.ui != null && gm.ui.UiBlocksKeys;

        // 드래그 범위 선택 (화면 픽셀 좌표, 아래가 0)
        internal Vector2? dragStart;
        public Rect? DragScreenRect { get; internal set; }
        internal const float DragThreshold = 10f;

        public AbilityDef SelectedAbilityDef =>
            gm.Selected != null && SelectedAbility >= 0 && SelectedAbility < gm.Selected.Abilities.Length
                ? Database.Ability(gm.Selected.Abilities[SelectedAbility]) : null;

        /// <summary>현재 대상 지정 중인 스킬 (유닛 스킬 또는 스킬 카드).</summary>
        internal AbilityDef TargetingAbility => SelectedCard >= 0 ? gm.CardSystem.SelectedCardAbility : SelectedAbilityDef;
        internal Unit TargetingCaster => SelectedCard >= 0 ? null : gm.Selected;

        // ── 메인 루프 ─────────────────────────────────────
        internal bool bossMusicOn;

        /// <summary>이번 터치가 UI 위에서 시작됨 (카메라를 움직이거나 월드를 클릭하지 않음).</summary>
        internal bool touchOnUi;
        public bool TouchOnUi => touchOnUi && TouchInput.Down;

        /// <summary>화면 버튼용: Esc와 같음.</summary>
        public void EscapePressed() => Escape();
        /// <summary>화면 버튼용: Tab과 같음 (다음 유닛).</summary>
        public void NextUnit() => CycleUnit();

        /// <summary>Esc: 열린 창 닫기 → 선택 모드 취소 → 메뉴 열기.</summary>
        internal void Escape()
        {
            if (gm.ui.TypingText) { GUIUtility.keyboardControl = 0; return; }   // 입력칸 입력 끝내기
            if (gm.ui.armedItem >= 0) { gm.ui.armedItem = -1; return; }              // 집어 든 아이템 카드 내려놓기
            if (gm.ui.MenuOpen) { gm.ui.MenuOpen = false; return; }
            if (gm.ui.DevOpen) { gm.ui.DevOpen = false; return; }
            if (gm.ItemSystem.PendingSwap != null) { gm.ItemSystem.ResolveSwap(-1); return; }
            if (gm.ui.GearOpen) { gm.ui.GearOpen = false; return; }                 // 장비 화면
            if (gm.WorldSystem.ActiveNpc != null) { gm.WorldSystem.CloseNpc(); return; }
            if (gm.ActionSystem.EndTurnConfirmOpen) { gm.ActionSystem.CancelEndTurn(); return; }
            if (SelectedCard >= 0 || SelectedAbility >= 0 || gm.OrderSystem.DisarmMode || gm.DevTools.DevKillMode || gm.InteractSystem.PushMode || gm.InteractSystem.DevSpawnDef != null || gm.DevTools.DevTeleportMode || gm.DevTools.DevPlace != DevPlaceKind.None) { gm.CommandSystem.ClearSticky(); ClearModes(); return; }
            // 선택한 유닛에 예약된 행동이 있으면 그 예약부터 취소
            if (gm.CanControl && gm.OrderSystem.CommandTargets().Exists(u => u != null && u.Order != null)) { gm.OrderSystem.CancelSelectedOrders(); return; }
            // 원형 행동 메뉴의 하위 단계(전투▶ · 특수▶) → 첫 단계로
            if (gm.Selected != null && gm.OrderSystem.RadialPage != "root") { gm.OrderSystem.RadialPage = "root"; AudioManager.Sfx(Sounds.Click, 0.4f); return; }
            // 선택 해제 (원형 행동 메뉴도 함께 닫힘)
            if (gm.Selected != null || gm.OrderSystem.Group.Count > 0) { gm.Selected = null; gm.OrderSystem.Group.Clear(); ClearModes(); return; }
            gm.ui.MenuOpen = true;
        }

        internal void Cancel()
        {
            if (gm.ActionSystem.EndTurnConfirmOpen) { gm.ActionSystem.CancelEndTurn(); return; }
            if (SelectedCard >= 0 || SelectedAbility >= 0 || gm.OrderSystem.DisarmMode || gm.DevTools.DevKillMode || gm.InteractSystem.PushMode || gm.InteractSystem.DevSpawnDef != null || gm.DevTools.DevTeleportMode || gm.DevTools.DevPlace != DevPlaceKind.None) { gm.CommandSystem.ClearSticky(); ClearModes(); }
            else { gm.Selected = null; gm.OrderSystem.Group.Clear(); }
        }

        // ── 명령 (UI에서도 호출) ──────────────────────────
        public void RollSelected()
        {
            if (!gm.CanControl) return;
            if (gm.OrderSystem.IsGrouped) { ClearModes(); gm.StartCoroutine(PlayerAction(gm.OrderSystem.GroupRoll())); return; }
            if (gm.Selected == null || !gm.Selected.Controllable) { gm.AddLog("주사위를 굴릴 유닛을 선택하세요."); return; }
            if (gm.Selected.Locked) { gm.AddLog($"{gm.Selected.Def.Name}은(는) 잠겨 있습니다. (L: 잠금 해제)"); return; }
            if (gm.Selected.SummonSick) { gm.AddLog($"{gm.Selected.Def.Name}: 소환된 턴에는 행동할 수 없습니다."); return; }
            if (gm.Selected.StunnedThisTurn) { gm.AddLog($"{gm.Selected.Def.Name}은(는) 기절해서 이번 턴에 행동할 수 없습니다."); return; }
            if (gm.Selected.Rolled) { gm.AddLog($"{gm.Selected.Def.Name}은(는) 이번 턴에 이미 주사위를 굴렸습니다."); return; }
            ClearModes();
            gm.StartCoroutine(PlayerAction(gm.OrderSystem.RollAndRunOrder(gm.Selected)));   // 예약이 있으면 굴린 뒤 바로 실행
        }

        public void SelectAbility(int i)
        {
            if (!gm.CanControl || gm.Selected == null || !gm.Selected.Controllable) return;
            if (i < 0 || i >= gm.Selected.Abilities.Length) return;
            if (gm.Selected.Locked) { gm.AddLog($"{gm.Selected.Def.Name}은(는) 잠겨 있습니다. (L: 잠금 해제)"); return; }
            if (gm.Selected.Vigil) { gm.AddLog($"{gm.Selected.Def.Name}은(는) 경계 중입니다. (K: 경계 해제)"); return; }
            var ab = Database.Ability(gm.Selected.Abilities[i]);
            if (!gm.Selected.Rolled) { gm.AddLog("먼저 주사위를 굴리세요. (Space)"); return; }
            if (!gm.ActionSystem.CanAct(gm.Selected)) { gm.AddLog($"{ActionSystem.StanceName(gm.Selected.Stance)} 중에는 행동할 수 없습니다. (N: 일반으로)"); return; }
            if (gm.Selected.Ap < gm.CombatSystem.ApCostOf(ab, gm.Selected)) { gm.AddLog($"AP가 부족합니다. ({ab.Name}: AP {gm.CombatSystem.ApCostOf(ab, gm.Selected)})"); return; }
            if (gm.Selected.Mp < ab.MpCost) { gm.AddLog($"MP가 부족합니다. ({ab.Name}: MP {ab.MpCost}, 보유 {gm.Selected.Mp}) — 휴식[V]으로 MP를 채우세요."); return; }

            if (gm.CommandSystem.TryStickyAbility(i, ab)) return;   // 더블클릭: 이번 턴 동안 선택 유지
            if (ab.IsInstant)
            {
                ClearModes();
                gm.StartCoroutine(PlayerAction(gm.AbilitySystem.Cast(ab, gm.Selected, Team.Player, gm.Selected.Pos)));
                return;
            }
            if (gm.AbilitySystem.ValidTargets(ab, gm.Selected, Team.Player).Count == 0 && !ApproachTargets(ab, gm.Selected).GetEnumerator().MoveNext()) { gm.AddLog($"{ab.Name}: 사거리 안에 대상이 없습니다."); return; }
            SelectedCard = -1;
            SelectedAbility = SelectedAbility == i ? -1 : i;
        }

        /// <summary>사거리 밖이지만 클릭하면 다가가서 쓸 수 있는 적 (길이 있는지는 클릭할 때 확인).</summary>
        internal IEnumerable<Unit> ApproachTargets(AbilityDef ab, Unit u)
        {
            if (u == null || !CommandSystem.IsApproachSkill(ab) || !gm.CommandSystem.CanMoveNow(u)) yield break;
            foreach (var o in gm.Units)
                if (o.Team == Team.Enemy && !o.Dead && gm.FogSystem.Seen(o) && !gm.AbilitySystem.IsValidTarget(ab, u, Team.Player, o.Pos)) yield return o;
        }

        internal void CycleUnit()
        {
            var players = gm.Units.FindAll(u => u.Controllable && !u.Locked);
            if (players.Count == 0) return;
            int start = gm.Selected != null ? players.IndexOf(gm.Selected) : -1;
            for (int i = 1; i <= players.Count; i++)
            {
                var c = players[(start + i + players.Count) % players.Count];
                if (!c.Exhausted) { Select(c); gm.FogSystem.PanCameraTo(c.Pos); return; }
            }
            var next = players[(start + 1 + players.Count) % players.Count];
            Select(next);
            gm.FogSystem.PanCameraTo(next.Pos);   // Tab: 그 유닛으로 카메라 이동
        }

        /// <summary>더블클릭 공격: 첫 클릭의 공격이 끝나길 기다렸다가 같은 공격을 AP가 있는 동안 반복.</summary>
        IEnumerator RepeatAttack(Unit sel, Unit target)
        {
            while (gm.Busy) yield return null;
            yield return PlayerAction(RepeatAttackLoop(sel, target));
        }

        IEnumerator RepeatAttackLoop(Unit sel, Unit target)
        {
            for (int guard = 0; guard < 12 && !sel.Dead && !target.Dead && !gm.IsOver && gm.Phase == GamePhase.Player; guard++)
            {
                var ab = gm.CommandSystem.ClickAttackFor(sel, target, out _) ?? BasicOf(sel);
                var hit = ab == BasicOf(sel) ? gm.OrderSystem.HitWith(sel, target) : ab;
                if (hit == null || sel.Ap < gm.CombatSystem.ApCostOf(hit, sel) || sel.Mp < hit.MpCost || !gm.ActionSystem.CanAct(sel)) yield break;
                gm.OrderSystem.CancelOrder(sel, OrderKind.Attack);
                if (hit == ab && !gm.AbilitySystem.IsValidTarget(hit, sel, Team.Player, target.Pos))
                {
                    yield return gm.CommandSystem.ApproachCast(hit, sel, target, sel.LastAbility);
                    if (sel.Dead || !gm.AbilitySystem.IsValidTarget(hit, sel, Team.Player, target.Pos)) yield break;
                    continue;
                }
                yield return gm.AbilitySystem.Cast(hit, sel, Team.Player, target.Pos, target);
            }
        }

        internal IEnumerator PlayerAction(IEnumerator action)
        {
            gm.Busy = true;
            yield return action;
            gm.Busy = false;
            gm.CheckVictory();

            if (gm.Phase == GamePhase.Player && !gm.OrderSystem.IsGrouped && (gm.Selected == null || gm.Selected.Dead || gm.Selected.Exhausted))
            {
                var next = gm.FirstPlayerUnit(u => !u.Rolled);
                if (next != null) Select(next);
                else if (gm.Selected != null && gm.Selected.Dead) gm.Selected = null;
            }
        }

        /// <summary>마우스 아래 유닛 (몸체 우선, 없으면 칸 위의 보이는 유닛).</summary>
        internal Unit HoveredUnitOrAt(Vector2Int p) => hoverUnit != null ? hoverUnit : gm.PickAt(p, x => gm.FogSystem.Seen(x));

        internal AbilityDef BasicOf(Unit u) => u != null && u.Abilities.Length > 0 ? Database.Ability(u.Abilities[0]) : null;

        internal void HandleClick()
        {
            if (Time.unscaledTime < gm.ItemSystem.swallowClickUntil) { gm.ItemSystem.swallowClickUntil = 0f; return; }
            if (gm.ItemSystem.hoverWallTorch.HasValue && gm.ItemSystem.TorchTaker(gm.ItemSystem.hoverWallTorch.Value) != null) { gm.ItemSystem.TakeWallTorch(gm.ItemSystem.hoverWallTorch.Value); return; }
            if (!hoverTile.HasValue) return;
            var p = hoverTile.Value;
            var u = HoveredUnitOrAt(p);

            if (gm.DevTools.DevKillMode)
            {
                if (u != null) gm.DevTools.DevKill(u);
                else gm.AddLog("[개발자] 유닛을 클릭하세요 (우클릭 취소)");
                return;
            }
            if (gm.DevTools.DevTeleportMode) { gm.DevTools.DevTeleportClick(p, hoverUnit ?? gm.PickAt(p, x => true)); return; }
            if (gm.OrderSystem.DisarmMode) { gm.OrderSystem.TryDisarmAt(p); return; }
            if (gm.InteractSystem.PushMode) { gm.InteractSystem.TryPushAt(p); return; }
            if (gm.InteractSystem.DevSpawnDef != null) { gm.InteractSystem.DevSpawnAt(p); return; }
            if (gm.DevTools.DevPlace != DevPlaceKind.None) { gm.DevTools.DevPlaceAt(p); return; }

            // 같은 적을 빠르게 두 번 클릭 = 더블클릭 (굴리기 전이면 굴리고 바로 공격)
            bool foe = u != null && (u.Team == Team.Enemy || (u.IsNeutral && u.Def.IsObstacle && !u.IsNpc));   // 방해물도 공격 대상
            bool dblEnemy = foe && u == gm.CommandSystem.lastEnemyClick && Time.unscaledTime - gm.CommandSystem.lastEnemyClickTime < CommandSystem.DoubleClickTime;
            gm.CommandSystem.lastEnemyClick = foe && !dblEnemy ? u : null;
            gm.CommandSystem.lastEnemyClickTime = Time.unscaledTime;

            // NPC(우호)는 공격 대상이 아니다: 스킬/카드를 고른 상태여도 NPC를 누르면 대화
            if (u != null && AbilitySystem.IsFriendlyNpc(u) && !(SelectedCard >= 0 && gm.CardSystem.SelectedCardDef != null && gm.CardSystem.SelectedCardDef.Type == CardType.Skill && !AbilitySystem.IsHarmful(gm.CardSystem.SelectedCardAbility)))
            {
                ClearModes();
                if (!gm.WorldSystem.TryTalk(u)) { gm.Selected = u; gm.OrderSystem.Group.Clear(); gm.AddLog($"{u.Def.Name}: 아군 유닛을 바로 옆에 두고 클릭하면 대화합니다."); }
                return;
            }

            if (SelectedCard >= 0)
            {
                gm.CardSystem.TryPlayCard(SelectedCard, p);
                return;
            }

            var ab = SelectedAbilityDef;
            if (ab != null)
            {
                if (gm.AbilitySystem.IsValidTarget(ab, gm.Selected, Team.Player, p))
                {
                    var caster = gm.Selected;
                    int idx = SelectedAbility;
                    SelectedAbility = -1;
                    gm.OrderSystem.CancelOrder(caster);
                    gm.StartCoroutine(PlayerAction(gm.CommandSystem.CastKeep(ab, caster, p, hoverUnit, idx)));
                }
                else if (gm.CommandSystem.CanApproach(ab, gm.Selected, u))   // 사거리 밖의 적: 쓸 수 있는 칸으로 다가가서 쓴다
                {
                    var caster = gm.Selected;
                    int idx = SelectedAbility;
                    SelectedAbility = -1;
                    gm.OrderSystem.CancelOrder(caster);
                    gm.StartCoroutine(PlayerAction(gm.CommandSystem.ApproachCast(ab, caster, u, idx)));
                }
                else if (u != null && u.IsPlayer && u != gm.Selected && ab.Target != TargetKind.Ally && ab.Target != TargetKind.AllyUnit)
                    Select(u);
                else gm.AddLog($"{ab.Name}: 유효한 대상이 아닙니다." + (ab.Range >= 2 ? " (높은 장애물에 가로막혔을 수 있음)" : ""));
                return;
            }

            // Shift+클릭: 그룹 선택에 넣기/빼기
            if (u != null && u.Controllable && OrderSystem.ShiftHeld) { gm.OrderSystem.ToggleGroup(u); return; }

            // NPC: 옆에 아군이 있으면 대화
            if (u != null && u.IsNpc && u.IsNeutral)
            {
                bool attackIt = u.Team == Team.Enemy && gm.Selected != null && gm.Selected.Controllable && gm.Selected.Rolled && OrderSystem.ShiftHeld;
                if (!attackIt)
                {
                    if (!gm.WorldSystem.TryTalk(u)) { gm.Selected = u; gm.OrderSystem.Group.Clear(); ClearModes(); gm.AddLog($"{u.Def.Name}: 아군 유닛을 바로 옆에 두고 클릭하면 대화합니다."); }
                    return;
                }
            }

            if (gm.OrderSystem.IsGrouped) { gm.CommandSystem.GroupClick(p, u, dblEnemy); return; }

            var sel = gm.Selected;
            bool commander = sel != null && sel.Controllable && !sel.Dead;

            // 잠금/경계 중인 유닛에게 이동·공격 명령: 풀고 그대로 실행(행동을 마친 상태면 예약)
            if (commander && (sel.Locked || sel.Vigil) &&
                ((hoverUnit == null && u == null && p != sel.Pos && gm.Map.IsPassable(p, sel.Flying)) || (u != null && u.Team == Team.Enemy && gm.FogSystem.Seen(u))))
                gm.CommandSystem.ReleaseForCommand(sel);

            // 주사위를 굴리기 전(또는 소환되어 이번 턴 행동 완료): 바닥 클릭 = 이동 예약, 적 클릭 = 공격 예약
            if (commander && (!sel.Rolled || sel.SummonSick) && !sel.Locked && !sel.StunnedThisTurn)
            {
                if (u == null && p != sel.Pos && gm.Map.IsPassable(p, sel.Flying))
                {
                    // 굴리기 전: 이동 명령 = 주사위를 굴리고 바로 그쪽으로 이동 (소환된 턴이면 예약만)
                    if (!sel.Rolled && !sel.SummonSick)
                    {
                        ClearModes();
                        gm.OrderSystem.SetMoveOrder(sel, p, true);
                        if (sel.Order != null) gm.StartCoroutine(PlayerAction(gm.OrderSystem.RollAndRunOrder(sel)));
                        return;
                    }
                    gm.OrderSystem.SetMoveOrder(sel, p);
                    return;
                }
                if (u != null && u.Team == Team.Enemy && gm.FogSystem.Seen(u))
                {
                    // 더블클릭: 주사위를 자동으로 굴리고 바로 다가가 공격
                    if (dblEnemy && !sel.Rolled && !sel.SummonSick)
                    {
                        ClearModes();
                        gm.OrderSystem.SetAttackOrder(sel, u, true);
                        gm.StartCoroutine(PlayerAction(gm.OrderSystem.RollAndRunOrder(sel)));
                        return;
                    }
                    gm.OrderSystem.SetAttackOrder(sel, u);
                    if (!sel.Rolled && !sel.SummonSick) gm.AddLog("<color=#aaaaaa>적을 한 번 더 클릭(더블클릭)하면 바로 굴려서 공격</color>");
                    return;
                }
            }

            // 유닛 몸체가 아닌 바닥을 클릭했고 이동 가능한 칸이면 이동 (다른 층의 유닛이 있는 칸 포함)
            if (hoverUnit == null && commander && sel.Rolled && p != sel.Pos && reachDist.TryGetValue(p, out int moveCost))
            {
                var mpath = EnemyAI.BuildPath(p, reachParent, sel.Pos);
                sel.Ap -= moveCost + gm.TacticsSystem.MoveApExtra(sel);
                sel.MovedThisTurn += mpath.Count;
                gm.ItemSystem.DarkMoveCheck(sel, p);
                gm.OrderSystem.CancelOrder(sel, OrderKind.Move);
                gm.StartCoroutine(PlayerAction(gm.MoveAlong(sel, mpath)));
                return;
            }

            // 이동 범위 밖의 바닥을 클릭: 그쪽으로 길을 따라 갈 수 있는 데까지 이동
            if (hoverUnit == null && u == null && commander && sel.Rolled && !sel.Locked && !sel.MoveSpent && !sel.StunnedThisTurn &&
                sel.Stance == Stance.None && sel.Ap - gm.TacticsSystem.MoveApExtra(sel) > 0 && p != sel.Pos && gm.Map.IsPassable(p, sel.Flying))
            {
                var full = gm.OrderSystem.OrderPathTo(sel, p);
                if (full != null && full.Count > 0)
                {
                    gm.OrderSystem.CancelOrder(sel, OrderKind.Move);
                    gm.StartCoroutine(PlayerAction(gm.OrderSystem.WalkPartOf(sel, full)));
                    return;
                }
                gm.AddLog($"{sel.Def.Name}: 그곳까지 가는 길이 없습니다.");
                return;
            }

            // 행동을 마친 유닛(굴렸고 AP가 없거나 이미 이동함): 바닥 = 이동 예약, 적 = 공격 예약 → 다음 턴을 끝낼 때 자동 실행
            if (commander && sel.Rolled && !sel.Locked)
            {
                bool moveDone = sel.Ap - gm.TacticsSystem.MoveApExtra(sel) <= 0 || sel.MoveSpent || sel.Stance != Stance.None;
                if (hoverUnit == null && u == null && p != sel.Pos && moveDone && gm.Map.IsPassable(p, sel.Flying)) { gm.OrderSystem.SetMoveOrder(sel, p); return; }
                var bas = BasicOf(sel);
                if (u != null && u.Team == Team.Enemy && gm.FogSystem.Seen(u) && bas != null && (sel.Ap < gm.CombatSystem.ApCostOf(bas, sel) || !gm.ActionSystem.CanAct(sel))) { gm.OrderSystem.SetAttackOrder(sel, u); return; }
            }

            if (u != null)
            {
                if (u.IsPlayer) { Select(u); return; }
                // 망가진 건물: 선택해서 재건/철거 (공격하려면 스킬[Q]로 지정)
                if (u.Broken) { Select(u); return; }

                // 적/방해물 클릭 → 일반 공격 (공격할 유닛이 없으면 정보를 보여줌)
                if (u.IsNeutral && (!commander || !sel.Rolled)) { Select(u); return; }
                if (!commander) { Select(u); return; }
                if (sel.Locked) { gm.AddLog($"{sel.Def.Name}은(는) 잠겨 있습니다. (L: 잠금 해제)"); return; }
                if (!sel.Rolled) { gm.AddLog("먼저 주사위를 굴리세요. (Space)"); return; }
                if (!gm.ActionSystem.CanAct(sel)) { gm.AddLog($"{ActionSystem.StanceName(sel.Stance)} 중에는 공격할 수 없습니다. (N: 일반으로)"); return; }
                if (dblEnemy && u.Team == Team.Enemy) { gm.StartCoroutine(RepeatAttack(sel, u)); return; }   // 더블클릭: 지금 공격으로 AP가 다하거나 쓰러질 때까지 계속
                if (u.Team == Team.Enemy && gm.CommandSystem.ClickAttack(sel, u)) return;   // 마지막으로 쓴 공격 스킬 반복
                var basic = BasicOf(sel);
                if (basic == null) return;
                var hit = gm.OrderSystem.HitWith(sel, u);   // 원거리 유닛이 바로 옆이면 단검 찌르기
                if (u.Team == Team.Enemy && hit != basic && sel.Ap >= gm.CombatSystem.ApCostOf(basic, sel))
                {
                    // 그룹 선택과 같게: 사거리 밖(또는 가로막힘)이면 다가가서 공격, 원거리 유닛이 붙어 있으면 물러서서 사격
                    // (물러설 AP가 없으면 단검 찌르기), 닿지 못하면 공격 예약 (다음 턴에 이어서)
                    gm.StartCoroutine(PlayerAction(gm.CommandSystem.GroupAttack(u, new List<Unit> { sel })));
                    return;
                }
                if (hit == null)
                {
                    if (sel.Ap < gm.CombatSystem.ApCostOf(basic, sel)) gm.AddLog($"AP가 부족합니다. ({basic.Name}: AP {gm.CombatSystem.ApCostOf(basic, sel)})");
                    else if (GameManager.RangeDist(sel.Pos, u.Pos) > basic.Range) gm.AddLog("사거리 밖입니다.");
                    else gm.AddLog("높은 장애물에 가로막혀 공격할 수 없습니다. (낮은 장애물은 원거리 공격이 넘어감)");
                    return;
                }
                if (sel.Ap < gm.CombatSystem.ApCostOf(hit, sel)) { gm.AddLog($"AP가 부족합니다. ({hit.Name}: AP {gm.CombatSystem.ApCostOf(hit, sel)})"); return; }
                gm.OrderSystem.CancelOrder(sel, OrderKind.Attack);
                gm.StartCoroutine(PlayerAction(gm.AbilitySystem.Cast(hit, sel, Team.Player, u.Pos, u)));
                return;
            }

            if (!commander || !gm.Map.IsPassable(p, sel.Flying)) return;
            if (p == sel.Pos) return;
            if (sel.Locked) { gm.AddLog($"{sel.Def.Name}은(는) 잠겨 있습니다. (L: 잠금 해제)"); return; }
            if (!sel.Rolled) { gm.AddLog("먼저 주사위를 굴리세요. (Space)"); return; }
            if (sel.MoveSpent) { gm.AddLog($"{sel.Def.Name}: 이번 턴엔 더 이동할 수 없습니다 (공격을 주고받았거나 어둠 속에서 이미 이동함)."); return; }
            if (sel.Stance != Stance.None) { gm.AddLog($"{ActionSystem.StanceName(sel.Stance)} 중에는 이동할 수 없습니다. (N: 일반으로)"); return; }
            gm.AddLog("AP가 부족해 이동할 수 없습니다.");
        }

        /// <summary>p에서 가장 가까운 빈 칸 (p 포함, taken 제외).</summary>
        internal Vector2Int? NearestOpenTile(Vector2Int p, bool flying, HashSet<Vector2Int> taken)
        {
            for (int d = 0; d <= 4; d++)
                for (int dx = -d; dx <= d; dx++)
                for (int dy = -d; dy <= d; dy++)
                {
                    if (Mathf.Abs(dx) + Mathf.Abs(dy) != d) continue;
                    var q = p + new Vector2Int(dx, dy);
                    if (taken.Contains(q) || !gm.Map.IsPassable(q, flying)) continue;
                    var occ = gm.UnitAtLayer(q, flying);
                    if (occ != null && !occ.Controllable) continue;
                    if (occ != null && occ.Controllable && !gm.OrderSystem.Group.Contains(occ)) continue;
                    return q;
                }
            return null;
        }

        // ── 호버 / 하이라이트 ─────────────────────────────
        /// <summary>
        /// 유닛 몸체(콜라이더)를 먼저 찾고, 없으면 바닥 평면과의 교점으로 칸을 구한다 (칸별 콜라이더 없음).
        /// 시야 밖(어둠)의 적은 콜라이더가 꺼져 있어 잡히지 않는다.
        /// </summary>
        internal void UpdateHover()
        {
            hoverTile = null;
            hoverUnit = null;
            gm.ItemSystem.HoverTorchWall = gm.ItemSystem.hoverWallTorch = null;
            var pp = TouchInput.PointerPosition();
            if (!pp.HasValue || gm.Cam == null || gm.ui.IsPointerOverUI()) return;
            if (TouchInput.Active && !TouchInput.Down && !TouchInput.TapThisFrame) return;   // 터치: 손을 떼면 가리키는 곳 없음

            var ray = gm.Cam.ScreenPointToRay(pp.Value);
            if (Physics.Raycast(ray, out var hit, 200f))
            {
                var u = hit.collider.GetComponentInParent<Unit>();
                if (u != null && !u.Dead)
                {
                    hoverUnit = u;
                    hoverTile = u.Pos;
                    return;
                }
            }
            gm.ItemSystem.PickTorch(ray);
            var plane = new Plane(Vector3.up, new Vector3(0f, GameManager.FloorY, 0f));
            if (!plane.Raycast(ray, out float enter)) return;
            var w = ray.GetPoint(enter);
            var p = new Vector2Int(Mathf.RoundToInt(w.x), Mathf.RoundToInt(-w.z));
            if (gm.Map.InBounds(p) && gm.FogSystem.IsExplored(p)) hoverTile = p;
        }

        internal bool ShowMoveOptions =>
            gm.CanControl && SelectedCard < 0 && SelectedAbility < 0 &&
            gm.Selected != null && gm.Selected.Controllable && !gm.Selected.Locked && !gm.Selected.MoveSpent && !gm.OrderSystem.IsGrouped && !gm.OrderSystem.DisarmMode &&
            gm.Selected.Rolled && gm.Selected.Ap > 0 && gm.Selected.Stance == Stance.None;

        internal static readonly Color AuraCol = new Color(1f, 0.6f, 0.2f, 0.12f);
        internal static readonly Color HealAuraCol = new Color(0.4f, 1f, 0.5f, 0.12f);
        internal static readonly Color DisarmCol = new Color(1f, 0.85f, 0.2f, 0.55f);
        internal static readonly Color GroupCol = new Color(0.45f, 0.85f, 1f, 0.3f);

        /// <summary>건물 효과 범위 (선택한 건물 또는 건설하려는 건물).</summary>
        internal void HlAura(Vector2Int c, UnitDef def)
        {
            // 감시탑처럼 매 턴 자동으로 쏘는 건물: 실제로 쏠 수 있는 칸(사거리 · 사선)을 격자 테두리로
            if (Database.Ability(def.AutoAbility) is AbilityDef auto && auto.Range > 0)
            {
                for (int dx = -auto.Range; dx <= auto.Range; dx++)
                for (int dy = -auto.Range; dy <= auto.Range; dy++)
                {
                    var q = c + new Vector2Int(dx, dy);
                    if (q == c || !gm.Map.InBounds(q) || gm.Map.Get(q) == TileType.Wall || !gm.FogSystem.IsExplored(q) || hlColor.ContainsKey(q)) continue;
                    if (GameManager.RangeDist(c, q) > auto.Range || (auto.MinRange > 0 && GameManager.RangeDist(c, q) < auto.MinRange)) continue;
                    if (auto.Range >= 2 && !gm.AbilitySystem.LineOfFire(c, q)) continue;
                    Hl(q, new Color(1f, 0.45f, 0.3f, 0.22f), true);
                }
            }
            int r = def.AtkAura > 0 ? def.AuraRange : def.HealAura > 0 ? def.HealAuraRange : 0;
            if (r <= 0) return;
            var col = def.AtkAura > 0 ? AuraCol : HealAuraCol;
            for (int dx = -r; dx <= r; dx++)
            for (int dy = -r; dy <= r; dy++)
            {
                var q = c + new Vector2Int(dx, dy);
                if (gm.Map.InBounds(q) && gm.Map.Get(q) != TileType.Wall && gm.FogSystem.IsExplored(q) && !hlColor.ContainsKey(q)) Hl(q, col);
            }
        }

        internal readonly Dictionary<Vector2Int, Color> hlColor = new Dictionary<Vector2Int, Color>();
        internal readonly HashSet<Vector2Int> hlFrame = new HashSet<Vector2Int>();
        internal readonly Dictionary<(Vector2Int wall, Vector2Int floor), Color> hlWall = new Dictionary<(Vector2Int wall, Vector2Int floor), Color>();
        static readonly Color TorchWallCol = new Color(1f, 0.62f, 0.2f, 0.32f), TorchWallOn = new Color(1f, 0.82f, 0.4f, 0.65f);

        internal void Hl(Vector2Int p, Color c, bool frame = false)
        {
            hlColor[p] = c;
            if (frame) hlFrame.Add(p);
        }

        /// <summary>튜토리얼이 가리킬 칸: 유닛 카드를 골랐으면 소환할 칸, 아니면 선택 유닛이 이동할 칸 (없으면 null).</summary>
        public Vector2Int? TutorialTile()
        {
            if (!gm.CanControl) return null;
            Vector2Int? best = null;
            var card = gm.CardSystem.SelectedCardDef;
            if (card != null)
            {
                if (card.Type != CardType.Unit || gm.PortalUnit == null) return null;
                int near = int.MaxValue;
                foreach (var p in SummonCandidates())
                {
                    int d = gm.Map.FloorDist(p, gm.PortalUnit.Pos);
                    if (d < near && gm.CardSystem.IsSummonTile(p, CardSystem.CardFlying(card))) { near = d; best = p; }
                }
                return best;
            }
            if (!ShowMoveOptions) return null;
            int far = 0;
            foreach (var kv in reachDist)
                if (kv.Value > far && kv.Value <= 3 && gm.Map.FloorOf(kv.Key) == gm.Map.FloorOf(gm.Selected.Pos) && !(gm.Map.Traps.ContainsKey(kv.Key) && gm.FogSystem.IsVisible(kv.Key))) { far = kv.Value; best = kv.Key; }
            return best;
        }

        /// <summary>하이라이트할 칸만 모아서 한 장의 메시로 그린다 (큰 맵에서도 칸 수와 무관하게 가벼움).</summary>
        internal void UpdateHighlights()
        {
            if (gm.BoardBuilder.cells == null) return;
            reachDist.Clear();
            reachParent.Clear();
            validTargets.Clear();
            areaPreview.Clear();
            hlColor.Clear();
            hlFrame.Clear();

            foreach (var sp in gm.FogSystem.spawnTiles) Hl(sp, SpawnBaseCol);

            bool showMove = ShowMoveOptions;
            if (showMove)
            {
                gm.EnemyAI.ComputeReach(gm.Selected, gm.Selected.Ap - gm.TacticsSystem.MoveApExtra(gm.Selected), reachDist, reachParent);
                foreach (var k in new List<Vector2Int>(reachDist.Keys))
                    if (k == gm.Selected.Pos || gm.UnitAtLayer(k, gm.Selected.Flying) is Unit o && !(o.Team != gm.Selected.Team && !o.IsBuilding && !gm.FogSystem.Seen(o))) reachDist.Remove(k);   // 못 보는 적이 있는 칸은 남긴다 (위치가 드러나지 않게, 가다가 부딪힘)
            }

            var card = gm.CanControl ? gm.CardSystem.SelectedCardDef : null;
            var tab = gm.CanControl ? TargetingAbility : null;
            if (tab != null && !tab.IsInstant)
            {
                foreach (var t in gm.AbilitySystem.ValidTargets(tab, TargetingCaster, Team.Player)) validTargets.Add(t);
                if (hoverTile.HasValue && validTargets.Contains(hoverTile.Value))
                    foreach (var t in gm.AbilitySystem.AreaTiles(tab, TargetingCaster, Team.Player, hoverTile.Value)) areaPreview.Add(t);
            }

            if (card != null && card.Type == CardType.Unit)
            {
                bool fly = CardSystem.CardFlying(card);
                foreach (var p in SummonCandidates()) if (gm.EntranceSystem.CanEnter && gm.CardSystem.IsSummonTile(p, fly)) Hl(p, SummonCol);
            }
            else if (card != null && card.Type == CardType.Building)
            {
                var bdef = Database.Unit(gm.CardSystem.SelectedCardDef.Ref);
                foreach (var p in BuildCandidates(bdef)) if (gm.CardSystem.IsBuildTile(p, bdef)) Hl(p, BuildCol);
                if (hoverTile.HasValue && gm.CardSystem.IsBuildTile(hoverTile.Value, bdef)) HlAura(hoverTile.Value, bdef);
            }
            else if (gm.OrderSystem.DisarmMode && gm.Selected != null)
            {
                foreach (var p in gm.OrderSystem.DisarmableTraps(gm.Selected)) Hl(p, DisarmCol, true);
            }
            else if (gm.InteractSystem.PushMode && gm.Selected != null)
            {
                foreach (var t in gm.InteractSystem.PushTargets(gm.Selected)) { Hl(t.box.Pos, DisarmCol, true); Hl(t.to, new Color(1f, 1f, 1f, 0.2f)); }
            }
            else if (tab != null)
            {
                bool harmful = AbilitySystem.IsHarmful(tab);
                foreach (var p in validTargets) Hl(p, TargetCol);
                if (SelectedAbilityDef != null) foreach (var o in ApproachTargets(tab, gm.Selected)) Hl(o.Pos, AttackCol);   // 사거리 밖: 다가가서 쓸 수 있는 적
                foreach (var p in areaPreview) Hl(p, harmful ? AreaHarmCol : AreaHelpCol);
            }
            else if (showMove)
            {
                foreach (var p in reachDist.Keys)
                    Hl(p, !gm.Selected.Flying && gm.Map.Traps.ContainsKey(p) ? MoveTrapCol : MoveCol, true);
                foreach (var o in gm.Units)
                    if (o.Team == Team.Enemy && !o.Dead && gm.FogSystem.Seen(o) && gm.OrderSystem.HitWith(gm.Selected, o) is AbilityDef h && gm.Selected.Ap >= gm.CombatSystem.ApCostOf(h, gm.Selected))
                    {
                        Hl(o.Pos, AttackCol);
                        hlFrame.Remove(o.Pos);
                    }
            }
            else if (gm.CanControl && gm.Selected != null && gm.Selected.Controllable && gm.Selected.Rolled && !gm.OrderSystem.IsGrouped && gm.ActionSystem.CanAct(gm.Selected))
            {
                // 이동은 끝났지만 공격은 가능
                foreach (var o in gm.Units)
                    if (o.Team == Team.Enemy && !o.Dead && gm.FogSystem.Seen(o) && gm.OrderSystem.HitWith(gm.Selected, o) is AbilityDef h && gm.Selected.Ap >= gm.CombatSystem.ApCostOf(h, gm.Selected)) Hl(o.Pos, AttackCol);
            }

            // 횃불 카드를 들고 있으면: 횃불을 걸 수 있는 벽면을 밝힌다
            hlWall.Clear();
            if (gm.ui.HoldingTorch)
                foreach (var u in gm.Units)
                    if (gm.ItemSystem.CanHoldItems(u)) foreach (var s in gm.ItemSystem.TorchSpots(u)) hlWall[(s.wall, s.floor)] = s.wall == gm.ItemSystem.HoverTorchWall ? TorchWallOn : TorchWallCol;

            if (gm.Selected != null && !gm.Selected.Dead && gm.Selected.IsBuilding && !gm.Selected.Broken && gm.Selected.IsPlayer) HlAura(gm.Selected.Pos, gm.Selected.Def);
            if (gm.OrderSystem.IsGrouped) foreach (var g in gm.OrderSystem.Group) if (g != null && !g.Dead && !hlColor.ContainsKey(g.Pos)) Hl(g.Pos, GroupCol);

            if (gm.Selected != null && !gm.Selected.Dead && (!hlColor.TryGetValue(gm.Selected.Pos, out var sc) || sc.a < 0.3f))
                Hl(gm.Selected.Pos, SelectedCol);
            // 레버에 마우스: 가시 천장이 떨어질 곳
            if (hoverTile.HasValue && gm.FloorSystem.LeverTargetAt(hoverTile.Value) is Vector2Int lt)
                for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    var q = lt + new Vector2Int(dx, dy);
                    if (gm.Map.InBounds(q) && gm.FogSystem.IsExplored(q)) Hl(q, new Color(1f, 0.3f, 0.2f, 0.4f), true);
                }
            if (hoverTile.HasValue)
            {
                var hp = hoverTile.Value;
                Hl(hp, hlColor.TryGetValue(hp, out var hc) && hc.a > 0 ? Color.Lerp(hc, Color.white, 0.25f) : new Color(1, 1, 1, 0.15f),
                    hlFrame.Contains(hp));
            }

            gm.FogSystem.RebuildHighlightMesh(hlColor, hlFrame, hlWall);
        }

        /// <summary>유닛 카드를 놓을 수 있을지 검사할 칸: 소환 구역 + 본진 주변.</summary>
        internal IEnumerable<Vector2Int> SummonCandidates()
        {
            foreach (var p in gm.FogSystem.spawnTiles) yield return p;
            foreach (var b in gm.CardSystem.SummonBuildings())
                for (int dx = -b.Def.SummonRadius; dx <= b.Def.SummonRadius; dx++)
                for (int dy = -b.Def.SummonRadius; dy <= b.Def.SummonRadius; dy++)
                    yield return b.Pos + new Vector2Int(dx, dy);
            if (gm.PortalUnit == null || gm.PortalUnit.Dead) yield break;
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            {
                var p = gm.PortalUnit.Pos + new Vector2Int(dx, dy);
                if (gm.Map.Get(p) != TileType.Spawn) yield return p;
            }
        }

        /// <summary>건물을 놓을 수 있을지 검사할 칸: 본진 2칸 이내 + 아군 건물 주변.</summary>
        internal IEnumerable<Vector2Int> BuildCandidates(UnitDef def = null)
        {
            if (def != null && def.NeedsEmptyRoom) return gm.WorldSystem.EmptyRoomCandidates();
            var set = new HashSet<Vector2Int>();
            if (def != null && def.BuildNearUnits)
                foreach (var u in gm.Units)
                    if (u.IsPlayer && !u.IsBuilding && !u.Dead)
                        for (int dx = -1; dx <= 1; dx++)
                        for (int dy = -1; dy <= 1; dy++)
                            set.Add(u.Pos + new Vector2Int(dx, dy));
            if (gm.PortalUnit != null && !gm.PortalUnit.Dead)
                for (int dx = -2; dx <= 2; dx++)
                for (int dy = -2; dy <= 2; dy++)
                    set.Add(gm.PortalUnit.Pos + new Vector2Int(dx, dy));
            foreach (var u in gm.Units)
                if (u.IsPlayer && u.IsBuilding)
                    foreach (var d in BoardBuilder.Dirs) set.Add(u.Pos + d);
            return set;
        }

        /// <summary>칸에 놓인 것(보물/상자/함정/지형) 설명.</summary>
        internal string TileInfo(Vector2Int p)
        {
            if (p == gm.Map.Treasure && !gm.TreasureTaken) return $"보물상자 — 유닛을 이동시켜 획득 (+{Database.TreasureGold} 골드)";
            if (gm.Map.Items.TryGetValue(p, out var item))
                return item == ItemType.Gem ? $"<color=#c58cff>다운잼 결정</color> — 밟으면 다운잼 +{Database.GemPickup} (채취)"
                    : item == ItemType.GemShard ? $"<color=#c58cff>다운잼 조각</color> — 밟으면 다운잼 +{Database.GemShardPickup} (주변에 무더기로 흩어져 있음)"
                    : item == ItemType.Torch ? "<color=#ffb060>버려진 횃불</color> — 밟으면 횃불 아이템 카드 (유닛에게 들려 주변을 밝힌다)"
                    : item == ItemType.Herb ? "<color=#9aff7a>약초</color> — 밟으면 체력 4 회복 + 독 해제 (캠프 약초원)"
                    : item == ItemType.Chest
                    ? $"보물 상자 — 열면 +{GenTuning.ChestGold} 골드 + 카드 {GenTuning.ChestCards}장"
                    : $"<color=#c080ff>저주 상자</color> — 시련(악조건)이 닥친다. {GenTuning.TrialTurns}턴을 버티면 영구 강화";
            if (gm.Map.Traps.TryGetValue(p, out var trap))
            {
                string t = trap == TrapType.Spike
                    ? $"<color=#ff8a6a>가시 함정</color> — 지상 유닛이 밟으면 {(gm.InteractSystem.IsPlayerTrap(p) ? GenTuning.PlayerTrapDmg : GenTuning.SpikeDmg)} 피해 (공중 유닛 무시)"
                    : $"<color=#9aff7a>독 함정</color> — 지상 유닛이 밟으면 독 {GenTuning.PoisonDmg} × {GenTuning.PoisonTurns}턴 (공중 유닛 무시)";
                if (gm.InteractSystem.IsPlayerTrap(p)) t += "\n<color=#9fd0ff>아군 덫 — 적만 발동, 적은 이 덫을 피하지 않음 (한 번 쓰면 사라짐)</color>";
                if (gm.OrderSystem.IsGrouped)
                {
                    // 여러 유닛 선택: 유닛별 성공률 (테두리 노랑 = 가장 높음, 빨강 = 낮음)
                    t += $"\n해제 [T]: 옆 칸에서 AP {Database.DisarmAp} · 실패 시 피해 2배";
                    int best = -1;
                    foreach (var g in gm.OrderSystem.Group) if (g != null && !g.Dead && g.Controllable) best = Mathf.Max(best, gm.OrderSystem.DisarmChanceOf(g));
                    foreach (var g in gm.OrderSystem.Group)
                        if (g != null && !g.Dead && g.Controllable)
                            t += $"\n  {(gm.OrderSystem.DisarmChanceOf(g) >= best ? "<color=#ffe033>●</color>" : "<color=#ff4a3a>●</color>")} {g.Def.Name} <color=#ffb855>{gm.OrderSystem.DisarmChanceOf(g)}%</color>";
                }
                else if (gm.Selected != null && gm.Selected.Controllable)
                    t += $"\n해제 [T]: 옆 칸에서 AP {Database.DisarmAp} · {gm.Selected.Def.Name} 성공률 <color=#ffb855>{gm.OrderSystem.DisarmChanceOf(gm.Selected)}%</color> · 실패 시 피해 2배" +
                         (gm.OrderSystem.DisarmMode && gm.OrderSystem.DisarmableTraps(gm.Selected).Contains(p) ? "\n<color=#ffb855>클릭: 해제 시도</color>" : "");
                return t;
            }
            var gim = gm.FloorSystem.GimmickTileInfo(p);   // 계단 · 순간이동 문양 · 뚫린 층 · 기믹
            if (gim != null) return gim;
            switch (gm.Map.Get(p))
            {
                case TileType.Pit: return "낭떠러지 — 공중 유닛만 지나갈 수 있음. 지상 유닛을 밀어 넣으면 추락";
                case TileType.Spawn: return "소환 구역";
            }
            foreach (var q in gm.WorldSystem.Quests)
                if (!q.Done && !q.Failed && q.Kind == QuestKind.Escort && q.Dest == p) return "<color=#ffb855>마차 호위 목적지</color>";
            return null;
        }

        /// <summary>범위 공격이 아군을 맞힐 때 경고 문구.</summary>
        internal string FriendlyFireWarning(AbilityDef ab)
        {
            if (!AbilitySystem.FriendlyFire(ab, Team.Player)) return "";
            int n = 0;
            foreach (var t in areaPreview)
            {
                var a = gm.UnitAtLayer(t, false);
                var b = gm.UnitAtLayer(t, true);
                if (a != null && a.IsPlayer && a != TargetingCaster && !a.Def.IsPortal) n++;
                if (b != null && b != a && b.IsPlayer && b != TargetingCaster && !b.Def.IsPortal) n++;
            }
            return n > 0 ? $"\n<color=#ff6a5a>주의: 범위 안의 아군 {n}명도 피해를 입습니다!</color>" : "\n<color=#ff9a7a>범위 공격 — 아군도 맞을 수 있음</color>";
        }

        internal void UpdateSelectionRing()
        {
            if (gm.BoardBuilder.selectionRing == null) return;
            bool on = gm.Selected != null && !gm.Selected.Dead;
            gm.BoardBuilder.selectionRing.SetActive(on);
            if (on) gm.BoardBuilder.selectionRing.transform.position = gm.Selected.transform.position + Vector3.up * 0.004f;
        }

        /// <summary>적에게 마우스를 댔을 때의 짧은 정보: 이름 · 체력 · 공격력 · 클릭하면 할 일. 자세한 것은 눌렀을 때의 정보 창에서.</summary>
        internal string EnemyHoverText(Unit u)
        {
            string s = $"<b>{u.Def.Name}</b>\n체력 {u.Hp}/{u.MaxHp} · 공격력 {gm.EffectiveAtk(u)}";
            var sel = gm.Selected;
            if (sel == null || !sel.Controllable) return s + "\n<color=#aaaaaa>클릭: 상세 정보</color>";
            if (!sel.Rolled || sel.SummonSick) return s + "\n<color=#ff9a8a>클릭: 공격 예약</color>";
            var ab = gm.ActionSystem.CanAct(sel) ? gm.CommandSystem.ClickAttackFor(sel, u, out _) : null;
            if (ab != null && sel.Ap >= gm.CombatSystem.ApCostOf(ab, sel) && GameManager.RangeDist(sel.Pos, u.Pos) <= ab.Range) return s + $"\n<color=#ffb855>클릭: {ab.Name}</color> (명중 {gm.CombatSystem.HitChance(sel, u)}%)";
            if (ab != null && sel.Ap >= gm.CombatSystem.ApCostOf(ab, sel) && gm.CommandSystem.CanApproach(ab, sel, u)) return s + $"\n<color=#ffb855>클릭: 다가가서 {ab.Name}</color>";
            return s + "\n<color=#aaaaaa>지금은 공격할 수 없음</color>";
        }

        internal void ComputeHoverInfo()
        {
            HoverInfo = null;
            if (gm.ItemSystem.hoverWallTorch.HasValue)
            {
                HoverInfo = "<color=#ffb060>벽 횃불</color> — " + (gm.ItemSystem.TorchTaker(gm.ItemSystem.hoverWallTorch.Value) != null ? "클릭: 회수 (아이템 카드로)" : "아군이 주변 8칸에 있으면 회수할 수 있음");
                return;
            }
            if (!hoverTile.HasValue) return;
            var p = hoverTile.Value;
            var u = HoveredUnitOrAt(p);

            var card = gm.CardSystem.SelectedCardDef;
            if (card != null)
            {
                switch (card.Type)
                {
                    case CardType.Unit: HoverInfo = !gm.EntranceSystem.CanEnter ? $"소환 불가: 이번 턴에 {EntranceSystem.MaxPerTurn}명이 모두 들어왔습니다" : gm.CardSystem.IsSummonTile(p, CardSystem.CardFlying(card)) ? $"클릭: {card.Name} 소환 ({gm.EntranceSystem.UsedThisTurn}/{EntranceSystem.MaxPerTurn})" : "소환 불가 (파란 칸/야영지 주변 빈 칸)"; break;
                    case CardType.Building:
                    {
                        var bd = Database.Unit(card.Ref);
                        string why = null;
                        if (bd.NeedsEmptyRoom) gm.WorldSystem.EmptyRoomBuildTile(p, out why);
                        HoverInfo = gm.CardSystem.IsBuildTile(p, bd) ? $"클릭: {card.Name} 건설" + (bd.AtkAura > 0 ? $" · 효과 범위 {bd.AuraRange}칸" : bd.HealAura > 0 ? $" · 효과 범위 {bd.HealAuraRange}칸" : "")
                            : bd.NeedsEmptyRoom ? $"건설 불가: {why ?? "빈 칸이 아님"}" : "건설 불가 (야영지 2칸 이내/건물 옆 빈 칸)";
                        break;
                    }
                    default:
                        var ab = Database.Ability(card.Ref);
                        HoverInfo = validTargets.Contains(p) ? $"클릭: {card.Name} 사용 — {ab.Desc}" + FriendlyFireWarning(ab) : $"{card.Name}: 대상이 아님";
                        break;
                }
                return;
            }

            var sab = SelectedAbilityDef;
            if (sab != null)
            {
                HoverInfo = validTargets.Contains(p) ? $"클릭: {sab.Name} (AP {gm.CombatSystem.ApCostOf(sab, gm.Selected)}) — {sab.Desc}" : $"{sab.Name}: 대상이 아님 (우클릭 취소)";
                if (gm.CommandSystem.IsSticky(gm.Selected, SelectedAbility)) HoverInfo += " <color=#ffb855>[연속 지정]</color>";
                if (validTargets.Contains(p)) HoverInfo += FriendlyFireWarning(sab);
                return;
            }

            if (u != null && u.Team == Team.Enemy && !u.IsBuilding)
            {
                HoverInfo = EnemyHoverText(u);
                return;
            }
            if (u != null)
            {
                string s = $"{u.Def.Name}  HP {u.Hp}/{u.MaxHp}";
                if (!u.IsBuilding) s += $" · 공격 {gm.EffectiveAtk(u)} · 주사위 {u.Def.DiceText}";
                if (!u.IsBuilding) s += $"\n<color=#aaaaaa>{gm.CombatSystem.CombatStatText(u)}</color>";
                if (u.Broken)
                    s += $"\n<color=#ff9a6a>망가짐</color> — 효과 없음, 길을 막는 방해물. 클릭해서 선택 → 재건 {Database.RebuildCost(u.Def)}골드 / 철거 {Database.DemolishCost}골드 (공격해서 부술 수도 있음)";
                else if (u.Def.IsObstacle)
                    s += u.Def.LowObstacle
                        ? $"\n<color=#c8b090>낮은 방해물</color> — 길을 막음. 궁수·마법사 등 원거리 공격은 넘어서 쏠 수 있음. 공격해서 부술 수 있음"
                        : $"\n<color=#c8b090>높은 방해물</color> — 길과 원거리 공격을 막음. 공격해서 부술 수 있음";
                if (u.IsNpc) s += $"\n<color=#9fe0d0>{gm.WorldSystem.NpcHint(u)}</color>";
                if (u.Def.IsSpawner) s += u.SpawnerActive ? "\n<color=#d080ff>깨어난 둥지 — 몇 턴마다 몬스터를 낳음. 부수면 큰 보상</color>"
                                                          : $"\n<color=#d080ff>잠든 둥지 — 아군이 {Database.SpawnerRadius}칸 안에 오면 깨어남. 멀수록 강한 몬스터·큰 보상</color>";
                if (u.Def.Pushable)
                    s += gm.Selected != null && gm.Selected.Controllable
                        ? (gm.Selected.Def.PushCost > 0 ? $"\n밀기 [P]: 옆 칸에서 AP {gm.Selected.Def.PushCost} (반대편으로 1칸, 낭떠러지면 떨어짐)" : $"\n<color=#999999>{gm.Selected.Def.Name}은(는) 상자를 밀 수 없음</color>")
                        : "\n밀 수 있음 (힘센 유닛 AP 1, 보통 AP 2)";
                if (u.Def.Unstoppable) s += "\n<color=#c080ff>밀쳐지지 않음 · 처치 보상 없음</color>";
                if (!string.IsNullOrEmpty(u.QuestId)) s += "\n<color=#ffb855>퀘스트 대상</color>";
                if (u.Locked) s += "\n<color=#c0c8f0>잠김 — 풀기 전까지 매 턴 행동 완료 (L)</color>";
                if (u.PatrolPoints != null && !u.Aggro && u.Team == Team.Enemy) s += $"\n<color=#d8c890>순찰 중</color> — {u.PatrolPoints.Count}곳을 오감 (턴당 {Database.PatrolSteps}칸)";
                int hitters = gm.BalanceSystem.AttackersThisTurn(u);
                if (hitters > 0) s += hitters >= Database.GangUpLimit
                    ? $"\n<color=#c8c8d8>포위 한계: 이번 턴 공격자 {hitters}명 — 새 공격자는 피해 {Database.GangUpDamagePct}%</color>"
                    : $"\n<color=#aaaaaa>이번 턴 공격자 {hitters}/{Database.GangUpLimit}명</color>";
                if (u.Vigil) s += "\n<color=#ffc080>경계 — 공격받으면 다음 내 턴 시작에 그 적에게 자동 반격 (K로 해제)</color>";
                if (u.Hotkey > 0) s += $" <color=#aac8ff>[{CommandSystem.HotkeyLabel(u)}]</color>";
                if (u.Order != null) s += u.Order.Kind == OrderKind.Move ? "\n<color=#c9a0ff>이동 예약됨</color>" : $"\n<color=#ff9a8a>공격 예약됨 → {(u.Order.Target != null ? u.Order.Target.Def.Name : "?")}</color>";
                if (u.Stance != Stance.None) s += $"\n<color=#9fd0ff>{ActionSystem.StanceName(u.Stance)}</color>: {ActionSystem.StanceDesc(u.Def, u.Stance)}";
                if (u.Flying) s += " · <color=#9fe8ff>공중</color>";
                if (u.Def.Boss) s += $"\n<color=#ff8a5a>{u.Def.Desc}</color>";
                int strong = gm.WorldSystem.DistStrengthPct(u);
                if (strong > 0) s += $"\n<color=#ff9a6a>{(gm.Map.MultiFloor ? $"{gm.Map.FloorName(gm.Map.FloorOf(u.Pos))} · 깊은 곳" : "야영지에서 먼")} 개체: 체력 +{strong}%</color> <color=#ffb855>(보상 +{gm.WorldSystem.DistRewardPct(u)}%)</color>";
                if (gm.DayNightSystem.IsNight && u.Team == Team.Enemy && !u.IsBuilding) s += $" <color=#8fa8ff>밤 공격 +{Database.NightEnemyAtk}</color>";
                var other = gm.UnitAtLayer(p, !u.Flying);
                if (other != null && hoverUnit == u) s += $"\n(같은 칸: {other.Def.Name})";
                var st = u.StatusText();
                if (st.Length > 0) s += $"\n{st}";
                if (u.IsBuilding && !u.Broken && !u.Def.IsObstacle && !string.IsNullOrEmpty(u.Def.Desc)) s += $"\n{u.Def.Desc}";
                if (u.IsNeutral && gm.Selected != null && gm.Selected.IsPlayer && gm.Selected.Rolled && !gm.Selected.IsBuilding && !u.Broken)
                {
                    var nb = gm.OrderSystem.HitWith(gm.Selected, u);
                    if (nb != null && gm.Selected.Ap >= gm.CombatSystem.ApCostOf(nb, gm.Selected))
                        s += $"\n클릭: {nb.Name} (AP {gm.CombatSystem.ApCostOf(nb, gm.Selected)}, 피해 {gm.EffectiveAtk(gm.Selected)})";
                }
                else if (u.Team == Team.Enemy)
                {
                    var names = new List<string>();
                    foreach (var id in u.Abilities) names.Add(Database.Ability(id).Name);
                    s += $"\n스킬: {string.Join(", ", names)}";
                    if (gm.Selected != null && gm.Selected.Controllable && (!gm.Selected.Rolled || gm.Selected.SummonSick) && !gm.Selected.Locked)
                        s += "\n<color=#ff9a8a>클릭: 공격 예약</color> (턴을 넘기면 자동으로 굴려 다가가 공격)";
                    if (gm.Selected != null && gm.Selected.Controllable && gm.Selected.Rolled)
                    {
                        var basic = BasicOf(gm.Selected);
                        string repWhy = null;
                        var rep = gm.ActionSystem.CanAct(gm.Selected) ? gm.CommandSystem.ClickAttackFor(gm.Selected, u, out repWhy) : basic;
                        if (rep == null) s += $"\n<color=#ff9a7a>{repWhy}</color> <color=#aaaaaa>(일반 공격은 Q)</color>";
                        else if (rep != basic) s += $"\n클릭: <color=#ffb855>{rep.Name}</color> (마지막 공격 반복, AP {gm.CombatSystem.ApCostOf(rep, gm.Selected)})";
                        else if (GameManager.RangeDist(gm.Selected.Pos, u.Pos) < basic.MinRange && OrderSystem.MeleeFallback(gm.Selected, basic) is AbilityDef mf)
                            s += $"\n클릭: 물러서서 {basic.Name} <color=#aaaaaa>(물러설 AP가 없으면 {mf.Name}, AP {gm.CombatSystem.ApCostOf(mf, gm.Selected)})</color>";
                        else if (GameManager.RangeDist(gm.Selected.Pos, u.Pos) > basic.Range) s += gm.CommandSystem.CanApproach(basic, gm.Selected, u) ? $"\n클릭: 다가가서 {basic.Name}" : "\n사거리 밖";
                        else if (!gm.OrderSystem.InAttackRange(gm.Selected, basic, u)) s += "\n높은 장애물에 가로막힘";
                        else if (gm.Selected.Ap < gm.CombatSystem.ApCostOf(basic, gm.Selected)) s += $"\nAP 부족 ({basic.Name}: AP {gm.CombatSystem.ApCostOf(basic, gm.Selected)})";
                        else s += $"\n클릭: {basic.Name} (AP {gm.CombatSystem.ApCostOf(basic, gm.Selected)}, 피해 {gm.EffectiveAtk(gm.Selected)}, " +
                                  $"<color=#9fd0ff>명중 {gm.CombatSystem.HitChance(gm.Selected, u)}%</color>, <color=#ffb855>치명 {gm.CombatSystem.CritChance(gm.Selected)}%</color>)";
                    }
                }
                HoverInfo = s;
                return;
            }

            string tile = TileInfo(p);
            var sel = gm.Selected;
            if (sel != null && reachDist.TryGetValue(p, out int cost))
                HoverInfo = $"이동 (AP {cost})" + (tile != null ? $" · {tile}" : "");
            else if (gm.OrderSystem.IsGrouped && gm.Map.IsPassable(p, false))
                HoverInfo = $"클릭: 그룹 이동 ({gm.OrderSystem.Group.Count}명, 가까운 유닛부터)" + (tile != null ? $"\n{tile}" : "");
            else if (sel != null && sel.Controllable && (!sel.Rolled || sel.SummonSick) && !sel.Locked && (gm.Map.IsPassable(p, sel.Flying) || !gm.FogSystem.IsExplored(p)) && p != sel.Pos)
                HoverInfo = $"<color=#c9a0ff>클릭: 이동 예약</color>" + (gm.OrderSystem.previewOrderPath != null ? $" ({gm.OrderSystem.previewOrderPath.Count}칸)" : " <color=#ff6a5a>— 갈 수 없음 (아는 길이 없음)</color>") + (tile != null ? $"\n{tile}" : "");
            else if (ShowMoveOptions && gm.Map.IsPassable(p, sel.Flying) && p != sel.Pos && gm.UnitAt(p) == null)
                HoverInfo = $"<color=#9fd0ff>클릭: 그쪽으로 갈 수 있는 데까지 이동 (AP {sel.Ap - gm.TacticsSystem.MoveApExtra(sel)})</color>" + (tile != null ? $"\n{tile}" : "");
            else if (sel != null && sel.Controllable && sel.Rolled && sel.MoveSpent && gm.Map.IsPassable(p, sel.Flying) && tile == null)
                HoverInfo = "<color=#999999>공격을 주고받아 이번 턴엔 더 이동할 수 없습니다</color>";
            else HoverInfo = tile;
        }
    }
}
