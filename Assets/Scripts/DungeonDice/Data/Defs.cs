using UnityEngine;

namespace DungeonDice
{
    /// <summary>Neutral: 방해물/망가진 건물. 양쪽 모두 공격할 수 있지만 어느 편에도 속하지 않는다.</summary>
    public enum Team { Player, Enemy, Neutral }
    public enum CardType { Unit, Building, Skill }

    /// <summary>스킬이 지정하는 대상.</summary>
    public enum TargetKind
    {
        Enemy,      // 적 유닛/건물
        Ally,       // 아군 (자기 자신, 건물 포함)
        AllyUnit,   // 아군 유닛 (건물 제외)
        EmptyTile,  // 비어 있는 칸 (소환 등)
        Tile,       // 아무 바닥 칸 (범위 공격)
        Self,       // 시전자 자신 (즉시 발동)
        None,       // 대상 없음 (전체 효과, 카드 전용)
    }

    /// <summary>대상 칸을 기준으로 영향을 받는 범위.</summary>
    public enum AreaKind
    {
        Single,      // 대상 칸 1개
        Diamond,     // 대상 칸 기준 맨해튼 거리 AreaSize 이내
        Square,      // 대상 칸 기준 (2*AreaSize+1)^2 사각형
        Sides,       // 대상 칸 + 시전 방향 기준 양 옆 칸
        Pierce,      // 대상 칸 + 시전 방향으로 뒤쪽 AreaSize칸 관통
        AroundSelf,  // 시전자 주변 8방향 (AreaSize 거리)
        AllAllies,   // 맵 위 모든 아군
        AllEnemies,  // 맵 위 모든 적
    }

    /// <summary>범위 안에서 효과가 적용될 대상 (시전자 팀 기준).</summary>
    public enum Affects { Enemies, Allies, Self, All }

    public enum EffectKind { Damage, Heal, Dot, Stun, AtkBuff, Shield, GainAp, Summon, Knockback, Regen, Pull, PlaceTrap, Stealth, Gems, Cleanse, Oil }

    /// <summary>NPC 종류. None이면 일반 유닛.</summary>
    public enum NpcKind { None, Merchant, QuestGiver, Recruit, Pilgrim, Bandit, Shrine, DarkMerchant, Gambler, CursedAltar, Captive, Vault }
    public enum AnimKind { Attack, Special, Cast }
    /// <summary>유닛 태세. 일반이 아니면 이동/공격 불가. 태세 중 능력치 변화(피격/버프/회복)가 생기면 그 턴에는 바꿀 수 없다.</summary>
    public enum Stance { None, Guard, Rest, Ambush }

    public enum StatusKind { Dot, Stun, AtkBuff, Regen, Trial, Guard, Ambush, Stealth, Oil }

    public class EffectDef
    {
        public EffectDef Clone() => (EffectDef)MemberwiseClone();
        public EffectKind Kind;
        public int Amount;
        public int Duration;
        public bool AddAtk;          // 피해량에 시전자 공격력을 더함
        public Affects Affects;
        public string SummonId;
        public int Count = 1;
        public string Label;         // 도트 이름 (독, 화상)

        public static EffectDef Dmg(int bonus = 0, bool addAtk = true) =>
            new EffectDef { Kind = EffectKind.Damage, Amount = bonus, AddAtk = addAtk, Affects = Affects.Enemies };
        public static EffectDef Heal(int amount, Affects affects = Affects.Allies) =>
            new EffectDef { Kind = EffectKind.Heal, Amount = amount, Affects = affects };
        public static EffectDef Dot(int perTurn, int turns, string label) =>
            new EffectDef { Kind = EffectKind.Dot, Amount = perTurn, Duration = turns, Label = label, Affects = Affects.Enemies };
        public static EffectDef Stun(int turns) =>
            new EffectDef { Kind = EffectKind.Stun, Duration = turns, Affects = Affects.Enemies };
        public static EffectDef Buff(int atk, int turns) =>
            new EffectDef { Kind = EffectKind.AtkBuff, Amount = atk, Duration = turns, Affects = Affects.Allies };
        public static EffectDef Shield(int amount) =>
            new EffectDef { Kind = EffectKind.Shield, Amount = amount, Affects = Affects.Allies };
        public static EffectDef Ap(int amount) =>
            new EffectDef { Kind = EffectKind.GainAp, Amount = amount, Affects = Affects.Allies };
        public static EffectDef Summon(string unitId, int count = 1) =>
            new EffectDef { Kind = EffectKind.Summon, SummonId = unitId, Count = count, Affects = Affects.Allies };
        public static EffectDef Push(int tiles) =>
            new EffectDef { Kind = EffectKind.Knockback, Amount = tiles, Affects = Affects.Enemies };
        /// <summary>대상을 시전자 쪽으로 tiles칸 끌어당긴다.</summary>
        public static EffectDef Pull(int tiles) =>
            new EffectDef { Kind = EffectKind.Pull, Amount = tiles, Affects = Affects.Enemies };
        /// <summary>은신: 적에게 보이지 않고 다른 지상 유닛 사이를 빠져나갈 수 있다. 대신 스킬 AP +1, 이동 AP +1. 공격하거나 맞으면 풀린다.</summary>
        public static EffectDef Stealth(int turns) =>
            new EffectDef { Kind = EffectKind.Stealth, Duration = turns, Affects = Affects.Allies };
        /// <summary>정화: 해로운 상태(독 등 도트 · 기절 · 공격력 약화)를 모두 없앤다.</summary>
        public static EffectDef Cleanse() =>
            new EffectDef { Kind = EffectKind.Cleanse, Affects = Affects.Allies };
        public static EffectDef Regen(int perTurn, int turns) =>
            new EffectDef { Kind = EffectKind.Regen, Amount = perTurn, Duration = turns, Affects = Affects.Allies };
    }

    /// <summary>
    /// 유닛의 일반/특수 공격, 적의 스킬, 스킬 카드, 건물 자동 행동이 모두 이 정의를 공유한다.
    /// </summary>
    public class AbilityDef
    {
        public AbilityDef Clone() => (AbilityDef)MemberwiseClone();
        /// <summary>능력치 표가 만든 사본(MonsterTable: "stab#m.rogue.0")이면 원래 스킬 Id.</summary>
        public static string BaseId(string id) { int i = id == null ? -1 : id.IndexOf('#'); return i < 0 ? id : id.Substring(0, i); }
        public string Id;
        public string Name;
        public string Desc;
        public int ApCost = 2;
        public int MpCost;                    // 마나 소모 (MP가 없는 유닛은 MP 스킬을 쓸 수 없음)
        public int Range = 1;
        public int MinRange;                  // 이보다 가까우면 못 씀 (원거리 사격 2 = 바로 옆에선 못 쏘고 단검 찌르기로 대신)
        public TargetKind Target = TargetKind.Enemy;
        public AreaKind Area = AreaKind.Single;
        public int AreaSize = 1;
        public EffectDef[] Effects = new EffectDef[0];
        public AnimKind Anim = AnimKind.Attack;
        public string ProjectileVfx;          // 원거리면 발사체 이펙트 키 (null = 근접/즉시)
        public string ProjectileModel;        // 발사체 모델 키 (화살 등, 진행 방향을 향함). 없으면 이펙트 → 가는 막대
        public bool Projectile;               // 발사체 사용 여부
        public Color ProjectileColor = Color.white;
        public string ImpactVfx;
        public string CastVfx;                // 시전자에게서 대상 쪽으로 뿜는 이펙트 (화염 방사 등). 범위 끝을 향함
        public float CastVfxScale = 1f;
        public float ImpactScale = 1f;
        /// <summary>다층 던전: 1이면 바로 위/아래 층의 같은 자리에도 절반 효과 (메테오 같은 큰 범위 스킬).</summary>
        public int VerticalRange;
        public Element Element;               // 공격 속성 (불 · 얼음 · 번개 · 독)
        public bool Blunt;                    // 둔기 공격: 슬라임에게는 피해 1
        public string FromItem;               // 가방 아이템이 준 기술: 쓰면 그 아이템이 하나 사라진다
        public int MaxTargets;                // 범위 공격이 맞히는 최대 수 (0 = 범위 안 전부). 대상 칸에서 가까운 순

        public bool IsInstant => Target == TargetKind.Self || Target == TargetKind.None;
    }

    public class UnitDef
    {
        public string Id;
        public string Name;
        public string Desc;
        public int MaxHp;
        public int MaxMp;                 // 0이면 MP 없음
        public int Atk;
        public string[] Abilities = new string[0];

        // 건물
        public bool IsBuilding;
        public bool IsPortal;
        public int Income;
        public int AtkAura;
        public int HealAura;
        public int HealAuraRange = 2;
        public int AuraRange = 6;         // 공격력 오라(AtkAura)가 닿는 거리 (체비셰프)
        public string AutoAbility;
        public string UnlockTag;

        // 특수
        public string[] StartHands;       // 처음 손 칸 (왼손, 오른손): 기사 검 · 방패, 도적 단검, 궁수 활, 마법사 지팡이 … 빼거나 바꿔 낄 수 있다
        public string NativeWeapon;       // 고유 두 손 무기 ("두손 검", "활"): 손 두 칸을 차지하고 뺄 수 없다 → 횃불 · 손 장비 불가
        public bool TwoHanded => NativeWeapon != null;
        public bool TwoHandGear;          // 고유 두 손 무기를 내려놓고 양손 장비(도끼 · 망치 …)로 바꿔 들 수 있다 (전사 · 광전사 · 검객)
        public int AltAtkPct = 100;       // 보조 무기(한 손)로 바꾸면 공격력이 이 %로 (광전사 50)
        // 무기 전환: 기본 무기 ↔ 보조 무기. 기본이 두 손(NativeWeapon)이면 보조는 한 손, 기본이 한 손(MainWeapon)이면 보조는 두 손
        public string MainWeapon;         // 기본 한 손 무기 이름 (NativeWeapon이 없을 때, 표시용)
        public string AltWeapon;          // 보조 무기 이름 (null이면 전환 불가)
        public string AltAnimSet;         // 보조 무기일 때 애니메이션 세트 (null = 그대로)
        public string[] AltAbilities;     // 보조 무기일 때 기술 (null = 그대로)
        public bool CanSwitchWeapon => AltWeapon != null;
        public bool AltTwoHand => NativeWeapon == null;   // 기본이 한 손이면 보조는 두 손
        public string BaseWeapon => NativeWeapon ?? MainWeapon;
        // 무기 전환 메뉴용: 한 손 쪽 / 양 손 쪽 무기 이름과 기술
        public string OneHandName => NativeWeapon != null ? AltWeapon : MainWeapon;
        public string TwoHandName => NativeWeapon ?? AltWeapon;
        public string[] OneHandSkills => NativeWeapon != null ? AltAbilities ?? Abilities : Abilities;
        public string[] TwoHandSkills => NativeWeapon != null ? Abilities : AltAbilities ?? Abilities;
        public bool BackRow;              // 후위 (궁수 · 마법사 · 성직자처럼 뒤에 서는 유닛). 아니면 전위: 시작 손패를 나눌 때 쓴다
        public bool Flying;               // 공중 유닛: 낭떠러지 위를 날고, 지상 유닛과 같은 칸에 있을 수 있음. 함정 무시
        public bool Boss;                 // 보스: 밀쳐내기 면역, 상단 체력바 표시
        public bool ChargesPortal;        // 소환 제단으로 무조건 돌진하며 막는 벽을 부순다 (오크)
        public float AnimSpeed = 1f;       // 모델 애니메이션 재생 속도 배율 (빠르게 만들어진 동작은 0.5 등으로 늦춘다)
        public string Procedural;         // 모델 대신 코드로 만드는 외형 ("bat", "wisp", "barricade")
        public bool IsObstacle;           // 방해물 (임시 벽/상자): 중립, 길을 막고 공격으로 부술 수 있음
        public int DropGoldMax;           // 방해물: 플레이어가 부수면 0~이 값의 골드
        public bool LowObstacle;          // 낮은 방해물: 원거리 공격(사거리 2+)은 넘어서 쏠 수 있음
        public bool NeedsEmptyRoom;       // 건물: 몬스터가 없는 방 안에만 건설 (전초 기지)
        public bool UniqueBuilding;       // 건물: 맵에 하나만. 완전히 파괴되기 전까지 카드가 다시 손에 들어오지 않음 (금광, 영웅의 전당, 마법탑)

        // NPC / 특수 적
        public NpcKind Npc;               // NPC 종류 (중립 NPC는 대화, 도적은 적)
        public bool IsSpawner;            // 몬스터 둥지: 아군이 반경 안에 들어오면 몬스터를 낳음
        public bool IsWagon;              // 호위 마차: 아군 편이지만 조종할 수 없음
        public bool NoReward;             // 처치 보상 없음 (대치 추적자)
        public bool Unstoppable;          // 밀쳐내기/끌어당기기 면역
        public int StealGold;             // 공격이 맞으면 골드를 빼앗음 (도적)
        public int BountyGold;            // 처치 시 추가 골드
        public int DisarmChance = 45;     // 함정 해제 성공률 (%)
        public int PushCost = 2;          // 상자 밀기 AP (힘센 유닛 1, 보통 2, 0 = 밀 수 없음)
        public bool Pushable;             // 밀 수 있는 방해물 (상자)

        // 전투 능력치 (%) — 명중 - 회피 = 맞힐 확률 (최소 10%)
        public int Defense;               // 방어력: 공격 피해를 이만큼 줄인다 (최소 1 피해). 도트/함정은 무시
        public int Upkeep = -1;           // 유지비 (다운잼/턴). -1 = 카드 비용과 등급으로 자동 계산
        public bool RoomBoss;             // 룸 보스: 자기 방을 지키다가 방에 들어오거나 공격받으면 깨어난다
        public bool AreaBoss;             // 에어리어 보스: 넓은 범위를 감지하고 주변 적에게 공격력 오라
        public bool Fleer;                // 황금 고블린: 싸우지 않고 도망치다가 몇 턴 뒤 사라진다
        public int GemDrop;               // 처치 시 다운잼 (0 = 기본값)
        public int Accuracy = 90;         // 명중률
        public int Evasion = 5;           // 회피율
        public int CritChance = 5;        // 치명타 확률
        public int CritDamage = 150;      // 치명타 피해 배율 (%)
        public int StunChance;            // 공격이 맞으면 1턴 기절시킬 확률
        public int StunResist;            // 기절 저항 확률 (스킬/카드 기절 포함)

        // 시너지 태그 (Database.Synergies)
        public string[] Tags = new string[0];
        // 주사위: DiceCount 개의 DiceSides 면체를 굴린 합 (MaxAp > 0이면 그 값이 상한)
        public int DiceCount = 2;
        public int DiceSides = 4;
        public int MaxAp;

        // 태세 능력치 (유닛마다 다름)
        public int GuardReduce = 40;      // 방어: 받는 피해 감소 %
        public int GuardCounter;          // 방어: 근접 공격자에게 반격 피해
        public int RestHp = 2;            // 휴식: 턴 종료 시 체력 회복
        public int RestMp = 2;            // 휴식: 턴 종료 시 MP 회복
        public int AmbushDmg;             // 매복: 기습 추가 피해 (0이면 매복 불가)
        public bool CanAmbush => AmbushDmg > 0;

        public string DiceText => MaxAp > 0 && MaxAp < DiceCount * DiceSides ? $"{DiceCount}d{DiceSides} (최대 {MaxAp})" : $"{DiceCount}d{DiceSides}";
        public int SummonRadius;          // 건물: 주변 이 거리(체비셰프)까지 유닛 소환 가능
        public bool BuildNearUnits;       // 건물: 아군 유닛 옆이면 어디든 건설 가능 (전초 기지)

        // 외형
        public string Model;              // ArtCatalog 모델 키
        public string AnimSet;            // ArtCatalog 애니메이션 세트 키
        public string Vfx;                // 상시 이펙트 (건물 불꽃 등)
        public float Height = 1.1f;
        /// <summary>무거운 유닛: 끌어당기기에 끌려오지 않는다 (보스 · 밀림 면역 · 덩치 큰 놈 · 중무장).</summary>
        public bool Heavy => Boss || Unstoppable || Height >= 1.3f || MaxHp >= 15;
        public float Footprint = 0.8f;
        public Color Tint = Color.white;
        public PrimitiveType FallbackShape = PrimitiveType.Capsule;
        public Color FallbackColor = Color.gray;
    }

    public class CardDef
    {
        public string Id;
        public string Name;
        public CardType Type;
        public int Cost;
        public string Ref;           // 유닛/건물/스킬 Id
        public string RequiresTag;   // 유니크 카드: 해당 태그 건물이 있어야 등장
        public float Weight = 1f;
        /// <summary>캠프 덱 구성용 가치 (덱 전체 가치는 최소~최대 범위 안이어야 한다).</summary>
        public int Value;
        /// <summary>유닛 카드 등급 (0 = 일반). 등급 카드는 기본 카드의 복사본이고 BaseId가 원본을 가리킨다.</summary>
        public int Grade;
        public string BaseId;
        /// <summary>그림/덱 비교용 원본 Id.</summary>
        public string ArtId => BaseId ?? Id;

        public bool Unique => RequiresTag != null;
    }

    /// <summary>
    /// 카드 시너지. 이 태그를 가진 아군 유닛들이 서로 Database.SynergyRadius칸 이내로 모인 무리에 서로 다른 종류가 Need[i]종 이상이면 i단계가 켜진다.
    /// 보너스는 그 무리에 속한 유닛에게만 적용된다.
    /// </summary>
    public class SynergyDef
    {
        public string Id;
        public string Name;
        public Color Color = Color.white;
        public int[] Need = { 2 };
        public SynergyTier[] Tiers = new SynergyTier[0];
    }

    public class SynergyTier
    {
        public string Desc;
        public int Atk, Accuracy, Evasion, Crit, StunChance, StunResist;
        public int MpRegen;          // 턴 시작 MP 추가 회복
        public int HealAll;          // 턴 시작 시 모든 아군 유닛 체력 회복
    }

    public class Status
    {
        public StatusKind Kind;
        public int Amount;
        public int Turns;
        public string Label;
    }
}
