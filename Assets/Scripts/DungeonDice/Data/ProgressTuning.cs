namespace DungeonDice
{
    /// <summary>한 판의 흐름에 얹은 것들의 수치: 레벨 업 선택 · 본진 제단 상점 · 첫 싸움 · 보스 각성 경고.</summary>
    public static class ProgressTuning
    {
        // ── 레벨 업 선택 ──
        public const int LevelChoices = 3;       // 고를 수 있는 가짓수
        public const int LevelSkillChoices = 2;  // 그중 새 기술은 많아야 몇 개
        public const int PerkHp = 3, PerkAtk = 1, PerkDef = 1, PerkEvasion = 8;

        // ── 본진 제단 (골드 쓰는 곳). 쓸 때마다 값이 오른다 ──
        public const int AltarRedraw = 3, AltarRedrawStep = 2;     // 손패 다시 뽑기
        public const int AltarHeal = 4, AltarHealStep = 2;         // 주변 아군 회복
        public const int AltarHealAmount = 6, AltarHealRange = 4;
        public static readonly int[] AltarUpgrade = { 8, 14, 20 }; // 제단 강화 (단계마다 한 번)
        public const int AltarUpgradeHp = 5;
        public const int AltarOffers = 3;                          // 한 번에 내놓는 카드
        public const int AltarMarkup = 2;                          // 카드 비용 + 이 값 (떠돌이 상인보다 비싸다) + 산 횟수
        public const int AltarOfferTurns = 5;                      // 이만큼 지나면 새 카드로 바뀐다

        // ── 첫 싸움: 본진에서 가까운 적이 이보다 멀면 약한 적 하나가 찾아온다 ──
        public const int FirstFightNear = 7;
        public const int FirstFightMin = 5, FirstFightMax = 8;
        public const int FirstFightMaxHp = 10;

        // ── 보스 각성 경고 ──
        public const float BossWarnAt = 0.75f;   // 게이지가 이만큼 차면
        public const int BossRoomWarnRange = 2;  // 보스룸 바깥 이 거리까지 다가가면
    }
}
