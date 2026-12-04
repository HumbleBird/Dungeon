using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>카드 획득/사용, 골드, 건물 효과.</summary>
    public partial class GameManager
    {
        public int Income
        {
            get
            {
                int n = Database.BaseIncome;
                foreach (var u in Units) if (u.IsPlayer && u.IsBuilding) n += u.Def.Income;
                return n;
            }
        }

        public bool HasTag(string tag)
        {
            if (tag == null) return true;
            foreach (var u in Units) if (u.IsPlayer && u.IsBuilding && u.Def.UnlockTag == tag) return true;
            return false;
        }

        CardDef RandomCard(System.Predicate<CardDef> filter = null)
        {
            var pool = new List<CardDef>();
            float total = 0f;
            foreach (var c in Database.Cards.Values)
            {
                if (c.Unique && !HasTag(c.RequiresTag)) continue;
                if (filter != null && !filter(c)) continue;
                pool.Add(c);
                total += c.Weight;
            }
            float r = Random.value * total;
            foreach (var c in pool)
            {
                r -= c.Weight;
                if (r <= 0f) return c;
            }
            return pool.Count > 0 ? pool[pool.Count - 1] : Database.Cards["c_warrior"];
        }

        void DrawCard(string reason)
        {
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
                    Art.Vfx("vfx_summon", GridToWorld(p), 0.5f, 2f, root);
                    AddPopup(u, "소환!", new Color(0.5f, 0.75f, 1f));
                    AddLog($"{c.Name} 소환! (-{c.Cost} 골드)");
                    StartCoroutine(PopIn(u));
                    Select(u);
                    break;
                }
                case CardType.Building:
                {
                    if (!IsBuildTile(p, Database.Unit(c.Ref))) { AddLog("건물은 본진 2칸 이내 또는 기존 건물 옆 빈 칸에 지을 수 있습니다. (전초 기지는 아군 유닛 옆도 가능)"); return; }
                    PayCard(index);
                    var def = Database.Unit(c.Ref);
                    var b = SpawnUnit(def, Team.Player, p);
                    Art.Vfx("vfx_dust", GridToWorld(p), 0.5f, 2f, root);
                    AddPopup(b, "건설!", new Color(1f, 0.8f, 0.4f));
                    AddLog($"{def.Name} 건설! (-{c.Cost} 골드) — {def.Desc}");
                    StartCoroutine(PopIn(b));
                    ClearModes();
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
                        if (u.Team == Team.Player || !IsValidTarget(ab, b, Team.Player, u.Pos)) continue;
                        if (target == null || u.Hp < target.Hp) target = u;
                    }
                    if (target != null) yield return Cast(ab, b, Team.Player, target.Pos, target);
                }
                if (IsOver) yield break;
            }
        }
    }
}
