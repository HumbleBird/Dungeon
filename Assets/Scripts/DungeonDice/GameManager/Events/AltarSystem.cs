using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 본진 제단에 골드 바치기: 손패 다시 뽑기 · 카드 사기 · 주변 아군 회복 · 제단 강화.
    /// NPC 대화창을 그대로 쓴다 (제단이 말 상대). 상인을 못 만나도 모은 골드를 쓸 수 있고, 쓸 때마다 비싸진다.
    /// </summary>
    public class AltarSystem
    {
        readonly GameManager gm;
        public AltarSystem(GameManager gm) { this.gm = gm; }

        AltarSave st = new AltarSave();
        internal void Reset() => st = new AltarSave();
        internal AltarSave Capture() => st;
        /// <summary>야영지를 보강한 횟수 (물건이 늘어난다).</summary>
        internal int Upgrades => st.upgrades;
        internal void Restore(AltarSave s) { st = s ?? new AltarSave(); st.offers ??= new List<string>(); if (st.upgrades > 0) gm.CampSystem.Refresh(); }

        public bool CanOpen => gm.CanControl && !gm.IsOver && gm.PortalUnit != null && !gm.PortalUnit.Dead && gm.WorldSystem.ActiveNpc == null;

        public void Open()
        {
            if (!CanOpen) return;
            EnsureOffers();
            gm.InputController.ClearModes();
            AudioManager.Sfx(Sounds.Click, 0.6f);
            gm.WorldSystem.OpenDialog(gm.PortalUnit, gm.PortalUnit);
        }

        public int RedrawPrice => ProgressTuning.AltarRedraw + st.redraws * ProgressTuning.AltarRedrawStep;
        public int HealPrice => ProgressTuning.AltarHeal + st.heals * ProgressTuning.AltarHealStep;
        public int UpgradePrice => st.upgrades < ProgressTuning.AltarUpgrade.Length ? ProgressTuning.AltarUpgrade[st.upgrades] : -1;
        int CardPrice(CardDef c) => c.Cost + ProgressTuning.AltarMarkup + st.buys;

        /// <summary>카드 제안: 몇 턴마다 바뀐다. 첫 장은 늘 유닛이라 아군을 다 잃어도 다시 일어설 수 있다.</summary>
        void EnsureOffers()
        {
            if (st.offerTurn > 0 && gm.Turn < st.offerTurn + ProgressTuning.AltarOfferTurns) return;
            st.offerTurn = Mathf.Max(1, gm.Turn);
            st.offers.Clear();
            for (int i = 0; i < ProgressTuning.AltarOffers; i++)
            {
                var c = i == 0 ? gm.CardSystem.RandomCard(x => x.Type == CardType.Unit && !x.Unique) : gm.CardSystem.RandomCard(x => !st.offers.Contains(x.Id));
                if (c != null) st.offers.Add(c.Id);
            }
        }

        /// <summary>아군과 손패를 모두 잃었어도 제단에서 유닛 카드를 살 골드가 있는가 (있으면 아직 지지 않는다).</summary>
        internal bool CanRescue()
        {
            if (gm.PortalUnit == null || gm.PortalUnit.Dead || gm.Turn < 1) return false;
            EnsureOffers();
            if (!st.offers.Exists(id => Database.TryCard(id, out var k) && k.Type == CardType.Unit))   // 유닛 카드를 이미 사 갔으면 하나 새로 내놓는다
            {
                var fresh = gm.CardSystem.RandomCard(x => x.Type == CardType.Unit && !x.Unique);
                if (fresh != null) st.offers.Insert(0, fresh.Id);
            }
            foreach (var id in st.offers)
                if (Database.TryCard(id, out var c) && c.Type == CardType.Unit && !gm.CardSystem.UniqueBlocked(c) && gm.Gold >= CardPrice(c)) return true;
            return false;
        }
        /// <summary>마지막 기회 알림은 위기마다 한 번만.</summary>
        internal bool RescueTold { get => st.rescueTold; set => st.rescueTold = value; }

        bool InHealRange(Unit u) => u.IsPlayer && !u.IsBuilding && !u.Dead && gm.Map.FloorOf(u.Pos) == gm.Map.FloorOf(gm.PortalUnit.Pos) && GameManager.Chebyshev(u.Pos, gm.PortalUnit.Pos) <= ProgressTuning.AltarHealRange;

        internal void AddOptions(List<NpcOption> list)
        {
            for (int i = 0; i < st.offers.Count; i++)
            {
                if (!Database.TryCard(st.offers[i], out var c)) continue;
                int price = CardPrice(c);
                string grade = c.Grade > 0 ? $"[{Grades.Tag(c.Grade)}] " : "";
                bool blocked = gm.CardSystem.UniqueBlocked(c);
                list.Add(new NpcOption { Id = "altar_buy" + i, Label = $"{grade}{c.Name} 카드 받기 — {price} 골드" + (blocked ? " (이미 있음)" : ""), Desc = Database.CardDesc(c), Enabled = gm.Gold >= price && !blocked });
            }
            list.Add(new NpcOption { Id = "altar_redraw", Label = $"손패를 모두 바꾼다 ({gm.Hand.Count}장) — {RedrawPrice} 골드", Desc = "손에 든 카드를 모두 버리고 같은 장수만큼 새로 뽑습니다", Enabled = gm.Hand.Count > 0 && gm.Gold >= RedrawPrice });
            list.Add(new NpcOption { Id = "altar_heal", Label = $"모닥불 곁에서 쉬기 (모닥불 {ProgressTuning.AltarHealRange}칸 안 아군 체력 +{ProgressTuning.AltarHealAmount}) — {HealPrice} 골드", Enabled = gm.Gold >= HealPrice && gm.Units.Exists(u => InHealRange(u) && u.Hp < u.MaxHp) });
            list.Add(UpgradePrice > 0
                ? new NpcOption { Id = "altar_up", Label = $"야영지 보강 {st.upgrades + 1}/{ProgressTuning.AltarUpgrade.Length} (모닥불 최대 체력과 체력 +{ProgressTuning.AltarUpgradeHp}) — {UpgradePrice} 골드", Enabled = gm.Gold >= UpgradePrice }
                : new NpcOption { Id = "altar_up", Label = "야영지 보강 (모두 마침)", Enabled = false });
        }

        /// <summary>선택을 처리하고 제단의 대답을 돌려준다 (아무 일도 없었으면 null).</summary>
        internal string Choose(string id)
        {
            var portal = gm.PortalUnit;
            if (id.StartsWith("altar_buy") && int.TryParse(id.Substring(9), out int i))
            {
                if (i < 0 || i >= st.offers.Count || !Database.TryCard(st.offers[i], out var c) || gm.CardSystem.UniqueBlocked(c)) return null;
                int price = CardPrice(c);
                if (!Pay(price)) return null;
                st.buys++;
                st.offers.RemoveAt(i);
                gm.CardSystem.AddToHand(c);
                gm.AddLog($"야영지에서 {c.Name} 카드를 받았습니다 (-{price} 골드)");
                st.rescueTold = false;
                return "소식을 들은 이가 카드 한 장을 두고 갑니다.";
            }
            switch (id)
            {
                case "altar_redraw":
                {
                    int n = gm.Hand.Count, price = RedrawPrice;
                    if (n == 0 || !Pay(price)) return null;
                    st.redraws++;
                    for (int k = n - 1; k >= 0; k--)
                    {
                        var old = gm.Hand[k];
                        gm.Hand.RemoveAt(k);
                        gm.ui.OnCardRemoved(k, old, true);
                    }
                    gm.InputController.SelectedCard = -1;
                    for (int k = 0; k < n; k++) gm.CardSystem.AddToHand(gm.CardSystem.RandomCard());
                    gm.AddLog($"야영지: 손패 {n}장을 새로 뽑았습니다 (-{price} 골드)");
                    return "지도 탁자에 둘러앉아 계획을 처음부터 다시 짭니다.";
                }
                case "altar_heal":
                {
                    int price = HealPrice;
                    if (!gm.Units.Exists(u => InHealRange(u) && u.Hp < u.MaxHp) || !Pay(price)) return null;
                    st.heals++;
                    foreach (var u in gm.Units.ToArray()) if (InHealRange(u)) gm.AbilitySystem.HealUnit(u, ProgressTuning.AltarHealAmount);
                    Art.Vfx("vfx_holy", portal.transform.position + Vector3.up * 0.3f, 0.6f, 2f, gm.root);
                    gm.AddLog($"야영지: 모닥불 곁에서 쉰 아군 체력 +{ProgressTuning.AltarHealAmount} (-{price} 골드)");
                    return "불가에 둘러앉아 상처를 돌보고 숨을 고릅니다.";
                }
                case "altar_up":
                {
                    int price = UpgradePrice;
                    if (price < 0 || !Pay(price)) return null;
                    st.upgrades++;
                    gm.CampSystem.Refresh();
                    portal.BonusMaxHp += ProgressTuning.AltarUpgradeHp;
                    portal.Hp = Mathf.Min(portal.MaxHp, portal.Hp + ProgressTuning.AltarUpgradeHp);
                    Art.Vfx("vfx_buff", portal.transform.position, 0.6f, 2f, gm.root);
                    gm.AddPopup(portal, $"야영지 보강! 체력 +{ProgressTuning.AltarUpgradeHp}", new Color(1f, 0.85f, 0.35f), true);
                    gm.AddLog($"<color=#8fd8ff>야영지 보강 {st.upgrades}/{ProgressTuning.AltarUpgrade.Length}: 최대 체력 +{ProgressTuning.AltarUpgradeHp} (-{price} 골드)</color>");
                    return "말뚝을 더 박고 짐을 쌓아 야영지가 든든해졌습니다.";
                }
            }
            return null;
        }

        bool Pay(int price)
        {
            if (gm.Gold < price) return false;
            gm.Gold -= price;
            AudioManager.Sfx(Sounds.ChestOpen, 0.5f);
            return true;
        }
    }
}
