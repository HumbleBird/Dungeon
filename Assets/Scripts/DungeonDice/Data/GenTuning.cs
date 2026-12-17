using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 던전 생성 수치: 몬스터 수 · 몬스터 구성(등급 표) · 카드 등급 확률 · 함정 수.
    /// 기본값은 Database / Grades 상수이고, 개발자 모드(F1 → 생성 탭)에서 바꾸면 PlayerPrefs에 저장되어
    /// 다음에 만드는 던전부터 적용된다 (카드 등급 확률은 바로).
    /// </summary>
    public static class GenTuning
    {
        /// <summary>방마다 몬스터 수 배율 (%).</summary>
        public static int MonsterPct = 100;
        /// <summary>방 하나의 최대 몬스터 수.</summary>
        public static int MaxPerRoom = 5;
        /// <summary>몬스터 없이 비워 두는 방의 확률 (%).</summary>
        public static int EmptyRoomPct = 30;
        /// <summary>함정 수 배율 (%). 0이면 함정 없음.</summary>
        public static int TrapPct = 100;
        /// <summary>테마 방: 층마다 최소~최대 개수, 몬스터 수 배율 %, 테마 보스 확률 %, 방마다 추가 함정 수.</summary>
        public static int ThemeMin = 1, ThemeMax = 2, ThemeMonsterPct = 130, ThemeBossPct = 35, ThemeTraps = 2, ThemeDecor = 2;

        /// <summary>몬스터 구성 가중치: 일반 · 등급 붙은 일반 · 룸 보스 · 에어리어 보스 · 황금 고블린.</summary>
        public static readonly int[] MonsterKindW = new int[5];
        public static readonly string[] MonsterKindNames = { "일반", "등급 몬스터", "룸 보스", "에어리어 보스", "황금 고블린" };
        static readonly int[] MonsterKindDefault =
        {
            Mathf.RoundToInt(Database.MonsterNormal), Mathf.RoundToInt(Database.MonsterGraded), Mathf.RoundToInt(Database.MonsterRoomBoss),
            Mathf.RoundToInt(Database.MonsterAreaBoss), Mathf.RoundToInt(Database.MonsterGoblin)
        };

        /// <summary>카드 등급 기본 확률 가중치 (×10): 일반 · 고급 · 희귀 · 영웅 · 전설. 훈련장 보너스는 이 위에 더해진다.</summary>
        public static readonly int[] CardGradeW10 = new int[Grades.Count];
        static readonly int[] CardGradeDefault = { 800, 120, 50, 24, 6 };

        // ── 시작 손패 ───────────────────────────────────
        /// <summary>새 던전에서 처음 받는 유닛 카드 수: 전위 · 후위 · 아무 유닛.</summary>
        public static int StartFront = 1, StartBack = 1, StartAny = 0;

        // ── 층 ─────────────────────────────────────────
        /// <summary>층 수 가중치: 1층 · 2층 · 3층 · 4층 · 5층.</summary>
        public static readonly int[] FloorW = new int[5];
        static readonly int[] FloorDefault = { 35, 25, 18, 12, 10 };
        /// <summary>한 판 목표 시간(분). 층이 많을수록 층 하나를 작게 해서 전체 넓이가 이 시간에 맞게.</summary>
        public static int TargetMinutes = 30;
        /// <summary>다층에서 보스가 본진과 같은 층에 있을 확률 (%).</summary>
        public static int BossSameFloorPct = 25;

        // ── 보스 각성 게이지 ─────────────────────────────
        public static int BossWakeKills = Database.BossWakeKills;    // 0 = 처치로는 안 참
        public static int BossWakeTurn = Database.BossWakeTurn;      // 0 = 턴으로는 안 참
        public static int BossWakeMinutes = Mathf.RoundToInt(Database.BossWakeMinutes);   // 타임 어택 전용
        public static bool BossWakeRoom = true;                      // 보스룸에 들어가면 깨어남
        public static bool BossWakeHit = true;                       // 공격받으면 깨어남

        // ── 거대 웜 ─────────────────────────────────────
        public static bool WormOn = true;
        public static int WormMinGap = 25, WormMaxGap = 50;          // 등장 간격 (턴)
        public static int WormMax = 3;                               // 한 판 최대 등장 수
        public static int WormWarn = 3;                              // 몇 턴 전에 지나갈 길을 표시
        public static int WormSize = 2;                              // 몸 굵기 (2 = 2×2 = 4칸)
        public static int WormDepth = 4;                             // 세로로 뚫는 층 경계 수 (던전 층 수 - 1까지, 기본 = 맨 아래부터 맨 위까지)
        public static int FallPctPerFloor = Database.VoidFallPct;    // 떨어질 때 층마다 최대 체력의 %
        public static int RopeAp = 4;                                // 밧줄로 구멍을 오르내리는 AP

        /// <summary>테스트 씬의 층 수 (1~5, 기본 3 — 다층 · 계단 · 거대 웜 시험용).</summary>
        public static int TestFloors = 3;

        // ── 낮 / 밤 ───────────────────────────────────────
        /// <summary>낮 턴 수 · 밤 턴 수 (낮 → 밤 → 낮 …).</summary>
        public static int DayLength = 5, NightLength = 3;
        /// <summary>밤: 아군 시야 감소 · 적 공격력 증가.</summary>
        public static int NightSight = 2, NightAtk = 1;
        /// <summary>밤 달빛 밝기 % (100 = 기본, 0 = 칠흑).</summary>
        public static int NightLightPct = 100;

        // ── 광원 ─────────────────────────────────────────
        /// <summary>횃불이 닿지 않는 곳의 광원 (기본 50 = 몬스터 보통).</summary>
        public static int LightAmbient = 50;
        /// <summary>광원 0일 때 몬스터 공격력 +%, 100일 때 -% (50 기준 비례).</summary>
        public static int LightPower = 30;
        /// <summary>광원 0일 때 몬스터 방어력 +, 100일 때 - (50 기준 비례).</summary>
        public static int LightDef = 1;
        /// <summary>맵 곳곳의 버려진 횃불 수.</summary>
        public static int TorchPickups = 6;

        // ── 함정 · 보물 상자 ─────────────────────────────
        public static int SpikeDmg = Database.SpikeDamage;           // 가시 함정 피해
        public static int PoisonDmg = Database.PoisonTrapDamage;     // 독 함정: 턴당 독 피해
        public static int PoisonTurns = Database.PoisonTrapTurns;    // 독 함정: 독 턴 수
        public static int SpikeSharePct = 60;                        // 생성되는 함정 중 가시 함정 비율 % (나머지 독, 불 함정은 기믹)
        public static int PlayerTrapDmg = Database.SpikeDamage;      // 아군이 설치한 덫(덫 설치) 피해
        public static int ChestCountPct = 100;                       // 보물 상자 수 배율 %
        public static int ChestGold = Database.ChestGold;            // 상자: 골드
        public static int ChestCards = 1;                            // 상자: 카드 장 수
        public static int ChestTorchPct = 35;                        // 상자: 횃불 카드가 함께 나올 확률 %
        public static int ChestWood = 1, ChestStone = 1;             // 상자: 목재 · 석재
        public static int CursedCountPct = 100;                      // 저주 상자 수 배율 %
        public static int TrialTurns = Database.TrialTurns;          // 저주 상자: 버틸 턴 수
        public static int TrialCrystal = 2;                          // 저주 상자 시련 극복: 마정석

        // ── 그 밖 ───────────────────────────────────────
        public static int MinePayouts = 5;                           // 금광이 골드를 내는 횟수 (그 뒤 고갈)
        public static int AmbushStunBonus = 35;                      // 매복 기습: 기절 확률 +%p
        public static int AmbushDebuffTurns = 1;                     // 매복 기습: 상태 이상 +턴
        public static int WallBurstMinDist = 10;                     // 벽 기습은 본진에서 이 거리 이상
        public static readonly int[] PixelLevels = { 200, 280, 360, 480, 640 };   // 설정 창의 픽셀 단계 1~5 (1 = 가장 굵음)
        public static int PixelLevel { get { int b = 0; for (int i = 1; i < PixelLevels.Length; i++) if (Mathf.Abs(PixelLevels[i] - PixelRes) < Mathf.Abs(PixelLevels[b] - PixelRes)) b = i; return b; } }
        public static int PixelRes = 360;                            // 카메라 픽셀화: 저해상도 타깃의 세로 픽셀 수 (작을수록 굵은 픽셀)
        public static int TrailLen = 3;                              // 보스/추적자가 시야 밖에서 부순 벽: 최근 몇 칸만 보임

        static bool loaded;

        static GenTuning() => SetDefaults();

        static void SetDefaults()
        {
            MonsterPct = 100; MaxPerRoom = 5; EmptyRoomPct = 30; TrapPct = 100;
            ThemeMin = 1; ThemeMax = 2; ThemeMonsterPct = 130; ThemeBossPct = 35; ThemeTraps = 2; ThemeDecor = 2;
            for (int i = 0; i < MonsterKindW.Length; i++) MonsterKindW[i] = MonsterKindDefault[i];
            for (int i = 0; i < CardGradeW10.Length; i++) CardGradeW10[i] = CardGradeDefault[i];
            for (int i = 0; i < FloorW.Length; i++) FloorW[i] = FloorDefault[i];
            StartFront = 1; StartBack = 1; StartAny = 0;
            TargetMinutes = 30; BossSameFloorPct = 25;
            BossWakeKills = Database.BossWakeKills; BossWakeTurn = Database.BossWakeTurn; BossWakeMinutes = Mathf.RoundToInt(Database.BossWakeMinutes);
            BossWakeRoom = true; BossWakeHit = true;
            WormOn = true; WormMinGap = 25; WormMaxGap = 50; WormMax = 3; WormWarn = 3; WormSize = 2; WormDepth = 4;
            FallPctPerFloor = Database.VoidFallPct; RopeAp = 4;
            TestFloors = 3;
            LightAmbient = 50; LightPower = 30; LightDef = 1; TorchPickups = 6;
            DayLength = 5; NightLength = 3; NightSight = 2; NightAtk = 1; NightLightPct = 100;
            SpikeDmg = Database.SpikeDamage; PoisonDmg = Database.PoisonTrapDamage; PoisonTurns = Database.PoisonTrapTurns; SpikeSharePct = 60;
            PlayerTrapDmg = Database.SpikeDamage; ChestCountPct = 100; ChestGold = Database.ChestGold; ChestCards = 1; ChestTorchPct = 35;
            ChestWood = 1; ChestStone = 1; CursedCountPct = 100; TrialTurns = Database.TrialTurns; TrialCrystal = 2;
            MinePayouts = 5; AmbushStunBonus = 35; AmbushDebuffTurns = 1; WallBurstMinDist = 10; TrailLen = 3; PixelRes = 360;
        }

        static int I(string k, int v) => PlayerPrefs.GetInt("dd.gen." + k, v);
        static bool B(string k, bool v) => PlayerPrefs.GetInt("dd.gen." + k, v ? 1 : 0) == 1;

        public static void Load()
        {
            if (loaded) return;
            loaded = true;
            MonsterPct = PlayerPrefs.GetInt("dd.gen.monsterPct", MonsterPct);
            MaxPerRoom = PlayerPrefs.GetInt("dd.gen.maxPerRoom", MaxPerRoom);
            EmptyRoomPct = PlayerPrefs.GetInt("dd.gen.emptyRoomPct", EmptyRoomPct);
            TrapPct = PlayerPrefs.GetInt("dd.gen.trapPct", TrapPct);
            ThemeMin = PlayerPrefs.GetInt("dd.gen.themeMin", ThemeMin); ThemeMax = PlayerPrefs.GetInt("dd.gen.themeMax", ThemeMax);
            ThemeMonsterPct = PlayerPrefs.GetInt("dd.gen.themeMon", ThemeMonsterPct); ThemeBossPct = PlayerPrefs.GetInt("dd.gen.themeBoss", ThemeBossPct);
            ThemeTraps = PlayerPrefs.GetInt("dd.gen.themeTraps", ThemeTraps); ThemeDecor = PlayerPrefs.GetInt("dd.gen.themeDecor", ThemeDecor);
            for (int i = 0; i < MonsterKindW.Length; i++) MonsterKindW[i] = PlayerPrefs.GetInt("dd.gen.kind" + i, MonsterKindW[i]);
            for (int i = 0; i < CardGradeW10.Length; i++) CardGradeW10[i] = PlayerPrefs.GetInt("dd.gen.grade" + i, CardGradeW10[i]);
            for (int i = 0; i < FloorW.Length; i++) FloorW[i] = I("floor" + i, FloorW[i]);
            StartFront = I("startFront", StartFront); StartBack = I("startBack", StartBack); StartAny = I("startAny", StartAny);
            TargetMinutes = I("minutes", TargetMinutes); BossSameFloorPct = I("bossSame", BossSameFloorPct);
            BossWakeKills = I("bossKills", BossWakeKills); BossWakeTurn = I("bossTurn", BossWakeTurn); BossWakeMinutes = I("bossMin", BossWakeMinutes);
            BossWakeRoom = B("bossRoom", BossWakeRoom); BossWakeHit = B("bossHit", BossWakeHit);
            WormOn = B("worm", WormOn); WormMinGap = I("wormMin", WormMinGap); WormMaxGap = I("wormMaxGap", WormMaxGap); WormMax = I("wormMax", WormMax);
            WormWarn = I("wormWarn", WormWarn); WormSize = I("wormSize", WormSize); WormDepth = I("wormDepth2", WormDepth);
            FallPctPerFloor = I("fallPct", FallPctPerFloor); RopeAp = I("ropeAp", RopeAp);
            TestFloors = I("testFloors", TestFloors);
            DayLength = I("dayLen", DayLength); NightLength = I("nightLen", NightLength); NightSight = I("nightSight", NightSight);
            NightAtk = I("nightAtk", NightAtk); NightLightPct = I("nightLight", NightLightPct);
            LightAmbient = I("lightAmb", LightAmbient); LightPower = I("lightPow", LightPower); LightDef = I("lightDef", LightDef); TorchPickups = I("torchPick", TorchPickups);
            SpikeDmg = I("spikeDmg", SpikeDmg); PoisonDmg = I("poisonDmg", PoisonDmg); PoisonTurns = I("poisonTurns", PoisonTurns);
            SpikeSharePct = I("spikeShare", SpikeSharePct); PlayerTrapDmg = I("playerTrap", PlayerTrapDmg);
            ChestCountPct = I("chestCount", ChestCountPct); ChestGold = I("chestGold2", ChestGold); ChestCards = I("chestCards", ChestCards);
            ChestTorchPct = I("chestTorch", ChestTorchPct); ChestWood = I("chestWood", ChestWood); ChestStone = I("chestStone", ChestStone);
            CursedCountPct = I("cursedCount", CursedCountPct); TrialTurns = I("trialTurns", TrialTurns); TrialCrystal = I("trialCrystal", TrialCrystal);
            MinePayouts = I("mine", MinePayouts); AmbushStunBonus = I("ambushStun", AmbushStunBonus); AmbushDebuffTurns = I("ambushTurns", AmbushDebuffTurns);
            WallBurstMinDist = I("burstDist", WallBurstMinDist); TrailLen = I("trail", TrailLen); PixelRes = I("pixelRes", PixelRes);
            Clamp();
        }

        public static void Clamp()
        {
            MonsterPct = Mathf.Clamp(MonsterPct, 0, 400);
            MaxPerRoom = Mathf.Clamp(MaxPerRoom, 1, 12);
            EmptyRoomPct = Mathf.Clamp(EmptyRoomPct, 0, 90);
            TrapPct = Mathf.Clamp(TrapPct, 0, 400);
            ThemeMin = Mathf.Clamp(ThemeMin, 0, 6); ThemeMax = Mathf.Clamp(ThemeMax, ThemeMin, 8);
            ThemeMonsterPct = Mathf.Clamp(ThemeMonsterPct, 50, 300); ThemeBossPct = Mathf.Clamp(ThemeBossPct, 0, 100); ThemeTraps = Mathf.Clamp(ThemeTraps, 0, 6); ThemeDecor = Mathf.Clamp(ThemeDecor, 0, 4);
            for (int i = 0; i < MonsterKindW.Length; i++) MonsterKindW[i] = Mathf.Clamp(MonsterKindW[i], 0, 1000);
            if (MonsterKindTotal <= 0) MonsterKindW[0] = 1;
            for (int i = 0; i < CardGradeW10.Length; i++) CardGradeW10[i] = Mathf.Clamp(CardGradeW10[i], 0, 1000);
            int g = 0;
            foreach (var w in CardGradeW10) g += w;
            if (g <= 0) CardGradeW10[0] = 1;
            int fw = 0;
            for (int i = 0; i < FloorW.Length; i++) { FloorW[i] = Mathf.Clamp(FloorW[i], 0, 100); fw += FloorW[i]; }
            if (fw <= 0) FloorW[0] = 1;
            StartFront = Mathf.Clamp(StartFront, 0, Database.MaxHand); StartBack = Mathf.Clamp(StartBack, 0, Database.MaxHand - StartFront);
            StartAny = Mathf.Clamp(StartAny, 0, Database.MaxHand - StartFront - StartBack);   // 손패를 넘치면 먼저 받은 카드가 파괴된다
            TargetMinutes = Mathf.Clamp(TargetMinutes, 10, 90);
            BossSameFloorPct = Mathf.Clamp(BossSameFloorPct, 0, 100);
            BossWakeKills = Mathf.Clamp(BossWakeKills, 0, 99);
            BossWakeTurn = Mathf.Clamp(BossWakeTurn, 0, 99);
            BossWakeMinutes = Mathf.Clamp(BossWakeMinutes, 1, 90);
            WormMinGap = Mathf.Clamp(WormMinGap, 3, 200);
            WormMaxGap = Mathf.Clamp(WormMaxGap, WormMinGap, 200);
            WormMax = Mathf.Clamp(WormMax, 0, 10);
            WormWarn = Mathf.Clamp(WormWarn, 1, 10);
            WormSize = Mathf.Clamp(WormSize, 1, 4);
            WormDepth = Mathf.Clamp(WormDepth, 1, 4);
            FallPctPerFloor = Mathf.Clamp(FallPctPerFloor, 0, 100);
            RopeAp = Mathf.Clamp(RopeAp, 1, 12);
            MinePayouts = Mathf.Clamp(MinePayouts, 1, 50);
            TestFloors = Mathf.Clamp(TestFloors, 1, 5);
            DayLength = Mathf.Clamp(DayLength, 1, 30); NightLength = Mathf.Clamp(NightLength, 0, 30);
            NightSight = Mathf.Clamp(NightSight, 0, 6); NightAtk = Mathf.Clamp(NightAtk, 0, 10); NightLightPct = Mathf.Clamp(NightLightPct, 0, 300);
            LightAmbient = Mathf.Clamp(LightAmbient, 0, 100); LightPower = Mathf.Clamp(LightPower, 0, 100); LightDef = Mathf.Clamp(LightDef, 0, 5); TorchPickups = Mathf.Clamp(TorchPickups, 0, 40);
            SpikeDmg = Mathf.Clamp(SpikeDmg, 0, 50); PoisonDmg = Mathf.Clamp(PoisonDmg, 0, 20); PoisonTurns = Mathf.Clamp(PoisonTurns, 1, 10);
            SpikeSharePct = Mathf.Clamp(SpikeSharePct, 0, 100); PlayerTrapDmg = Mathf.Clamp(PlayerTrapDmg, 0, 50);
            ChestCountPct = Mathf.Clamp(ChestCountPct, 0, 400); ChestGold = Mathf.Clamp(ChestGold, 0, 99); ChestCards = Mathf.Clamp(ChestCards, 0, 5);
            ChestTorchPct = Mathf.Clamp(ChestTorchPct, 0, 100); ChestWood = Mathf.Clamp(ChestWood, 0, 20); ChestStone = Mathf.Clamp(ChestStone, 0, 20);
            CursedCountPct = Mathf.Clamp(CursedCountPct, 0, 400); TrialTurns = Mathf.Clamp(TrialTurns, 1, 10); TrialCrystal = Mathf.Clamp(TrialCrystal, 0, 20);
            AmbushStunBonus = Mathf.Clamp(AmbushStunBonus, 0, 100);
            AmbushDebuffTurns = Mathf.Clamp(AmbushDebuffTurns, 0, 5);
            WallBurstMinDist = Mathf.Clamp(WallBurstMinDist, 0, 40);
            TrailLen = Mathf.Clamp(TrailLen, 0, 20);
            PixelRes = Mathf.Clamp(PixelRes, 120, 1080);
        }

        public static void Save()
        {
            Clamp();
            PlayerPrefs.SetInt("dd.gen.monsterPct", MonsterPct);
            PlayerPrefs.SetInt("dd.gen.maxPerRoom", MaxPerRoom);
            PlayerPrefs.SetInt("dd.gen.emptyRoomPct", EmptyRoomPct);
            PlayerPrefs.SetInt("dd.gen.trapPct", TrapPct);
            PlayerPrefs.SetInt("dd.gen.themeMin", ThemeMin); PlayerPrefs.SetInt("dd.gen.themeMax", ThemeMax);
            PlayerPrefs.SetInt("dd.gen.themeMon", ThemeMonsterPct); PlayerPrefs.SetInt("dd.gen.themeBoss", ThemeBossPct);
            PlayerPrefs.SetInt("dd.gen.themeTraps", ThemeTraps); PlayerPrefs.SetInt("dd.gen.themeDecor", ThemeDecor);
            for (int i = 0; i < MonsterKindW.Length; i++) PlayerPrefs.SetInt("dd.gen.kind" + i, MonsterKindW[i]);
            for (int i = 0; i < CardGradeW10.Length; i++) PlayerPrefs.SetInt("dd.gen.grade" + i, CardGradeW10[i]);
            for (int i = 0; i < FloorW.Length; i++) S("floor" + i, FloorW[i]);
            S("startFront", StartFront); S("startBack", StartBack); S("startAny", StartAny);
            S("minutes", TargetMinutes); S("bossSame", BossSameFloorPct);
            S("bossKills", BossWakeKills); S("bossTurn", BossWakeTurn); S("bossMin", BossWakeMinutes);
            S("bossRoom", BossWakeRoom ? 1 : 0); S("bossHit", BossWakeHit ? 1 : 0);
            S("worm", WormOn ? 1 : 0); S("wormMin", WormMinGap); S("wormMaxGap", WormMaxGap); S("wormMax", WormMax);
            S("wormWarn", WormWarn); S("wormSize", WormSize); S("wormDepth2", WormDepth);
            S("fallPct", FallPctPerFloor); S("ropeAp", RopeAp);
            S("testFloors", TestFloors);
            S("dayLen", DayLength); S("nightLen", NightLength); S("nightSight", NightSight); S("nightAtk", NightAtk); S("nightLight", NightLightPct);
            S("lightAmb", LightAmbient); S("lightPow", LightPower); S("lightDef", LightDef); S("torchPick", TorchPickups);
            S("spikeDmg", SpikeDmg); S("poisonDmg", PoisonDmg); S("poisonTurns", PoisonTurns); S("spikeShare", SpikeSharePct); S("playerTrap", PlayerTrapDmg);
            S("chestCount", ChestCountPct); S("chestGold2", ChestGold); S("chestCards", ChestCards); S("chestTorch", ChestTorchPct);
            S("chestWood", ChestWood); S("chestStone", ChestStone); S("cursedCount", CursedCountPct); S("trialTurns", TrialTurns); S("trialCrystal", TrialCrystal);
            S("mine", MinePayouts); S("ambushStun", AmbushStunBonus); S("ambushTurns", AmbushDebuffTurns);
            S("burstDist", WallBurstMinDist); S("trail", TrailLen); S("pixelRes", PixelRes);
            PlayerPrefs.Save();
        }

        public static void ResetDefaults()
        {
            SetDefaults();
            Save();
        }

        static void S(string k, int v) => PlayerPrefs.SetInt("dd.gen." + k, v);

        /// <summary>층 수를 가중치로 고른다 (1~5).</summary>
        public static int RollFloors()
        {
            Load();
            int total = 0;
            foreach (var w in FloorW) total += w;
            int r = Random.Range(0, Mathf.Max(1, total));
            for (int i = 0; i < FloorW.Length; i++) { if (r < FloorW[i]) return i + 1; r -= FloorW[i]; }
            return 1;
        }

        /// <summary>층 수 확률 (%) 표시용.</summary>
        public static int FloorPct(int i)
        {
            int total = 0;
            foreach (var w in FloorW) total += w;
            return Mathf.RoundToInt(FloorW[i] * 100f / Mathf.Max(1, total));
        }

        /// <summary>
        /// 목표 시간에 맞춘 던전 전체 넓이(칸). 30분 ≈ 1350칸.
        /// 예전 120칸/분(30분 ≈ 3600칸)은 실제 플레이가 33분에 한참 남아 3시간 넘게 걸릴 속도라 약 1/3로 줄였다 (2026-12-14).
        /// </summary>
        public static int AreaBudget => TargetMinutes * 45;

        /// <summary>층 수에 맞춘 층 하나의 한 변 길이 범위.</summary>
        public static Vector2Int FloorSide(int floors)
        {
            float side = Mathf.Sqrt(AreaBudget / (float)Mathf.Max(1, floors));
            int lo = Mathf.Clamp(Mathf.RoundToInt(side * 0.85f), floors > 1 ? 24 : 32, 70);
            int hi = Mathf.Clamp(Mathf.RoundToInt(side * 1.1f), lo, 72);
            return new Vector2Int(lo, hi);
        }

        public static int MonsterKindTotal
        {
            get { int t = 0; foreach (var w in MonsterKindW) t += w; return t; }
        }

        /// <summary>몬스터 구성 비율 (%) 표시용.</summary>
        public static int MonsterKindPct(int i) => Mathf.RoundToInt(MonsterKindW[i] * 100f / Mathf.Max(1, MonsterKindTotal));

        /// <summary>카드 등급 기본 가중치 (Grades.Weight가 쓴다).</summary>
        public static float CardGradeBase(int g) => CardGradeW10[Mathf.Clamp(g, 0, Grades.Count - 1)] / 10f;
    }
}
