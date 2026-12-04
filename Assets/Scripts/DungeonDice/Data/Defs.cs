using UnityEngine;

namespace DungeonDice
{
    public enum Team { Player, Enemy }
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

    public enum EffectKind { Damage, Heal, Dot, Stun, AtkBuff, Shield, GainAp, Summon, Knockback, Regen }
    public enum AnimKind { Attack, Special, Cast }
    /// <summary>유닛 태세. 일반이 아니면 이동/공격 불가. 태세 중 능력치 변화(피격/버프/회복)가 생기면 그 턴에는 바꿀 수 없다.</summary>
    public enum Stance { None, Guard, Rest, Ambush }

    public enum StatusKind { Dot, Stun, AtkBuff, Regen, Trial, Guard, Ambush }

    public class EffectDef
    {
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
        public static EffectDef Regen(int perTurn, int turns) =>
            new EffectDef { Kind = EffectKind.Regen, Amount = perTurn, Duration = turns, Affects = Affects.Allies };
    }

    /// <summary>
    /// 유닛의 일반/특수 공격, 적의 스킬, 스킬 카드, 건물 자동 행동이 모두 이 정의를 공유한다.
    /// </summary>
    public class AbilityDef
    {
        public string Id;
        public string Name;
        public string Desc;
        public int ApCost = 2;
        public int MpCost;                    // 마나 소모 (MP가 없는 유닛은 MP 스킬을 쓸 수 없음)
        public int Range = 1;
        public TargetKind Target = TargetKind.Enemy;
        public AreaKind Area = AreaKind.Single;
        public int AreaSize = 1;
        public EffectDef[] Effects = new EffectDef[0];
        public AnimKind Anim = AnimKind.Attack;
        public string ProjectileVfx;          // 원거리면 발사체 이펙트 키 (null = 근접/즉시)
        public bool Projectile;               // 발사체 사용 여부
        public Color ProjectileColor = Color.white;
        public string ImpactVfx;
        public float ImpactScale = 1f;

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
        public string AutoAbility;
        public string UnlockTag;

        // 특수
        public bool Flying;               // 공중 유닛: 낭떠러지 위를 날고, 지상 유닛과 같은 칸에 있을 수 있음. 함정 무시
        public bool Boss;                 // 보스: 밀쳐내기 면역, 상단 체력바 표시
        public bool ChargesPortal;        // 소환 제단으로 무조건 돌진하며 막는 벽을 부순다 (오크)
        public string Procedural;         // 모델 대신 코드로 만드는 외형 ("bat", "wisp")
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

        public bool Unique => RequiresTag != null;
    }

    public class Status
    {
        public StatusKind Kind;
        public int Amount;
        public int Turns;
        public string Label;
    }
}
