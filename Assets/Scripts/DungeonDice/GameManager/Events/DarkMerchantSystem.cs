using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 암흑 상인: 골드 대신 '대가'를 받고 말을 건 유닛의 능력을 영구히 키워 준다.
    /// 상인마다 Database.DarkPacts 중 3가지가 놓이고, 각 거래는 한 번만 할 수 있다.
    /// </summary>
    public class DarkMerchantSystem
    {
        readonly GameManager gm;
        public DarkMerchantSystem(GameManager gm) { this.gm = gm; }

        internal void RestockDarkMerchant(Unit u)
        {
            u.Stock = new List<string>();
            foreach (var id in RunEventSystem.Shuffle(Database.DarkPacts))
            {
                u.Stock.Add(id);
                if (u.Stock.Count >= 3) break;
            }
        }

        internal int BaseAtkOf(Unit u) => u.Def.Atk + u.BonusAtk;

        /// <summary>거래 설명: 이름 · 대가 · 얻는 것 · 지금 할 수 있는가(안 되면 이유).</summary>
        internal (string name, string cost, string gain, string why) PactInfo(string id, Unit t)
        {
            switch (id)
            {
                case "blood": return ("피의 계약", "최대 체력 -4", "공격력 +2", t.MaxHp > 6 ? null : "체력이 너무 낮음");
                case "iron": return ("강철의 맹세", "공격력 -1", "방어 +2", BaseAtkOf(t) >= 2 ? null : "공격력이 너무 낮음");
                case "frenzy": return ("광기의 주사위", "최대 체력 -3", "매 턴 AP +1", t.MaxHp > 5 ? null : "체력이 너무 낮음");
                case "soul": return ("영혼 저당", "지금 체력의 절반", "등급 +1", t.Grade >= Grades.Count - 1 ? "이미 전설 등급" : t.Hp < 4 ? "체력이 너무 낮음" : null);
                case "shadow": return ("그림자 거래", "최대 체력 -2", "회피 +12", t.MaxHp > 4 ? null : "체력이 너무 낮음");
                case "gold": return ("저주받은 금화", "본진 체력 -4", "골드 +10", gm.PortalUnit != null && !gm.PortalUnit.Dead && gm.PortalUnit.Hp > 6 ? null : "본진이 버티지 못함");
                case "vigor": return ("생명 착취", "공격력 -1", "최대 체력 +6", BaseAtkOf(t) >= 2 ? null : "공격력이 너무 낮음");
            }
            return ("?", "?", "?", "알 수 없는 거래");
        }

        internal void AddDarkMerchantOptions(Unit n, List<NpcOption> list)
        {
            var t = gm.WorldSystem.NpcTalker;
            if (n.Stock == null || t == null) return;
            for (int i = 0; i < n.Stock.Count; i++)
            {
                var (name, cost, gain, why) = PactInfo(n.Stock[i], t);
                list.Add(new NpcOption
                {
                    Id = "pact" + i,
                    Label = $"<color=#c9a0ff>[{name}]</color> 대가: <color=#ff8a8a>{cost}</color> → <color=#9fe89f>{gain}</color> ({t.Def.Name})" + (why != null ? $" <color=#888888>— {why}</color>" : ""),
                    Enabled = why == null,
                });
            }
        }

        /// <summary>거래 실행. 성공하면 true (NPC 대사는 호출한 쪽에서).</summary>
        internal bool DoPact(Unit n, int idx)
        {
            var t = gm.WorldSystem.NpcTalker;
            if (n.Stock == null || idx < 0 || idx >= n.Stock.Count || t == null) return false;
            string id = n.Stock[idx];
            var (name, cost, gain, why) = PactInfo(id, t);
            if (why != null) return false;
            switch (id)
            {
                case "blood": t.BonusMaxHp -= 4; t.BonusAtk += 2; break;
                case "iron": t.BonusAtk -= 1; t.BonusDef += 2; break;
                case "frenzy": t.BonusMaxHp -= 3; t.BonusApPerTurn += 1; break;
                case "soul":
                    t.Hp = Mathf.Max(1, t.Hp - t.Hp / 2);
                    t.SetGrade(t.Grade + 1);
                    break;
                case "shadow": t.BonusMaxHp -= 2; t.BonusEvasion += 12; break;
                case "gold":
                    gm.PortalUnit.Hp = Mathf.Max(1, gm.PortalUnit.Hp - 4);
                    gm.AddPopup(gm.PortalUnit, "-4", new Color(0.8f, 0.4f, 1f));
                    gm.Gold += 10;
                    break;
                case "vigor": t.BonusAtk -= 1; t.BonusMaxHp += 6; t.Hp += 6; break;
            }
            if (t.Hp > t.MaxHp) t.Hp = t.MaxHp;
            n.Stock.RemoveAt(idx);
            Art.Vfx("vfx_curse", t.transform.position + Vector3.up * 0.3f, 0.5f, 2f, gm.root);
            AudioManager.Sfx(Sounds.Curse, 0.7f);
            gm.AddPopup(t, $"{gain}!", new Color(0.8f, 0.55f, 1f), true);
            gm.AddLog($"<color=#c9a0ff>암흑 거래 [{name}]</color>: {t.Def.Name} — {cost} → {gain}");
            t.RefreshVisualNow();
            return true;
        }

        internal static readonly string[] DarkPactReplies =
        {
            "크크... 계약은 성립되었네. 그 힘, 아껴 쓰게.",
            "좋아, 좋아... 대가는 이미 받았네. 후회는 받지 않지.",
            "느껴지나? 몸 안에서 무언가가 바뀌는 게. 흐흐흐...",
        };
    }
}
