using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 위험과 보상을 고르는 만남: 주사위 도박꾼 · 저주받은 제단 · 묶인 포로 · 봉인된 금고.
    /// 상태는 Unit.Stock에 둔다 (저장됨). 끝난 만남은 "done"이 되고 대화를 닫을 때 사라진다.
    /// </summary>
    public class EncounterSystem
    {
        readonly GameManager gm;
        public EncounterSystem(GameManager gm) { this.gm = gm; }

        public static bool Is(Unit n) => n != null && n.Def.Npc >= NpcKind.Gambler;
        static bool Done(Unit n) => n.Stock != null && n.Stock.Contains("done");
        static void Finish(Unit n) => n.Stock = new List<string> { "done" };
        internal static bool Leaves(Unit n) => Is(n) && !n.Dead && Done(n);
        int Plays(Unit n) => n.Stock != null && n.Stock.Count > 0 && int.TryParse(n.Stock[0], out int k) ? k : ContentTuning.GamblePlays;
        static int BloodCost(Unit t) => Mathf.Max(1, Mathf.FloorToInt(t.Hp * ContentTuning.BloodPrice));

        internal string Hint(Unit n) => n.Def.Npc switch
        {
            NpcKind.Gambler => "도박꾼: 골드를 걸고 주사위 대결",
            NpcKind.CursedAltar => "저주받은 제단: 피를 바치거나 부순다",
            NpcKind.Captive => "묶인 포로: 풀어 줄지 고른다",
            _ => "봉인된 금고: 부수거나 자물쇠를 딴다",
        };

        internal string Greeting(Unit n) => n.Def.Npc switch
        {
            NpcKind.Gambler => "두 주사위의 합이 큰 쪽이 이기네. 비기면 돌려주지. 한 판 어떤가?",
            NpcKind.CursedAltar => "(검게 그을린 제단에서 낮은 속삭임이 들립니다. 피를 원하는 것 같습니다.)",
            NpcKind.Captive => "제발... 이 밧줄 좀 풀어 주시오. 도적들에게 붙잡혔소.",
            _ => "(두꺼운 쇠문에 낡은 봉인이 걸려 있습니다. 안에서 금속 소리가 납니다.)",
        };

        internal string Farewell(Unit n) => n.Def.Npc switch
        {
            NpcKind.Gambler => "운이 따르길 비네.",
            NpcKind.Captive => "부디... 살펴 가시오.",
            _ => "(조용히 물러납니다.)",
        };

        internal void AddOptions(Unit n, Unit t, List<NpcOption> list)
        {
            if (Done(n)) return;
            void O(string id, string label, bool on, string desc) => list.Add(new NpcOption { Id = id, Label = label, Enabled = on, Desc = desc });
            switch (n.Def.Npc)
            {
                case NpcKind.Gambler:
                    foreach (int bet in new[] { ContentTuning.GambleSmall, ContentTuning.GambleBig })
                        O("bet" + bet, $"내기 대결 (남은 판 {Plays(n)}) — {bet} 골드", gm.Gold >= bet, $"이기면 {bet * 2}골드를 받습니다. 지면 건 골드를 잃습니다.");
                    break;
                case NpcKind.CursedAltar:
                    O("blood", $"피를 바친다 ({t.Def.Name} 체력 -{BloodCost(t)})", t.Hp > 1, $"지금 체력의 절반을 잃고 카드 {ContentTuning.BloodCards}장을 얻습니다.");
                    O("break", "제단을 부순다 (도박)", true, $"{ContentTuning.BreakLuckPct}%: 골드 {ContentTuning.BreakGold}. 아니면 적 {ContentTuning.BreakFoes}마리가 나타납니다.");
                    break;
                case NpcKind.Captive:
                    O("free", "밧줄을 풀어 준다", true, $"{ContentTuning.CaptiveTruePct}%: 동료가 됩니다. 아니면 도적의 함정입니다 (도적 {ContentTuning.CaptiveFoes}명).");
                    O("search", "소지품만 챙긴다", true, "아이템 카드 한 장을 얻고 포로는 달아납니다.");
                    break;
                case NpcKind.Vault:
                    O("force", $"힘으로 부순다 ({t.Def.Name} 체력 -{ContentTuning.VaultForceHp})", t.Hp > ContentTuning.VaultForceHp, $"골드 {ContentTuning.VaultForceGold}과 아이템 카드 한 장을 확실히 얻습니다.");
                    O("pick", $"자물쇠를 딴다 (성공 {PickPct}%)", true, $"성공: 골드 {ContentTuning.VaultPickGold}과 아이템 카드. 실패: 경보가 울려 적 {ContentTuning.VaultFoes}마리가 옵니다.");
                    break;
            }
        }

        int PickPct => Mathf.Min(90, ContentTuning.VaultPickPct + RunConfig.Current.DisarmBonus);

        /// <summary>고른 것을 처리하고 대답을 돌려준다 (할 수 없으면 null).</summary>
        internal string Choose(Unit n, Unit t, string id)
        {
            if (Done(n)) return null;
            if (id.StartsWith("bet") && int.TryParse(id.Substring(3), out int bet)) return Gamble(n, bet);
            switch (id)
            {
                case "blood":
                    if (t.Hp <= 1) return null;
                    Finish(n);
                    t.Hp -= BloodCost(t);
                    t.Flash(new Color(0.8f, 0.1f, 0.15f));
                    gm.InteractSystem.MarkActed(t);
                    for (int i = 0; i < ContentTuning.BloodCards; i++) gm.CardSystem.DrawCard("저주받은 제단");
                    return End("(피가 돌 틈으로 스며들고, 재 속에서 카드가 떠오릅니다.)");
                case "break":
                    Finish(n);
                    AudioManager.Sfx(Sounds.OrcSmash, 0.8f);
                    if (Random.Range(0, 100) < ContentTuning.BreakLuckPct) { GainGold(ContentTuning.BreakGold, "저주받은 제단"); return End("(제단이 무너지며 숨겨진 금화가 쏟아집니다!)"); }
                    AudioManager.Sfx(Sounds.Curse, 0.8f);
                    Ambush(n.Pos, ContentTuning.BreakFoes, null);
                    return End("(제단이 갈라지며 갇혀 있던 것들이 기어 나옵니다!)");
                case "free":
                    Finish(n);
                    if (Random.Range(0, 100) < ContentTuning.CaptiveTruePct && Join(n)) return End("고맙소! 이 은혜는 싸움으로 갚겠소.");
                    Ambush(n.Pos, ContentTuning.CaptiveFoes, "bandit");
                    return End("크크... 순진하긴. 얘들아, 나와라!");
                case "search":
                    Finish(n);
                    gm.ItemSystem.GiveItemCard(gm.ItemSystem.RandomItem(), "포로의 소지품");
                    return End("이, 이런... 두고 보시오!");
                case "force":
                    if (t.Hp <= ContentTuning.VaultForceHp) return null;
                    Finish(n);
                    t.Hp -= ContentTuning.VaultForceHp;
                    t.Flash(new Color(1f, 0.3f, 0.25f));
                    gm.InteractSystem.MarkActed(t);
                    AudioManager.Sfx(Sounds.OrcSmash, 0.8f);
                    GainGold(ContentTuning.VaultForceGold, "봉인된 금고");
                    gm.ItemSystem.GiveItemCard(gm.ItemSystem.RandomItem(), "봉인된 금고");
                    return End("(어깨가 부서질 듯 아프지만, 쇠문이 떨어져 나갑니다.)");
                case "pick":
                    Finish(n);
                    if (Random.Range(0, 100) < PickPct)
                    {
                        GainGold(ContentTuning.VaultPickGold, "봉인된 금고");
                        gm.ItemSystem.GiveItemCard(gm.ItemSystem.RandomItem(), "봉인된 금고");
                        return End("(찰칵. 봉인이 소리 없이 풀립니다.)");
                    }
                    AudioManager.Sfx(Sounds.Curse, 0.8f);
                    Ambush(n.Pos, ContentTuning.VaultFoes, null);
                    return End("(철컥! 경보가 울리고 발소리가 몰려옵니다!)");
            }
            return null;
        }

        string End(string line) { gm.DialogSystem.npcEnding = true; return line; }

        void GainGold(int g, string why)
        {
            gm.Gold += g;
            AudioManager.Sfx(Sounds.ChestOpen, 0.9f);
            gm.AddLog($"<color=#ffd34d>{why}: +{g} 골드</color>");
        }

        string Gamble(Unit n, int bet)
        {
            if (gm.Gold < bet) return null;
            int left = Plays(n) - 1;
            if (left <= 0) Finish(n); else n.Stock = new List<string> { left.ToString() };
            int me = Random.Range(1, 7) + Random.Range(1, 7), you = Random.Range(1, 7) + Random.Range(1, 7);
            AudioManager.Sfx(Sounds.DiceLand, 0.6f);
            gm.Gold += me > you ? bet : me < you ? -bet : 0;
            gm.AddLog($"내기 결과: 나 {me} · 도박꾼 {you} — {(me > you ? $"+{bet}" : me < you ? $"-{bet}" : "0")} 골드");
            string line = me > you ? $"그대 {me}, 나 {you}. 제길, 가져가게!" : me < you ? $"그대 {me}, 나 {you}. 내가 이겼군!" : $"둘 다 {me}. 비겼네, 돌려주지.";
            if (left <= 0) gm.DialogSystem.npcEnding = true;
            return line;
        }

        bool Join(Unit n)
        {
            var spot = gm.WorldSystem.FreeSpotNear(n.Pos, 2, false);
            if (!spot.HasValue) return false;
            var u = gm.SpawnUnit(Database.Unit(new[] { "warrior", "archer", "mage", "cleric" }[Random.Range(0, 4)]), Team.Player, spot.Value);
            u.Rolled = true; u.Ap = 0; u.SummonSick = true;
            gm.FxSystem.Summon(u.transform.position, FxSystem.SummonAlly, u);
            gm.AddPopup(u, "동료 합류!", new Color(0.5f, 0.85f, 1f));
            gm.AddLog($"<color=#9fd0ff>{u.Def.Name}이(가) 동료가 되었습니다! (다음 턴부터 행동)</color>");
            return true;
        }

        void Ambush(Vector2Int at, int count, string id)
        {
            for (int i = 0; i < count; i++)
            {
                var p = gm.WorldSystem.FreeSpotNear(at, 3, false);
                if (!p.HasValue) break;
                var m = gm.SpawnUnit(Database.Unit(id ?? gm.DayNightSystem.PickSpawnEnemy(gm.WorldSystem.TierAtPos(at))), Team.Enemy, p.Value);
                gm.WorldSystem.ApplyDistanceScaling(m);
                m.Aggro = true;
                gm.AddPopup(m, "!", Color.yellow);
                Art.Vfx("vfx_dust", m.transform.position, 0.45f, 2f, gm.root);
            }
            gm.AddLog("<color=#ff8a5a>적이 나타났습니다!</color>");
        }
    }
}
