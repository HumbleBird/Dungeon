namespace DungeonDice
{
    /// <summary>새 콘텐츠의 수치: 유물의 힘 · 만남(도박꾼 · 저주받은 제단 · 포로 · 금고) · 새 의뢰 · 층 목표 · 해골 지네.</summary>
    public static class ContentTuning
    {
        // ── 유물 ──
        public const int HunterApCap = 2;          // 처치 시 AP +1: 유닛마다 한 턴에 이만큼까지
        public const int LuckyGold = 1, LuckyShield = 2;   // 주사위 최고 눈
        public const int PlagueDmg = 1, PlagueTurns = 2;
        public const int BloodAtk = 2, BloodTurns = 2;
        public const int EchoPct = 30;
        public const int ThornDmg = 2;

        // ── 만남 ──
        public const int GamblePlays = 3, GambleSmall = 3, GambleBig = 6;
        public const float BloodPrice = 0.5f;      // 저주받은 제단에 바치는 체력
        public const int BloodCards = 2, BreakGold = 8, BreakLuckPct = 50, BreakFoes = 3;
        public const int CaptiveTruePct = 70, CaptiveFoes = 2;
        public const int VaultForceHp = 5, VaultForceGold = 4, VaultPickPct = 50, VaultPickGold = 8, VaultFoes = 3;

        // ── 의뢰 ──
        public const int SlayNeed = 5, SlayTurns = 14, SlayReward = 5;
        public const int ScoutTurns = 16, ScoutReward = 4;

        // ── 층 목표 ──
        public const int GoalSlay = 4, GoalChests = 2, GoalGold = 4;
        public const float GoalExplore = 0.5f;     // 그 층의 방 가운데 이만큼

        // ── 해골 지네 ──
        public const int BurrowRange = 6, BurrowCooldown = 4, CoilCooldown = 3, CoilStun = 1;
        public const float BurrowMult = 1.5f;      // 솟구치기 피해 = 공격력 x 이 값
        public const float ShedAt1 = 0.66f, ShedAt2 = 0.33f;
        public const int ShedShield = 4;
    }
}
