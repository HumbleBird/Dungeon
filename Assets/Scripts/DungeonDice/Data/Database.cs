using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>게임 콘텐츠 정의. 밸런스 조정은 이 파일에서 한다.</summary>
    public static class Database
    {
        public static readonly Dictionary<string, AbilityDef> Abilities = new Dictionary<string, AbilityDef>();
        public static readonly Dictionary<string, UnitDef> Units = new Dictionary<string, UnitDef>();
        public static readonly Dictionary<string, CardDef> Cards = new Dictionary<string, CardDef>();
        public static readonly List<SynergyDef> Synergies = new List<SynergyDef>();

        /// <summary>
        /// 시작 골드. 턴마다 자동으로 들어오는 기본 수입은 없다 — 골드는 적 처치 · 퀘스트 · 거래 · 상자 등
        /// 맵 오브젝트로만 얻는다. 카드 사용은 무료, 골드는 거래 · 재건 · 통행료에만 쓴다.
        /// </summary>
        public const int StartGold = 4;
        public const float KillGoldScale = 0.5f;    // 처치 골드(보상표 + 현상금 + 등급) 전체 배율
        public const float KillGoldFar = 2f;        // 본진에서 먼 곳의 몬스터일수록 추가 골드 (최대)
        /// <summary>뽑는 카드 중 유닛 카드의 비율 (최소). 시작 손패는 모두 유닛.</summary>
        public const float UnitCardShare = 0.6f;
        public const int MaxBonusCardsPerTurn = 2;
        public const int MaxHand = 8;
        public const int TreasureGold = 3;

        // 상자
        public const int ChestGold = 2;           // 일반 상자: 골드 + 카드 1장
        public const int TrialTurns = 3;          // 저주 상자: 이 턴 수만큼 버티면 보상

        // 함정 (지상 유닛만 발동)
        public const int SpikeDamage = 3;
        public const int PoisonTrapDamage = 2, PoisonTrapTurns = 3;

        // 보스 오크
        // 태세 / 마나
        public const int MpRegen = 1;             // 매 턴 MP 자연 회복
        // 방어/휴식/매복 수치와 주사위는 유닛마다 다르다 → 아래 TuneUnits()

        public const int WallBreakAp = 1;         // 벽 1칸을 부수는 AP 비용 (보스는 일직선으로 벽을 부수며 온다)
        // 보스 각성 게이지 = 처치 수 / BossWakeKills + 지난 턴 / BossWakeTurn. 가득 차면(1) 보스가 깨어난다
        public const int BossWakeKills = 14;
        public const int BossWakeTurn = 18;
        /// <summary>[타임 어택 전용] 보스 각성 게이지의 시간 몫: 이 분(실제 시간)이 지나면 시간만으로도 가득 찬다.</summary>
        public const float BossWakeMinutes = 16f;

        // 판 설계 목표: 한 판을 약 30분 안에 깰 수 있는 분량 (맵 크기·웨이브·보스 각성 턴을 여기에 맞춤).
        // 실제 시간 제한은 기본으로 없다. 타임 어택(RunConfig.TimeAttack)에서만 경고 → 상한에 닿으면 던전이 무너져 자동 귀환 (자원 50%)
        public const float TargetRunMinutes = 30f;
        public const float RunWarnMinutes = 25f, RunLimitMinutes = 30f;

        // 판 구성: 단층 / 다층 (Docs/MultiFloor.md)
        public const float MultiFloorChance = 0.5f;
        public const int VoidFallPct = 10;         // 뚫린 층으로 떨어지면 최대 체력의 10% 피해
        public const int StairsAp = 1;             // 계단 오르내리기 / 순간이동 문양 / 뛰어내리기 AP

        // 던전 기믹
        public const int VentDamage = 3;           // 불 함정(분사구) 분출 피해 (+ 화상 1 x 2턴)
        public const int FountainHeal = 6;         // 회복의 샘
        public const int FountainCooldown = 6;     // 샘이 다시 차오르는 턴

        // 시너지: 이 거리(체비셰프) 이내로 모여 있는 유닛끼리만 시너지가 이어진다
        public const int SynergyRadius = 3;

        // 대치: 이 턴 수 동안 적과 싸우지 않으면 강력한 추적자가 나타나 제단으로 향한다
        public const int StalemateTurns = 20;
        public const int StalemateWarn = 15;

        // 몬스터 둥지
        public const int SpawnerRadius = 7;       // 아군이 이 거리 안에 들어와야 작동
        public const int SpawnerInterval = 3;     // 몇 턴마다 한 마리
        public const int SpawnerMaxChildren = 2;  // 동시에 살아 있을 수 있는 새끼 수
        // 벽/빈 방에서 튀어나오는 적
        public const float WallBurstChance = 0.12f;   // 적 턴마다 아군 근처 벽에서 적이 튀어나올 확률 (3턴부터, 안 나올수록 조금씩 오름)
        public const float WallBurstRamp = 0.04f;     // 기습이 없던 적 턴마다 확률 증가
        public const int WallBurstLocalCap = 6;       // 아군 주변(12칸) 적이 이 수 이상이면 기습하지 않음 (맵 전체 수와 무관)
        public const float RoomAmbushChance = 0.22f;  // 처음 들어간 빈 방에서 적이 튀어나올 확률
        public const int MaxEnemiesOnMap = 32;

        // 몬스터 웨이브: FirstWaveTurn 턴에 첫 웨이브, 이후 WaveInterval 턴마다. WaveWarnTurns 턴 전에 경로와 실루엣을 보여 줌
        public const int FirstWaveTurn = 11;
        public const int WaveInterval = 10;
        public const int WaveWarnTurns = 3;
        public const int WaveBaseSize = 2, WaveMaxSize = 14;   // 1회차 2마리, 회차마다 +WaveGrowth
        public static int WaveGrowth => RunConfig.Current.Difficulty >= 2 ? 2 : 1;   // 어려움 +2, 쉬움 · 보통 +1 (구성은 GameManager.WaveRoster)
        // 웨이브 출발 거리 (본진까지 걸음 수 / 가장 먼 칸): 첫 웨이브는 가까이, 회차가 오를수록 멀리서 (WaveFarAt 회차에 최대)
        public const float WaveNearFrac = 0.22f, WaveFarFrac = 0.85f;
        public const int WaveFarAt = 5;
        public const int WaveMinSteps = 7;           // 가장 가까워도 본진에서 이만큼은 떨어진 곳
        public const int WaveEngageRange = 3;         // 웨이브 무리는 이 거리 안에 적대 유닛이 오거나 공격받기 전까지 한 덩어리로 행군
        public const int WaveSearchTurns = 2;        // 표적을 놓친 웨이브가 마지막으로 본 곳 근처를 뒤지는 턴 수 (그래도 없으면 본진으로)
        /// <summary>다층: 다른 층에 나타나는 상인은 그 층 입구(아군 층과 이어진 계단)에서 이 걸음 안의 방에.</summary>
        public const int MerchantEntranceDist = 14;

        // 포위 한계: 수치/방 구성은 유닛 4명 ↔ 몬스터 1마리 기준. 한 대상을 한 턴에 GangUpLimit명을 넘게 공격하면 그다음부터 피해 GangUpDamagePct%
        public const int GangUpLimit = 4;
        public const int GangUpDamagePct = 50;
        // 순찰: 처음 놓인 일반 몬스터 중 PatrolChance 비율이 지금 자리 ↔ PatrolMinDist~PatrolMaxDist 걸음 떨어진 곳을 오간다 (턴당 PatrolSteps칸)
        public const float PatrolChance = 0.25f;
        public const int PatrolMinDist = 6, PatrolMaxDist = 12, PatrolSteps = 2;

        // 다운잼 (유지비 재화): 유닛/건물은 매 턴 시작에 유지비를 먹는다. 못 먹으면 굶주림 1단계(능력치 -10%)씩, 10단계면 소멸.
        // 다시 먹기 시작해도 회복은 느리다 (StarveRecoverTurns 턴 연속으로 먹어야 1단계 회복)
        /// <summary>몬스터 웨이브 출발지와 떠돌이 상인은 본진에서 본 방향이 이 각도 이상 벌어지게 (같은 선상 금지).</summary>
        public const float SpawnApartAngle = 70f;

        /// <summary>
        /// 도적단 출현 거리 = (상인 ↔ 가장 가까운 아군 거리) × 이 배율. 곧장 상인에게 달려가면 도적보다 먼저 닿는다.
        /// 난이도가 오르면 배율이 낮아져 도적이 더 가까이에서 나타난다.
        /// </summary>
        public static float BanditDistMult(bool hard) => hard ? 0.8f : 1f;

        /// <summary>암흑 상인의 거래 (대가 → 얻는 것). 상인마다 3가지가 무작위로 놓이고, 각각 한 번만.</summary>
        public static readonly string[] DarkPacts = { "blood", "iron", "frenzy", "soul", "shadow", "gold", "vigor" };
        public const int StartGems = 18;
        // 개발자 창(F1 → 생성)에서 조절하는 값은 Data/GenTuning.cs
        public static int MinePayouts => GenTuning.MinePayouts;             // 금광: 골드를 이만큼 내면 고갈되어 무너짐 (기본 5)
        public static int AmbushStunBonus => GenTuning.AmbushStunBonus;     // 매복 기습: 공격의 기절 확률 +%p (기본 35)
        public static int AmbushDebuffTurns => GenTuning.AmbushDebuffTurns; // 매복 기습: 기절 · 중독 등 상태 이상 +턴 (기본 1)
        public const int GemIncome = 2;            // 본진 다운잼 샘: 매 턴 +2 (초반 버티기)
        public const int StarveGrace = 5;          // 못 먹어도 5턴까지는 배고픔만 (굶주림은 6턴째부터)
        public const int StarveMax = 10;
        public const int StarveRecoverTurns = 3;
        public const int GemPickup = 3;            // 다운잼 결정 채취
        public const int GemShardPickup = 1;       // 다운잼 조각 (무더기로 흩어져 있음)
        public static int GemPiles(int area) => Mathf.Clamp(area / 900, 4, 10);
        public const int QuestGems = 6;            // 퀘스트 보상
        public const int MerchantGemCount = 4, MerchantGemPrice = 3;   // 상인: 다운잼 4개 = 3골드
        public static int GemVeins(int area) => Mathf.Clamp(area / 650, 5, 14);

        // 몬스터 구성 비율 (%): 일반 54 · 일반+등급 20 · 룸 보스 15 · 에어리어 보스 10 · 황금 고블린 1
        public const float MonsterNormal = 54f, MonsterGraded = 20f, MonsterRoomBoss = 15f, MonsterAreaBoss = 10f, MonsterGoblin = 1f;
        /// <summary>던전 보스 후보: 판마다 하나를 무작위로 (보스를 추가하면 여기에 넣으면 됨).</summary>
        public static readonly string[] Bosses = { "orc", "boss_slime", "boss_spider", "boss_zombie", "boss_centipede" };
        public static string PickBoss() => Bosses[Random.Range(0, Bosses.Length)];

        public static readonly string[] RoomBosses = { "ghoul_matron", "bone_knight", "plague_lord", "king_slime" };
        /// <summary>쓰러지면 쪼개지는 몬스터: 다음 단계 유닛 (두 마리). 대왕 슬라임 → 큰 → 덩어리 → 꼬마 (최대 3번).</summary>
        public static readonly Dictionary<string, string> SlimeSplits = new Dictionary<string, string>
        {
            ["king_slime"] = "king_slime_1", ["boss_slime"] = "king_slime_1", ["king_slime_1"] = "king_slime_2", ["king_slime_2"] = "king_slime_3",
        };
        public static readonly string[] AreaBosses = { "wraith_lord", "orc_warlord", "shadow_assassin" };
        public const int AreaBossSense = 9;        // 에어리어 보스 감지 거리 (일반 몬스터 5)
        public const int GoblinLifeTurns = 8;      // (안 씀) 예전 황금 고블린 수명
        public const int GoblinEscapes = 3;        // 황금 고블린: 맞은 뒤 아군 시야에서 이만큼 벗어나면 벽 속으로 사라진다

        // 떠돌이 상인 습격 이벤트가 일어나는 턴 범위
        public const int MerchantEventMin = 5, MerchantEventMax = 15;

        // 함정 해제
        public const int DisarmAp = 2;
        public const int DisarmGoldMin = 0, DisarmGoldMax = 2;
        public const float DisarmCardChance = 0.25f;

        // NPC / 퀘스트
        public const int MerchantMarkup = 1;      // 상인 카드 가격 = 카드 비용 + 이 값
        public const int MerchantPotion = 3;      // 체력 회복 물약
        public const int MerchantReroll = 1;
        public const int BanditToll = 5;          // 도적 통행료
        public const int BountyReward = 5;        // 현상수배 처치 보상
        public const int EscortReward = 6;       // 마차 호위 성공 보상
        public const int WagonSteps = 3;          // 마차가 한 턴에 움직이는 칸 수
        public const int WagonEscortRange = 4;    // 이 거리 안에 아군이 있어야 마차가 움직임
        public const int BossEngageRange = 3;     // 깨어난 보스는 이 거리 안의 유닛과 먼저 싸운다
        public const int ChargeStallTurns = 2;    // 돌진하는 적이 이만큼 제단에 다가가지 못하면 막힌 곳을 뛰어넘는다
        public const int ChargeLeapRange = 4;     // 그때 뛰어넘는 거리

        // 망가진 건물 (체력 0이 되면 바로 사라지지 않고 '망가짐' 상태의 방해물이 된다)
        public const int DemolishCost = 1;        // 완전 파괴 (철거)
        public static int RebuildCost(UnitDef d) => Mathf.Max(3, BuildingCardCost(d) + 2);   // 재건 (비쌈)
        public static int BrokenHp(UnitDef d) => Mathf.Max(3, d.MaxHp / 2);                  // 망가진 뒤 남는 내구도

        // 전투 판정
        public const int MinHitChance = 10;       // 명중 - 회피가 아무리 낮아도 이 확률로는 맞는다
        public const int StunOnHitTurns = 1;

        // 방해물 (맵 생성)
        public static int ObstacleCount(int area) => Mathf.Clamp(area / 160, 10, 60);

        // 시야 (칸)
        public const int SightUnit = 6, SightFlying = 7, SightBuilding = 3, SightPortal = 7;

        // 유닛 행동
        public const int MovesPerTurn = 1;
        // 낮과 밤
        // 낮/밤 수치는 개발자 창(F1 → 생성 → 낮 / 밤)에서 조절 (GenTuning)
        public static int DayLength => GenTuning.DayLength;
        public static int NightLength => GenTuning.NightLength;
        public static int DayNightCycle => Mathf.Max(1, DayLength + NightLength);
        public static int NightSightPenalty => GenTuning.NightSight;   // 밤: 아군 시야 감소
        public static int NightEnemyAtk => GenTuning.NightAtk;        // 밤: 적 공격력 증가
        public const float NightBountyMult = 1.5f;
        // 본진에서 먼 몬스터: 강해지는 비율 > 보상이 늘어나는 비율
        /// <summary>
        /// 몬스터 압박 배율 (방 몬스터 수 · 벽 기습 · 빈 방 기습): 쉬움 0.6 · 보통 0.8 · 어려움 1.
        /// 플레이 기록(runlog.jsonl, 2026-12): 보통 6판 모두 패배, 최대 11턴 4처치 — 처치보다 몰려오는 속도가 빨랐다.
        /// </summary>
        public static float Pressure => RunConfig.Current.Difficulty <= 0 ? 0.6f : RunConfig.Current.Difficulty == 1 ? 0.8f : 1f;
        public const float EasyHpCut = 0.3f;      // 쉬움: 적 체력 -30% (공격력은 -1)
        public const float DistHpScale = 1.0f;    // 가장 먼 곳: 체력 +100%
        public const float DistAtkScale = 0.6f;   // 가장 먼 곳: 공격력 +60%
        public const float DistRewardScale = 0.5f; // 가장 먼 곳: 처치 골드 +50%        // 한 턴에 이동은 한 번만 (이동 후 남은 AP는 공격/스킬에)

        /// <summary>저주 상자 시련 종류 (이름, 설명).</summary>
        public static readonly string[,] Trials =
        {
            { "피의 시련", "매 턴 저주 피해 2" },
            { "망령의 습격", "주변에 망령 2마리 출현" },
            { "쇠약의 시련", "공격력 -2" },
        };

        /// <summary>시련 보상 (이름, 설명).</summary>
        public static readonly string[,] TrialRewards =
        {
            { "광전사의 낙인", "공격력(피해량) +2 영구" },
            { "불굴의 육체", "최대 체력 +5, 체력 완전 회복" },
            { "질풍의 맥박", "주사위 AP +1 영구" },
        };

        static readonly Color Arrow = new Color(0.95f, 0.85f, 0.55f);
        /// <summary>화살 색 (이 색의 발사체는 화살 모델 m_arrow로 날아감).</summary>
        public static Color ArrowColor => Arrow;
        static readonly Color Arcane = new Color(0.55f, 0.5f, 1f);
        static readonly Color Holy = new Color(1f, 0.9f, 0.5f);
        static readonly Color Curse = new Color(0.7f, 0.3f, 0.9f);

        static Database()
        {
            // ── 스킬 ───────────────────────────────────────────
            // 일반 공격
            A(new AbilityDef { Id = "slash", Name = "베기", Desc = "인접한 적 1명에게 공격력만큼 피해", ApCost = 2, Range = 1,
                Effects = new[] { EffectDef.Dmg() } });
            A(new AbilityDef { Id = "stab", Name = "찌르기", Desc = "인접한 적에게 공격력만큼 피해 (AP 2). 두 손 무기 유닛이 한 손 무기로 쓰면 턴당 1번", ApCost = 2, Range = 1,
                Effects = new[] { EffectDef.Dmg() } });
            // 원거리 유닛이 바로 옆의 적에게 쓰는 약한 근접 공격 (사격 · 마법탄은 2칸 이상 떨어져야 쓸 수 있다). 자기 근접 스킬이 없을 때 자동으로 쓴다
            A(new AbilityDef { Id = "dagger", Name = "단검 찌르기", Desc = "바로 옆 적에게 공격력-1 피해 (AP 2). 원거리 유닛은 붙어 있으면 이것밖에 못 쓴다", ApCost = 2, Range = 1,
                Effects = new[] { EffectDef.Dmg(-1) } });
            // 궁수가 활을 한 손으로 쥐고 휘두르는 공격 (사격 불가)
            A(new AbilityDef { Id = "bow_bash", Name = "휘두르기", Desc = "활을 휘둘러 인접한 적에게 공격력-1 피해 (AP 2). 한 손으로 쥔 활로는 쏠 수 없다", ApCost = 2, Range = 1,
                Effects = new[] { EffectDef.Dmg(-1) } });
            A(new AbilityDef { Id = "staff", Name = "휘두르기", Desc = "지팡이를 휘둘러 인접한 적에게 공격력-1 피해", ApCost = 2, Range = 1,
                Effects = new[] { EffectDef.Dmg(-1) } });
            A(new AbilityDef { Id = "shoot", Name = "사격", Desc = "2~3칸 거리의 적 1명에게 공격력만큼 피해 (바로 옆은 못 쏨)", ApCost = 2, Range = 3, MinRange = 2,
                Effects = new[] { EffectDef.Dmg() }, Projectile = true, ProjectileColor = Arrow, ProjectileModel = "m_arrow" });
            A(new AbilityDef { Id = "magic_bolt", Name = "마력탄", Desc = "2칸 거리의 적 1명에게 공격력만큼 피해 (바로 옆은 못 쏨)", ApCost = 2, Range = 2, MinRange = 2,
                Effects = new[] { EffectDef.Dmg() }, Projectile = true, ProjectileColor = Arcane });
            A(new AbilityDef { Id = "curse_bolt", Name = "저주탄", Desc = "2칸 거리의 적 1명에게 공격력만큼 피해 (바로 옆은 못 쏨)", ApCost = 2, Range = 2, MinRange = 2,
                Effects = new[] { EffectDef.Dmg() }, Projectile = true, ProjectileColor = Curse, ImpactVfx = "vfx_curse" });
            A(new AbilityDef { Id = "bite", Name = "물어뜯기", Desc = "인접한 적에게 공격력만큼 피해", ApCost = 2, Range = 1,
                Effects = new[] { EffectDef.Dmg() } });

            // 특수 공격
            A(new AbilityDef { Id = "whirlwind", Name = "회전베기", Desc = "주변 8칸의 모든 적에게 공격력만큼 피해",
                ApCost = 4, Target = TargetKind.Self, Area = AreaKind.AroundSelf, AreaSize = 1, Anim = AnimKind.Special,
                Effects = new[] { EffectDef.Dmg() }, ImpactVfx = "vfx_dust" });
            A(new AbilityDef { Id = "shield_bash", Name = "방패 강타", Desc = "공격력+1 피해, 1턴 기절, 1칸 밀쳐냄",
                ApCost = 3, Range = 1, Anim = AnimKind.Special,
                Effects = new[] { EffectDef.Dmg(1), EffectDef.Stun(1), EffectDef.Push(1) } });
            A(new AbilityDef { Id = "spread_shot", Name = "확산 사격", Desc = "대상과 그 양 옆의 적에게 공격력만큼 피해 (2칸 이상 떨어져야 함)",
                ApCost = 4, Range = 3, MinRange = 2, Area = AreaKind.Sides, Anim = AnimKind.Special,
                Effects = new[] { EffectDef.Dmg() }, Projectile = true, ProjectileColor = Arrow, ProjectileModel = "m_arrow" });
            A(new AbilityDef { Id = "fireball", Name = "화염구", Desc = "대상 칸과 십자 1칸에 공격력만큼 피해 + 화상(1, 2턴)",
                ApCost = 4, MpCost = 3, Range = 3, Target = TargetKind.Tile, Area = AreaKind.Diamond, AreaSize = 1, Anim = AnimKind.Special,
                Effects = new[] { EffectDef.Dmg(), EffectDef.Dot(1, 2, "화상") },
                Projectile = true, ProjectileVfx = "vfx_fireball", ProjectileColor = new Color(1f, 0.5f, 0.1f), ImpactVfx = "vfx_explosion" });
            A(new AbilityDef { Id = "poison_blade", Name = "독 단검", Desc = "공격력만큼 피해 + 독(2, 3턴)",
                ApCost = 3, Range = 1, Anim = AnimKind.Special,
                Effects = new[] { EffectDef.Dmg(), EffectDef.Dot(2, 3, "독") }, ImpactVfx = "vfx_poison_small" });
            A(new AbilityDef { Id = "heal", Name = "치유", Desc = "2칸 이내 아군의 체력 4 회복",
                ApCost = 2, MpCost = 2, Range = 2, Target = TargetKind.Ally, Anim = AnimKind.Cast,
                Effects = new[] { EffectDef.Heal(4) }, ImpactVfx = "vfx_heal" });
            A(new AbilityDef { Id = "cleanse", Name = "정화", Desc = "2칸 이내 아군의 해로운 상태(독 · 기절 · 약화)를 모두 없애고 체력 2 회복",
                ApCost = 2, MpCost = 2, Range = 2, Target = TargetKind.AllyUnit, Anim = AnimKind.Cast,
                Effects = new[] { EffectDef.Cleanse(), EffectDef.Heal(2) }, ImpactVfx = "vfx_holy" });
            A(new AbilityDef { Id = "bless", Name = "축복", Desc = "대상 주변 아군에게 공격력+1(2턴), 보호막 2",
                ApCost = 3, MpCost = 3, Range = 2, Target = TargetKind.Ally, Area = AreaKind.Diamond, AreaSize = 1, Anim = AnimKind.Cast,
                Effects = new[] { EffectDef.Buff(1, 2), EffectDef.Shield(2) }, ImpactVfx = "vfx_buff" });
            A(new AbilityDef { Id = "raise_skeleton", Name = "해골 소환", Desc = "인접한 빈 칸에 해골 병사를 소환",
                ApCost = 3, MpCost = 4, Range = 1, Target = TargetKind.EmptyTile, Anim = AnimKind.Cast,
                Effects = new[] { EffectDef.Summon("skeleton") }, ImpactVfx = "vfx_summon" });
            A(new AbilityDef { Id = "holy_burst", Name = "신성 폭발", Desc = "주변 적에게 공격력+1 피해, 주변 아군 체력 3 회복",
                ApCost = 4, MpCost = 3, Target = TargetKind.Self, Area = AreaKind.AroundSelf, AreaSize = 1, Anim = AnimKind.Special,
                Effects = new[] { EffectDef.Dmg(1), EffectDef.Heal(3) }, ImpactVfx = "vfx_holy", ImpactScale = 1.5f });
            A(new AbilityDef { Id = "infect", Name = "감염", Desc = "공격력만큼 피해 + 독(1, 3턴)",
                ApCost = 3, Range = 1, Anim = AnimKind.Special,
                Effects = new[] { EffectDef.Dmg(), EffectDef.Dot(1, 3, "독") }, ImpactVfx = "vfx_poison_small" });
            A(new AbilityDef { Id = "drain", Name = "흡혈", Desc = "공격력+1 피해, 자신의 체력 2 회복",
                ApCost = 3, Range = 1, Anim = AnimKind.Special,
                Effects = new[] { EffectDef.Dmg(1), EffectDef.Heal(2, Affects.Self) }, ImpactVfx = "vfx_curse" });
            A(new AbilityDef { Id = "summon_ghoul", Name = "구울 소환", Desc = "인접한 빈 칸에 구울을 소환",
                ApCost = 4, MpCost = 3, Range = 1, Target = TargetKind.EmptyTile, Anim = AnimKind.Cast,
                Effects = new[] { EffectDef.Summon("ghoul") }, ImpactVfx = "vfx_summon" });

            // 신규 보스 기술 (거미 여왕 · 도살 거인 · 해골 지네)
            A(new AbilityDef { Id = "spider_bite", Name = "독니 물기", Desc = "인접한 대상에게 공격력만큼 피해", ApCost = 2, Range = 1, Effects = new[] { EffectDef.Dmg() } });
            A(new AbilityDef { Id = "venom_fang", Name = "맹독 이빨", Desc = "공격력 피해 + 독(2, 3턴)", ApCost = 3, Range = 1, Anim = AnimKind.Special,
                Effects = new[] { EffectDef.Dmg(), EffectDef.Dot(2, 3, "독") }, Element = Element.Poison });
            A(new AbilityDef { Id = "web_shot", Name = "거미줄 발사", Desc = "4칸 안의 적: 피해 1 + 1턴 기절 (거미줄에 묶임)", ApCost = 2, Range = 4, MinRange = 2, Anim = AnimKind.Cast,
                Effects = new[] { EffectDef.Dmg(1, false), EffectDef.Stun(1) }, Projectile = true, ProjectileColor = new Color(0.9f, 0.9f, 0.9f) });
            A(new AbilityDef { Id = "leg_sweep", Name = "다리 휩쓸기", Desc = "주변 8칸의 모든 적에게 공격력-1 피해", ApCost = 3, Target = TargetKind.Self, Area = AreaKind.AroundSelf, AreaSize = 1, Anim = AnimKind.Special,
                Effects = new[] { EffectDef.Dmg(-1) }, ImpactVfx = "vfx_dust" });
            A(new AbilityDef { Id = "summon_spiderling", Name = "새끼 거미 부화", Desc = "인접한 빈 칸에 새끼 거미 2마리를 부화시킴", ApCost = 3, Range = 1, Target = TargetKind.EmptyTile, Anim = AnimKind.Cast,
                Effects = new[] { EffectDef.Summon("spiderling", 2) }, ImpactVfx = "vfx_summon" });
            A(new AbilityDef { Id = "cleaver_chop", Name = "식칼 내려찍기", Desc = "인접한 대상에게 공격력+1 피해", ApCost = 2, Range = 1, Anim = AnimKind.Special, Effects = new[] { EffectDef.Dmg(1) } });
            A(new AbilityDef { Id = "chain_hook", Name = "사슬 갈고리", Desc = "4칸 안의 적: 피해 1 + 2칸 끌어당김", ApCost = 2, Range = 4, MinRange = 2, Anim = AnimKind.Cast,
                Effects = new[] { EffectDef.Dmg(1, false), EffectDef.Pull(2) }, Projectile = true, ProjectileColor = new Color(0.5f, 0.35f, 0.25f) });
            A(new AbilityDef { Id = "rot_belch", Name = "부패 토사", Desc = "앞쪽 일직선 3칸에 공격력-1 피해 + 독(1, 3턴)", ApCost = 3, Range = 1, Target = TargetKind.Tile, Area = AreaKind.Pierce, AreaSize = 2, Anim = AnimKind.Cast,
                Effects = new[] { EffectDef.Dmg(-1), EffectDef.Dot(1, 3, "독") }, Element = Element.Poison, ImpactVfx = "vfx_poison_small" });
            A(new AbilityDef { Id = "gut_stomp", Name = "발구르기", Desc = "주변 8칸의 모든 적에게 공격력 피해 + 1칸 밀쳐냄", ApCost = 3, Target = TargetKind.Self, Area = AreaKind.AroundSelf, AreaSize = 1, Anim = AnimKind.Special,
                Effects = new[] { EffectDef.Dmg(), EffectDef.Push(1) }, ImpactVfx = "vfx_dust" });
            A(new AbilityDef { Id = "raise_dead", Name = "시체 일으키기", Desc = "인접한 빈 칸에 좀비 1마리를 일으킴", ApCost = 4, Range = 1, Target = TargetKind.EmptyTile, Anim = AnimKind.Cast,
                Effects = new[] { EffectDef.Summon("zombie") }, ImpactVfx = "vfx_summon" });
            A(new AbilityDef { Id = "scythe_slash", Name = "낫 베기", Desc = "인접한 대상에게 공격력 피해", ApCost = 2, Range = 1, Anim = AnimKind.Special, Effects = new[] { EffectDef.Dmg() } });
            A(new AbilityDef { Id = "scythe_cross", Name = "낫 십자참", Desc = "대상과 그 양 옆의 적에게 공격력 피해", ApCost = 3, Range = 1, Area = AreaKind.Sides, Anim = AnimKind.Special, Effects = new[] { EffectDef.Dmg() } });
            A(new AbilityDef { Id = "bone_spikes", Name = "뼈 가시 난타", Desc = "주변 8칸의 모든 적에게 공격력-1 피해 + 독(1, 2턴)", ApCost = 3, Target = TargetKind.Self, Area = AreaKind.AroundSelf, AreaSize = 1, Anim = AnimKind.Special,
                Effects = new[] { EffectDef.Dmg(-1), EffectDef.Dot(1, 2, "출혈") }, ImpactVfx = "vfx_dust" });
            A(new AbilityDef { Id = "tail_whip", Name = "꼬리 후려치기", Desc = "앞쪽 일직선 3칸에 공격력-1 피해 + 1칸 밀쳐냄", ApCost = 3, Range = 1, Target = TargetKind.Tile, Area = AreaKind.Pierce, AreaSize = 2, Anim = AnimKind.Special,
                Effects = new[] { EffectDef.Dmg(-1), EffectDef.Push(1) } });
            A(new AbilityDef { Id = "scythe_lunge", Name = "낫 내려찍기", Desc = "2칸 안의 적에게 공격력+1 피해", ApCost = 3, Range = 2, Anim = AnimKind.Special, Effects = new[] { EffectDef.Dmg(1) } });
            A(new AbilityDef { Id = "orc_smash", Name = "강타", Desc = "인접한 대상에게 공격력만큼 피해", ApCost = 2, Range = 1,
                Effects = new[] { EffectDef.Dmg() } });
            A(new AbilityDef { Id = "flamethrower", Name = "화염 방사", Desc = "앞쪽 일직선 3칸에 공격력-1 피해 + 화상(1, 2턴)",
                ApCost = 3, MpCost = 2, Range = 1, Target = TargetKind.Tile, Area = AreaKind.Pierce, AreaSize = 2, Anim = AnimKind.Cast,
                Effects = new[] { EffectDef.Dmg(-1), EffectDef.Dot(1, 2, "화상") },
                CastVfx = "vfx_flamethrower", CastVfxScale = 0.6f, ImpactVfx = "vfx_flames", ImpactScale = 0.35f });
            A(new AbilityDef { Id = "wind_blade", Name = "바람 칼날", Desc = "2칸 거리의 적 1명에게 공격력만큼 피해 (바로 옆은 못 쏨)", ApCost = 2, Range = 2, MinRange = 2,
                Effects = new[] { EffectDef.Dmg() }, Projectile = true, ProjectileColor = new Color(0.7f, 1f, 0.9f) });
            A(new AbilityDef { Id = "gust", Name = "돌풍", Desc = "공격력만큼 피해 + 2칸 밀쳐냄 (낭떠러지로 밀면 추락)",
                ApCost = 3, MpCost = 2, Range = 2, Anim = AnimKind.Special,
                Effects = new[] { EffectDef.Dmg(), EffectDef.Push(2) }, Projectile = true, ProjectileColor = new Color(0.7f, 1f, 0.9f), ImpactVfx = "vfx_dust" });

            A(new AbilityDef { Id = "hook", Name = "갈고리 던지기", Desc = "2~3칸 떨어진 적에게 공격력-1 피해 + 1칸 끌어당김 (무거운 적은 안 끌림, 저항 가능)",
                ApCost = 3, Range = 3, MinRange = 2, Anim = AnimKind.Special,
                Effects = new[] { EffectDef.Dmg(-1), EffectDef.Pull(1) }, Projectile = true, ProjectileColor = new Color(0.75f, 0.75f, 0.8f) });
            A(new AbilityDef { Id = "set_trap", Name = "덫 설치", Desc = "2칸 이내 빈 칸에 가시 덫 설치 (적만 발동, 적은 덫을 모름)",
                ApCost = 2, Range = 2, Target = TargetKind.EmptyTile, Anim = AnimKind.Cast,
                Effects = new[] { new EffectDef { Kind = EffectKind.PlaceTrap, Amount = 0 } }, ImpactVfx = "vfx_dust" });
            A(new AbilityDef { Id = "vanish", Name = "은신", Desc = "3턴 동안 은신: 적에게 보이지 않고 아군 사이를 빠져나감. 스킬·이동 AP +1. 공격하거나 맞으면 풀림",
                ApCost = 1, Target = TargetKind.Self, Anim = AnimKind.Cast, Effects = new[] { EffectDef.Stealth(3) }, ImpactVfx = "vfx_curse", ImpactScale = 0.5f });
            A(new AbilityDef { Id = "soul_pull", Name = "영혼 끌기", Desc = "3칸 이내 적에게 1 피해 + 2칸 끌어당김",
                ApCost = 3, Range = 3, Anim = AnimKind.Special,
                Effects = new[] { EffectDef.Dmg(1, false), EffectDef.Pull(2) }, Projectile = true, ProjectileColor = Curse, ImpactVfx = "vfx_curse" });
            A(new AbilityDef { Id = "abyss_smash", Name = "심연의 일격", Desc = "인접한 대상에게 공격력만큼 피해", ApCost = 2, Range = 1,
                Effects = new[] { EffectDef.Dmg() }, ImpactVfx = "vfx_curse" });

            // 건물 자동 행동
            A(new AbilityDef { Id = "tower_shot", Name = "감시탑 사격", Desc = "3칸 이내 적에게 2 피해", ApCost = 0, Range = 3,
                Effects = new[] { EffectDef.Dmg(2, false) }, Projectile = true, ProjectileColor = Arrow, ProjectileModel = "m_arrow" });

            // 스킬 카드 (시전자 없음, 공격력 대신 고정 수치)
            A(new AbilityDef { Id = "card_fireball", Name = "화염구", Desc = "대상 칸과 십자 1칸에 3 피해 + 화상(1, 2턴)",
                Target = TargetKind.Tile, Area = AreaKind.Diamond, AreaSize = 1,
                Effects = new[] { EffectDef.Dmg(3, false), EffectDef.Dot(1, 2, "화상") }, ImpactVfx = "vfx_explosion" });
            A(new AbilityDef { Id = "card_lightning", Name = "번개", Desc = "적 1명에게 4 피해",
                Target = TargetKind.Enemy, Effects = new[] { EffectDef.Dmg(4, false) }, ImpactVfx = "vfx_lightning" });
            A(new AbilityDef { Id = "card_poison", Name = "독안개", Desc = "3x3 범위의 적에게 독(2, 3턴)",
                Target = TargetKind.Tile, Area = AreaKind.Square, AreaSize = 1,
                Effects = new[] { EffectDef.Dot(2, 3, "독") }, ImpactVfx = "vfx_poison", ImpactScale = 0.7f });
            A(new AbilityDef { Id = "card_heal", Name = "치유의 빛", Desc = "아군 1명의 체력 5 회복",
                Target = TargetKind.Ally, Effects = new[] { EffectDef.Heal(5) }, ImpactVfx = "vfx_heal" });
            A(new AbilityDef { Id = "card_ward", Name = "수호의 축복", Desc = "아군 1명에게 보호막 4 + 공격력+1(2턴)",
                Target = TargetKind.AllyUnit, Effects = new[] { EffectDef.Shield(4), EffectDef.Buff(1, 2) }, ImpactVfx = "vfx_buff" });
            A(new AbilityDef { Id = "card_haste", Name = "신속", Desc = "아군 유닛 1명의 AP +3",
                Target = TargetKind.AllyUnit, Effects = new[] { EffectDef.Ap(3) }, ImpactVfx = "vfx_buff" });
            A(new AbilityDef { Id = "card_regen", Name = "재생의 숨결", Desc = "대상 주변 아군에게 재생(2, 3턴)",
                Target = TargetKind.Ally, Area = AreaKind.Diamond, AreaSize = 1,
                Effects = new[] { EffectDef.Regen(2, 3) }, ImpactVfx = "vfx_heal" });
            A(new AbilityDef { Id = "card_raise", Name = "망자의 부름", Desc = "아군 근처 빈 칸에 해골 병사 소환",
                Target = TargetKind.EmptyTile, Effects = new[] { EffectDef.Summon("skeleton") }, ImpactVfx = "vfx_summon" });
            A(new AbilityDef { Id = "card_meteor", Name = "메테오", Desc = "3x3 범위의 적에게 6 피해 + 1턴 기절",
                Target = TargetKind.Tile, Area = AreaKind.Square, AreaSize = 1,
                Effects = new[] { EffectDef.Dmg(6, false), EffectDef.Stun(1) }, ImpactVfx = "vfx_big_explosion", ImpactScale = 0.8f });
            A(new AbilityDef { Id = "card_stealth", Name = "그림자 망토", Desc = "아군 유닛 1명 3턴 은신 (적에게 보이지 않음, 스킬·이동 AP +1, 공격하면 풀림)",
                Target = TargetKind.AllyUnit, Effects = new[] { EffectDef.Stealth(3) }, ImpactVfx = "vfx_curse", ImpactScale = 0.6f });
            A(new AbilityDef { Id = "card_gems", Name = "다운잼 주머니", Desc = "다운잼 +5. 대상이 굶주리고 있으면 배고픔을 없애고 굶주림 1단계 회복",
                Target = TargetKind.Ally, Effects = new[] { new EffectDef { Kind = EffectKind.Gems, Amount = 5, Affects = Affects.Allies } }, ImpactVfx = "vfx_buff", ImpactScale = 0.6f });
            A(new AbilityDef { Id = "card_timewarp", Name = "시간 왜곡", Desc = "모든 아군 유닛의 AP +2",
                Target = TargetKind.None, Area = AreaKind.AllAllies,
                Effects = new[] { EffectDef.Ap(2) }, ImpactVfx = "vfx_arcane" });

            // ── 유닛 ───────────────────────────────────────────
            U(new UnitDef { Id = "warrior", Name = "전사", Desc = "균형 잡힌 근접 전투원", MaxHp = 11, Atk = 3,
                Abilities = new[] { "slash", "whirlwind" }, Model = "m_warrior", AnimSet = "a_greatsword", NativeWeapon = "두손 검", TwoHandGear = true,
                AltWeapon = "한손 검", AltAnimSet = "a_swordshield", AltAbilities = new[] { "slash" },
                FallbackColor = new Color(0.8f, 0.28f, 0.22f) });
            U(new UnitDef { Id = "berserker", Name = "광전사", Desc = "주사위 1d12 — 한 방을 노리는 도박", MaxHp = 9, Atk = 3,
                Abilities = new[] { "slash", "whirlwind" }, Model = "m_v_berserker", AnimSet = "a_v_berserker", AnimSpeed = 0.5f, NativeWeapon = "두손 검", TwoHandGear = true,
                AltWeapon = "한손 검", AltAnimSet = "a_swordshield", AltAbilities = new[] { "slash", "stab" },
                FallbackColor = new Color(0.9f, 0.2f, 0.15f) });
            U(new UnitDef { Id = "knight", Name = "기사", Desc = "단단한 방패. 적을 기절시킨다", MaxHp = 15, Atk = 2,
                Abilities = new[] { "slash", "shield_bash" }, Model = "m_v_knight", AnimSet = "a_v_knight", AnimSpeed = 0.5f,
                MainWeapon = "한손 검 · 방패", StartHands = new[] { "i_kn_sword", "i_kn_shield" }, AltWeapon = "두손 검", AltAnimSet = "a_greatsword", AltAbilities = new[] { "slash", "whirlwind" },
                FallbackShape = PrimitiveType.Cylinder, FallbackColor = new Color(0.68f, 0.7f, 0.78f) });
            U(new UnitDef { Id = "archer", BackRow = true, Name = "궁수", Desc = "원거리 사격, 확산 사격", MaxHp = 7, Atk = 2,
                Abilities = new[] { "shoot", "spread_shot" }, Model = "m_v_archer", AnimSet = "a_v_archer", AnimSpeed = 0.5f, NativeWeapon = "활", StartHands = new[] { "i_b_bow", null },
                AltWeapon = "활 (한 손)", AltAbilities = new[] { "bow_bash" },
                FallbackColor = new Color(0.25f, 0.62f, 0.3f) });
            U(new UnitDef { Id = "mage", BackRow = true, Name = "마법사", Desc = "강력한 범위 마법, 허약함", MaxHp = 6, MaxMp = 6, Atk = 3,
                Abilities = new[] { "magic_bolt", "fireball", "flamethrower" }, Model = "m_mage", AnimSet = "a_mage",
                MainWeapon = "지팡이", StartHands = new[] { "i_b_staff", null },
                FallbackColor = new Color(0.45f, 0.3f, 0.85f) });
            U(new UnitDef { Id = "rogue", Name = "도적", Desc = "싼 공격과 독. 매복 가능. 관찰: 가까운 미믹 상자를 간파", MaxHp = 8, Atk = 2,
                Abilities = new[] { "stab", "poison_blade", "hook", "set_trap", "vanish" }, Model = "m_v_rogue", AnimSet = "a_v_rogue", AnimSpeed = 0.5f,
                MainWeapon = "단검", StartHands = new[] { "i_b_dagger", null },
                Height = 1.0f, FallbackColor = new Color(0.22f, 0.22f, 0.28f) });
            U(new UnitDef { Id = "cleric", BackRow = true, Name = "성직자", Desc = "치유 · 축복 · 정화(해로운 상태 해제)", MaxHp = 8, MaxMp = 6, Atk = 1,
                Abilities = new[] { "staff", "heal", "bless", "cleanse" }, Model = "m_priest", AnimSet = "a_priest",
                MainWeapon = "지팡이", StartHands = new[] { "i_b_staff", null },
                FallbackColor = new Color(0.95f, 0.92f, 0.75f) });
            U(new UnitDef { Id = "necromancer", BackRow = true, Name = "강령술사", Desc = "해골 병사를 일으킨다", MaxHp = 7, MaxMp = 6, Atk = 2,
                Abilities = new[] { "curse_bolt", "raise_skeleton" }, Model = "m_v_necromancer", AnimSet = "a_v_necro", AnimSpeed = 0.5f,
                MainWeapon = "지팡이", StartHands = new[] { "i_b_staff", null },
                FallbackColor = new Color(0.4f, 0.2f, 0.5f) });
            U(new UnitDef { Id = "paladin", Name = "성기사", Desc = "적을 치고 아군을 치유하는 영웅", MaxHp = 12, MaxMp = 4, Atk = 3,
                Abilities = new[] { "slash", "holy_burst", "shield_bash" }, Model = "m_v_paladin", AnimSet = "a_v_paladin", AnimSpeed = 0.5f,
                MainWeapon = "한손 검 · 방패", StartHands = new[] { "i_kn_sword", "i_kn_shield" }, AltWeapon = "두손 검", AltAnimSet = "a_greatsword", AltAbilities = new[] { "slash", "whirlwind", "holy_burst" },
                Height = 1.25f, FallbackColor = new Color(1f, 0.85f, 0.4f) });
            U(new UnitDef { Id = "wisp", BackRow = true, Name = "바람 정령", Desc = "공중 유닛. 낭떠러지 위를 날고 함정을 무시한다", MaxHp = 6, MaxMp = 4, Atk = 2,
                Abilities = new[] { "wind_blade", "gust" }, Procedural = "wisp", Flying = true, Height = 0.6f,
                FallbackShape = PrimitiveType.Sphere, FallbackColor = new Color(0.5f, 0.95f, 1f) });
            U(new UnitDef { Id = "skeleton", Name = "해골 병사", Desc = "소환된 해골", MaxHp = 4, Atk = 2,
                Abilities = new[] { "slash" }, Model = "m_skel_soldier", AnimSet = "a_skel_soldier", AnimSpeed = 0.5f,
                FallbackColor = new Color(0.85f, 0.85f, 0.78f) });

            // 적
            U(new UnitDef { Id = "ghoul", Name = "구울", MaxHp = 5, Atk = 1, Abilities = new[] { "bite" },
                Model = "m_v_ghoul", AnimSet = "a_v_ghoul", AnimSpeed = 0.5f, Height = 0.95f, FallbackShape = PrimitiveType.Sphere,
                FallbackColor = new Color(0.4f, 0.55f, 0.35f) });
            U(new UnitDef { Id = "zombie", Name = "좀비", MaxHp = 8, Atk = 2, Abilities = new[] { "bite", "infect" },
                Model = "m_v_zombie", AnimSet = "a_v_zombie", AnimSpeed = 0.5f, FallbackColor = new Color(0.45f, 0.5f, 0.3f) });
            U(new UnitDef { Id = "skel_archer", Name = "해골 궁수", MaxHp = 5, Atk = 2, Abilities = new[] { "shoot", "spread_shot" },
                Model = "m_skel_archer", AnimSet = "a_skel_archer", AnimSpeed = 0.5f,
                FallbackColor = new Color(0.82f, 0.82f, 0.9f) });
            U(new UnitDef { Id = "skel_mage", Name = "해골 법사", Desc = "눈에서 붉은 빛이 새어 나오는 해골 마법사. 멀리서 마력탄 · 저주탄을 쏜다", MaxHp = 4, Atk = 3,
                Abilities = new[] { "magic_bolt", "curse_bolt" }, Model = "m_skel_mage", AnimSet = "a_skel_mage", AnimSpeed = 0.5f,
                FallbackColor = new Color(0.7f, 0.55f, 0.5f) });
            U(new UnitDef { Id = "vampire", Name = "뱀파이어 군주", MaxHp = 20, MaxMp = 6, Atk = 3,
                Abilities = new[] { "bite", "drain", "summon_ghoul" }, Model = "m_vampire", AnimSet = "a_vampire",
                Height = 1.35f, FallbackShape = PrimitiveType.Cube, FallbackColor = new Color(0.5f, 0.15f, 0.2f) });

            U(new UnitDef { Id = "mimic", Name = "미믹", Desc = "상자로 위장해 열려는 자를 기습한다", MaxHp = 9, Atk = 3, Abilities = new[] { "bite" },
                Model = "m_chest", Procedural = "mimic", Height = 0.62f, Footprint = 0.85f, FallbackShape = PrimitiveType.Cube, FallbackColor = new Color(0.45f, 0.28f, 0.12f) });
            U(new UnitDef { Id = "bat", Name = "흡혈 박쥐", Desc = "공중 유닛", MaxHp = 4, Atk = 1, Abilities = new[] { "bite", "drain" },
                Model = "m_bat", AnimSet = "a_bat", AnimSpeed = 0.5f, Procedural = "bat", Flying = true, Height = 0.5f, Footprint = 0.75f, FallbackShape = PrimitiveType.Sphere,
                FallbackColor = new Color(0.3f, 0.15f, 0.3f) });
            U(new UnitDef { Id = "wraith", Name = "망령", Desc = "공중 유닛. 영혼을 끌어당긴다", MaxHp = 7, Atk = 2, Abilities = new[] { "curse_bolt", "soul_pull" },
                Model = "m_wraith", AnimSet = "a_wraith", AnimSpeed = 0.5f, Flying = true, Height = 0.95f,
                FallbackColor = new Color(0.6f, 0.7f, 0.95f) });
            U(new UnitDef { Id = "orc", Name = "오크 족장", Desc = "보스. 소환 제단으로 돌진하며 가로막는 벽을 부순다",
                MaxHp = 30, Atk = 4, Abilities = new[] { "orc_smash" }, Boss = true, ChargesPortal = true,
                Model = "m_orc_chief", Height = 1.6f, Footprint = 1.4f,   // 높이 = 치켜든 도끼 끝까지
                FallbackShape = PrimitiveType.Cube, FallbackColor = new Color(0.35f, 0.55f, 0.25f) });

            U(new UnitDef { Id = "boss_spider", Name = "독거미 여왕", Desc = "보스. 소환 제단으로 진군한다. 보스방에 거미줄을 치고 새끼 거미를 부화시킨다",
                MaxHp = 44, Atk = 4, Abilities = new[] { "spider_bite", "venom_fang", "web_shot", "leg_sweep", "summon_spiderling" }, Boss = true, ChargesPortal = true,
                Model = "m_boss_spider", AnimSet = "a_boss_spider", AnimSpeed = 0.5f, Height = 1.5f, Footprint = 1.4f, FallbackShape = PrimitiveType.Sphere, FallbackColor = new Color(0.25f, 0.15f, 0.35f) });
            U(new UnitDef { Id = "spiderling", Name = "새끼 거미", Desc = "독거미 여왕이 부화시키는 새끼. 약하지만 떼로 덤빈다", MaxHp = 4, Atk = 1, Abilities = new[] { "bite" },
                Model = "m_spiderling", AnimSet = "a_spiderling", AnimSpeed = 0.5f, Height = 0.5f, Footprint = 0.7f, Evasion = 10, NoReward = true,
                FallbackShape = PrimitiveType.Sphere, FallbackColor = new Color(0.25f, 0.15f, 0.35f) });
            U(new UnitDef { Id = "boss_zombie", Name = "도살 거인", Desc = "보스. 소환 제단으로 진군한다. 주변에 역병을 퍼뜨리고 좀비를 일으킨다",
                MaxHp = 36, Atk = 4, Abilities = new[] { "cleaver_chop", "chain_hook", "rot_belch", "gut_stomp", "raise_dead" }, Boss = true, ChargesPortal = true,
                Model = "m_boss_zombie", AnimSet = "a_v_boss_zombie", AnimSpeed = 0.5f, Height = 1.7f, Footprint = 1.4f, FallbackShape = PrimitiveType.Cube, FallbackColor = new Color(0.4f, 0.5f, 0.3f) });
            U(new UnitDef { Id = "boss_centipede", Name = "해골 지네", Desc = "보스. 땅을 파고들어 솟구치고, 몸을 말아 조인다. 다치면 뼈마디를 떼어 낸다",
                MaxHp = 34, Atk = 4, Abilities = new[] { "scythe_slash", "scythe_cross", "bone_spikes", "tail_whip", "scythe_lunge" }, Boss = true, ChargesPortal = true,
                Model = "m_boss_centipede", AnimSet = "a_boss_centipede", AnimSpeed = 0.5f, Height = 1.8f, Footprint = 1.5f, FallbackShape = PrimitiveType.Cube, FallbackColor = new Color(0.8f, 0.75f, 0.65f) });

            U(new UnitDef { Id = "slime", Name = "슬라임", Desc = "끈적한 산성 덩어리. 감염으로 독을 묻힌다", MaxHp = 6, Atk = 2, Abilities = new[] { "bite", "infect" },
                Model = "m_slime", AnimSet = "a_slime", Height = 0.6f, Footprint = 0.75f, Evasion = 0, StunResist = 30,
                FallbackShape = PrimitiveType.Sphere, FallbackColor = new Color(0.35f, 0.85f, 0.45f) });

            // 대왕 슬라임 (룸 보스): 쓰러지면 반으로 쪼개진다 (최대 3번). 쪼개질수록 작고 약해진다 — SlimeSplits
            U(new UnitDef { Id = "king_slime", Name = "대왕 슬라임", Desc = "룸 보스. 쓰러지면 두 마리로 쪼개진다 (최대 3번, 쪼개질 때마다 작고 약해짐)",
                MaxHp = 26, Atk = 4, Defense = 1, Abilities = new[] { "orc_smash", "infect" }, RoomBoss = true, GemDrop = 6, BountyGold = 4,
                Accuracy = 85, Evasion = 0, StunResist = 60, DiceCount = 2, DiceSides = 4,
                Model = "m_slime_king", Height = 1.7f, Footprint = 1.0f, FallbackShape = PrimitiveType.Sphere, FallbackColor = new Color(0.3f, 0.8f, 0.5f) });
            // 보스 슬라임 (던전 보스): 오크 족장처럼 깨어나면 본진으로 진군. 쓰러지면 큰 슬라임 둘로 쪼개지고(최대 3번), 조각이 모두 쓰러져야 처치
            U(new UnitDef { Id = "boss_slime", Name = "보스 슬라임", Desc = "보스. 소환 제단으로 밀려온다. 쓰러지면 두 마리로 쪼개지고(최대 3번) 조각이 모두 쓰러져야 처치",
                MaxHp = 34, Atk = 4, Abilities = new[] { "orc_smash", "infect" }, Boss = true, ChargesPortal = true,
                Accuracy = 85, Evasion = 0, StunResist = 80, DiceCount = 2, DiceSides = 4,
                Model = "m_slime_king", Height = 2.0f, Footprint = 1.0f, FallbackShape = PrimitiveType.Sphere, FallbackColor = new Color(0.3f, 0.8f, 0.5f) });
            U(new UnitDef { Id = "king_slime_1", Name = "큰 슬라임", Desc = "대왕 슬라임 조각 (1번 쪼개짐). 쓰러지면 또 쪼개진다",
                MaxHp = 13, Atk = 3, Defense = 1, Abilities = new[] { "orc_smash", "infect" }, GemDrop = 2, BountyGold = 1,
                Accuracy = 85, Evasion = 3, StunResist = 40, DiceCount = 2, DiceSides = 4,
                Model = "m_slime_king", Height = 1.25f, Footprint = 0.9f, FallbackShape = PrimitiveType.Sphere, FallbackColor = new Color(0.3f, 0.8f, 0.5f) });
            U(new UnitDef { Id = "king_slime_2", Name = "슬라임 덩어리", Desc = "대왕 슬라임 조각 (2번 쪼개짐). 쓰러지면 또 쪼개진다",
                MaxHp = 7, Atk = 2, Abilities = new[] { "bite", "infect" }, GemDrop = 1, BountyGold = 0,
                Accuracy = 85, Evasion = 6, StunResist = 20, DiceCount = 2, DiceSides = 3,
                Model = "m_slime_king", Height = 0.9f, Footprint = 0.75f, FallbackShape = PrimitiveType.Sphere, FallbackColor = new Color(0.3f, 0.8f, 0.5f) });
            U(new UnitDef { Id = "king_slime_3", Name = "꼬마 슬라임", Desc = "대왕 슬라임의 마지막 조각 (더 쪼개지지 않음)",
                MaxHp = 4, Atk = 1, Abilities = new[] { "bite" }, GemDrop = 1, BountyGold = 0,
                Accuracy = 85, Evasion = 10, DiceCount = 2, DiceSides = 3,
                Model = "m_slime_king", Height = 0.6f, Footprint = 0.6f, FallbackShape = PrimitiveType.Sphere, FallbackColor = new Color(0.3f, 0.8f, 0.5f) });

            // 룸 보스: 자기 방을 지키다가 방에 들어오거나 공격받으면 깨어난다
            U(new UnitDef { Id = "ghoul_matron", Name = "구울 여왕", Desc = "룸 보스. 방을 지키며 구울을 낳는다", MaxHp = 18, MaxMp = 6, Atk = 3,
                Abilities = new[] { "bite", "drain", "summon_ghoul" }, RoomBoss = true, GemDrop = 6, BountyGold = 4,
                Model = "m_v_ghoul_matron", AnimSet = "a_v_matron", AnimSpeed = 0.5f, Height = 1.45f, Footprint = 0.95f,
                FallbackShape = PrimitiveType.Sphere, FallbackColor = new Color(0.5f, 0.3f, 0.6f) });
            U(new UnitDef { Id = "bone_knight", Name = "해골 기사", Desc = "룸 보스. 방패로 기절시키는 단단한 기사", MaxHp = 20, Atk = 3,
                Abilities = new[] { "slash", "shield_bash" }, RoomBoss = true, GemDrop = 6, BountyGold = 4,
                Model = "m_bone_knight", AnimSet = "a_bone_knight", AnimSpeed = 0.5f, Height = 1.55f, Footprint = 0.95f,
                FallbackColor = new Color(0.9f, 0.85f, 0.6f) });
            U(new UnitDef { Id = "plague_lord", Name = "역병 군주", Desc = "룸 보스. 독을 퍼뜨린다", MaxHp = 22, Atk = 3,
                Abilities = new[] { "bite", "infect" }, RoomBoss = true, GemDrop = 6, BountyGold = 4,
                Model = "m_v_plague_lord", AnimSet = "a_v_plague", AnimSpeed = 0.5f, Height = 1.6f, Footprint = 0.95f,
                FallbackColor = new Color(0.4f, 0.6f, 0.25f) });
            // 에어리어 보스: 넓게 감지하고 주변 몬스터의 공격력을 올린다
            U(new UnitDef { Id = "wraith_lord", Name = "망령 군주", Desc = "에어리어 보스. 공중 유닛. 3칸 안의 몬스터 공격력 +1", MaxHp = 22, Atk = 3,
                Abilities = new[] { "curse_bolt", "soul_pull" }, AreaBoss = true, AtkAura = 1, AuraRange = 3, Flying = true, GemDrop = 8, BountyGold = 6,
                Model = "m_wraith_lord", AnimSet = "a_wraith_lord", AnimSpeed = 0.5f, Height = 1.4f, Footprint = 0.95f,
                FallbackColor = new Color(0.4f, 0.5f, 0.95f) });
            U(new UnitDef { Id = "orc_warlord", Name = "오크 전쟁군주", Desc = "에어리어 보스. 3칸 안의 몬스터 공격력 +1", MaxHp = 28, Atk = 4,
                Abilities = new[] { "orc_smash", "whirlwind" }, AreaBoss = true, AtkAura = 1, AuraRange = 3, GemDrop = 8, BountyGold = 6,
                Model = "m_orc", AnimSet = "a_v_bandit_boss", AnimSpeed = 0.5f, Height = 1.6f, Footprint = 1.0f,
                FallbackShape = PrimitiveType.Cube, FallbackColor = new Color(0.6f, 0.3f, 0.2f) });
            U(new UnitDef { Id = "shadow_assassin", Name = "그림자 암살자", Desc = "에어리어 보스. 은신해서 다가온다 (바로 옆에서만 보임). 3칸 안의 몬스터 공격력 +1", MaxHp = 16, Atk = 4,
                Abilities = new[] { "stab", "poison_blade", "vanish" }, AreaBoss = true, AtkAura = 1, AuraRange = 3, GemDrop = 8, BountyGold = 6,
                Model = "m_v_shadow_assassin", AnimSet = "a_v_assassin", AnimSpeed = 0.5f, Height = 1.2f,
                FallbackColor = new Color(0.2f, 0.2f, 0.3f) });
            // 이로운 특수 몬스터
            U(new UnitDef { Id = "gold_goblin", Name = "황금 고블린", Desc = "싸우지 않는다. 맞으면 계속 도망치고, 아군 시야에서 3번 벗어나면 벽 속으로 사라진다. 잡으면 골드와 다운잼을 엄청나게 준다", MaxHp = 5, Atk = 0,
                Abilities = new string[0], Fleer = true, GemDrop = 40, BountyGold = 80,
                Model = "m_v_golden_goblin", AnimSet = "a_v_goblin", AnimSpeed = 0.5f, Height = 0.85f,
                FallbackShape = PrimitiveType.Sphere, FallbackColor = new Color(1f, 0.8f, 0.2f) });

            // 건물
            U(new UnitDef { Id = "portal", Name = "소환 제단 (본진)", Desc = "파괴되면 패배. 주변에 유닛을 소환할 수 있다",
                MaxHp = 20, IsBuilding = true, IsPortal = true, Model = "m_altar", Height = 1.1f, Footprint = 0.95f,
                FallbackShape = PrimitiveType.Cylinder, FallbackColor = new Color(0.3f, 0.45f, 0.9f) });
            U(new UnitDef { Id = "mine", Name = "금광", Desc = "매 턴 골드 +1, 5번 내면 고갈되어 무너짐. 맵에 하나만 (사라지기 전까지 카드가 다시 나오지 않음)", MaxHp = 8, IsBuilding = true, Income = 1, UniqueBuilding = true,
                Model = "m_gold_mine", Height = 1.0f, Footprint = 0.95f, FallbackShape = PrimitiveType.Cube,
                FallbackColor = new Color(0.85f, 0.7f, 0.2f) });
            U(new UnitDef { Id = "forge", Name = "대장간", Desc = "6칸 이내 아군 유닛 공격력 +1", MaxHp = 10, IsBuilding = true, AtkAura = 1, AuraRange = 6,
                Model = "kit:Braiser", Vfx = "vfx_fire_small", Height = 0.9f, Footprint = 0.8f,
                FallbackShape = PrimitiveType.Cube, FallbackColor = new Color(0.6f, 0.3f, 0.15f) });
            U(new UnitDef { Id = "sanctuary", Name = "성소", Desc = "매 턴 4칸 내 아군 체력 2 회복", MaxHp = 8, IsBuilding = true,
                HealAura = 2, HealAuraRange = 4, Model = "m_angel", Height = 1.3f, Footprint = 0.85f,
                FallbackShape = PrimitiveType.Cylinder, FallbackColor = new Color(0.9f, 0.95f, 1f) });
            U(new UnitDef { Id = "tower", Name = "감시탑", Desc = "매 턴 3칸 내 적에게 2 피해", MaxHp = 10, IsBuilding = true,
                AutoAbility = "tower_shot", Model = "m_watchtower", Height = 1.5f, Footprint = 0.7f,
                FallbackShape = PrimitiveType.Cylinder, FallbackColor = new Color(0.5f, 0.45f, 0.4f) });
            U(new UnitDef { Id = "arcane", Name = "마법탑", Desc = "유니크 스킬 카드(메테오, 시간 왜곡) 등장. 맵에 하나만", MaxHp = 8,
                IsBuilding = true, UniqueBuilding = true, UnlockTag = "arcane", Model = "m_heart", Vfx = "vfx_arcane_idle", Height = 1.2f, Footprint = 0.8f,
                FallbackShape = PrimitiveType.Cylinder, FallbackColor = new Color(0.5f, 0.4f, 1f) });
            U(new UnitDef { Id = "outpost", Name = "전초 기지", Desc = "주변 1칸에 유닛 소환 가능. 몬스터가 없는 빈 방(아군이 있는 방) 안에만 건설", MaxHp = 10,
                IsBuilding = true, SummonRadius = 1, NeedsEmptyRoom = true, Model = "m_altar", Tint = new Color(0.55f, 0.85f, 0.75f),
                Height = 0.8f, Footprint = 0.75f, FallbackShape = PrimitiveType.Cylinder, FallbackColor = new Color(0.3f, 0.7f, 0.6f) });
            U(new UnitDef { Id = "hall", Name = "영웅의 전당", Desc = "유니크 유닛 카드(성기사, 강령술사) 등장. 맵에 하나만", MaxHp = 12,
                IsBuilding = true, UniqueBuilding = true, UnlockTag = "hall", Model = "m_statue", Height = 1.4f, Footprint = 0.85f,
                FallbackShape = PrimitiveType.Cube, FallbackColor = new Color(0.9f, 0.8f, 0.5f) });

            // 방해물 (중립): 길을 막고, 공격해서 부술 수 있다
            U(new UnitDef { Id = "barricade", Name = "엉성한 나무 벽", Desc = "높은 나무 바리케이드. 길과 원거리 공격을 막는다. 공격해서 부술 수 있음 (아군 유닛 옆에도 설치 가능)", MaxHp = 7,
                IsBuilding = true, IsObstacle = true, BuildNearUnits = true, Model = "m_barricade", Procedural = "barricade", Height = 0.9f, Footprint = 0.9f,
                FallbackShape = PrimitiveType.Cube, FallbackColor = new Color(0.45f, 0.3f, 0.17f) });
            U(new UnitDef { Id = "crate", Name = "낡은 상자", Desc = "낮은 나무 상자. 길을 막지만 궁수/마법사는 넘어서 쏠 수 있음. 부수면 골드가 나올 수 있음", MaxHp = 4,
                IsBuilding = true, IsObstacle = true, LowObstacle = true, DropGoldMax = 2, Model = "m_v_crate", Height = 0.6f, Footprint = 0.7f,
                FallbackShape = PrimitiveType.Cube, FallbackColor = new Color(0.55f, 0.38f, 0.2f) });

            // 특수 적
            U(new UnitDef { Id = "nest", Name = "몬스터 둥지", Desc = "아군이 7칸 안에 들어오면 2턴마다 몬스터를 낳는다. 본진에서 멀수록 강한 몬스터와 큰 보상",
                MaxHp = 14, IsBuilding = true, IsSpawner = true, Model = "m_nest", Procedural = "nest", Height = 0.9f, Footprint = 0.95f,
                FallbackShape = PrimitiveType.Sphere, FallbackColor = new Color(0.45f, 0.15f, 0.4f) });
            U(new UnitDef { Id = "stalker", Name = "심연의 추적자", Desc = "오래 싸우지 않으면 나타나 제단으로 돌진한다. 처치해도 보상 없음",
                MaxHp = 40, Atk = 5, Abilities = new[] { "abyss_smash" }, ChargesPortal = true, NoReward = true, Unstoppable = true,
                Model = "m_abyss_tracer", Height = 1.9f, Footprint = 1.2f,
                FallbackShape = PrimitiveType.Cube, FallbackColor = new Color(0.3f, 0.15f, 0.45f) });
            U(new UnitDef { Id = "bandit_boss", Name = "도적 두목", Desc = "적대 NPC. 공격이 맞으면 골드를 빼앗는다. 옆에서 말을 걸면 통행료로 보낼 수 있다",
                MaxHp = 12, Atk = 3, Abilities = new[] { "slash", "poison_blade" }, Npc = NpcKind.Bandit, StealGold = 2, BountyGold = 4,
                Model = "m_v_bandit_boss", AnimSet = "a_v_bandit_boss", AnimSpeed = 0.5f, Height = 1.15f,
                FallbackColor = new Color(0.5f, 0.2f, 0.15f) });
            U(new UnitDef { Id = "bandit", Name = "도적", Desc = "적대 NPC. 공격이 맞으면 골드를 빼앗는다", MaxHp = 7, Atk = 2,
                Abilities = new[] { "stab" }, Npc = NpcKind.Bandit, StealGold = 1, BountyGold = 1,
                Model = "m_v_bandit", AnimSet = "a_v_bandit", AnimSpeed = 0.5f, Height = 1.0f,
                FallbackColor = new Color(0.45f, 0.25f, 0.2f) });

            // 우호 NPC (중립): 아군 유닛을 옆에 두고 클릭하면 대화
            U(new UnitDef { Id = "merchant", Name = "떠돌이 상인", Desc = "카드와 물약을 판다", MaxHp = 10, Npc = NpcKind.Merchant,
                Model = "m_v_merchant", AnimSet = "a_v_merchant", AnimSpeed = 0.5f, FallbackColor = new Color(0.9f, 0.7f, 0.3f) });
            U(new UnitDef { Id = "dark_merchant", Name = "암흑 상인", Desc = "대가를 받고 유닛의 능력을 키워 준다 (체력·공격 등을 깎는 거래)", MaxHp = 10, Npc = NpcKind.DarkMerchant,
                Model = "m_v_dark_merchant", AnimSet = "a_v_dark_merchant", AnimSpeed = 0.5f, FallbackColor = new Color(0.35f, 0.2f, 0.5f) });
            U(new UnitDef { Id = "questgiver", Name = "의뢰인", Desc = "퀘스트(마차 호위, 현상수배)를 준다", MaxHp = 10, Npc = NpcKind.QuestGiver,
                Model = "m_v_questgiver", AnimSet = "a_v_quest", AnimSpeed = 0.5f, FallbackColor = new Color(0.6f, 0.65f, 0.9f) });
            U(new UnitDef { Id = "ronin", Name = "떠돌이 검객", Desc = "말을 걸면 동료가 된다", MaxHp = 10, Atk = 3, Npc = NpcKind.Recruit,
                Abilities = new[] { "slash", "whirlwind" }, Model = "m_v_ronin", AnimSet = "a_v_ronin", AnimSpeed = 0.5f,
                NativeWeapon = "두손 검", TwoHandGear = true, AltWeapon = "한손 검", AltAnimSet = "a_swordshield", AltAbilities = new[] { "slash", "stab" },
                FallbackColor = new Color(0.4f, 0.7f, 0.5f) });
            U(new UnitDef { Id = "pilgrim", Name = "순례자", Desc = "말을 걸면 주변 아군을 치유한다 (3턴마다)", MaxHp = 8, Npc = NpcKind.Pilgrim,
                Model = "m_v_pilgrim", AnimSet = "a_v_pilgrim", AnimSpeed = 0.5f, FallbackColor = new Color(0.8f, 0.95f, 0.8f) });
            U(new UnitDef { Id = "blessing_stone", Name = "축복의 비석", Desc = "캠프 기도소의 선물. 옆에서 말을 걸면 주변 아군에게 축복 (4턴마다)",
                MaxHp = 12, IsBuilding = true, Npc = NpcKind.Shrine, Model = "m_blessing_stone", Height = 1.1f, Footprint = 0.7f,
                FallbackShape = PrimitiveType.Cylinder, FallbackColor = new Color(0.6f, 0.8f, 1f) });
            // 고르는 만남 (한 번 쓰면 사라진다, EncounterSystem). 모델은 있는 것을 빌려 쓴다
            U(new UnitDef { Id = "gambler", Name = "주사위 도박꾼", Desc = "골드를 걸고 주사위로 겨룬다", MaxHp = 10, Npc = NpcKind.Gambler,
                Model = "m_v_merchant", AnimSet = "a_v_merchant", AnimSpeed = 0.5f, FallbackColor = new Color(0.8f, 0.5f, 0.2f) });
            U(new UnitDef { Id = "captive", Name = "묶인 포로", Desc = "풀어 주면 동료가 될지도, 함정일지도 모른다", MaxHp = 8, Npc = NpcKind.Captive,
                Model = "m_v_pilgrim", AnimSet = "a_v_pilgrim", AnimSpeed = 0.5f, FallbackColor = new Color(0.7f, 0.65f, 0.55f) });
            U(new UnitDef { Id = "cursed_altar", Name = "저주받은 제단", Desc = "피를 바치면 카드를 준다. 부수면 무엇이 나올지 모른다", MaxHp = 12, IsBuilding = true, Npc = NpcKind.CursedAltar,
                Model = "m_altar", Height = 1.0f, Footprint = 0.8f, FallbackShape = PrimitiveType.Cube, FallbackColor = new Color(0.4f, 0.15f, 0.35f) });
            U(new UnitDef { Id = "vault", Name = "봉인된 금고", Desc = "힘으로 부수거나 자물쇠를 딴다", MaxHp = 12, IsBuilding = true, Npc = NpcKind.Vault,
                Model = "m_chest", Height = 1.0f, Footprint = 0.9f, FallbackShape = PrimitiveType.Cube, FallbackColor = new Color(0.55f, 0.55f, 0.6f) });
            U(new UnitDef { Id = "wagon", Name = "상인 마차", Desc = "호위 퀘스트: 아군이 4칸 안에 있으면 목적지로 3칸씩 움직인다. 부서지면 실패",
                MaxHp = 14, IsWagon = true, Unstoppable = true, Model = "m_wagon", Height = 0.8f, Footprint = 0.95f,
                FallbackShape = PrimitiveType.Cube, FallbackColor = new Color(0.6f, 0.45f, 0.25f) });

            // ── 카드 ───────────────────────────────────────────
            TuneUnits();
            TuneCombat();
            // 다층 던전: 큰 범위 스킬은 위아래 층에도 절반 효과
            foreach (var id in new[] { "card_meteor", "card_fireball", "card_poison", "holy_burst", "abyss_smash", "fireball" })
                if (Abilities.TryGetValue(id, out var vab)) vab.VerticalRange = 1;
            BuildSynergies();
            C("c_warrior", CardType.Unit, 3, "warrior");
            C("c_berserker", CardType.Unit, 3, "berserker", null, 0.8f);
            C("c_knight", CardType.Unit, 4, "knight");
            C("c_archer", CardType.Unit, 3, "archer");
            C("c_mage", CardType.Unit, 4, "mage");
            C("c_rogue", CardType.Unit, 2, "rogue");
            C("c_cleric", CardType.Unit, 3, "cleric");
            C("c_wisp", CardType.Unit, 3, "wisp", null, 0.8f);
            C("c_paladin", CardType.Unit, 6, "paladin", "hall", 0.6f);
            C("c_necromancer", CardType.Unit, 5, "necromancer", "hall", 0.6f);

            C("c_mine", CardType.Building, 2, "mine", null, 0.8f);
            C("c_outpost", CardType.Building, 4, "outpost", null, 0.8f);
            C("c_forge", CardType.Building, 4, "forge", null, 0.6f);
            C("c_sanctuary", CardType.Building, 3, "sanctuary", null, 0.6f);
            C("c_tower", CardType.Building, 3, "tower", null, 0.7f);
            C("c_arcane", CardType.Building, 4, "arcane", null, 0.5f);
            C("c_hall", CardType.Building, 5, "hall", null, 0.5f);
            C("c_barricade", CardType.Building, 1, "barricade", null, 0.7f);

            C("c_fireball", CardType.Skill, 3, "card_fireball");
            C("c_lightning", CardType.Skill, 2, "card_lightning");
            C("c_poison", CardType.Skill, 3, "card_poison", null, 0.8f);
            C("c_heal", CardType.Skill, 2, "card_heal");
            C("c_ward", CardType.Skill, 2, "card_ward", null, 0.8f);
            C("c_haste", CardType.Skill, 1, "card_haste", null, 0.8f);
            C("c_regen", CardType.Skill, 2, "card_regen", null, 0.7f);
            C("c_raise", CardType.Skill, 3, "card_raise", null, 0.7f);
            C("c_meteor", CardType.Skill, 5, "card_meteor", "arcane", 0.6f);
            C("c_timewarp", CardType.Skill, 4, "card_timewarp", "arcane", 0.6f);
            C("c_stealth", CardType.Skill, 2, "card_stealth", null, 0.6f);
            C("c_gems", CardType.Skill, 2, "card_gems", null, 0.7f);   // 어려움 난이도에서만 나온다

            // 유지비 (다운잼/턴): 유닛 = (비용-1)/2 (최소 1), 건물 = 비용/3. 등급은 희귀부터 추가. 카드가 없는 아군(해골 병사, 검객)은 1
            foreach (var u in Units.Values)
            {
                if (u.Upkeep >= 0) continue;
                int cost = -1;
                foreach (var c in Cards.Values) if (c.Type != CardType.Skill && c.Ref == u.Id) { cost = c.Cost; break; }
                u.Upkeep = u.IsPortal || u.IsObstacle || u.IsWagon || u.Npc != NpcKind.None ? 0
                    : cost < 0 ? (u.IsBuilding ? 0 : 1)
                    : u.IsBuilding ? cost / 3 : Mathf.Max(1, (cost - 1) / 2);
            }

            // 전위 아군 유닛 (유닛 카드로 나오는 앞줄 유닛): 체력 x1.5
            var front = new HashSet<string>();
            foreach (var c in Cards.Values) if (c.Type == CardType.Unit && Units.TryGetValue(c.Ref, out var fu) && !fu.BackRow && !fu.IsBuilding) front.Add(c.Ref);
            foreach (var id in front) Units[id].MaxHp = Mathf.RoundToInt(Units[id].MaxHp * FrontHpMult);
            Units["knight"].MaxHp = 17;   // 직접 정한 값 (x1.5로는 나오지 않는 수)

            // 공격 속성 · 둔기
            foreach (var id in new[] { "fireball", "flamethrower", "card_fireball", "card_meteor" }) if (Abilities.TryGetValue(id, out var fa)) fa.Element = Element.Fire;
            foreach (var id in new[] { "poison_blade", "card_poison", "infect" }) if (Abilities.TryGetValue(id, out var pa)) pa.Element = Element.Poison;
            if (Abilities.TryGetValue("card_lightning", out var la)) la.Element = Element.Lightning;
            foreach (var id in new[] { "orc_smash", "shield_bash", "staff", "abyss_smash" }) if (Abilities.TryGetValue(id, out var ba)) ba.Blunt = true;

            // 가방 아이템이 주는 기술 (던지기 · 특수 화살)
            var orange = new Color(1f, 0.5f, 0.15f);
            A(new AbilityDef { Id = "throw_firebomb", Name = "화염 폭탄", Desc = "4칸 안의 칸에 던짐: 주변 1칸 불 피해 2 + 화상(1, 2턴)", FromItem = "i_firebomb", Element = Element.Fire,
                ApCost = 2, Range = 4, Target = TargetKind.Tile, Area = AreaKind.Diamond, AreaSize = 1, Effects = new[] { EffectDef.Dmg(2, false), EffectDef.Dot(1, 2, "화상") },
                Projectile = true, ProjectileModel = "m_i_firebomb", ProjectileVfx = "vfx_fireball", ProjectileColor = orange, ImpactVfx = "vfx_explosion", ImpactScale = 0.7f });
            A(new AbilityDef { Id = "throw_frostbomb", Name = "냉기 폭탄", Desc = "4칸 안의 칸에 던짐: 주변 1칸 얼음 피해 1, 25% 빙결", FromItem = "i_frostbomb", Element = Element.Ice,
                ApCost = 2, Range = 4, Target = TargetKind.Tile, Area = AreaKind.Diamond, AreaSize = 1, Effects = new[] { EffectDef.Dmg(1, false) },
                Projectile = true, ProjectileModel = "m_i_frostbomb", ProjectileColor = new Color(0.6f, 0.9f, 1f), ImpactVfx = "vfx_arcane" });
            A(new AbilityDef { Id = "throw_shuriken", Name = "수리검", Desc = "4칸 안의 적 1명에게 공격력 + 1 피해", FromItem = "i_shuriken",
                ApCost = 1, Range = 4, Effects = new[] { EffectDef.Dmg(1) }, Projectile = true, ProjectileModel = "m_i_shuriken", ProjectileColor = new Color(0.8f, 0.82f, 0.88f) });
            A(new AbilityDef { Id = "shoot_fire", Name = "불화살", Desc = "2~3칸 거리의 적: 공격력 + 1 불 피해 + 화상(1, 2턴)", FromItem = "i_fire_arrow", Element = Element.Fire,
                ApCost = 0, Range = 3, MinRange = 2, Effects = new[] { EffectDef.Dmg(1), EffectDef.Dot(1, 2, "화상") }, Projectile = true, ProjectileColor = orange, ProjectileModel = "m_i_fire_arrow" });
            A(new AbilityDef { Id = "shoot_poison", Name = "독화살", Desc = "2~3칸 거리의 적: 공격력만큼 피해 + 독(2, 3턴)", FromItem = "i_poison_arrow", Element = Element.Poison,
                ApCost = 0, Range = 3, MinRange = 2, Effects = new[] { EffectDef.Dmg(), EffectDef.Dot(2, 3, "독") }, Projectile = true, ProjectileColor = new Color(0.45f, 0.85f, 0.3f), ProjectileModel = "m_i_poison_arrow" });
        }

        // ── 직업 계열과 장비 ──────────────────────────────
        /// <summary>직업 계열: 어떤 장비를 들 수 있는지가 여기서 갈린다.</summary>
        public static ClassLine LineOf(string unitId) => unitId switch
        {
            "warrior" or "berserker" or "ronin" or "knight" or "paladin" or "skeleton" => ClassLine.Fighter,
            "mage" or "necromancer" or "wisp" => ClassLine.Magic,
            "cleric" => ClassLine.Faith,
            "rogue" or "archer" => ClassLine.Stealth,
            _ => ClassLine.None,
        };

        public static string LineName(ClassLine l) => l switch
        {
            ClassLine.Fighter => "전사", ClassLine.Magic => "마법", ClassLine.Faith => "신앙", ClassLine.Stealth => "잠입 · 원거리", _ => "모두",
        };

        /// <summary>
        /// 계열이 이 장비를 들 수 있는가. null = 들 수 없음, 0 = 그대로, -1 = 들 수 있지만 공격력 -1.
        /// 두 손 근접 무기 · 방패는 전사만, 한 손 검은 전사와 잠입 · 원거리(-1), 단검은 모두(전사 -1), 활은 잠입 · 원거리만, 지팡이는 마법 · 신앙만.
        /// </summary>
        public static int? GearRule(ClassLine l, ItemDef it)
        {
            var c = it.Category;
            if (c == WeaponCat.None || l == ClassLine.None) return 0;
            bool fighter = l == ClassLine.Fighter;
            if (c == WeaponCat.Shield || it.IsWeapon && it.Kind == ItemKind.TwoHand) return fighter ? 0 : (int?)null;
            return c switch
            {
                WeaponCat.Dagger => fighter ? -1 : 0,
                WeaponCat.Bow => l == ClassLine.Stealth ? 0 : (int?)null,
                WeaponCat.Staff => l == ClassLine.Magic || l == ClassLine.Faith ? 0 : (int?)null,
                WeaponCat.Blunt => fighter || l == ClassLine.Faith ? 0 : (int?)null,
                WeaponCat.Axe => fighter ? 0 : (int?)null,
                _ => fighter ? 0 : l == ClassLine.Stealth ? -1 : (int?)null,   // 한 손 검
            };
        }
        public static int? GearRule(string unitId, ItemDef it) => GearRule(LineOf(unitId), it);

        /// <summary>이 장비를 들 수 있는 계열 이름들 (설명용). 누구나 들 수 있으면 null.</summary>
        public static string GearUsers(ItemDef it)
        {
            if (it.Category == WeaponCat.None) return null;
            var l = new List<string>();
            foreach (var c in new[] { ClassLine.Fighter, ClassLine.Magic, ClassLine.Faith, ClassLine.Stealth })
                if (GearRule(c, it) is int m) l.Add(LineName(c) + (m < 0 ? $" (공격력 {m})" : ""));
            return string.Join(", ", l);
        }

        public const float FrontHpMult = 1.5f;
        /// <summary>양손 장비 아이템을 들면 일반 무기 공격에 더 드는 AP (2 → 3). 직업 기본 무기는 그대로.</summary>
        public const int TwoHandGearAp = 1;

        static void A(AbilityDef a) => Abilities[a.Id] = a;
        static void U(UnitDef u) => Units[u.Id] = u;

        /// <summary>매복할 수 있는 직업군과 기습 추가 피해. 직업을 늘리려면 여기에 넣고 TuneUnits의 매복 칸에서 가리킨다 (몬스터는 표의 값을 따로 쓴다).</summary>
        public static readonly Dictionary<string, int> AmbushClasses = new Dictionary<string, int> { ["archer"] = 2, ["rogue"] = 3 };

        /// <summary>
        /// 유닛별 주사위와 태세 수치. 여기 한 줄씩 고치면 된다.
        /// 주사위: 개수, 면, 최대 AP(0 = 제한 없음)
        /// 태세: 방어 피해감소%, 방어 반격, 휴식 HP, 휴식 MP, 매복 추가 피해(0 = 매복 불가)
        /// </summary>
        static void TuneUnits()
        {
            //       id              주사위         방어%  반격  휴식HP 휴식MP 매복
            T("warrior",      2, 4, 0,      50, 0,   2, 0,   0);
            T("berserker",    1, 12, 0,     0,  3,   4, 0,   0);   // 도박: 1~12, 방어 대신 반격
            T("knight",       2, 3, 0,      70, 1,   2, 0,   0);   // 느리지만 단단함
            T("archer",       2, 4, 0,      30, 0,   2, 0,   AmbushClasses["archer"]);
            T("mage",         1, 8, 0,      20, 0,   1, 6,   0);   // 휴식하면 MP 가득
            T("rogue",        4, 2, 0,      30, 0,   2, 0,   AmbushClasses["rogue"]);   // 4~8 안정적, 매복 특화
            T("cleric",       2, 4, 6,      40, 0,   3, 4,   0);
            T("necromancer",  1, 10, 0,     30, 0,   1, 6,   0);
            T("paladin",      2, 4, 0,      60, 2,   3, 2,   0);
            T("wisp",         3, 3, 0,      30, 0,   1, 4,   0);
            T("skeleton",     2, 4, 0,      40, 0,   1, 0,   0);
            T("ghoul",        2, 3, 0,      20, 0,   2, 0,   2);
            T("zombie",       1, 6, 0,      40, 0,   2, 0,   0);
            T("skel_archer",  2, 4, 0,      30, 0,   1, 0,   2);
            T("vampire",      2, 6, 9,      40, 1,   3, 6,   3);
            T("bat",          3, 2, 0,      10, 0,   2, 0,   1);
            T("mimic",        2, 4, 0,      30, 0,   1, 0,   2);
            T("wraith",       2, 4, 0,      30, 0,   1, 2,   2);
            T("skel_mage",    2, 4, 0,      20, 0,   1, 2,   1);
            T("orc",          2, 4, 0,      0,  0,   0, 0,   0);
            T("boss_slime",   2, 4, 0,      0,  0,   0, 0,   0);
            T("boss_spider",  2, 4, 0,      0,  0,   0, 0,   0);
            T("spiderling",   2, 3, 0,      0,  0,   0, 0,   0);
            T("boss_zombie",  2, 4, 0,      0,  0,   0, 0,   0);
            T("boss_centipede", 2, 4, 0,    0,  0,   0, 0,   0);
            T("stalker",      2, 4, 0,      0,  0,   0, 0,   0);
            T("bandit_boss",  2, 4, 0,      30, 1,   2, 0,   2);
            T("bandit",       2, 4, 0,      20, 0,   2, 0,   2);
            T("ronin",        2, 4, 0,      40, 1,   2, 0,   0);
            T("blessing_stone", 2, 4, 0,    0,  0,   0, 0,   0);
            T("ghoul_matron", 2, 4, 0,      30, 0,   2, 3,   0);
            T("bone_knight",  2, 4, 0,      60, 2,   2, 0,   0);
            T("plague_lord",  1, 8, 0,      30, 0,   2, 0,   0);
            T("wraith_lord",  2, 4, 0,      30, 0,   1, 2,   2);
            T("orc_warlord",  2, 4, 0,      40, 1,   2, 0,   0);
            T("shadow_assassin", 3, 3, 0,   20, 0,   1, 0,   3);
            T("gold_goblin",  3, 3, 0,      0,  0,   0, 0,   0);

            // 함정 해제 성공률 (%): 도적 계열이 높고, 성직자/마법사 계열이 가장 낮다
            D("rogue", 85); D("archer", 60); D("wisp", 55); D("warrior", 50); D("ronin", 50); D("knight", 45);
            D("berserker", 40); D("paladin", 40); D("skeleton", 30); D("necromancer", 25); D("cleric", 20); D("mage", 20);

            // 상자 밀기 AP: 힘센 유닛 1, 보통 2 (기본값), 성직자·궁수·마법사 계열은 밀 수 없음 (0)
            foreach (var id in new[] { "warrior", "knight", "berserker", "paladin" }) P(id, 1);
            foreach (var id in new[] { "cleric", "archer", "mage", "wisp", "necromancer", "pilgrim", "merchant", "questgiver", "wagon" }) P(id, 0);
            if (Units.TryGetValue("crate", out var crate)) crate.Pushable = true;
        }

        static void P(string id, int cost)
        {
            if (Units.TryGetValue(id, out var u)) u.PushCost = cost;
        }

        static void D(string id, int disarm)
        {
            if (Units.TryGetValue(id, out var u)) u.DisarmChance = disarm;
        }

        /// <summary>
        /// 유닛별 전투 능력치 (%). 명중 - 대상 회피 = 맞힐 확률 (최소 MinHitChance).
        /// 건물/방해물은 회피 0, 기절 면역.
        /// </summary>
        static void TuneCombat()
        {
            //        id            명중  회피  치명  치명배율  기절확률  기절저항
            K("warrior",      90,   5,   10,   150,      0,       10);
            K("berserker",    85,   5,   25,   200,      0,       20);   // 치명타 도박
            K("knight",       90,   0,   5,    150,      15,      40);   // 방패로 기절, 단단함
            K("archer",       95,   10,  15,   150,      0,       0);
            K("mage",         95,   5,   5,    150,      0,       0);
            K("rogue",        95,   17,  20,   175,      0,       0);    // 회피·치명 특화
            K("cleric",       90,   5,   0,    150,      0,       10);
            K("necromancer",  90,   5,   5,    150,      0,       10);
            K("paladin",      90,   5,   10,   150,      10,      50);
            K("wisp",         90,   18,  5,    150,      0,       0);    // 날렵한 공중 유닛
            K("skeleton",     85,   5,   5,    150,      0,       30);
            K("ghoul",        85,   10,  5,    150,      0,       0);
            K("zombie",       80,   0,   5,    150,      10,      30);
            K("skel_archer",  90,   5,   10,   150,      0,       20);
            K("vampire",      90,   15,  15,   175,      0,       40);
            K("bat",          85,   30,  5,    150,      0,       0);
            K("mimic",        80,   20,  5,    150,      0,       0);
            K("wraith",       90,   25,  5,    150,      0,       30);
            K("skel_mage",    90,   5,   10,   150,      0,       10);
            K("orc",          85,   0,   10,   175,      15,      80);   // 보스: 묵직한 한 방
            K("boss_slime",   85,   0,   10,   150,      0,       80);
            K("boss_spider",  85,   5,   10,   150,      0,       80);
            K("spiderling",   85,   10,  5,    150,      0,       0);
            K("boss_zombie",  80,   0,   10,   175,      15,      80);
            K("boss_centipede", 90, 5,   15,   175,      20,      80);
            K("stalker",      90,   0,   10,   175,      30,      100);
            K("bandit_boss",  90,   15,  15,   150,      0,       20);
            K("bandit",       90,   20,  10,   150,      0,       0);
            K("ronin",        95,   15,  20,   175,      0,       20);
            K("ghoul_matron", 85,   10,  10,   150,      0,       40);
            K("bone_knight",  90,   0,   10,   150,      20,      60);
            K("plague_lord",  85,   0,   10,   150,      10,      50);
            K("wraith_lord",  90,   25,  10,   175,      0,       50);
            K("orc_warlord",  85,   0,   15,   175,      20,      70);
            K("shadow_assassin", 95, 25, 25,   200,      0,       30);
            K("gold_goblin",  50,   45,  0,    150,      0,       0);

            // 방어력: 공격 피해를 이만큼 줄인다 (최소 1). 도트/함정/반격은 무시
            foreach (var kv in new (string id, int def)[] {
                ("warrior", 1), ("knight", 2), ("paladin", 1), ("cleric", 1), ("skeleton", 1), ("ronin", 1),
                ("zombie", 1), ("vampire", 1), ("orc", 1), ("boss_slime", 1), ("stalker", 2), ("bandit_boss", 1),
                ("ghoul_matron", 1), ("bone_knight", 2), ("plague_lord", 1), ("wraith_lord", 1), ("orc_warlord", 2), ("shadow_assassin", 0),
                ("portal", 1), ("tower", 1), ("forge", 1), ("hall", 1), ("outpost", 1), ("nest", 1), ("wagon", 1) })
                if (Units.TryGetValue(kv.id, out var du)) du.Defense = kv.def;
            foreach (var u in Units.Values)
                if (u.IsBuilding) { u.Evasion = 0; u.StunResist = 100; u.CritChance = 0; }
            Units["tower"].Accuracy = 85;
        }

        static void K(string id, int acc, int eva, int crit, int critDmg, int stun, int stunRes)
        {
            if (!Units.TryGetValue(id, out var u)) return;
            u.Accuracy = acc; u.Evasion = eva; u.CritChance = crit; u.CritDamage = critDmg;
            u.StunChance = stun; u.StunResist = stunRes;
        }

        /// <summary>
        /// 카드 시너지. 같은 태그를 가진 서로 다른 유닛 종류가 필요 수 이상 맵에 있으면 발동.
        /// 태그는 유닛 카드 하단에 표시된다.
        /// </summary>
        static void BuildSynergies()
        {
            Syn("blade", "검술", new Color(1f, 0.55f, 0.4f), new[] { 2, 4 },
                new SynergyTier { Desc = "검술 유닛 공격력 +1", Atk = 1 },
                new SynergyTier { Desc = "검술 유닛 공격력 +2, 치명타 +10%", Atk = 2, Crit = 10 });
            Syn("guard", "수호", new Color(0.55f, 0.75f, 1f), new[] { 2, 3 },
                new SynergyTier { Desc = "수호 유닛 회피 +10, 기절 저항 +30", Evasion = 10, StunResist = 30 },
                new SynergyTier { Desc = "수호 유닛 회피 +15, 기절 저항 +60", Evasion = 15, StunResist = 60 });
            Syn("ranged", "사격", new Color(0.6f, 0.95f, 0.55f), new[] { 2, 3 },
                new SynergyTier { Desc = "사격 유닛 명중 +15, 치명타 +10%", Accuracy = 15, Crit = 10 },
                new SynergyTier { Desc = "사격 유닛 명중 +25, 치명타 +20%", Accuracy = 25, Crit = 20 });
            Syn("arcane", "비전", new Color(0.65f, 0.6f, 1f), new[] { 2, 3 },
                new SynergyTier { Desc = "비전 유닛 매 턴 MP +1 추가", MpRegen = 1 },
                new SynergyTier { Desc = "비전 유닛 매 턴 MP +1 추가, 공격력 +1", MpRegen = 1, Atk = 1 });
            Syn("holy", "신성", new Color(1f, 0.9f, 0.5f), new[] { 2, 3 },
                new SynergyTier { Desc = "턴 시작 시 신성 무리의 유닛 체력 +1", HealAll = 1 },
                new SynergyTier { Desc = "턴 시작 시 신성 무리의 유닛 체력 +2", HealAll = 2 });
            Syn("shadow", "그림자", new Color(0.75f, 0.6f, 0.9f), new[] { 2, 3 },
                new SynergyTier { Desc = "그림자 유닛 회피 +15, 기절 확률 +10%", Evasion = 15, StunChance = 10 },
                new SynergyTier { Desc = "그림자 유닛 회피 +25, 기절 확률 +15%, 치명타 +10%", Evasion = 25, StunChance = 15, Crit = 10 });
            Syn("undead", "언데드", new Color(0.7f, 0.85f, 0.7f), new[] { 2 },
                new SynergyTier { Desc = "언데드 유닛 공격력 +1, 기절 저항 +50", Atk = 1, StunResist = 50 });

            Tag("warrior", "blade", "guard");
            Tag("berserker", "blade", "shadow");
            Tag("knight", "guard", "holy");
            Tag("archer", "ranged");
            Tag("mage", "arcane", "ranged");
            Tag("rogue", "blade", "shadow");
            Tag("cleric", "holy", "arcane");
            Tag("necromancer", "arcane", "shadow", "undead");
            Tag("paladin", "blade", "guard", "holy");
            Tag("wisp", "ranged", "arcane");
            Tag("skeleton", "blade", "undead");
            Tag("ronin", "blade", "shadow");
        }

        static void Syn(string id, string name, Color c, int[] need, params SynergyTier[] tiers) =>
            Synergies.Add(new SynergyDef { Id = id, Name = name, Color = c, Need = need, Tiers = tiers });

        static void Tag(string unit, params string[] tags)
        {
            if (Units.TryGetValue(unit, out var u)) u.Tags = tags;
        }

        public static SynergyDef Synergy(string id)
        {
            foreach (var s in Synergies) if (s.Id == id) return s;
            return null;
        }

        static int BuildingCardCost(UnitDef d)
        {
            foreach (var c in Cards.Values) if (c.Type == CardType.Building && c.Ref == d.Id) return c.Cost;
            return 3;
        }

        static void T(string id, int dice, int sides, int maxAp, int guard, int counter, int restHp, int restMp, int ambush)
        {
            if (!Units.TryGetValue(id, out var u)) return;
            u.DiceCount = dice; u.DiceSides = sides; u.MaxAp = maxAp;
            u.GuardReduce = guard; u.GuardCounter = counter;
            u.RestHp = restHp; u.RestMp = restMp; u.AmbushDmg = ambush;
        }

        static void C(string id, CardType type, int cost, string refId, string requires = null, float weight = 1f)
        {
            string name = type == CardType.Skill ? Abilities[refId].Name : Units[refId].Name;
            Cards[id] = new CardDef { Id = id, Name = name, Type = type, Cost = cost, Ref = refId, RequiresTag = requires, Weight = weight,
                Value = cost + (requires != null ? 1 : 0) };
        }

        // ── 등급 카드 ─────────────────────────────────────
        static readonly Dictionary<string, CardDef> graded = new Dictionary<string, CardDef>();

        /// <summary>유닛 카드의 등급 복사본 (Id = "c_warrior@2"). 0등급은 원본 그대로.</summary>
        public static CardDef Graded(CardDef c, int grade)
        {
            if (c == null) return null;
            if (c.BaseId != null && Cards.TryGetValue(c.BaseId, out var b)) c = b;
            grade = Mathf.Clamp(grade, 0, Grades.Count - 1);
            if (grade == 0 || c.Type != CardType.Unit) return c;
            string id = c.Id + "@" + grade;
            if (!graded.TryGetValue(id, out var g))
            {
                g = new CardDef { Id = id, Name = c.Name, Type = c.Type, Cost = c.Cost + Grades.CostAdd[grade], Ref = c.Ref, RequiresTag = c.RequiresTag,
                    Weight = c.Weight, Value = c.Value, Grade = grade, BaseId = c.Id };
                graded[id] = g;
            }
            return g;
        }

        /// <summary>카드 Id(등급 포함 "c_warrior@2")로 카드를 찾는다.</summary>
        public static bool TryCard(string id, out CardDef c)
        {
            c = null;
            if (string.IsNullOrEmpty(id)) return false;
            if (Cards.TryGetValue(id, out c)) return true;
            int at = id.IndexOf('@');
            if (at > 0 && Cards.TryGetValue(id.Substring(0, at), out var b) && int.TryParse(id.Substring(at + 1), out int g))
            {
                c = Graded(b, g);
                return true;
            }
            return false;
        }

        public static CardDef Card(string id) => TryCard(id, out var c) ? c : null;

        public static AbilityDef Ability(string id) => id != null && Abilities.TryGetValue(id, out var a) ? a : null;
        public static UnitDef Unit(string id) => id != null && Units.TryGetValue(id, out var u) ? u : null;

        public static string CardDesc(CardDef c)
        {
            switch (c.Type)
            {
                case CardType.Unit:
                {
                    var u = Units[c.Ref];
                    var sp = u.Abilities.Length > 1 ? Abilities[u.Abilities[u.Abilities.Length - 1]].Name : "-";
                    int up = u.Upkeep + Grades.UpkeepAdd[Mathf.Clamp(c.Grade, 0, Grades.Count - 1)];
                    string gradeCost = c.Grade > 0 ? $" <color=#{Grades.Hex(c.Grade)}>(등급 +{Grades.CostAdd[c.Grade]}골드)</color>" : "";
                    return $"HP {u.MaxHp} · 공격 {u.Atk}{(u.Defense > 0 ? $" · 방어 {u.Defense}" : "")}{(u.Flying ? " · 공중" : "")}" +
                           (RunConfig.Current.Hard ? $" · <color=#c58cff>유지 {up}</color>" : "") + gradeCost + "\n" +
                           $"<color=#9a9a9a>회피 {u.Evasion} · 치명 {u.CritChance}%</color>\n특수: {sp}";
                }
                case CardType.Building: return Units[c.Ref].Desc + (RunConfig.Current.Hard && Units[c.Ref].Upkeep > 0 ? $"\n<color=#c58cff>유지비 다운잼 {Units[c.Ref].Upkeep}/턴</color>" : "");
                default: return Abilities[c.Ref].Desc;
            }
        }
    }
}
