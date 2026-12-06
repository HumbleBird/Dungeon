using System.Collections.Generic;

namespace DungeonDice
{
    /// <summary>
    /// 게임이 사용하는 에셋 목록 (키 → 프로젝트 경로).
    /// 에디터의 ArtRegistryBuilder가 이 목록으로 Resources/DungeonDice/ArtRegistry.asset을 만든다.
    /// 에셋을 바꾸려면 경로만 수정하면 된다. 없는 에셋은 기본 도형으로 대체된다.
    /// </summary>
    public static class ArtCatalog
    {
        public enum Kind { Asset, Clip }

        public struct Item
        {
            public string Key;
            public string Path;
            public Kind Kind;
            public Item(string key, string path, Kind kind) { Key = key; Path = path; Kind = kind; }
        }

        const string Char = "Assets/Resources/Art/Pack/Character/";
        const string Env = "Assets/Resources/Art/Pack/Environment/";
        const string Anim = "Assets/Resources/Animation/Humonoid/";
        const string PP = "Assets/Plugins/Model/UnityTechnologies/ParticlePack/EffectExamples/";
        const string Fire = "Assets/Plugins/Model/Procedural fire/Prefabs/";

        public static readonly Item[] Items =
        {
            // 캐릭터 모델
            M("m_warrior", Char + "Player/Great Sword/Maria WProp J J Ong.fbx"),
            M("m_paladin", Char + "Player/Paladin/Paladin WProp J Nordstrom.fbx"),
            M("m_archer", Char + "Player/Archer/Erika Archer.fbx"),
            M("m_mage", Char + "Player/Magiction/Prefab/Magician_RIO.prefab"),
            M("m_priest", Char + "Player/Priest/Priest.fbx"),
            M("m_skeleton", Char + "Enemies/Skeleton Animations/Models/Skeleton.fbx"),
            M("m_ghoul", Char + "Enemies/Ghoul/guol.fbx"),
            M("m_zombie", Char + "Enemies/Parasite Zombi/Parasite L Starkie.fbx"),
            M("m_vampire", Char + "Enemies/Vampire_alucard/source/Vampire.fbx"),
            M("m_orc", Char + "Enemies/Zombi/Zombi.fbx"),

            // 함정
            M("m_spike", "Assets/Resources/Art/Pack/Trap/WoodenSpike/Wooden_Spike.prefab"),
            M("m_poison_trap", "Assets/Resources/Art/Pack/Trap/Poison_Floor/Poison_Trap.prefab"),

            // 건물 / 오브젝트
            M("m_altar", Env + "Structure/Altar_for_Diana/Altar_for_Diana.prefab"),
            M("m_wagon", "Assets/Resources/Art/Wagon.fbx"),
            M("m_angel", "Assets/Resources/Art/Pack/Building/Enemy/Angel/Angel.prefab"),
            M("m_heart", Env + "Structure/Heart_in_glass/Heart_in_glass.prefab"),
            M("m_statue", Env + "Structure/Santa_Muerte_statue/Santa_Muerte_statue.prefab"),
            M("m_chest", "Assets/Resources/Art/Pack/Interact Object/Chest/Chest.prefab"),
            M("m_torch", "Assets/Resources/Art/Pack/Environment/Prop/Torch/Torch.prefab"),
            M("m_box", "Assets/Resources/Art/Pack/Interact Object/wooden_box/wooden_box.prefab"),
            M("kit", Env + "Structure/Modular_Dungeon_Kit/Modular_Dungeon_Kit.prefab"),

            // 이펙트
            M("vfx_hit", PP + "Weapon Effects/Prefabs/FleshImpacts.prefab"),
            M("vfx_hit_metal", PP + "Weapon Effects/Prefabs/MetalImpacts.prefab"),
            M("vfx_dust", PP + "Fire & Explosion Effects/Prefabs/DustExplosion.prefab"),
            M("vfx_explosion", PP + "Fire & Explosion Effects/Prefabs/SmallExplosion.prefab"),
            M("vfx_big_explosion", PP + "Fire & Explosion Effects/Prefabs/BigExplosion.prefab"),
            M("vfx_fireball", PP + "Fire & Explosion Effects/Prefabs/FireBall.prefab"),
            M("vfx_poison", PP + "Smoke & Steam Effects/Prefabs/PoisonGas.prefab"),
            M("vfx_poison_small", PP + "Smoke & Steam Effects/Prefabs/PoisonGas.prefab"),
            M("vfx_lightning", PP + "Misc Effects/Prefabs/ElectricalSparks.prefab"),
            M("vfx_sparks", PP + "Misc Effects/Prefabs/SparksEffect.prefab"),
            M("vfx_summon", PP + "Fire & Explosion Effects/Prefabs/EnergyExplosion.prefab"),
            M("vfx_heal", Fire + "Magic fire pro green.prefab"),
            M("vfx_buff", Fire + "Magic fire pro yellow.prefab"),
            M("vfx_holy", Fire + "Magic fire pro yellow.prefab"),
            M("vfx_arcane", Fire + "Magic fire pro blue.prefab"),
            M("vfx_arcane_idle", Fire + "Magic fire pro blue.prefab"),
            M("vfx_curse", Fire + "Magic fire pro red.prefab"),
            M("vfx_fire_small", PP + "Fire & Explosion Effects/Prefabs/TinyFlames.prefab"),

            // 애니메이션 (휴머노이드: 모델 간 리타겟팅)
            C("Great Warior/Move/great sword idle.fbx"),
            C("Great Warior/Move/great sword walk front.fbx"),
            C("Great Warior/Battle/Attack/great sword attack 1.fbx"),
            C("Great Warior/Battle/Attack/great sword attack 2.fbx"),
            C("Great Warior/Battle/Attack/great sword attack 3.fbx"),
            C("Great Warior/React/great sword impact Damaged.fbx"),
            C("Great Warior/React/two handed sword death.fbx"),

            C("Warior(Paladin)/Move/sword and shield idle.fbx"),
            C("Warior(Paladin)/Move/sword and shield walk Front.fbx"),
            C("Warior(Paladin)/Battle/Attack/sword and shield attack 1.fbx"),
            C("Warior(Paladin)/React/sword and shield Shield Attack.fbx"),
            C("Warior(Paladin)/Battle/Attack/sword and shield attack Jump Spin.fbx"),
            C("Warior(Paladin)/React/sword and shield impact Damaged.fbx"),
            C("Warior(Paladin)/React/sword and shield death.fbx"),

            C("Archer/Move/standing idle 01.fbx"),
            C("Archer/Move/standing walk forward.fbx"),
            C("Archer/Battle/Attack/standing aim recoil.fbx"),
            C("Archer/Battle/Attack/standing aim overdraw.fbx"),
            C("Archer/Battle/Attack/standing draw arrow.fbx"),
            C("Archer/React/standing react small from front Damaged.fbx"),
            C("Archer/React/standing death forward 01.fbx"),

            C("Magician/Move/standing idle.fbx"),
            C("Magician/Move/Standing Walk Forward.fbx"),
            C("Magician/Battle/Attack/Standing 1H Magic Attack 01 Straight.fbx"),
            C("Magician/Battle/Attack/Standing 2H Magic Area Attack 01.fbx"),
            C("Magician/Battle/Attack/standing 1H cast spell 01.fbx"),
            C("Magician/React/Standing React Small From Front.fbx"),
            C("Magician/React/Standing React Death Forward.fbx"),
            C("Preist/Priest@Magic Heal.fbx"),

            C("Skeleton/Move/Skeleton@Idle01.fbx"),
            C("Skeleton/Move/Skeleton@Walk01.fbx"),
            C("Skeleton/Battle/Attack/Skeleton@Attack01.fbx"),
            C("Skeleton/React/Skeleton@Damage01.fbx"),
            C("Skeleton/React/Skeleton@Death01.fbx"),

            C("Zombi/Move/zombie idle.fbx"),
            C("Zombi/Move/walking.fbx"),
            C("Zombi/Battle/zombie attack.fbx"),
            C("Zombi/Battle/zombie attack 2.fbx"),
            C("Zombi/Battle/zombie attack 3.fbx"),
            C("Zombi/React/zombie reaction Damaged.fbx"),
            C("Zombi/React/Zombie Death.fbx"),

            C("Vampire/Move/Vampire Idle.fbx"),
            C("Vampire/Move/Vampire Walk.fbx"),
            C("Vampire/Battle/Attack/One Arm Scratch.fbx"),
            C("Vampire/Battle/Attack/Two Arm Scratch.fbx"),
            C("Vampire/Battle/Attack/Vampire Summon_Ghoul.fbx"),

            // 회피 / 치명타 피격 (휴머노이드라 모든 뼈대 모델에 공용)
            C(DodgeClip),
            C("Archer/React/standing react small from front Critical Damaged.fbx"),
            C("Great Warior/React/great sword impact Critical Damaged.fbx"),
            C("Warior(Paladin)/React/sword and shield impact Critical Damaged.fbx"),
            C("Magician/React/Standing React Critical Damaged From Front.fbx"),
            C("Zombi/React/zombie reaction Critical Damaged.fbx"),
        };

        const string DodgeClip = "Archer/Archive/standing dodge backward.fbx";

        /// <summary>추가 동작: 회피, 치명타 피격 (기절할 때도 치명타 피격 동작을 쓴다). 없으면 코드 동작/일반 피격으로 대체.</summary>
        public static readonly Dictionary<string, string[]> AnimExtras = new Dictionary<string, string[]>
        {
            ["a_greatsword"] = new[] { DodgeClip, "Great Warior/React/great sword impact Critical Damaged.fbx" },
            ["a_swordshield"] = new[] { DodgeClip, "Warior(Paladin)/React/sword and shield impact Critical Damaged.fbx" },
            ["a_archer"] = new[] { DodgeClip, "Archer/React/standing react small from front Critical Damaged.fbx" },
            ["a_mage"] = new[] { DodgeClip, "Magician/React/Standing React Critical Damaged From Front.fbx" },
            ["a_priest"] = new[] { DodgeClip, "Magician/React/Standing React Critical Damaged From Front.fbx" },
            ["a_skeleton"] = new[] { DodgeClip, "Archer/React/standing react small from front Critical Damaged.fbx" },
            ["a_zombie"] = new[] { DodgeClip, "Zombi/React/zombie reaction Critical Damaged.fbx" },
            ["a_vampire"] = new[] { DodgeClip, "Zombi/React/zombie reaction Critical Damaged.fbx" },
        };

        /// <summary>애니메이션 세트: Idle, Move, Attack, Special, Cast, Hit, Death 순서 (Anim 폴더 기준 상대 경로).</summary>
        public static readonly Dictionary<string, string[]> AnimSets = new Dictionary<string, string[]>
        {
            ["a_greatsword"] = new[]
            {
                "Great Warior/Move/great sword idle.fbx", "Great Warior/Move/great sword walk front.fbx",
                "Great Warior/Battle/Attack/great sword attack 1.fbx", "Great Warior/Battle/Attack/great sword attack 2.fbx",
                "Great Warior/Battle/Attack/great sword attack 3.fbx", "Great Warior/React/great sword impact Damaged.fbx",
                "Great Warior/React/two handed sword death.fbx",
            },
            ["a_swordshield"] = new[]
            {
                "Warior(Paladin)/Move/sword and shield idle.fbx", "Warior(Paladin)/Move/sword and shield walk Front.fbx",
                "Warior(Paladin)/Battle/Attack/sword and shield attack 1.fbx", "Warior(Paladin)/React/sword and shield Shield Attack.fbx",
                "Warior(Paladin)/Battle/Attack/sword and shield attack Jump Spin.fbx", "Warior(Paladin)/React/sword and shield impact Damaged.fbx",
                "Warior(Paladin)/React/sword and shield death.fbx",
            },
            ["a_archer"] = new[]
            {
                "Archer/Move/standing idle 01.fbx", "Archer/Move/standing walk forward.fbx",
                "Archer/Battle/Attack/standing aim recoil.fbx", "Archer/Battle/Attack/standing aim overdraw.fbx",
                "Archer/Battle/Attack/standing draw arrow.fbx", "Archer/React/standing react small from front Damaged.fbx",
                "Archer/React/standing death forward 01.fbx",
            },
            ["a_mage"] = new[]
            {
                "Magician/Move/standing idle.fbx", "Magician/Move/Standing Walk Forward.fbx",
                "Magician/Battle/Attack/Standing 1H Magic Attack 01 Straight.fbx", "Magician/Battle/Attack/Standing 2H Magic Area Attack 01.fbx",
                "Magician/Battle/Attack/standing 1H cast spell 01.fbx", "Magician/React/Standing React Small From Front.fbx",
                "Magician/React/Standing React Death Forward.fbx",
            },
            ["a_priest"] = new[]
            {
                "Magician/Move/standing idle.fbx", "Magician/Move/Standing Walk Forward.fbx",
                "Magician/Battle/Attack/Standing 1H Magic Attack 01 Straight.fbx", "Magician/Battle/Attack/Standing 2H Magic Area Attack 01.fbx",
                "Preist/Priest@Magic Heal.fbx", "Magician/React/Standing React Small From Front.fbx",
                "Magician/React/Standing React Death Forward.fbx",
            },
            ["a_skeleton"] = new[]
            {
                "Skeleton/Move/Skeleton@Idle01.fbx", "Skeleton/Move/Skeleton@Walk01.fbx",
                "Skeleton/Battle/Attack/Skeleton@Attack01.fbx", "Skeleton/Battle/Attack/Skeleton@Attack01.fbx",
                "Skeleton/Battle/Attack/Skeleton@Attack01.fbx", "Skeleton/React/Skeleton@Damage01.fbx",
                "Skeleton/React/Skeleton@Death01.fbx",
            },
            ["a_zombie"] = new[]
            {
                "Zombi/Move/zombie idle.fbx", "Zombi/Move/walking.fbx",
                "Zombi/Battle/zombie attack.fbx", "Zombi/Battle/zombie attack 2.fbx",
                "Zombi/Battle/zombie attack 3.fbx", "Zombi/React/zombie reaction Damaged.fbx",
                "Zombi/React/Zombie Death.fbx",
            },
            ["a_vampire"] = new[]
            {
                "Vampire/Move/Vampire Idle.fbx", "Vampire/Move/Vampire Walk.fbx",
                "Vampire/Battle/Attack/One Arm Scratch.fbx", "Vampire/Battle/Attack/Two Arm Scratch.fbx",
                "Vampire/Battle/Attack/Vampire Summon_Ghoul.fbx", "Zombi/React/zombie reaction Damaged.fbx",
                "Zombi/React/Zombie Death.fbx",
            },
        };

        static Item M(string key, string path) => new Item(key, path, Kind.Asset);
        static Item C(string rel) => new Item(rel, Anim + rel, Kind.Clip);
    }
}
