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
        }

        public void Select(Unit u)
        {
            Selected = u;
            ClearModes();
        }

        public AbilityDef SelectedAbilityDef =>
            Selected != null && SelectedAbility >= 0 && SelectedAbility < Selected.Def.Abilities.Length
                ? Database.Ability(Selected.Def.Abilities[SelectedAbility]) : null;

        /// <summary>현재 대상 지정 중인 스킬 (유닛 스킬 또는 스킬 카드).</summary>
        AbilityDef TargetingAbility => SelectedCard >= 0 ? SelectedCardAbility : SelectedAbilityDef;
        Unit TargetingCaster => SelectedCard >= 0 ? null : Selected;

        // ── 메인 루프 ─────────────────────────────────────
        void Update()
        {
            if (Map == null) return;
            UpdatePopups();
            UpdateCamera();
            UpdateFog();
            UpdateHover();
            UpdateHighlights();
            ComputeHoverInfo();
            UpdateSelectionRing();

            var kb = Keyboard.current;
            if (kb != null && kb.hKey.wasPressedThisFrame) ui.ShowHelp = !ui.ShowHelp;
            if (kb != null && kb.rKey.wasPressedThisFrame && IsOver) { NewGame(); return; }
            if (!CanControl) return;

            if (kb != null)
            {
                if (kb.spaceKey.wasPressedThisFrame) RollSelected();
                if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) { RequestEndTurn(); return; }
                if (kb.xKey.wasPressedThisFrame) SkipSelected();
                if (kb.gKey.wasPressedThisFrame) Defend();
                if (kb.nKey.wasPressedThisFrame) NormalStance();
                if (kb.vKey.wasPressedThisFrame) Rest();
                if (kb.bKey.wasPressedThisFrame) Ambush();
                if (kb.tabKey.wasPressedThisFrame) CycleUnit();
                if (kb.escapeKey.wasPressedThisFrame) Cancel();
                for (int i = 0; i < Database.MaxHand && i < 9; i++)
                    if (kb[Key.Digit1 + i].wasPressedThisFrame) SelectCard(i);
                for (int i = 0; i < AbilityKeys.Length; i++)
                    if (kb[AbilityKeys[i]].wasPressedThisFrame) SelectAbility(i);
            }

            var mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.rightButton.wasPressedThisFrame) Cancel();
                if (mouse.leftButton.wasPressedThisFrame && !ui.IsPointerOverUI()) HandleClick();
            }
        }

        void Cancel()
        {
            if (EndTurnConfirmOpen) { CancelEndTurn(); return; }
            if (SelectedCard >= 0 || SelectedAbility >= 0) ClearModes();
            else Selected = null;
        }

        // ── 명령 (UI에서도 호출) ──────────────────────────
        public void RollSelected()
        {
            if (!CanControl) return;
            if (Selected == null || Selected.IsBuilding || !Selected.IsPlayer) { AddLog("주사위를 굴릴 유닛을 선택하세요."); return; }
            if (Selected.StunnedThisTurn) { AddLog($"{Selected.Def.Name}은(는) 기절해서 이번 턴에 행동할 수 없습니다."); return; }
            if (Selected.Rolled) { AddLog($"{Selected.Def.Name}은(는) 이번 턴에 이미 주사위를 굴렸습니다."); return; }
            ClearModes();
            StartCoroutine(PlayerAction(RollDice(Selected)));
        }

        public void SelectAbility(int i)
        {
            if (!CanControl || Selected == null || !Selected.IsPlayer || Selected.IsBuilding) return;
            if (i < 0 || i >= Selected.Def.Abilities.Length) return;
            var ab = Database.Ability(Selected.Def.Abilities[i]);
            if (!Selected.Rolled) { AddLog("먼저 주사위를 굴리세요. (Space)"); return; }
            if (!CanAct(Selected)) { AddLog($"{StanceName(Selected.Stance)} 중에는 행동할 수 없습니다. (N: 일반으로)"); return; }
            if (Selected.Ap < ab.ApCost) { AddLog($"AP가 부족합니다. ({ab.Name}: AP {ab.ApCost})"); return; }
            if (Selected.Mp < ab.MpCost) { AddLog($"MP가 부족합니다. ({ab.Name}: MP {ab.MpCost}, 보유 {Selected.Mp}) — 휴식[V]으로 MP를 채우세요."); return; }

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
            var players = Units.FindAll(u => u.IsPlayer && !u.IsBuilding);
            if (players.Count == 0) return;
            int start = Selected != null ? players.IndexOf(Selected) : -1;
            for (int i = 1; i <= players.Count; i++)
            {
                var c = players[(start + i + players.Count) % players.Count];
                if (!c.Exhausted) { Select(c); return; }
            }
            Select(players[(start + 1 + players.Count) % players.Count]);
        }

        IEnumerator PlayerAction(IEnumerator action)
        {
            Busy = true;
            yield return action;
            Busy = false;
            CheckVictory();

            if (Phase == GamePhase.Player && (Selected == null || Selected.Dead || Selected.Exhausted))
            {
                var next = FirstPlayerUnit(u => !u.Rolled);
                if (next != null) Select(next);
                else if (Selected != null && Selected.Dead) Selected = null;
            }
        }

        /// <summary>마우스 아래 유닛 (몸체 우선, 없으면 칸 위의 보이는 유닛).</summary>
        Unit HoveredUnitOrAt(Vector2Int p) => hoverUnit != null ? hoverUnit : PickAt(p, x => Seen(x));

        AbilityDef BasicOf(Unit u) => u != null && u.Def.Abilities.Length > 0 ? Database.Ability(u.Def.Abilities[0]) : null;

        void HandleClick()
        {
            if (!hoverTile.HasValue) return;
            var p = hoverTile.Value;
            var u = HoveredUnitOrAt(p);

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
                    SelectedAbility = -1;
                    StartCoroutine(PlayerAction(Cast(ab, caster, Team.Player, p, hoverUnit)));
                }
                else if (u != null && u.IsPlayer && u != Selected && ab.Target != TargetKind.Ally && ab.Target != TargetKind.AllyUnit)
                    Select(u);
                else AddLog($"{ab.Name}: 유효한 대상이 아닙니다.");
                return;
            }

            // 유닛 몸체가 아닌 바닥을 클릭했고 이동 가능한 칸이면 이동 (다른 층의 유닛이 있는 칸 포함)
            if (hoverUnit == null && Selected != null && Selected.IsPlayer && !Selected.IsBuilding && Selected.Rolled &&
                p != Selected.Pos && reachDist.TryGetValue(p, out int moveCost))
            {
                var mpath = BuildPath(p, reachParent, Selected.Pos);
                Selected.Ap -= moveCost;
                Selected.MovedThisTurn += mpath.Count;
                StartCoroutine(PlayerAction(MoveAlong(Selected, mpath)));
                return;
            }

            if (u != null)
            {
                if (u.IsPlayer) { Select(u); return; }

                // 적 클릭 → 일반 공격
                if (Selected == null || Selected.IsBuilding || !Selected.IsPlayer) return;
                if (!Selected.Rolled) { AddLog("먼저 주사위를 굴리세요. (Space)"); return; }
                if (!CanAct(Selected)) { AddLog($"{StanceName(Selected.Stance)} 중에는 공격할 수 없습니다. (N: 일반으로)"); return; }
                var basic = BasicOf(Selected);
                if (basic == null) return;
                if (Manhattan(Selected.Pos, u.Pos) > basic.Range) { AddLog("사거리 밖입니다."); return; }
                if (Selected.Ap < basic.ApCost) { AddLog($"AP가 부족합니다. ({basic.Name}: AP {basic.ApCost})"); return; }
                StartCoroutine(PlayerAction(Cast(basic, Selected, Team.Player, u.Pos, u)));
                return;
            }

            if (Selected == null || Selected.IsBuilding || !Selected.IsPlayer || !Map.IsPassable(p, Selected.Flying)) return;
            if (!Selected.Rolled) { AddLog("먼저 주사위를 굴리세요. (Space)"); return; }
            if (p == Selected.Pos) return;
            if (!reachDist.TryGetValue(p, out int cost)) { AddLog("AP가 부족해 이동할 수 없습니다."); return; }

            var path = BuildPath(p, reachParent, Selected.Pos);
            Selected.Ap -= cost;
            StartCoroutine(PlayerAction(MoveAlong(Selected, path)));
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
            var mouse = Mouse.current;
            if (mouse == null || Cam == null || ui.IsPointerOverUI()) return;

            var ray = Cam.ScreenPointToRay(mouse.position.ReadValue());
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
            Selected != null && Selected.IsPlayer && !Selected.IsBuilding && Selected.Rolled && Selected.Ap > 0 && Selected.Stance == Stance.None;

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
                ComputeReach(Selected, Selected.Ap, reachDist, reachParent);
                foreach (var k in new List<Vector2Int>(reachDist.Keys))
                    if (k == Selected.Pos || UnitAtLayer(k, Selected.Flying) != null) reachDist.Remove(k);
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
                var basic = BasicOf(Selected);
                if (basic != null && Selected.Ap >= basic.ApCost)
                    foreach (var o in Units)
                        if (o.Team == Team.Enemy && !o.Dead && Seen(o) && Manhattan(Selected.Pos, o.Pos) <= basic.Range)
                        {
                            Hl(o.Pos, AttackCol);
                            hlFrame.Remove(o.Pos);
                        }
            }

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
                return item == ItemType.Chest
                    ? $"보물 상자 — 열면 +{Database.ChestGold} 골드 + 카드 1장"
                    : $"<color=#c080ff>저주 상자</color> — 시련(악조건)이 닥친다. {Database.TrialTurns}턴을 버티면 영구 강화";
            if (Map.Traps.TryGetValue(p, out var trap))
                return trap == TrapType.Spike
                    ? $"<color=#ff8a6a>가시 함정</color> — 지상 유닛이 밟으면 {Database.SpikeDamage} 피해 (공중 유닛 무시)"
                    : $"<color=#9aff7a>독 함정</color> — 지상 유닛이 밟으면 독 {Database.PoisonTrapDamage} × {Database.PoisonTrapTurns}턴 (공중 유닛 무시)";
            switch (Map.Get(p))
            {
                case TileType.Pit: return "낭떠러지 — 공중 유닛만 지나갈 수 있음. 지상 유닛을 밀어 넣으면 추락";
                case TileType.Spawn: return "소환 구역";
            }
            return null;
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
                    case CardType.Building: HoverInfo = IsBuildTile(p, Database.Unit(card.Ref)) ? $"클릭: {card.Name} 건설 ({card.Cost} 골드)" : "건설 불가 (본진 2칸 이내/건물 옆 빈 칸)"; break;
                    default:
                        var ab = Database.Ability(card.Ref);
                        HoverInfo = validTargets.Contains(p) ? $"클릭: {card.Name} 사용 — {ab.Desc}" : $"{card.Name}: 대상이 아님";
                        break;
                }
                return;
            }

            var sab = SelectedAbilityDef;
            if (sab != null)
            {
                HoverInfo = validTargets.Contains(p) ? $"클릭: {sab.Name} (AP {sab.ApCost}) — {sab.Desc}" : $"{sab.Name}: 대상이 아님 (우클릭 취소)";
                return;
            }

            if (u != null)
            {
                string s = $"{u.Def.Name}  HP {u.Hp}/{u.MaxHp}";
                if (!u.IsBuilding) s += $" · 공격 {EffectiveAtk(u)} · 주사위 {u.Def.DiceText}";
                if (u.Stance != Stance.None) s += $"\n<color=#9fd0ff>{StanceName(u.Stance)}</color>: {StanceDesc(u.Def, u.Stance)}";
                if (u.Flying) s += " · <color=#9fe8ff>공중</color>";
                if (u.Def.Boss) s += $"\n<color=#ff8a5a>{u.Def.Desc}</color>";
                var other = UnitAtLayer(p, !u.Flying);
                if (other != null && hoverUnit == u) s += $"\n(같은 칸: {other.Def.Name})";
                var st = u.StatusText();
                if (st.Length > 0) s += $"\n{st}";
                if (u.IsBuilding && !string.IsNullOrEmpty(u.Def.Desc)) s += $"\n{u.Def.Desc}";
                else if (u.Team == Team.Enemy)
                {
                    var names = new List<string>();
                    foreach (var id in u.Def.Abilities) names.Add(Database.Ability(id).Name);
                    s += $"\n스킬: {string.Join(", ", names)}";
                    if (Selected != null && Selected.IsPlayer && Selected.Rolled && !Selected.IsBuilding)
                    {
                        var basic = BasicOf(Selected);
                        if (Manhattan(Selected.Pos, u.Pos) > basic.Range) s += "\n사거리 밖";
                        else if (Selected.Ap < basic.ApCost) s += $"\nAP 부족 ({basic.Name}: AP {basic.ApCost})";
                        else s += $"\n클릭: {basic.Name} (AP {basic.ApCost}, 피해 {EffectiveAtk(Selected)})";
                    }
                }
                HoverInfo = s;
                return;
            }

            string tile = TileInfo(p);
            if (Selected != null && reachDist.TryGetValue(p, out int cost))
                HoverInfo = $"이동 (AP {cost})" + (tile != null ? $" · {tile}" : "");
            else HoverInfo = tile;
        }
    }
}
