using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DungeonDice
{
    /// <summary>입력, 선택 모드(스킬/카드 대상 지정), 타일 하이라이트, 툴팁.</summary>
    public partial class GameManager
    {
        public int SelectedCard { get; private set; } = -1;
        public int SelectedAbility { get; private set; } = -1;
        public string HoverInfo { get; private set; }
        public Unit HoverUnit => hoverUnit;

        static readonly Key[] AbilityKeys = { Key.Q, Key.E, Key.F };

        static readonly Color SpawnBaseCol = new Color(0.3f, 0.55f, 1f, 0.16f);
        static readonly Color SummonCol = new Color(0.3f, 0.6f, 1f, 0.5f);
        static readonly Color BuildCol = new Color(1f, 0.7f, 0.25f, 0.45f);
        static readonly Color MoveCol = new Color(0.55f, 0.55f, 0.55f, 0.45f);   // 이동 가능: 회색 + 흰 테두리
        static readonly Color MoveTrapCol = new Color(0.75f, 0.4f, 0.35f, 0.5f); // 이동 가능하지만 함정
        static readonly Color AttackCol = new Color(1f, 0.2f, 0.15f, 0.5f);
        static readonly Color TargetCol = new Color(1f, 0.6f, 0.2f, 0.32f);
        static readonly Color AreaHarmCol = new Color(1f, 0.15f, 0.1f, 0.6f);
        static readonly Color AreaHelpCol = new Color(0.4f, 1f, 0.5f, 0.55f);
        static readonly Color ReserveCol = new Color(0.75f, 0.45f, 1f, 0.45f);
        static readonly Color SelectedCol = new Color(1f, 0.9f, 0.3f, 0.35f);

        Vector2Int? hoverTile;
        Unit hoverUnit;
        readonly Dictionary<Vector2Int, int> reachDist = new Dictionary<Vector2Int, int>();
        readonly Dictionary<Vector2Int, Vector2Int> reachParent = new Dictionary<Vector2Int, Vector2Int>();
        readonly HashSet<Vector2Int> validTargets = new HashSet<Vector2Int>();
        readonly HashSet<Vector2Int> areaPreview = new HashSet<Vector2Int>();

        void ClearModes()
        {
            SelectedCard = -1;
            SelectedAbility = -1;
            DisarmMode = false;
            DevKillMode = false;
            PushMode = false;
            DevSpawnDef = null;
            DevTeleportMode = false;
            DevTeleportUnit = null;
            DevPlace = DevPlaceKind.None;
        }

        public void Select(Unit u)
        {
            Selected = u;
            Group.Clear();
            ClearModes();
            radialSuppressed = false;
            radialFor = null;   // 원형 메뉴는 처음 단계부터
        }

        public bool UiBlocksKeys => ui != null && ui.UiBlocksKeys;

        // 드래그 범위 선택 (화면 픽셀 좌표, 아래가 0)
        Vector2? dragStart;
        public Rect? DragScreenRect { get; private set; }
        const float DragThreshold = 10f;

        public AbilityDef SelectedAbilityDef =>
            Selected != null && SelectedAbility >= 0 && SelectedAbility < Selected.Abilities.Length
                ? Database.Ability(Selected.Abilities[SelectedAbility]) : null;

        /// <summary>현재 대상 지정 중인 스킬 (유닛 스킬 또는 스킬 카드).</summary>
        AbilityDef TargetingAbility => SelectedCard >= 0 ? SelectedCardAbility : SelectedAbilityDef;
        Unit TargetingCaster => SelectedCard >= 0 ? null : Selected;

        // ── 메인 루프 ─────────────────────────────────────
        void Update()
        {
            if (Map == null) return;
            TickPlayTime();
            UpdateWaveVisuals();
            UpdateGimmickVisuals();
            UpdateFeel();
            UpdatePopups();
            UpdateCamera();
            UpdateFog();
            UpdateHover();
            UpdateHighlights();
            ComputeHoverInfo();
            ComputePreviews();
            AppendPreviewInfo();
            UpdateSelectionRing();
            UpdateGroupRings();
            UpdateSilhouettes();
            UpdatePlacementPreview();
            UpdateArrows(ShowMoveOptions);
            UpdateOutlines();
            UpdateAutoPass();
            if (synDirty && !Busy) { synDirty = false; RefreshSynergies(); }

            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) { Escape(); return; }
            if (kb != null && kb.f1Key.wasPressedThisFrame && DevAccess.Allowed) ui.DevOpen = !ui.DevOpen;   // 개발자 PC에서만
            if (kb != null && kb.iKey.wasPressedThisFrame && !ui.TypingText) ui.ToggleItemHand();          // 아이템 카드 ↔ 유닛·스킬·건물 카드
            SyncHeldTorches();
            if (ui.MenuOpen) { dragStart = null; DragScreenRect = null; return; }
            HandleSpeedKeys(kb);
            if (kb != null && kb.hKey.wasPressedThisFrame) ui.ShowHelp = !ui.ShowHelp;
            if (kb != null && kb.rKey.wasPressedThisFrame && IsOver) { NewGame(); return; }
            // F5 = 지금 판의 슬롯에 저장 (없으면 첫 빈 슬롯, 그것도 없으면 슬롯 1) · F9 = 지금 판의 슬롯 불러오기
            if (kb != null && kb.f5Key.wasPressedThisFrame) SaveGame(QuickSlot());
            if (kb != null && kb.f9Key.wasPressedThisFrame) { int q = QuickSlot(); if (SaveSystem.Exists(q)) LoadGame(q); else AddLog($"슬롯 {q}에 저장이 없습니다."); return; }
            if (kb != null && !ui.TypingText) HandleSquadKeys(kb);   // Ctrl+숫자 지정 · 숫자 = 그 부대로 카메라 즉시 이동 (적 턴 · 연출 중에도)
            if (!CanControl) { dragStart = null; DragScreenRect = null; return; }
            if (ActiveNpc != null)
            {
                if (ActiveNpc.Dead || NpcTalker == null || NpcTalker.Dead) CloseNpc();
                if ((mouse != null && mouse.rightButton.wasPressedThisFrame) || TouchInput.LongPressThisFrame) CloseNpc();
                return;
            }

            if (kb != null && !ui.TypingText)   // 개발자 창 입력칸에 숫자를 치는 중이면 단축키 무시
            {
                if (kb.spaceKey.wasPressedThisFrame) RollSelected();
                if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) { RequestEndTurn(); return; }
                if (kb.xKey.wasPressedThisFrame) SkipSelected();
                if (kb.gKey.wasPressedThisFrame) Defend();
                if (kb.nKey.wasPressedThisFrame) NormalStance();
                if (kb.vKey.wasPressedThisFrame) Rest();
                if (kb.bKey.wasPressedThisFrame) Ambush();
                if (kb.lKey.wasPressedThisFrame) ToggleLock();
                if (kb.tKey.wasPressedThisFrame) BeginDisarm();
                if (kb.pKey.wasPressedThisFrame) BeginPush();
                if (kb.rKey.wasPressedThisFrame)
                {
                    var cd = SelectedCardDef;
                    if ((cd != null && cd.Type != CardType.Skill) || DevSpawnDef != null) RotatePlacement();   // 설치 실루엣 회전
                    else SelectAbility(3);
                }
                if (kb.backspaceKey.wasPressedThisFrame) CancelSelectedOrders();
                if (kb.tabKey.wasPressedThisFrame) CycleUnit();
                if (kb.kKey.wasPressedThisFrame) ToggleVigil();
                HandleNumberKeys(kb);   // Ctrl+숫자: 유닛 지정 · 숫자: 지정 유닛으로 (없으면 카드)
                for (int i = 0; i < AbilityKeys.Length; i++)
                    if (kb[AbilityKeys[i]].wasPressedThisFrame) SelectAbility(i);
            }

            // 터치: 탭 = 클릭, 길게 누르기 = 취소, 끌기 = 카메라 이동 (범위 선택 대신)
            if (TouchInput.Active)
            {
                dragStart = null;
                DragScreenRect = null;
                if (TouchInput.PressedThisFrame) touchOnUi = ui.IsPointerOverUI();
                if (TouchInput.LongPressThisFrame && !touchOnUi) Cancel();
                if (TouchInput.TapThisFrame && !touchOnUi && !ui.IsPointerOverUI()) HandleClick();
            }
            else if (mouse != null)
            {
                if (mouse.rightButton.wasPressedThisFrame) { dragStart = null; DragScreenRect = null; Cancel(); }
                var mp = mouse.position.ReadValue();
                if (mouse.leftButton.wasPressedThisFrame && !ui.IsPointerOverUI()) dragStart = mp;
                if (dragStart.HasValue && mouse.leftButton.isPressed)
                {
                    var a = dragStart.Value;
                    DragScreenRect = (mp - a).magnitude > DragThreshold && SelectedCard < 0 && SelectedAbility < 0
                        ? Rect.MinMaxRect(Mathf.Min(a.x, mp.x), Mathf.Min(a.y, mp.y), Mathf.Max(a.x, mp.x), Mathf.Max(a.y, mp.y))
                        : (Rect?)null;
                }
                if (dragStart.HasValue && mouse.leftButton.wasReleasedThisFrame)
                {
                    var box = DragScreenRect;
                    dragStart = null;
                    DragScreenRect = null;
                    if (box.HasValue) BoxSelect(box.Value);
                    else HandleClick();
                }
            }
        }

        /// <summary>이번 터치가 UI 위에서 시작됨 (카메라를 움직이거나 월드를 클릭하지 않음).</summary>
        bool touchOnUi;
        public bool TouchOnUi => touchOnUi && TouchInput.Down;

        /// <summary>화면 버튼용: Esc와 같음.</summary>
        public void EscapePressed() => Escape();
        /// <summary>화면 버튼용: Tab과 같음 (다음 유닛).</summary>
        public void NextUnit() => CycleUnit();

        /// <summary>Esc: 열린 창 닫기 → 선택 모드 취소 → 메뉴 열기.</summary>
        void Escape()
        {
            if (ui.TypingText) { GUIUtility.keyboardControl = 0; return; }   // 입력칸 입력 끝내기
            if (ui.armedItem >= 0) { ui.armedItem = -1; return; }              // 집어 든 아이템 카드 내려놓기
            if (ui.MenuOpen) { ui.MenuOpen = false; return; }
            if (ui.DevOpen) { ui.DevOpen = false; return; }
            if (ActiveNpc != null) { CloseNpc(); return; }
            if (EndTurnConfirmOpen) { CancelEndTurn(); return; }
            if (SelectedCard >= 0 || SelectedAbility >= 0 || DisarmMode || DevKillMode || PushMode || DevSpawnDef != null || DevTeleportMode || DevPlace != DevPlaceKind.None) { ClearSticky(); ClearModes(); return; }
            // 원형 행동 메뉴의 하위 단계(전투▶ · 특수▶) → 첫 단계로
            if (Selected != null && RadialPage != "root") { RadialPage = "root"; AudioManager.Sfx(Sounds.Click, 0.4f); return; }
            // 선택 해제 (원형 행동 메뉴도 함께 닫힘)
            if (Selected != null || Group.Count > 0) { Selected = null; Group.Clear(); ClearModes(); return; }
            ui.MenuOpen = true;
        }

        void Cancel()
        {
            if (EndTurnConfirmOpen) { CancelEndTurn(); return; }
            if (SelectedCard >= 0 || SelectedAbility >= 0 || DisarmMode || DevKillMode || PushMode || DevSpawnDef != null || DevTeleportMode || DevPlace != DevPlaceKind.None) { ClearSticky(); ClearModes(); }
            else { Selected = null; Group.Clear(); }
        }

        // ── 명령 (UI에서도 호출) ──────────────────────────
        public void RollSelected()
        {
            if (!CanControl) return;
            if (IsGrouped) { ClearModes(); StartCoroutine(PlayerAction(GroupRoll())); return; }
            if (Selected == null || !Selected.Controllable) { AddLog("주사위를 굴릴 유닛을 선택하세요."); return; }
            if (Selected.Locked) { AddLog($"{Selected.Def.Name}은(는) 잠겨 있습니다. (L: 잠금 해제)"); return; }
            if (Selected.SummonSick) { AddLog($"{Selected.Def.Name}: 소환된 턴에는 행동할 수 없습니다."); return; }
            if (Selected.StunnedThisTurn) { AddLog($"{Selected.Def.Name}은(는) 기절해서 이번 턴에 행동할 수 없습니다."); return; }
            if (Selected.Rolled) { AddLog($"{Selected.Def.Name}은(는) 이번 턴에 이미 주사위를 굴렸습니다."); return; }
            ClearModes();
            StartCoroutine(PlayerAction(RollAndRunOrder(Selected)));   // 예약이 있으면 굴린 뒤 바로 실행
        }

        public void SelectAbility(int i)
        {
            if (!CanControl || Selected == null || !Selected.Controllable) return;
            if (i < 0 || i >= Selected.Abilities.Length) return;
            if (Selected.Locked) { AddLog($"{Selected.Def.Name}은(는) 잠겨 있습니다. (L: 잠금 해제)"); return; }
            if (Selected.Vigil) { AddLog($"{Selected.Def.Name}은(는) 경계 중입니다. (K: 경계 해제)"); return; }
            var ab = Database.Ability(Selected.Abilities[i]);
            if (!Selected.Rolled) { AddLog("먼저 주사위를 굴리세요. (Space)"); return; }
            if (!CanAct(Selected)) { AddLog($"{StanceName(Selected.Stance)} 중에는 행동할 수 없습니다. (N: 일반으로)"); return; }
            if (Selected.Ap < ApCostOf(ab, Selected)) { AddLog($"AP가 부족합니다. ({ab.Name}: AP {ApCostOf(ab, Selected)})"); return; }
            if (Selected.Mp < ab.MpCost) { AddLog($"MP가 부족합니다. ({ab.Name}: MP {ab.MpCost}, 보유 {Selected.Mp}) — 휴식[V]으로 MP를 채우세요."); return; }

            if (TryStickyAbility(i, ab)) return;   // 더블클릭: 이번 턴 동안 선택 유지
            if (ab.IsInstant)
            {
                ClearModes();
                StartCoroutine(PlayerAction(Cast(ab, Selected, Team.Player, Selected.Pos)));
                return;
            }
            if (ValidTargets(ab, Selected, Team.Player).Count == 0) { AddLog($"{ab.Name}: 사거리 안에 대상이 없습니다."); return; }
            SelectedCard = -1;
            SelectedAbility = SelectedAbility == i ? -1 : i;
        }

        void CycleUnit()
        {
            var players = Units.FindAll(u => u.Controllable && !u.Locked);
            if (players.Count == 0) return;
            int start = Selected != null ? players.IndexOf(Selected) : -1;
            for (int i = 1; i <= players.Count; i++)
            {
                var c = players[(start + i + players.Count) % players.Count];
                if (!c.Exhausted) { Select(c); PanCameraTo(c.Pos); return; }
            }
            var next = players[(start + 1 + players.Count) % players.Count];
            Select(next);
            PanCameraTo(next.Pos);   // Tab: 그 유닛으로 카메라 이동
        }

        IEnumerator PlayerAction(IEnumerator action)
        {
            Busy = true;
            yield return action;
            Busy = false;
            CheckVictory();

            if (Phase == GamePhase.Player && !IsGrouped && (Selected == null || Selected.Dead || Selected.Exhausted))
            {
                var next = FirstPlayerUnit(u => !u.Rolled);
                if (next != null) Select(next);
                else if (Selected != null && Selected.Dead) Selected = null;
            }
        }

        static int QuickSlot()
        {
            if (SaveSystem.CurrentSlot > 0) return SaveSystem.CurrentSlot;
            int e = SaveSystem.FirstEmpty();
            return e > 0 ? e : SaveSystem.FirstSlot;
        }

        /// <summary>마우스 아래 유닛 (몸체 우선, 없으면 칸 위의 보이는 유닛).</summary>
        Unit HoveredUnitOrAt(Vector2Int p) => hoverUnit != null ? hoverUnit : PickAt(p, x => Seen(x));

        AbilityDef BasicOf(Unit u) => u != null && u.Abilities.Length > 0 ? Database.Ability(u.Abilities[0]) : null;

        void HandleClick()
        {
            if (!hoverTile.HasValue) return;
            var p = hoverTile.Value;
            var u = HoveredUnitOrAt(p);

            if (DevKillMode)
            {
                if (u != null) DevKill(u);
                else AddLog("[개발자] 유닛을 클릭하세요 (우클릭 취소)");
                return;
            }
            if (DevTeleportMode) { DevTeleportClick(p, hoverUnit ?? PickAt(p, x => true)); return; }
            if (DisarmMode) { TryDisarmAt(p); return; }
            if (PushMode) { TryPushAt(p); return; }
            if (DevSpawnDef != null) { DevSpawnAt(p); return; }
            if (DevPlace != DevPlaceKind.None) { DevPlaceAt(p); return; }

            // 같은 적을 빠르게 두 번 클릭 = 더블클릭 (굴리기 전이면 굴리고 바로 공격)
            bool foe = u != null && (u.Team == Team.Enemy || (u.IsNeutral && u.Def.IsObstacle && !u.IsNpc));   // 방해물도 공격 대상
            bool dblEnemy = foe && u == lastEnemyClick && Time.unscaledTime - lastEnemyClickTime < DoubleClickTime;
            lastEnemyClick = foe && !dblEnemy ? u : null;
            lastEnemyClickTime = Time.unscaledTime;

            // NPC(우호)는 공격 대상이 아니다: 스킬/카드를 고른 상태여도 NPC를 누르면 대화
            if (u != null && IsFriendlyNpc(u) && !(SelectedCard >= 0 && SelectedCardDef != null && SelectedCardDef.Type == CardType.Skill && !IsHarmful(SelectedCardAbility)))
            {
                ClearModes();
                if (!TryTalk(u)) { Selected = u; Group.Clear(); AddLog($"{u.Def.Name}: 아군 유닛을 바로 옆에 두고 클릭하면 대화합니다."); }
                return;
            }

            if (SelectedCard >= 0)
            {
                TryPlayCard(SelectedCard, p);
                return;
            }

            var ab = SelectedAbilityDef;
            if (ab != null)
            {
                if (IsValidTarget(ab, Selected, Team.Player, p))
                {
                    var caster = Selected;
                    int idx = SelectedAbility;
                    SelectedAbility = -1;
                    CancelOrder(caster);
                    StartCoroutine(PlayerAction(CastKeep(ab, caster, p, hoverUnit, idx)));
                }
                else if (u != null && u.IsPlayer && u != Selected && ab.Target != TargetKind.Ally && ab.Target != TargetKind.AllyUnit)
                    Select(u);
                else AddLog($"{ab.Name}: 유효한 대상이 아닙니다." + (ab.Range >= 2 ? " (높은 장애물에 가로막혔을 수 있음)" : ""));
                return;
            }

            // Shift+클릭: 그룹 선택에 넣기/빼기
            if (u != null && u.Controllable && ShiftHeld) { ToggleGroup(u); return; }

            // NPC: 옆에 아군이 있으면 대화
            if (u != null && ((u.IsNpc && u.IsNeutral) || (u.Def.Npc == NpcKind.Bandit && u.Team == Team.Enemy && !u.Aggro)))
            {
                bool attackIt = u.Team == Team.Enemy && Selected != null && Selected.Controllable && Selected.Rolled && ShiftHeld;
                if (!attackIt)
                {
                    if (!TryTalk(u)) { Selected = u; Group.Clear(); ClearModes(); AddLog($"{u.Def.Name}: 아군 유닛을 바로 옆에 두고 클릭하면 대화합니다."); }
                    return;
                }
            }

            if (IsGrouped) { GroupClick(p, u, dblEnemy); return; }

            var sel = Selected;
            bool commander = sel != null && sel.Controllable && !sel.Dead;

            // 잠금/경계 중인 유닛에게 이동·공격 명령: 풀고 그대로 실행(행동을 마친 상태면 예약)
            if (commander && (sel.Locked || sel.Vigil) &&
                ((hoverUnit == null && u == null && p != sel.Pos && Map.IsPassable(p, sel.Flying)) || (u != null && u.Team == Team.Enemy && Seen(u))))
                ReleaseForCommand(sel);

            // 주사위를 굴리기 전(또는 소환되어 이번 턴 행동 완료): 바닥 클릭 = 이동 예약, 적 클릭 = 공격 예약
            if (commander && (!sel.Rolled || sel.SummonSick) && !sel.Locked && !sel.StunnedThisTurn)
            {
                if (u == null && p != sel.Pos && Map.IsPassable(p, sel.Flying))
                {
                    // 굴리기 전: 이동 명령 = 주사위를 굴리고 바로 그쪽으로 이동 (소환된 턴이면 예약만)
                    if (!sel.Rolled && !sel.SummonSick)
                    {
                        ClearModes();
                        SetMoveOrder(sel, p, true);
                        if (sel.Order != null) StartCoroutine(PlayerAction(RollAndRunOrder(sel)));
                        return;
                    }
                    SetMoveOrder(sel, p);
                    return;
                }
                if (u != null && u.Team == Team.Enemy && Seen(u))
                {
                    // 더블클릭: 주사위를 자동으로 굴리고 바로 다가가 공격
                    if (dblEnemy && !sel.Rolled && !sel.SummonSick)
                    {
                        ClearModes();
                        SetAttackOrder(sel, u, true);
                        StartCoroutine(PlayerAction(RollAndRunOrder(sel)));
                        return;
                    }
                    SetAttackOrder(sel, u);
                    if (!sel.Rolled && !sel.SummonSick) AddLog("<color=#aaaaaa>적을 한 번 더 클릭(더블클릭)하면 바로 굴려서 공격</color>");
                    return;
                }
            }

            // 유닛 몸체가 아닌 바닥을 클릭했고 이동 가능한 칸이면 이동 (다른 층의 유닛이 있는 칸 포함)
            if (hoverUnit == null && commander && sel.Rolled && p != sel.Pos && reachDist.TryGetValue(p, out int moveCost))
            {
                var mpath = BuildPath(p, reachParent, sel.Pos);
                sel.Ap -= moveCost + MoveApExtra(sel);
                sel.MovedThisTurn += mpath.Count;
                DarkMoveCheck(sel, p);
                CancelOrder(sel, OrderKind.Move);
                StartCoroutine(PlayerAction(MoveAlong(sel, mpath)));
                return;
            }

            // 이동 범위 밖의 바닥을 클릭: 그쪽으로 길을 따라 갈 수 있는 데까지 이동
            if (hoverUnit == null && u == null && commander && sel.Rolled && !sel.Locked && !sel.MoveSpent && !sel.StunnedThisTurn &&
                sel.Stance == Stance.None && sel.Ap - MoveApExtra(sel) > 0 && p != sel.Pos && Map.IsPassable(p, sel.Flying))
            {
                var full = OrderPathTo(sel, p);
                if (full != null && full.Count > 0)
                {
                    CancelOrder(sel, OrderKind.Move);
                    StartCoroutine(PlayerAction(WalkPartOf(sel, full)));
                    return;
                }
                AddLog($"{sel.Def.Name}: 그곳까지 가는 길이 없습니다.");
                return;
            }

            // 행동을 마친 유닛(굴렸고 AP가 없거나 이미 이동함): 바닥 = 이동 예약, 적 = 공격 예약 → 다음 턴을 끝낼 때 자동 실행
            if (commander && sel.Rolled && !sel.Locked)
            {
                bool moveDone = sel.Ap - MoveApExtra(sel) <= 0 || sel.MoveSpent || sel.Stance != Stance.None;
                if (hoverUnit == null && u == null && p != sel.Pos && moveDone && Map.IsPassable(p, sel.Flying)) { SetMoveOrder(sel, p); return; }
                var bas = BasicOf(sel);
                if (u != null && u.Team == Team.Enemy && Seen(u) && bas != null && (sel.Ap < ApCostOf(bas, sel) || !CanAct(sel))) { SetAttackOrder(sel, u); return; }
            }

            if (u != null)
            {
                if (u.IsPlayer) { Select(u); return; }
                // 망가진 건물: 선택해서 재건/철거 (공격하려면 스킬[Q]로 지정)
                if (u.Broken) { Select(u); return; }

                // 적/방해물 클릭 → 일반 공격 (공격할 유닛이 없으면 정보를 보여줌)
                if (u.IsNeutral && (!commander || !sel.Rolled)) { Select(u); return; }
                if (!commander) { Select(u); return; }
                if (sel.Locked) { AddLog($"{sel.Def.Name}은(는) 잠겨 있습니다. (L: 잠금 해제)"); return; }
                if (!sel.Rolled) { AddLog("먼저 주사위를 굴리세요. (Space)"); return; }
                if (!CanAct(sel)) { AddLog($"{StanceName(sel.Stance)} 중에는 공격할 수 없습니다. (N: 일반으로)"); return; }
                if (u.Team == Team.Enemy && ClickAttack(sel, u)) return;   // 마지막으로 쓴 공격 스킬 반복
                var basic = BasicOf(sel);
                if (basic == null) return;
                var hit = HitWith(sel, u);   // 원거리 유닛이 바로 옆이면 단검 찌르기
                if (u.Team == Team.Enemy && hit != basic && sel.Ap >= ApCostOf(basic, sel))
                {
                    // 그룹 선택과 같게: 사거리 밖(또는 가로막힘)이면 다가가서 공격, 원거리 유닛이 붙어 있으면 물러서서 사격
                    // (물러설 AP가 없으면 단검 찌르기), 닿지 못하면 공격 예약 (다음 턴에 이어서)
                    StartCoroutine(PlayerAction(GroupAttack(u, new List<Unit> { sel })));
                    return;
                }
                if (hit == null)
                {
                    if (sel.Ap < ApCostOf(basic, sel)) AddLog($"AP가 부족합니다. ({basic.Name}: AP {ApCostOf(basic, sel)})");
                    else if (RangeDist(sel.Pos, u.Pos) > basic.Range) AddLog("사거리 밖입니다.");
                    else AddLog("높은 장애물에 가로막혀 공격할 수 없습니다. (낮은 장애물은 원거리 공격이 넘어감)");
                    return;
                }
                if (sel.Ap < ApCostOf(hit, sel)) { AddLog($"AP가 부족합니다. ({hit.Name}: AP {ApCostOf(hit, sel)})"); return; }
                CancelOrder(sel, OrderKind.Attack);
                StartCoroutine(PlayerAction(Cast(hit, sel, Team.Player, u.Pos, u)));
                return;
            }

            if (!commander || !Map.IsPassable(p, sel.Flying)) return;
            if (p == sel.Pos) return;
            if (sel.Locked) { AddLog($"{sel.Def.Name}은(는) 잠겨 있습니다. (L: 잠금 해제)"); return; }
            if (!sel.Rolled) { AddLog("먼저 주사위를 굴리세요. (Space)"); return; }
            if (sel.MoveSpent) { AddLog($"{sel.Def.Name}: 이번 턴엔 더 이동할 수 없습니다 (공격을 주고받았거나 어둠 속에서 이미 이동함)."); return; }
            if (sel.Stance != Stance.None) { AddLog($"{StanceName(sel.Stance)} 중에는 이동할 수 없습니다. (N: 일반으로)"); return; }
            AddLog("AP가 부족해 이동할 수 없습니다.");
        }

        /// <summary>p에서 가장 가까운 빈 칸 (p 포함, taken 제외).</summary>
        Vector2Int? NearestOpenTile(Vector2Int p, bool flying, HashSet<Vector2Int> taken)
        {
            for (int d = 0; d <= 4; d++)
                for (int dx = -d; dx <= d; dx++)
                for (int dy = -d; dy <= d; dy++)
                {
                    if (Mathf.Abs(dx) + Mathf.Abs(dy) != d) continue;
                    var q = p + new Vector2Int(dx, dy);
                    if (taken.Contains(q) || !Map.IsPassable(q, flying)) continue;
                    var occ = UnitAtLayer(q, flying);
                    if (occ != null && !occ.Controllable) continue;
                    if (occ != null && occ.Controllable && !Group.Contains(occ)) continue;
                    return q;
                }
            return null;
        }

        // ── 호버 / 하이라이트 ─────────────────────────────
        /// <summary>
        /// 유닛 몸체(콜라이더)를 먼저 찾고, 없으면 바닥 평면과의 교점으로 칸을 구한다 (칸별 콜라이더 없음).
        /// 시야 밖(어둠)의 적은 콜라이더가 꺼져 있어 잡히지 않는다.
        /// </summary>
        void UpdateHover()
        {
            hoverTile = null;
            hoverUnit = null;
            var pp = TouchInput.PointerPosition();
            if (!pp.HasValue || Cam == null || ui.IsPointerOverUI()) return;
            if (TouchInput.Active && !TouchInput.Down && !TouchInput.TapThisFrame) return;   // 터치: 손을 떼면 가리키는 곳 없음

            var ray = Cam.ScreenPointToRay(pp.Value);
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
            var plane = new Plane(Vector3.up, new Vector3(0f, FloorY, 0f));
            if (!plane.Raycast(ray, out float enter)) return;
            var w = ray.GetPoint(enter);
            var p = new Vector2Int(Mathf.RoundToInt(w.x), Mathf.RoundToInt(-w.z));
            if (Map.InBounds(p) && IsExplored(p)) hoverTile = p;
        }

        bool ShowMoveOptions =>
            CanControl && SelectedCard < 0 && SelectedAbility < 0 &&
            Selected != null && Selected.Controllable && !Selected.Locked && !Selected.MoveSpent && !IsGrouped && !DisarmMode &&
            Selected.Rolled && Selected.Ap > 0 && Selected.Stance == Stance.None;

        static readonly Color AuraCol = new Color(1f, 0.6f, 0.2f, 0.12f);
        static readonly Color HealAuraCol = new Color(0.4f, 1f, 0.5f, 0.12f);
        static readonly Color DisarmCol = new Color(1f, 0.85f, 0.2f, 0.55f);
        static readonly Color GroupCol = new Color(0.45f, 0.85f, 1f, 0.3f);

        /// <summary>건물 효과 범위 (선택한 건물 또는 건설하려는 건물).</summary>
        void HlAura(Vector2Int c, UnitDef def)
        {
            int r = def.AtkAura > 0 ? def.AuraRange : def.HealAura > 0 ? def.HealAuraRange : 0;
            if (r <= 0) return;
            var col = def.AtkAura > 0 ? AuraCol : HealAuraCol;
            for (int dx = -r; dx <= r; dx++)
            for (int dy = -r; dy <= r; dy++)
            {
                var q = c + new Vector2Int(dx, dy);
                if (Map.InBounds(q) && Map.Get(q) != TileType.Wall && IsExplored(q) && !hlColor.ContainsKey(q)) Hl(q, col);
            }
        }

        readonly Dictionary<Vector2Int, Color> hlColor = new Dictionary<Vector2Int, Color>();
        readonly HashSet<Vector2Int> hlFrame = new HashSet<Vector2Int>();

        void Hl(Vector2Int p, Color c, bool frame = false)
        {
            hlColor[p] = c;
            if (frame) hlFrame.Add(p);
        }

        /// <summary>하이라이트할 칸만 모아서 한 장의 메시로 그린다 (큰 맵에서도 칸 수와 무관하게 가벼움).</summary>
        void UpdateHighlights()
        {
            if (cells == null) return;
            reachDist.Clear();
            reachParent.Clear();
            validTargets.Clear();
            areaPreview.Clear();
            hlColor.Clear();
            hlFrame.Clear();

            foreach (var sp in spawnTiles) Hl(sp, SpawnBaseCol);

            bool showMove = ShowMoveOptions;
            if (showMove)
            {
                ComputeReach(Selected, Selected.Ap - MoveApExtra(Selected), reachDist, reachParent);
                foreach (var k in new List<Vector2Int>(reachDist.Keys))
                    if (k == Selected.Pos || UnitAtLayer(k, Selected.Flying) is Unit o && !(o.Team != Selected.Team && !o.IsBuilding && !Seen(o))) reachDist.Remove(k);   // 못 보는 적이 있는 칸은 남긴다 (위치가 드러나지 않게, 가다가 부딪힘)
            }

            var card = CanControl ? SelectedCardDef : null;
            var tab = CanControl ? TargetingAbility : null;
            if (tab != null && !tab.IsInstant)
            {
                foreach (var t in ValidTargets(tab, TargetingCaster, Team.Player)) validTargets.Add(t);
                if (hoverTile.HasValue && validTargets.Contains(hoverTile.Value))
                    foreach (var t in AreaTiles(tab, TargetingCaster, Team.Player, hoverTile.Value)) areaPreview.Add(t);
            }

            if (card != null && card.Type == CardType.Unit)
            {
                bool fly = CardFlying(card);
                foreach (var p in SummonCandidates()) if (IsSummonTile(p, fly)) Hl(p, SummonCol);
            }
            else if (card != null && card.Type == CardType.Building)
            {
                var bdef = Database.Unit(SelectedCardDef.Ref);
                foreach (var p in BuildCandidates(bdef)) if (IsBuildTile(p, bdef)) Hl(p, BuildCol);
                if (hoverTile.HasValue && IsBuildTile(hoverTile.Value, bdef)) HlAura(hoverTile.Value, bdef);
            }
            else if (DisarmMode && Selected != null)
            {
                foreach (var p in DisarmableTraps(Selected)) Hl(p, DisarmCol, true);
            }
            else if (PushMode && Selected != null)
            {
                foreach (var t in PushTargets(Selected)) { Hl(t.box.Pos, DisarmCol, true); Hl(t.to, new Color(1f, 1f, 1f, 0.2f)); }
            }
            else if (tab != null)
            {
                bool harmful = IsHarmful(tab);
                foreach (var p in validTargets) Hl(p, TargetCol);
                foreach (var p in areaPreview) Hl(p, harmful ? AreaHarmCol : AreaHelpCol);
            }
            else if (showMove)
            {
                foreach (var p in reachDist.Keys)
                    Hl(p, !Selected.Flying && Map.Traps.ContainsKey(p) ? MoveTrapCol : MoveCol, true);
                foreach (var o in Units)
                    if (o.Team == Team.Enemy && !o.Dead && Seen(o) && HitWith(Selected, o) is AbilityDef h && Selected.Ap >= ApCostOf(h, Selected))
                    {
                        Hl(o.Pos, AttackCol);
                        hlFrame.Remove(o.Pos);
                    }
            }
            else if (CanControl && Selected != null && Selected.Controllable && Selected.Rolled && !IsGrouped && CanAct(Selected))
            {
                // 이동은 끝났지만 공격은 가능
                foreach (var o in Units)
                    if (o.Team == Team.Enemy && !o.Dead && Seen(o) && HitWith(Selected, o) is AbilityDef h && Selected.Ap >= ApCostOf(h, Selected)) Hl(o.Pos, AttackCol);
            }

            if (Selected != null && !Selected.Dead && Selected.IsBuilding && !Selected.Broken && Selected.IsPlayer) HlAura(Selected.Pos, Selected.Def);
            if (IsGrouped) foreach (var g in Group) if (g != null && !g.Dead && !hlColor.ContainsKey(g.Pos)) Hl(g.Pos, GroupCol);

            if (Selected != null && !Selected.Dead && (!hlColor.TryGetValue(Selected.Pos, out var sc) || sc.a < 0.3f))
                Hl(Selected.Pos, SelectedCol);
            if (hoverTile.HasValue)
            {
                var hp = hoverTile.Value;
                Hl(hp, hlColor.TryGetValue(hp, out var hc) && hc.a > 0 ? Color.Lerp(hc, Color.white, 0.25f) : new Color(1, 1, 1, 0.15f),
                    hlFrame.Contains(hp));
            }

            foreach (var r in Reservations) if (CanControl) Hl(r.Target, ReserveCol, true);   // 예약된 카드의 대상
            RebuildHighlightMesh(hlColor, hlFrame);
        }

        /// <summary>유닛 카드를 놓을 수 있을지 검사할 칸: 소환 구역 + 본진 주변.</summary>
        IEnumerable<Vector2Int> SummonCandidates()
        {
            foreach (var p in spawnTiles) yield return p;
            foreach (var b in SummonBuildings())
                for (int dx = -b.Def.SummonRadius; dx <= b.Def.SummonRadius; dx++)
                for (int dy = -b.Def.SummonRadius; dy <= b.Def.SummonRadius; dy++)
                    yield return b.Pos + new Vector2Int(dx, dy);
            if (PortalUnit == null || PortalUnit.Dead) yield break;
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            {
                var p = PortalUnit.Pos + new Vector2Int(dx, dy);
                if (Map.Get(p) != TileType.Spawn) yield return p;
            }
        }

        /// <summary>건물을 놓을 수 있을지 검사할 칸: 본진 2칸 이내 + 아군 건물 주변.</summary>
        IEnumerable<Vector2Int> BuildCandidates(UnitDef def = null)
        {
            if (def != null && def.NeedsEmptyRoom) return EmptyRoomCandidates();
            var set = new HashSet<Vector2Int>();
            if (def != null && def.BuildNearUnits)
                foreach (var u in Units)
                    if (u.IsPlayer && !u.IsBuilding && !u.Dead)
                        for (int dx = -1; dx <= 1; dx++)
                        for (int dy = -1; dy <= 1; dy++)
                            set.Add(u.Pos + new Vector2Int(dx, dy));
            if (PortalUnit != null && !PortalUnit.Dead)
                for (int dx = -2; dx <= 2; dx++)
                for (int dy = -2; dy <= 2; dy++)
                    set.Add(PortalUnit.Pos + new Vector2Int(dx, dy));
            foreach (var u in Units)
                if (u.IsPlayer && u.IsBuilding)
                    foreach (var d in Dirs) set.Add(u.Pos + d);
            return set;
        }

        /// <summary>칸에 놓인 것(보물/상자/함정/지형) 설명.</summary>
        string TileInfo(Vector2Int p)
        {
            if (p == Map.Treasure && !TreasureTaken) return $"보물상자 — 유닛을 이동시켜 획득 (+{Database.TreasureGold} 골드)";
            if (Map.Items.TryGetValue(p, out var item))
                return item == ItemType.Gem ? $"<color=#c58cff>다운잼 결정</color> — 밟으면 다운잼 +{Database.GemPickup} (채취)"
                    : item == ItemType.GemShard ? $"<color=#c58cff>다운잼 조각</color> — 밟으면 다운잼 +{Database.GemShardPickup} (주변에 무더기로 흩어져 있음)"
                    : item == ItemType.Torch ? "<color=#ffb060>버려진 횃불</color> — 밟으면 횃불 아이템 카드 (유닛에게 들려 주변을 밝힌다)"
                    : item == ItemType.Herb ? "<color=#9aff7a>약초</color> — 밟으면 체력 4 회복 + 독 해제 (캠프 약초원)"
                    : item == ItemType.Chest
                    ? $"보물 상자 — 열면 +{GenTuning.ChestGold} 골드 + 카드 {GenTuning.ChestCards}장"
                    : $"<color=#c080ff>저주 상자</color> — 시련(악조건)이 닥친다. {GenTuning.TrialTurns}턴을 버티면 영구 강화";
            if (Map.Traps.TryGetValue(p, out var trap))
            {
                string t = trap == TrapType.Spike
                    ? $"<color=#ff8a6a>가시 함정</color> — 지상 유닛이 밟으면 {(IsPlayerTrap(p) ? GenTuning.PlayerTrapDmg : GenTuning.SpikeDmg)} 피해 (공중 유닛 무시)"
                    : $"<color=#9aff7a>독 함정</color> — 지상 유닛이 밟으면 독 {GenTuning.PoisonDmg} × {GenTuning.PoisonTurns}턴 (공중 유닛 무시)";
                if (IsPlayerTrap(p)) t += "\n<color=#9fd0ff>아군 덫 — 적만 발동, 적은 이 덫을 피하지 않음 (한 번 쓰면 사라짐)</color>";
                if (IsGrouped)
                {
                    // 여러 유닛 선택: 유닛별 성공률 (테두리 노랑 = 가장 높음, 빨강 = 낮음)
                    t += $"\n해제 [T]: 옆 칸에서 AP {Database.DisarmAp} · 실패 시 피해 2배";
                    int best = -1;
                    foreach (var g in Group) if (g != null && !g.Dead && g.Controllable) best = Mathf.Max(best, DisarmChanceOf(g));
                    foreach (var g in Group)
                        if (g != null && !g.Dead && g.Controllable)
                            t += $"\n  {(DisarmChanceOf(g) >= best ? "<color=#ffe033>●</color>" : "<color=#ff4a3a>●</color>")} {g.Def.Name} <color=#ffd34d>{DisarmChanceOf(g)}%</color>";
                }
                else if (Selected != null && Selected.Controllable)
                    t += $"\n해제 [T]: 옆 칸에서 AP {Database.DisarmAp} · {Selected.Def.Name} 성공률 <color=#ffd34d>{DisarmChanceOf(Selected)}%</color> · 실패 시 피해 2배" +
                         (DisarmMode && DisarmableTraps(Selected).Contains(p) ? "\n<color=#ffd34d>클릭: 해제 시도</color>" : "");
                return t;
            }
            var gim = GimmickTileInfo(p);   // 계단 · 순간이동 문양 · 뚫린 층 · 기믹
            if (gim != null) return gim;
            switch (Map.Get(p))
            {
                case TileType.Pit: return "낭떠러지 — 공중 유닛만 지나갈 수 있음. 지상 유닛을 밀어 넣으면 추락";
                case TileType.Spawn: return "소환 구역";
            }
            foreach (var q in Quests)
                if (!q.Done && !q.Failed && q.Kind == QuestKind.Escort && q.Dest == p) return "<color=#ffd34d>마차 호위 목적지</color>";
            return null;
        }

        /// <summary>범위 공격이 아군을 맞힐 때 경고 문구.</summary>
        string FriendlyFireWarning(AbilityDef ab)
        {
            if (!FriendlyFire(ab, Team.Player)) return "";
            int n = 0;
            foreach (var t in areaPreview)
            {
                var a = UnitAtLayer(t, false);
                var b = UnitAtLayer(t, true);
                if (a != null && a.IsPlayer && a != TargetingCaster && !a.Def.IsPortal) n++;
                if (b != null && b != a && b.IsPlayer && b != TargetingCaster && !b.Def.IsPortal) n++;
            }
            return n > 0 ? $"\n<color=#ff6a5a>주의: 범위 안의 아군 {n}명도 피해를 입습니다!</color>" : "\n<color=#ff9a7a>범위 공격 — 아군도 맞을 수 있음</color>";
        }

        void UpdateSelectionRing()
        {
            if (selectionRing == null) return;
            bool on = Selected != null && !Selected.Dead;
            selectionRing.SetActive(on);
            if (on) selectionRing.transform.position = Selected.transform.position + Vector3.up * 0.004f;
        }

        void ComputeHoverInfo()
        {
            HoverInfo = null;
            if (!hoverTile.HasValue) return;
            var p = hoverTile.Value;
            var u = HoveredUnitOrAt(p);

            var card = SelectedCardDef;
            if (card != null)
            {
                switch (card.Type)
                {
                    case CardType.Unit: HoverInfo = IsSummonTile(p, CardFlying(card)) ? $"클릭: {card.Name} 소환 ({card.Cost} 골드)" : "소환 불가 (파란 칸/본진 주변 빈 칸)"; break;
                    case CardType.Building:
                    {
                        var bd = Database.Unit(card.Ref);
                        string why = null;
                        if (bd.NeedsEmptyRoom) EmptyRoomBuildTile(p, out why);
                        HoverInfo = IsBuildTile(p, bd) ? $"클릭: {card.Name} 건설 ({card.Cost} 골드)" + (bd.AtkAura > 0 ? $" · 효과 범위 {bd.AuraRange}칸" : bd.HealAura > 0 ? $" · 효과 범위 {bd.HealAuraRange}칸" : "")
                            : bd.NeedsEmptyRoom ? $"건설 불가: {why ?? "빈 칸이 아님"}" : "건설 불가 (본진 2칸 이내/건물 옆 빈 칸)";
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
                HoverInfo = validTargets.Contains(p) ? $"클릭: {sab.Name} (AP {ApCostOf(sab, Selected)}) — {sab.Desc}" : $"{sab.Name}: 대상이 아님 (우클릭 취소)";
                if (IsSticky(Selected, SelectedAbility)) HoverInfo += " <color=#ffd34d>[연속 지정]</color>";
                if (validTargets.Contains(p)) HoverInfo += FriendlyFireWarning(sab);
                return;
            }

            if (u != null)
            {
                string s = $"{u.Def.Name}  HP {u.Hp}/{u.MaxHp}";
                if (!u.IsBuilding) s += $" · 공격 {EffectiveAtk(u)} · 주사위 {u.Def.DiceText}";
                if (!u.IsBuilding) s += $"\n<color=#aaaaaa>{CombatStatText(u)}</color>";
                if (u.Broken)
                    s += $"\n<color=#ff9a6a>망가짐</color> — 효과 없음, 길을 막는 방해물. 클릭해서 선택 → 재건 {Database.RebuildCost(u.Def)}골드 / 철거 {Database.DemolishCost}골드 (공격해서 부술 수도 있음)";
                else if (u.Def.IsObstacle)
                    s += u.Def.LowObstacle
                        ? $"\n<color=#c8b090>낮은 방해물</color> — 길을 막음. 궁수·마법사 등 원거리 공격은 넘어서 쏠 수 있음. 공격해서 부술 수 있음"
                        : $"\n<color=#c8b090>높은 방해물</color> — 길과 원거리 공격을 막음. 공격해서 부술 수 있음";
                if (u.IsNpc) s += $"\n<color=#9fe0d0>{NpcHint(u)}</color>";
                if (u.Def.IsSpawner) s += u.SpawnerActive ? "\n<color=#d080ff>깨어난 둥지 — 몇 턴마다 몬스터를 낳음. 부수면 큰 보상</color>"
                                                          : $"\n<color=#d080ff>잠든 둥지 — 아군이 {Database.SpawnerRadius}칸 안에 오면 깨어남. 멀수록 강한 몬스터·큰 보상</color>";
                if (u.Def.Pushable)
                    s += Selected != null && Selected.Controllable
                        ? (Selected.Def.PushCost > 0 ? $"\n밀기 [P]: 옆 칸에서 AP {Selected.Def.PushCost} (반대편으로 1칸, 낭떠러지면 떨어짐)" : $"\n<color=#999999>{Selected.Def.Name}은(는) 상자를 밀 수 없음</color>")
                        : "\n밀 수 있음 (힘센 유닛 AP 1, 보통 AP 2)";
                if (u.Def.Unstoppable) s += "\n<color=#c080ff>밀쳐지지 않음 · 처치 보상 없음</color>";
                if (!string.IsNullOrEmpty(u.QuestId)) s += "\n<color=#ffd34d>퀘스트 대상</color>";
                if (u.Locked) s += "\n<color=#c0c8f0>잠김 — 풀기 전까지 매 턴 행동 완료 (L)</color>";
                if (u.PatrolPoints != null && !u.Aggro && u.Team == Team.Enemy) s += $"\n<color=#d8c890>순찰 중</color> — {u.PatrolPoints.Count}곳을 오감 (턴당 {Database.PatrolSteps}칸)";
                int hitters = AttackersThisTurn(u);
                if (hitters > 0) s += hitters >= Database.GangUpLimit
                    ? $"\n<color=#c8c8d8>포위 한계: 이번 턴 공격자 {hitters}명 — 새 공격자는 피해 {Database.GangUpDamagePct}%</color>"
                    : $"\n<color=#aaaaaa>이번 턴 공격자 {hitters}/{Database.GangUpLimit}명</color>";
                if (u.Vigil) s += "\n<color=#ffc080>경계 — 공격받으면 다음 내 턴 시작에 그 적에게 자동 반격 (K로 해제)</color>";
                if (u.Hotkey > 0) s += $" <color=#aac8ff>[{HotkeyLabel(u)}]</color>";
                if (u.Order != null) s += u.Order.Kind == OrderKind.Move ? "\n<color=#c9a0ff>이동 예약됨</color>" : $"\n<color=#ff9a8a>공격 예약됨 → {(u.Order.Target != null ? u.Order.Target.Def.Name : "?")}</color>";
                if (u.Stance != Stance.None) s += $"\n<color=#9fd0ff>{StanceName(u.Stance)}</color>: {StanceDesc(u.Def, u.Stance)}";
                if (u.Flying) s += " · <color=#9fe8ff>공중</color>";
                if (u.Def.Boss) s += $"\n<color=#ff8a5a>{u.Def.Desc}</color>";
                int strong = DistStrengthPct(u);
                if (strong > 0) s += $"\n<color=#ff9a6a>{(Map.MultiFloor ? $"{Map.FloorName(Map.FloorOf(u.Pos))} · 깊은 곳" : "본진에서 먼")} 개체: 체력 +{strong}%</color> <color=#ffd34d>(보상 +{DistRewardPct(u)}%)</color>";
                if (IsNight && u.Team == Team.Enemy && !u.IsBuilding) s += $" <color=#8fa8ff>밤 공격 +{Database.NightEnemyAtk}</color>";
                var other = UnitAtLayer(p, !u.Flying);
                if (other != null && hoverUnit == u) s += $"\n(같은 칸: {other.Def.Name})";
                var st = u.StatusText();
                if (st.Length > 0) s += $"\n{st}";
                if (u.IsBuilding && !u.Broken && !u.Def.IsObstacle && !string.IsNullOrEmpty(u.Def.Desc)) s += $"\n{u.Def.Desc}";
                if (u.IsNeutral && Selected != null && Selected.IsPlayer && Selected.Rolled && !Selected.IsBuilding && !u.Broken)
                {
                    var nb = HitWith(Selected, u);
                    if (nb != null && Selected.Ap >= ApCostOf(nb, Selected))
                        s += $"\n클릭: {nb.Name} (AP {ApCostOf(nb, Selected)}, 피해 {EffectiveAtk(Selected)})";
                }
                else if (u.Team == Team.Enemy)
                {
                    var names = new List<string>();
                    foreach (var id in u.Abilities) names.Add(Database.Ability(id).Name);
                    s += $"\n스킬: {string.Join(", ", names)}";
                    if (Selected != null && Selected.Controllable && (!Selected.Rolled || Selected.SummonSick) && !Selected.Locked)
                        s += "\n<color=#ff9a8a>클릭: 공격 예약</color> (턴을 넘기면 자동으로 굴려 다가가 공격)";
                    if (Selected != null && Selected.Controllable && Selected.Rolled)
                    {
                        var basic = BasicOf(Selected);
                        string repWhy = null;
                        var rep = CanAct(Selected) ? ClickAttackFor(Selected, u, out repWhy) : basic;
                        if (rep == null) s += $"\n<color=#ff9a7a>{repWhy}</color> <color=#aaaaaa>(일반 공격은 Q)</color>";
                        else if (rep != basic) s += $"\n클릭: <color=#ffd34d>{rep.Name}</color> (마지막 공격 반복, AP {ApCostOf(rep, Selected)})";
                        else if (RangeDist(Selected.Pos, u.Pos) < basic.MinRange && MeleeFallback(Selected, basic) is AbilityDef mf)
                            s += $"\n클릭: 물러서서 {basic.Name} <color=#aaaaaa>(물러설 AP가 없으면 {mf.Name}, AP {ApCostOf(mf, Selected)})</color>";
                        else if (RangeDist(Selected.Pos, u.Pos) > basic.Range) s += "\n사거리 밖";
                        else if (!InAttackRange(Selected, basic, u)) s += "\n높은 장애물에 가로막힘";
                        else if (Selected.Ap < ApCostOf(basic, Selected)) s += $"\nAP 부족 ({basic.Name}: AP {ApCostOf(basic, Selected)})";
                        else s += $"\n클릭: {basic.Name} (AP {ApCostOf(basic, Selected)}, 피해 {EffectiveAtk(Selected)}, " +
                                  $"<color=#9fd0ff>명중 {HitChance(Selected, u)}%</color>, <color=#ffd34d>치명 {CritChance(Selected)}%</color>)";
                    }
                }
                HoverInfo = s;
                return;
            }

            string tile = TileInfo(p);
            var sel = Selected;
            if (sel != null && reachDist.TryGetValue(p, out int cost))
                HoverInfo = $"이동 (AP {cost})" + (tile != null ? $" · {tile}" : "");
            else if (IsGrouped && Map.IsPassable(p, false))
                HoverInfo = $"클릭: 그룹 이동 ({Group.Count}명, 가까운 유닛부터)" + (tile != null ? $"\n{tile}" : "");
            else if (sel != null && sel.Controllable && (!sel.Rolled || sel.SummonSick) && !sel.Locked && (Map.IsPassable(p, sel.Flying) || !IsExplored(p)) && p != sel.Pos)
                HoverInfo = $"<color=#c9a0ff>클릭: 이동 예약</color>" + (previewOrderPath != null ? $" ({previewOrderPath.Count}칸)" : " <color=#ff6a5a>— 갈 수 없음 (아는 길이 없음)</color>") + (tile != null ? $"\n{tile}" : "");
            else if (ShowMoveOptions && Map.IsPassable(p, sel.Flying) && p != sel.Pos && UnitAt(p) == null)
                HoverInfo = $"<color=#9fd0ff>클릭: 그쪽으로 갈 수 있는 데까지 이동 (AP {sel.Ap - MoveApExtra(sel)})</color>" + (tile != null ? $"\n{tile}" : "");
            else if (sel != null && sel.Controllable && sel.Rolled && sel.MoveSpent && Map.IsPassable(p, sel.Flying) && tile == null)
                HoverInfo = "<color=#999999>공격을 주고받아 이번 턴엔 더 이동할 수 없습니다</color>";
            else HoverInfo = tile;
        }
    }
}
