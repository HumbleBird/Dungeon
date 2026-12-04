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

        public const int StartGold = 4;
        public const int BaseIncome = 2;
        public const int CardsPerTurn = 2;
        public const int MaxBonusCardsPerTurn = 2;
        public const int MaxHand = 8;
        public const int TreasureGold = 5;

        // 상자
        public const int ChestGold = 3;           // 일반 상자: 골드 + 카드 1장
        public const int TrialTurns = 3;          // 저주 상자: 이 턴 수만큼 버티면 보상

        // 함정 (지상 유닛만 발동)
        public const int SpikeDamage = 3;
        public const int PoisonTrapDamage = 2, PoisonTrapTurns = 3;

        // 보스 오크
        // 태세 / 마나
        public const int MpRegen = 1;             // 매 턴 MP 자연 회복
        // 방어/휴식/매복 수치와 주사위는 유닛마다 다르다 → 아래 TuneUnits()

        public const int WallBreakAp = 2;         // 벽 1칸을 부수는 AP 비용
        public const int BossWakeKills = 10;      // 이만큼 적을 처치하면 보스가 깨어나 본진으로 진군
        public const int BossWakeTurn = 15;       // 이 턴이 되면 보스가 깨어남
        public const int BossEngageRange = 3;     // 깨어난 보스는 이 거리 안의 유닛과 먼저 싸운다

        // 시야 (칸)
        public const int SightUnit = 6, SightFlying = 7, SightBuilding = 3, SightPortal = 7;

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
        static readonly Color Arcane = new Color(0.55f, 0.5f, 1f);
        static readonly Color Holy = new Color(1f, 0.9f, 0.5f);
        static readonly Color Curse = new Color(0.7f, 0.3f, 0.9f);

        static Database()
        {
            // ── 스킬 ───────────────────────────────────────────
            // 일반 공격
            A(new AbilityDef { Id = "slash", Name = "베기", Desc = "인접한 적 1명에게 공격력만큼 피해", ApCost = 2, Range = 1,
                Effects = new[] { EffectDef.Dmg() } });
            A(new AbilityDef { Id = "stab", Name = "찌르기", Desc = "인접한 적에게 공격력만큼 피해 (AP 1)", ApCost = 1, Range = 1,
                Effects = new[] { EffectDef.Dmg() } });
            A(new AbilityDef { Id = "staff", Name = "지팡이", Desc = "인접한 적에게 공격력만큼 피해", ApCost = 2, Range = 1,
                Effects = new[] { EffectDef.Dmg() } });
            A(new AbilityDef { Id = "shoot", Name = "사격", Desc = "3칸 이내 적 1명에게 공격력만큼 피해", ApCost = 2, Range = 3,
                Effects = new[] { EffectDef.Dmg() }, Projectile = true, ProjectileColor = Arrow });
            A(new AbilityDef { Id = "magic_bolt", Name = "마력탄", Desc = "2칸 이내 적 1명에게 공격력만큼 피해", ApCost = 2, Range = 2,
                Effects = new[] { EffectDef.Dmg() }, Projectile = true, ProjectileColor = Arcane });
            A(new AbilityDef { Id = "curse_bolt", Name = "저주탄", Desc = "2칸 이내 적 1명에게 공격력만큼 피해", ApCost = 2, Range = 2,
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
            A(new AbilityDef { Id = "spread_shot", Name = "확산 사격", Desc = "대상과 그 양 옆의 적에게 공격력만큼 피해",
                ApCost = 4, Range = 3, Area = AreaKind.Sides, Anim = AnimKind.Special,
                Effects = new[] { EffectDef.Dmg() }, Projectile = true, ProjectileColor = Arrow });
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

            A(new AbilityDef { Id = "orc_smash", Name = "강타", Desc = "인접한 대상에게 공격력만큼 피해", ApCost = 2, Range = 1,
                Effects = new[] { EffectDef.Dmg() } });
            A(new AbilityDef { Id = "wind_blade", Name = "바람 칼날", Desc = "2칸 이내 적 1명에게 공격력만큼 피해", ApCost = 2, Range = 2,
                Effects = new[] { EffectDef.Dmg() }, Projectile = true, ProjectileColor = new Color(0.7f, 1f, 0.9f) });
            A(new AbilityDef { Id = "gust", Name = "돌풍", Desc = "공격력만큼 피해 + 2칸 밀쳐냄 (낭떠러지로 밀면 추락)",
                ApCost = 3, MpCost = 2, Range = 2, Anim = AnimKind.Special,
                Effects = new[] { EffectDef.Dmg(), EffectDef.Push(2) }, Projectile = true, ProjectileColor = new Color(0.7f, 1f, 0.9f), ImpactVfx = "vfx_dust" });

            // 건물 자동 행동
            A(new AbilityDef { Id = "tower_shot", Name = "감시탑 사격", Desc = "3칸 이내 적에게 2 피해", ApCost = 0, Range = 3,
                Effects = new[] { EffectDef.Dmg(2, false) }, Projectile = true, ProjectileColor = Arrow });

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
            A(new AbilityDef { Id = "card_timewarp", Name = "시간 왜곡", Desc = "모든 아군 유닛의 AP +2",
                Target = TargetKind.None, Area = AreaKind.AllAllies,
                Effects = new[] { EffectDef.Ap(2) }, ImpactVfx = "vfx_arcane" });

            // ── 유닛 ───────────────────────────────────────────
            U(new UnitDef { Id = "warrior", Name = "전사", Desc = "균형 잡힌 근접 전투원", MaxHp = 11, Atk = 3,
                Abilities = new[] { "slash", "whirlwind" }, Model = "m_warrior", AnimSet = "a_greatsword",
                FallbackColor = new Color(0.8f, 0.28f, 0.22f) });
            U(new UnitDef { Id = "berserker", Name = "광전사", Desc = "주사위 1d12 — 한 방을 노리는 도박", MaxHp = 9, Atk = 3,
                Abilities = new[] { "slash", "whirlwind" }, Model = "m_warrior", AnimSet = "a_greatsword",
                Tint = new Color(1f, 0.55f, 0.45f), FallbackColor = new Color(0.9f, 0.2f, 0.15f) });
            U(new UnitDef { Id = "knight", Name = "기사", Desc = "단단한 방패. 적을 기절시킨다", MaxHp = 15, Atk = 2,
                Abilities = new[] { "slash", "shield_bash" }, Model = "m_paladin", AnimSet = "a_swordshield",
                FallbackShape = PrimitiveType.Cylinder, FallbackColor = new Color(0.68f, 0.7f, 0.78f) });
            U(new UnitDef { Id = "archer", Name = "궁수", Desc = "원거리 사격, 확산 사격", MaxHp = 7, Atk = 2,
                Abilities = new[] { "shoot", "spread_shot" }, Model = "m_archer", AnimSet = "a_archer",
                FallbackColor = new Color(0.25f, 0.62f, 0.3f) });
            U(new UnitDef { Id = "mage", Name = "마법사", Desc = "강력한 범위 마법, 허약함", MaxHp = 6, MaxMp = 6, Atk = 3,
                Abilities = new[] { "magic_bolt", "fireball" }, Model = "m_mage", AnimSet = "a_mage",
                FallbackColor = new Color(0.45f, 0.3f, 0.85f) });
            U(new UnitDef { Id = "rogue", Name = "도적", Desc = "싼 공격과 독. 매복 가능", MaxHp = 8, Atk = 2,
                Abilities = new[] { "stab", "poison_blade" }, Model = "m_warrior", AnimSet = "a_greatsword",
                Tint = new Color(0.55f, 0.45f, 0.7f), Height = 1.0f, FallbackColor = new Color(0.22f, 0.22f, 0.28f) });
            U(new UnitDef { Id = "cleric", Name = "성직자", Desc = "치유와 축복", MaxHp = 8, MaxMp = 6, Atk = 1,
                Abilities = new[] { "staff", "heal", "bless" }, Model = "m_priest", AnimSet = "a_priest",
                FallbackColor = new Color(0.95f, 0.92f, 0.75f) });
            U(new UnitDef { Id = "necromancer", Name = "강령술사", Desc = "해골 병사를 일으킨다", MaxHp = 7, MaxMp = 6, Atk = 2,
                Abilities = new[] { "curse_bolt", "raise_skeleton" }, Model = "m_priest", AnimSet = "a_mage",
                Tint = new Color(0.6f, 0.45f, 0.95f), FallbackColor = new Color(0.4f, 0.2f, 0.5f) });
            U(new UnitDef { Id = "paladin", Name = "성기사", Desc = "적을 치고 아군을 치유하는 영웅", MaxHp = 16, MaxMp = 4, Atk = 3,
                Abilities = new[] { "slash", "holy_burst", "shield_bash" }, Model = "m_paladin", AnimSet = "a_swordshield",
                Tint = new Color(1f, 0.92f, 0.65f), Height = 1.25f, FallbackColor = new Color(1f, 0.85f, 0.4f) });
            U(new UnitDef { Id = "wisp", Name = "바람 정령", Desc = "공중 유닛. 낭떠러지 위를 날고 함정을 무시한다", MaxHp = 6, MaxMp = 4, Atk = 2,
                Abilities = new[] { "wind_blade", "gust" }, Procedural = "wisp", Flying = true, Height = 0.6f,
                FallbackShape = PrimitiveType.Sphere, FallbackColor = new Color(0.5f, 0.95f, 1f) });
            U(new UnitDef { Id = "skeleton", Name = "해골 병사", Desc = "소환된 해골", MaxHp = 5, Atk = 2,
                Abilities = new[] { "slash" }, Model = "m_skeleton", AnimSet = "a_skeleton",
                FallbackColor = new Color(0.85f, 0.85f, 0.78f) });

            // 적
            U(new UnitDef { Id = "ghoul", Name = "구울", MaxHp = 5, Atk = 1, Abilities = new[] { "bite" },
                Model = "m_ghoul", AnimSet = "a_zombie", Height = 0.95f, FallbackShape = PrimitiveType.Sphere,
                FallbackColor = new Color(0.4f, 0.55f, 0.35f) });
            U(new UnitDef { Id = "zombie", Name = "좀비", MaxHp = 8, Atk = 2, Abilities = new[] { "bite", "infect" },
                Model = "m_zombie", AnimSet = "a_zombie", FallbackColor = new Color(0.45f, 0.5f, 0.3f) });
            U(new UnitDef { Id = "skel_archer", Name = "해골 궁수", MaxHp = 5, Atk = 2, Abilities = new[] { "shoot", "spread_shot" },
                Model = "m_skeleton", AnimSet = "a_skeleton", Tint = new Color(0.75f, 0.85f, 1f),
                FallbackColor = new Color(0.82f, 0.82f, 0.9f) });
            U(new UnitDef { Id = "vampire", Name = "뱀파이어 군주", MaxHp = 20, MaxMp = 6, Atk = 3,
                Abilities = new[] { "bite", "drain", "summon_ghoul" }, Model = "m_vampire", AnimSet = "a_vampire",
                Height = 1.35f, FallbackShape = PrimitiveType.Cube, FallbackColor = new Color(0.5f, 0.15f, 0.2f) });

            U(new UnitDef { Id = "bat", Name = "흡혈 박쥐", Desc = "공중 유닛", MaxHp = 4, Atk = 1, Abilities = new[] { "bite", "drain" },
                Procedural = "bat", Flying = true, Height = 0.5f, FallbackShape = PrimitiveType.Sphere,
                FallbackColor = new Color(0.3f, 0.15f, 0.3f) });
            U(new UnitDef { Id = "wraith", Name = "망령", Desc = "공중 유닛", MaxHp = 7, Atk = 2, Abilities = new[] { "curse_bolt" },
                Model = "m_skeleton", AnimSet = "a_skeleton", Tint = new Color(0.55f, 0.75f, 1f), Flying = true, Height = 0.95f,
                FallbackColor = new Color(0.6f, 0.7f, 0.95f) });
            U(new UnitDef { Id = "orc", Name = "오크 족장", Desc = "보스. 소환 제단으로 돌진하며 가로막는 벽을 부순다",
                MaxHp = 30, Atk = 4, Abilities = new[] { "orc_smash" }, Boss = true, ChargesPortal = true,
                Model = "m_orc", AnimSet = "a_zombie", Tint = new Color(0.55f, 0.85f, 0.45f), Height = 1.75f, Footprint = 1.0f,
                FallbackShape = PrimitiveType.Cube, FallbackColor = new Color(0.35f, 0.55f, 0.25f) });

            // 건물
            U(new UnitDef { Id = "portal", Name = "소환 제단 (본진)", Desc = "파괴되면 패배. 주변에 유닛을 소환할 수 있다",
                MaxHp = 20, IsBuilding = true, IsPortal = true, Model = "m_altar", Height = 1.1f, Footprint = 0.95f,
                FallbackShape = PrimitiveType.Cylinder, FallbackColor = new Color(0.3f, 0.45f, 0.9f) });
            U(new UnitDef { Id = "mine", Name = "금광", Desc = "매 턴 골드 +2", MaxHp = 8, IsBuilding = true, Income = 2,
                Model = "m_wagon", Height = 0.8f, Footprint = 0.95f, FallbackShape = PrimitiveType.Cube,
                FallbackColor = new Color(0.85f, 0.7f, 0.2f) });
            U(new UnitDef { Id = "forge", Name = "대장간", Desc = "모든 아군 유닛 공격력 +1", MaxHp = 10, IsBuilding = true, AtkAura = 1,
                Model = "kit:Braiser", Vfx = "vfx_fire_small", Height = 0.9f, Footprint = 0.8f,
                FallbackShape = PrimitiveType.Cube, FallbackColor = new Color(0.6f, 0.3f, 0.15f) });
            U(new UnitDef { Id = "sanctuary", Name = "성소", Desc = "매 턴 2칸 내 아군 체력 2 회복", MaxHp = 8, IsBuilding = true,
                HealAura = 2, HealAuraRange = 2, Model = "m_angel", Height = 1.3f, Footprint = 0.85f,
                FallbackShape = PrimitiveType.Cylinder, FallbackColor = new Color(0.9f, 0.95f, 1f) });
            U(new UnitDef { Id = "tower", Name = "감시탑", Desc = "매 턴 3칸 내 적에게 2 피해", MaxHp = 10, IsBuilding = true,
                AutoAbility = "tower_shot", Model = "kit:Pillar", Height = 1.5f, Footprint = 0.7f,
                FallbackShape = PrimitiveType.Cylinder, FallbackColor = new Color(0.5f, 0.45f, 0.4f) });
            U(new UnitDef { Id = "arcane", Name = "마법탑", Desc = "유니크 스킬 카드(메테오, 시간 왜곡) 등장", MaxHp = 8,
                IsBuilding = true, UnlockTag = "arcane", Model = "m_heart", Vfx = "vfx_arcane_idle", Height = 1.2f, Footprint = 0.8f,
                FallbackShape = PrimitiveType.Cylinder, FallbackColor = new Color(0.5f, 0.4f, 1f) });
            U(new UnitDef { Id = "outpost", Name = "전초 기지", Desc = "주변 1칸에 유닛 소환 가능. 아군 유닛 옆이면 어디든 건설", MaxHp = 10,
                IsBuilding = true, SummonRadius = 1, BuildNearUnits = true, Model = "m_altar", Tint = new Color(0.55f, 0.85f, 0.75f),
                Height = 0.8f, Footprint = 0.75f, FallbackShape = PrimitiveType.Cylinder, FallbackColor = new Color(0.3f, 0.7f, 0.6f) });
            U(new UnitDef { Id = "hall", Name = "영웅의 전당", Desc = "유니크 유닛 카드(성기사, 강령술사) 등장", MaxHp = 12,
                IsBuilding = true, UnlockTag = "hall", Model = "m_statue", Height = 1.4f, Footprint = 0.85f,
                FallbackShape = PrimitiveType.Cube, FallbackColor = new Color(0.9f, 0.8f, 0.5f) });

            // ── 카드 ───────────────────────────────────────────
            TuneUnits();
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
        }

        static void A(AbilityDef a) => Abilities[a.Id] = a;
        static void U(UnitDef u) => Units[u.Id] = u;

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
            T("archer",       2, 4, 0,      30, 0,   2, 0,   2);
            T("mage",         1, 8, 0,      20, 0,   1, 6,   0);   // 휴식하면 MP 가득
            T("rogue",        4, 2, 0,      30, 0,   2, 0,   3);   // 4~8 안정적, 매복 특화
            T("cleric",       2, 4, 6,      40, 0,   3, 4,   0);
            T("necromancer",  1, 10, 0,     30, 0,   1, 6,   0);
            T("paladin",      2, 6, 10,     60, 2,   3, 2,   0);
            T("wisp",         3, 3, 0,      30, 0,   1, 4,   0);
            T("skeleton",     2, 4, 0,      40, 0,   1, 0,   0);
            T("ghoul",        2, 3, 0,      20, 0,   2, 0,   2);
            T("zombie",       1, 6, 0,      40, 0,   2, 0,   0);
            T("skel_archer",  2, 4, 0,      30, 0,   1, 0,   2);
            T("vampire",      2, 6, 9,      40, 1,   3, 6,   3);
            T("bat",          3, 2, 0,      10, 0,   2, 0,   1);
            T("wraith",       2, 4, 0,      30, 0,   1, 2,   2);
            T("orc",          2, 4, 0,      0,  0,   0, 0,   0);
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
            Cards[id] = new CardDef { Id = id, Name = name, Type = type, Cost = cost, Ref = refId, RequiresTag = requires, Weight = weight };
        }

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
                    return $"HP {u.MaxHp} · 공격 {u.Atk}{(u.Flying ? " · 공중" : "")}\n특수: {sp}";
                }
                case CardType.Building: return Units[c.Ref].Desc;
                default: return Abilities[c.Ref].Desc;
            }
        }
    }
}
