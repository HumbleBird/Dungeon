using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 아군 레벨 (한 판 동안). 처치와 특정 오브젝트(상자 · 시련 · 방해물)로 경험치를 얻는다.
    /// - Lv1에는 기본 기술만 (유닛 기술 목록의 앞쪽, 마지막 2개를 뺀 것 · 최소 1개).
    /// - 레벨이 오를 때마다 아직 못 배운 기술 중 하나를 무작위로 배운다 (예: 성직자 Lv1 지팡이 · 치유 → 축복 또는 정화).
    /// - 레벨마다 최대 체력 +2, Lv2 · Lv4에 공격력 +1.
    /// </summary>
    public static class Leveling
    {
        public const int MaxLevel = 5;
        // 경험치는 처치와 몇몇 오브젝트로만: 보물 상자 2 · 시련 3 · 부순 방해물 1
        public const int ChestXp = 2, TrialXp = 3, ObstacleXp = 1;
        public static int XpToNext(int level) => 4 << (level - 1);           // 4 · 8 · 16 · 32 (레벨마다 이전의 2배)
        public static int BaseSkillCount(UnitDef d) => Mathf.Max(1, d.Abilities.Length - 2);
        public static int KillXp(Unit dead) => dead.Def.Boss ? 12 : dead.Def.RoomBoss || dead.Def.AreaBoss ? 6 : 2 + dead.Def.MaxHp / 6;
        /// <summary>레벨마다 기본 능력치의 10%씩 (반올림).</summary>
        public static int LevelHp(int level, int baseHp) => Mathf.Max(0, Mathf.RoundToInt(baseHp * 0.1f * (level - 1)));
        public static int LevelAtk(int level, int baseAtk) => Mathf.Max(0, Mathf.RoundToInt(baseAtk * 0.1f * (level - 1)));
    }
}
