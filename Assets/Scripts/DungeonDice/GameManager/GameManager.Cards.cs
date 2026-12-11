using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>카드 획득/사용, 골드, 건물 효과.</summary>
    public partial class GameManager
    {
        /// <summary>건물(금광) 수입 합.</summary>
        public int BuildingIncome
        {
            get
            {
                int n = 0;
                foreach (var u in Units) if (u.IsPlayer && u.IsBuilding && !u.Broken && !u.Dead) n += u.Def.Income;
                return n;
            }
        }

        /// <summary>이번 턴 시작에 들어오는 골드 (기본 수입은 턴이 지날수록 줄어든다).</summary>
        /// <summary>턴 시작: 수입 건물이 골드를 낸다. 금광은 MinePayouts번 내면 고갈되어 무너진다.</summary>
        void PayBuildingIncome()
        {
            var spent = new List<Unit>();
            foreach (var u in Units)
            {
                if (!u.IsPlayer || !u.IsBuilding || u.Broken || u.Dead || u.Def.Income <= 0) continue;
                Gold += u.Def.Income;
                u.IncomePaid++;
                int left = Database.MinePayouts - u.IncomePaid;
                AddPopup(u, left > 0 ? $"+{u.Def.Income} 골드 (남은 {left}번)" : $"+{u.Def.Income} 골드 · 고갈", new Color(1f, 0.85f, 0.3f));
                if (left <= 0) spent.Add(u);
                else if (left == 1) AddLog($"<color=#ffd34d>{u.Def.Name}: 다음 턴이 마지막 수입입니다.</color>");
            }
            foreach (var u in spent)
            {
                AddLog($"<color=#ffd34d>{u.Def.Name}이(가) 고갈되어 무너졌습니다. (골드 {Database.MinePayouts}번 지급)</color>");
                u.Depleted = true;
                Kill(u);
            }
        }

        public int Income => BuildingIncome;   // 기본 턴 수입 없음 (금광 등 건물 수입만)
        /// <summary>다음 턴 시작에 들어올 골드 (UI 표시용).</summary>
        public int NextIncome => BuildingIncome;

        public bool HasTag(string tag)
        {
            if (tag == null) return true;
            foreach (var u in Units) if (u.IsPlayer && u.IsBuilding && u.Def.UnlockTag == tag) return true;
            return false;
        }

        /// <summary>
        /// 카드 한 장을 뽑는다. 캠프에서 고른 덱이 있으면 덱 안에서(같은 카드 여러 장 = 더 자주) 뽑고,
        /// 유닛 카드는 등급이 정해진다. 맵에 하나만 있을 수 있는 건물(금광 등)은 이미 있으면 나오지 않는다.
        /// </summary>
        CardDef RandomCard(System.Predicate<CardDef> filter = null)
        {
            var pool = new List<CardDef>();
            float total = 0f;
            void Collect(IEnumerable<CardDef> source)
            {
                foreach (var c in source)
                {
                    if (c == null) continue;
                    if (c.Unique && !HasTag(c.RequiresTag)) continue;
                    if (c.Id == "c_gems" && !GemsOn) continue;   // 다운잼 카드는 어려움 난이도에서만
                    if (UniqueBlocked(c)) continue;
                    if (filter != null && !filter(c)) continue;
                    pool.Add(c);
                    total += c.Weight;
                }
            }
            var deck = RunConfig.Current.Deck;
            if (deck != null && deck.Count > 0)
            {
                var cards = new List<CardDef>();
                foreach (var id in deck) if (Database.Cards.TryGetValue(id, out var c)) cards.Add(c);
                if (GemsOn && Database.Cards.TryGetValue("c_gems", out var gc) && !cards.Contains(gc)) cards.Add(gc);   // 어려움: 덱과 상관없이 다운잼 주머니가 섞인다
                Collect(cards);
            }
            if (pool.Count == 0) Collect(Database.Cards.Values);   // 덱에 맞는 카드가 없으면 전체에서
            // 유닛 카드 비율 보장: 먼저 유닛/그 외를 정하고 그 안에서 가중치로 뽑는다 (한쪽이 비면 다른 쪽에서)
            if (filter == null && pool.Count > 0)
            {
                bool wantUnit = Random.value < Database.UnitCardShare;
                var part = pool.FindAll(c => (c.Type == CardType.Unit) == wantUnit);
                if (part.Count > 0)
                {
                    pool = part;
                    total = 0f;
                    foreach (var c in pool) total += c.Weight;
                }
            }
            float r = Random.value * total;
            CardDef pick = null;
            foreach (var c in pool)
            {
                r -= c.Weight;
                if (r <= 0f) { pick = c; break; }
            }
            if (pick == null) pick = pool.Count > 0 ? pool[pool.Count - 1] : Database.Cards["c_warrior"];
            return WithGrade(pick);
        }

        /// <summary>유닛 카드에 등급을 붙인다 (훈련장 레벨만큼 높은 등급이 잘 나옴).</summary>
        CardDef WithGrade(CardDef c)
        {
            if (c == null || c.Type != CardType.Unit || c.Grade > 0) return c;
            return Database.Graded(c, Grades.Roll(RunConfig.Current.GradeLuck));
        }

        /// <summary>맵에 하나만 있을 수 있는 건물이 이미 있거나(망가진 상태 포함) 손패에 있으면 막는다.</summary>
        public bool UniqueBlocked(CardDef c)
        {
            if (c == null || c.Type != CardType.Building) return false;
            var d = Database.Unit(c.Ref);
            if (d == null || !d.UniqueBuilding) return false;
            if (UniqueBuildingExists(c.Ref)) return true;
            foreach (var h in Hand) if (h.Type == CardType.Building && h.Ref == c.Ref) return true;
            return false;
        }

        bool UniqueBuildingExists(string unitId)
        {
            foreach (var u in Units) if (!u.Dead && u.Def.Id == unitId && (u.IsPlayer || u.Broken)) return true;
            return false;
        }

        /// <summary>하나뿐인 건물을 지었으면 손패의 같은 카드는 사라진다.</summary>
        void PurgeUniqueFromHand(string unitId)
        {
            for (int i = Hand.Count - 1; i >= 0; i--)
            {
                var c = Hand[i];
                if (c.Type != CardType.Building || c.Ref != unitId) continue;
                Hand.RemoveAt(i);
                OnHandRemoved(i, true);
                if (SelectedCard == i) SelectedCard = -1;
                else if (SelectedCard > i) SelectedCard--;
                ui.OnCardRemoved(i, c, true);
                AddLog($"<color=#aaaaaa>{c.Name}은(는) 맵에 하나만 지을 수 있어 손패에서 사라졌습니다.</color>");
            }
        }

        void DrawCard(string reason)
        {
            if (TryItemInstead(reason)) return;   // 캠프에서 정한 확률로 아이템 카드
            var c = RandomCard();
            AddToHand(c);
            AddLog($"카드 획득 ({reason}): {(c.Unique ? "★" : "")}{c.Name}");
        }

        /// <summary>
        /// 손패 오른쪽 끝에 카드를 추가한다. 최대 장수를 넘으면 가장 먼저 얻은(가장 왼쪽) 카드가 파괴된다.
        /// </summary>
        void AddToHand(CardDef c)
        {
            Hand.Add(c);
            ui.OnCardAdded(Hand.Count - 1);
            AudioManager.Sfx(Sounds.CardDraw, 0.8f);

            while (Hand.Count > Database.MaxHand)
            {
                var old = Hand[0];
                Hand.RemoveAt(0);
                OnHandRemoved(0, true);
                if (SelectedCard == 0) SelectedCard = -1;
                else if (SelectedCard > 0) SelectedCard--;
                ui.OnCardRemoved(0, old, true);
                AudioManager.Sfx(Sounds.CardShatter, 0.7f);
                AddLog($"손패가 가득 차 가장 오래된 카드 {old.Name}이(가) 파괴되었습니다.");
            }
        }

        /// <summary>적 처치/아이템으로 얻는 보너스 카드. 턴당 최대 2장.</summary>
        bool GrantBonusCard(string reason, CardDef card = null)
        {
            if (BonusCardsThisTurn >= Database.MaxBonusCardsPerTurn) return false;
            BonusCardsThisTurn++;
            if (card != null && UniqueBlocked(card)) card = null;   // 하나뿐인 건물이 이미 있으면 다른 카드
            card = WithGrade(card);
            if (card == null) DrawCard($"{reason} {BonusCardsThisTurn}/{Database.MaxBonusCardsPerTurn}");
            else
            {
                AddToHand(card);
                AddLog($"카드 획득 ({reason} {BonusCardsThisTurn}/{Database.MaxBonusCardsPerTurn}): {card.Name}");
            }
            return true;
        }

        /// <summary>유닛 카드를 놓을 수 있는 칸: 소환 구역 또는 본진 주변의 빈 칸 (공중 유닛은 공중 층이 비어 있으면 됨).</summary>
        public bool IsSummonTile(Vector2Int p, bool flying = false)
        {
            if (!IsFreeTile(p, flying)) return false;
            if (Map.Get(p) == TileType.Spawn) return true;
            if (PortalUnit != null && !PortalUnit.Dead && Chebyshev(p, PortalUnit.Pos) <= 1) return true;
            // 전초 기지 등 소환 반경이 있는 건물 주변
            foreach (var u in Units)
                if (u.IsPlayer && u.IsBuilding && !u.Dead && u.Def.SummonRadius > 0 && Chebyshev(p, u.Pos) <= u.Def.SummonRadius) return true;
            return false;
        }

        /// <summary>소환 구역을 넓혀 주는 건물들 (하이라이트 후보 계산용).</summary>
        IEnumerable<Unit> SummonBuildings()
        {
            foreach (var u in Units) if (u.IsPlayer && u.IsBuilding && !u.Dead && u.Def.SummonRadius > 0) yield return u;
        }

        public static bool CardFlying(CardDef c) => c != null && c.Type == CardType.Unit && Database.Unit(c.Ref).Flying;

        public bool IsBuildTile(Vector2Int p, UnitDef def = null)
        {
            if (!IsFreeTile(p)) return false;
            if (def != null && def.NeedsEmptyRoom) return EmptyRoomBuildTile(p, out _);
            if (def != null && def.BuildNearUnits && IsVisible(p))
                foreach (var u in Units) if (u.IsPlayer && !u.IsBuilding && !u.Dead && Chebyshev(u.Pos, p) <= 1) return true;
            if (PortalUnit != null && !PortalUnit.Dead && Manhattan(p, PortalUnit.Pos) <= 2) return true;
            foreach (var u in Units) if (u.IsPlayer && u.IsBuilding && Manhattan(u.Pos, p) <= 1) return true;
            return false;
        }

        public CardDef SelectedCardDef => SelectedCard >= 0 && SelectedCard < Hand.Count ? Hand[SelectedCard] : null;

        public AbilityDef SelectedCardAbility
        {
            get
            {
                var c = SelectedCardDef;
                return c != null && c.Type == CardType.Skill ? Database.Ability(c.Ref) : null;
            }
        }

        public void SelectCard(int index)
        {
            if (!CanControl || index < 0 || index >= Hand.Count) return;
            var c = Hand[index];
            if (ReservationAt(index) != null) { CancelReservation(index); return; }
            if (SelectedCard == index)
            {
                // 대상이 필요 없는 스킬은 같은 카드를 다시 누르면 사용
                var ab = c.Type == CardType.Skill ? Database.Ability(c.Ref) : null;
                if (ab != null && ab.Target == TargetKind.None) TryPlayCard(index, PortalUnit != null ? PortalUnit.Pos : Vector2Int.zero);
                else SelectedCard = -1;
                return;
            }
            if (Gold < c.Cost)
                AddLog($"골드 부족 ({c.Cost} 필요, 보유 {Gold}) — 대상을 고르면 <color=#c9a0ff>예약</color>되어 다음 턴에 자동 사용됩니다.");
            SelectedCard = index;
            SelectedAbility = -1;
            if (c.Type == CardType.Skill && Database.Ability(c.Ref).Target == TargetKind.None)
                AddLog($"{c.Name}: 카드를 한 번 더 누르면 사용합니다.");
        }

        /// <summary>손패에서 끌어다 놓은 카드: 마우스 아래 칸을 대상으로 클릭한 것과 같다.</summary>
        public void DropCard(int index)
        {
            if (!CanControl || index < 0 || index >= Hand.Count || ReservationAt(index) != null) return;
            if (SelectedCard != index) SelectCard(index);
            if (SelectedCard == index && hoverTile.HasValue) HandleClick();
        }

        /// <summary>Shift를 누른 채 클릭하거나 골드가 모자라면 바로 쓰지 않고 다음 턴으로 예약한다.</summary>
        void TryPlayCard(int index, Vector2Int p, bool allowReserve = true)
        {
            if (index < 0 || index >= Hand.Count) return;
            var c = Hand[index];
            var kb = UnityEngine.InputSystem.Keyboard.current;
            bool shift = kb != null && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed);
            if (allowReserve && (shift || Gold < c.Cost))
            {
                bool instantSkill = c.Type == CardType.Skill && Database.Ability(c.Ref).Target == TargetKind.None;
                if (!instantSkill && !CardTargetValid(c, p)) { AddLog($"{c.Name}: 예약할 수 없는 칸입니다."); return; }
                Reserve(index, p);
                return;
            }
            if (Gold < c.Cost) { AddLog("골드가 부족합니다."); return; }

            switch (c.Type)
            {
                case CardType.Unit:
                {
                    if (!IsSummonTile(p, CardFlying(c))) { AddLog("소환 구역(파란 칸 또는 본진 주변)의 빈 칸에만 소환할 수 있습니다."); return; }
                    PayCard(index);
                    var u = SpawnUnit(Database.Unit(c.Ref), Team.Player, p);
                    u.SetGrade(c.Grade);
                    ApplyPlaceYaw(u);
                    Art.Vfx("vfx_summon", GridToWorld(p), 0.5f, 2f, root);
                    AddPopup(u, c.Grade > 0 ? $"소환! [{Grades.Name(c.Grade)}]" : "소환!", c.Grade > 0 ? Grades.Color(c.Grade) : new Color(0.5f, 0.75f, 1f));
                    AddLog($"{(c.Grade > 0 ? $"[{Grades.Tag(c.Grade)}] " : "")}{c.Name} 소환! (-{c.Cost} 골드)");
                    if (Turn > 1)
                    {
                        // 첫 턴이 아니면 소환된 턴에는 아무 행동도 할 수 없다
                        u.Rolled = true;
                        u.Ap = 0;
                        u.SummonSick = true;
                        AddLog($"<color=#aaaaaa>{u.Def.Name}: 소환된 턴에는 행동할 수 없습니다 (다음 턴부터).</color>");
                    }
                    StartCoroutine(PopIn(u));
                    ClearModes();   // 소환한 유닛을 자동 선택하지 않음 (원형 메뉴가 바로 뜨지 않게)
                    break;
                }
                case CardType.Building:
                {
                    var bdef0 = Database.Unit(c.Ref);
                    if (bdef0.UniqueBuilding && UniqueBuildingExists(bdef0.Id))
                    {
                        AddLog($"{bdef0.Name}은(는) 맵에 하나만 지을 수 있습니다. (완전히 파괴된 뒤에 다시 지을 수 있음)");
                        return;
                    }
                    if (!IsBuildTile(p, bdef0))
                    {
                        if (bdef0.NeedsEmptyRoom) { EmptyRoomBuildTile(p, out var why); AddLog($"{bdef0.Name} 건설 불가: {why}"); }
                        else AddLog("건물은 본진 2칸 이내 또는 기존 건물 옆 빈 칸에 지을 수 있습니다. (임시 벽은 아군 유닛 옆도 가능)");
                        return;
                    }
                    PayCard(index);
                    var def = Database.Unit(c.Ref);
                    if (!def.IsObstacle && ++buildingsBuilt >= 5) Achievements.Unlock("builder");
                    var b = SpawnUnit(def, def.IsObstacle ? Team.Neutral : Team.Player, p);   // 임시 벽은 중립 방해물
                    ApplyPlaceYaw(b);
                    Art.Vfx("vfx_dust", GridToWorld(p), 0.5f, 2f, root);
                    AddPopup(b, "건설!", new Color(1f, 0.8f, 0.4f));
                    AddLog($"{def.Name} 건설! (-{c.Cost} 골드) — {def.Desc}");
                    StartCoroutine(PopIn(b));
                    ClearModes();
                    if (def.UniqueBuilding) PurgeUniqueFromHand(def.Id);
                    break;
                }
                case CardType.Skill:
                {
                    var ab = Database.Ability(c.Ref);
                    if (!IsValidTarget(ab, null, Team.Player, p)) { AddLog($"{c.Name}: 유효한 대상이 아닙니다."); return; }
                    PayCard(index);
                    ClearModes();
                    StartCoroutine(PlayerAction(Cast(ab, null, Team.Player, p)));
                    break;
                }
            }
        }

        void PayCard(int index)
        {
            var c = Hand[index];
            Gold -= c.Cost;
            Hand.RemoveAt(index);
            OnHandRemoved(index, false);
            SelectedCard = -1;
            ui.OnCardRemoved(index, c, false);
            AudioManager.Sfx(Sounds.CardUse, 0.8f);
        }

        /// <summary>플레이어 턴 시작 시 건물 효과 (성소 치유, 감시탑 사격).</summary>
        IEnumerator BuildingTurnEffects()
        {
            foreach (var b in Units.FindAll(u => u.IsPlayer && u.IsBuilding))
            {
                if (b.Dead) continue;
                if (b.Def.HealAura > 0)
                {
                    bool healed = false;
                    foreach (var u in Units)
                    {
                        if (!u.IsPlayer || u.IsBuilding || u.Hp >= u.MaxHp) continue;
                        if (Manhattan(u.Pos, b.Pos) > b.Def.HealAuraRange) continue;
                        HealUnit(u, b.Def.HealAura);
                        healed = true;
                    }
                    if (healed)
                    {
                        Art.Vfx("vfx_heal", b.transform.position + Vector3.up * 0.5f, 0.4f, 1.5f, root);
                        yield return new WaitForSeconds(0.3f);
                    }
                }

                var ab = Database.Ability(b.Def.AutoAbility);
                if (ab != null)
                {
                    Unit target = null;
                    foreach (var u in Units)
                    {
                        if (u.Team != Team.Enemy || !IsValidTarget(ab, b, Team.Player, u.Pos)) continue;
                        if (target == null || u.Hp < target.Hp) target = u;
                    }
                    if (target != null) yield return Cast(ab, b, Team.Player, target.Pos, target);
                }
                if (IsOver) yield break;
            }
        }
    }
}
