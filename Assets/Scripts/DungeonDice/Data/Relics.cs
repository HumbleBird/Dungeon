using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>유물: 던전에서 얻고 캠프의 유물 보관소에 장착한다. 장착한 유물은 출정할 때 RunConfig에 효과를 더한다.</summary>
    public class RelicDef
    {
        public string Id, Name, Desc;
        public Color Color;
        public System.Action<RunConfig> Apply;
    }

    public static class Relics
    {
        public static readonly List<RelicDef> List = new List<RelicDef>
        {
            R("r_gold_crown", "녹슨 왕관", "시작 골드 +3", new Color(1f, 0.8f, 0.3f), r => r.StartGoldBonus += 3),
            R("r_gem_eye", "보석 눈", "시작 다운잼 +5", new Color(0.75f, 0.45f, 1f), r => r.StartGemBonus += 5),
            R("r_heart_stone", "심장석", "유닛 최대 체력 +2", new Color(0.9f, 0.25f, 0.3f), r => r.UnitHpBonus += 2),
            R("r_mana_pearl", "마나 진주", "매 턴 MP 회복 +1", new Color(0.4f, 0.6f, 1f), r => r.MpRegenBonus += 1),
            R("r_sage_tome", "현자의 책", "경험치 +50%", new Color(0.95f, 0.9f, 0.6f), r => r.XpMult += 0.5f),
            R("r_lucky_die", "행운의 주사위", "유닛 카드 등급 운 +1", new Color(0.95f, 0.95f, 0.85f), r => r.GradeLuck += 1),
            R("r_herb_pouch", "약초 주머니", "던전에 약초 +2", new Color(0.45f, 0.85f, 0.4f), r => r.Herbs += 2),
            R("r_supply_seal", "보급 인장", "보급 상자 +2", new Color(0.7f, 0.5f, 0.3f), r => r.Supplies += 2),
            R("r_watch_horn", "파수꾼의 뿔피리", "웨이브 경고 +1턴", new Color(0.8f, 0.7f, 0.5f), r => r.WaveWarnBonus += 1),
            R("r_thief_gloves", "도둑의 장갑", "함정 해제 +20%", new Color(0.4f, 0.4f, 0.45f), r => r.DisarmBonus += 20),
            R("r_bone_totem", "뼈 토템", "해골 공격력 +1 · 체력 +2", new Color(0.85f, 0.85f, 0.75f), r => { r.SkeletonAtk += 1; r.SkeletonHp += 2; }),
            R("r_war_banner", "전쟁 깃발", "시작 유닛 +1", new Color(0.8f, 0.2f, 0.2f), r => r.ExtraStartUnits += 1),
            R("r_tower_stone", "초석", "시작 감시탑 +1", new Color(0.6f, 0.58f, 0.55f), r => r.FreeTowers += 1),
        };

        static RelicDef R(string id, string name, string desc, Color c, System.Action<RunConfig> a) =>
            new RelicDef { Id = id, Name = name, Desc = desc, Color = c, Apply = a };

        public static RelicDef Get(string id) => List.Find(x => x.Id == id);

        /// <summary>장착 칸 수 = 유물 보관소 레벨 (0~3).</summary>
        public static int Slots => Meta.Level("relic_vault");

        public const float ObjectDropPct = 1f;     // 일반 오브젝트(상자 · 부순 방해물)
        public const float RoomBossDropPct = 15f;  // 룸 보스 · 에어리어 보스

        /// <summary>캠프에도, 이번 판에도 아직 없는 유물 하나 (다 있으면 null).</summary>
        public static RelicDef RollNew(List<string> pending)
        {
            var pool = List.FindAll(x => !Meta.Data.relics.Contains(x.Id) && !pending.Contains(x.Id));
            return pool.Count > 0 ? pool[Random.Range(0, pool.Count)] : null;
        }

        public static void ApplyEquipped(RunConfig r)
        {
            int n = 0;
            foreach (var id in Meta.Data.relicsOn)
            {
                if (n >= Slots) break;
                var d = Get(id);
                if (d == null || !Meta.Data.relics.Contains(id)) continue;
                d.Apply(r); n++;
            }
        }
    }
}
