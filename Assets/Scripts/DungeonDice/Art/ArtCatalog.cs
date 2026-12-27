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

        const string Env = "Assets/ArtLib/Pack/Environment/";
        const string Anim = "Assets/ArtLib/Animation/Humonoid/";
        const string PP = "Assets/Plugins/Model/UnityTechnologies/ParticlePack/EffectExamples/";
        const string Fire = "Assets/Plugins/Model/Procedural fire/Prefabs/";
        const string SF = "Assets/Plugins/Model/Sketchfab/";
        const string Varco = "Assets/VARCO3DImports/";
        const string BossSpiderG = Varco + "Boss Spider/BossSpider.glb";
        const string SpiderlingG = Varco + "Spiderling/Spiderling.glb";
        const string CentipedeG = Varco + "Boss Centipede/BossCentipede.glb";
        /// <summary>VARCO 3D 해골 몬스터 (휴머노이드 리그 + 동작 FBX). 에디터가 임포트 설정 · 무기 장착 프리팹을 만든다 (Editor/VarcoSkeletonSetup).</summary>
        const string Skel = Varco + "Skeletons/";
        const string SkSoldier = Skel + "Skeleton_Soldier/Skeleton_Soldier@";
        const string SkArcher = Skel + "Skeleton_Archer/Skeleton_Archer@";
        const string SkMage = Skel + "Skeleton_Mage/Skeleton_Mage@";
        const string SkWraith = Skel + "Wraith/Wraith@";
        const string SkKnight = Skel + "Bone_Knight/Bone_Knight@";
        const string SkLord = Skel + "Wraith_Lord/Wraith_Lord@";
        /// <summary>VARCO 3D 다른 케릭터 (같은 파이프라인, Editor/VarcoSkeletonSetup).</summary>
        const string Chr = Varco + "Characters/";
        const string VZombie = Chr + "Zombie/Zombie@";
        const string VGhoul = Chr + "Ghoul/Ghoul@";
        const string VMatron = Chr + "Ghoul_Matron/Ghoul_Matron@";
        const string VPlague = Chr + "Plague_Lord/Plague_Lord@";
        const string VBZombie = Chr + "Boss_Zombie/Boss_Zombie@";
        const string VGoblin = Chr + "Golden_Goblin/Golden_Goblin@";
        const string VKnight = Chr + "Knight/Knight@";
        const string VArcher = Chr + "Archer/Archer@";
        const string VPaladin = Chr + "Paladin/Paladin@";
        const string VQuest = Chr + "QuestGiver/QuestGiver@";
        const string VBandit = Chr + "Bandit/Bandit@";
        const string VBerserker = Chr + "Berserker/Berserker@";
        const string VRogue = Chr + "Rogue/Rogue@";
        const string VAssassin = Chr + "Shadow_Assassin/Shadow_Assassin@";
        const string VBanditBoss = Chr + "Bandit_Boss/Bandit_Boss@";
        const string VRonin = Chr + "Ronin/Ronin@";
        const string VNecro = Chr + "Necromancer/Necromancer@";
        const string VMerchant = Chr + "Merchant/Merchant@";
        const string VDarkMerchant = Chr + "Dark_Merchant/Dark_Merchant@";
        const string VPilgrim = Chr + "Pilgrim/Pilgrim@";
        /// <summary>무기 교체 (모든 휴머노이드 공용). VARCO "dungeon" 플로우. 두 손 무기만 넣기 · 뽑기 파일이 따로 있고 나머지는 한 동작을 앞뒤로 재생한다.</summary>
        const string SwapSheathe = Chr + "Common/Swap@Sheathe", SwapDraw = Chr + "Common/Swap@Draw", SwapSword = Chr + "Common/Swap@Sword",
            SwapBow = Chr + "Common/Swap@Bow", SwapStaff = Chr + "Common/Swap@Staff", SwapDagger = Chr + "Common/Swap@Dagger";
        /// <summary>RPG Animations Pack (DoubleL). 에디터가 Humanoid로 바꿔 임포트한다 (Editor/DoubleLAnimSetup).</summary>
        public const string DL = "Assets/Plugins/Animation_DoubleL/";
        const string Worm = SF + "Monsters/Worm Monster/scene.gltf";
        const string ZombieG = SF + "Monsters/Zombie/scene.gltf";
        const string Slime = SF + "Monsters/Slime/slime.glb";
        const string Bat = SF + "Monsters/Vampire Bat/source/bat.glb";

        public static readonly Item[] Items =
        {
            // 캐릭터 모델
            M("m_warrior", Chr + "Warrior/Warrior.prefab"),
            M("m_mage", Chr + "Mage/Mage.prefab"),
            M("m_priest", Chr + "Cleric/Cleric.prefab"),
            M("m_vampire", Chr + "Vampire_Lord/Vampire_Lord.prefab"),
            M("m_orc", Chr + "Orc_Warlord/Orc_Warlord.prefab"),
            M("m_worm", Worm),
            M("m_slime", Slime),
            M("m_slime_king", Chr + "Props/KingSlime.prefab"),
            M("m_bat", Bat),
            // VARCO 3D 생성 모델 (뼈대 없음 → 코드 애니메이션). 원래 -Z를 봐서 프리팹에서 180도 돌려 둠
            M("m_orc_chief", Varco + "Orch Clan Chief/OrcChief.prefab"),          // 도끼를 오른손에 쥐도록 옮긴 메시
            M("m_abyss_tracer", Varco + "Tracer of the Abyss/AbyssTracer.prefab"),
            M("m_nest", Varco + "Monster Nest/d2c8c894.prefab"),
            M("m_boss_spider", BossSpiderG),          // 독거미 여왕 (직접 리깅한 glb: Idle/Walk/Attack/Hit/Death)
            M("m_spiderling", SpiderlingG),
            M("m_boss_zombie", Chr + "Boss_Zombie/Boss_Zombie.prefab"),
            M("m_boss_centipede", CentipedeG),
            M("m_blessing_stone", Varco + "BlessingStone/BlessingStone.prefab"),   // 축복의 비석 (Editor/VarcoDungeonKit이 glb → 프리팹)
            // VARCO 납골당 던전 키트 (Editor/VarcoDungeonKit이 glb → LOD 메시 프리팹으로 만든다)
            M("ck_floor_a", Varco + "Dungeon Kit/Crypt_FloorA.prefab"),
            M("ck_floor_b", Varco + "Dungeon Kit/Crypt_FloorB.prefab"),
            M("ck_wall_a", Varco + "Dungeon Kit/Crypt_WallA.prefab"),
            M("ck_wall_b", Varco + "Dungeon Kit/Crypt_WallB.prefab"),
            M("ck_wall_c", Varco + "Dungeon Kit/Crypt_WallC.prefab"),
            M("ck_pillar", Varco + "Dungeon Kit/Crypt_Pillar.prefab"),
            M("ck_door", Varco + "Dungeon Kit/Crypt_Door.prefab"),
            // VARCO 3D 해골 군단 (리그 있음, 무기는 프리팹에서 손 뼈에 장착)
            M("m_skel_soldier", Skel + "Skeleton_Soldier/Skeleton_Soldier.prefab"),
            M("m_skel_archer", Skel + "Skeleton_Archer/Skeleton_Archer.prefab"),
            M("m_skel_mage", Skel + "Skeleton_Mage/Skeleton_Mage.prefab"),
            M("m_wraith", Skel + "Wraith/Wraith.prefab"),
            M("m_bone_knight", Skel + "Bone_Knight/Bone_Knight.prefab"),
            M("m_wraith_lord", Skel + "Wraith_Lord/Wraith_Lord.prefab"),
            // VARCO 3D 케릭터 (좀비 · 구울 · 영웅 · NPC): 리그 있음, 무기는 프리팜에서 손 뼈에 장착
            M("m_v_zombie", Chr + "Zombie/Zombie.prefab"),
            M("m_v_ghoul", Chr + "Ghoul/Ghoul.prefab"),
            M("m_v_ghoul_matron", Chr + "Ghoul_Matron/Ghoul_Matron.prefab"),
            M("m_v_plague_lord", Chr + "Plague_Lord/Plague_Lord.prefab"),
            M("m_v_golden_goblin", Chr + "Golden_Goblin/Golden_Goblin.prefab"),
            M("m_v_knight", Chr + "Knight/Knight.prefab"),
            M("m_v_archer", Chr + "Archer/Archer.prefab"),
            M("m_v_paladin", Chr + "Paladin/Paladin.prefab"),
            M("m_v_questgiver", Chr + "QuestGiver/QuestGiver.prefab"),
            M("m_v_bandit", Chr + "Bandit/Bandit.prefab"),
            M("m_v_crate", Chr + "Props/Crate.fbx"),
            M("m_v_berserker", Chr + "Berserker/Berserker.prefab"),
            M("m_v_rogue", Chr + "Rogue/Rogue.prefab"),
            M("m_v_shadow_assassin", Chr + "Shadow_Assassin/Shadow_Assassin.prefab"),
            M("m_v_bandit_boss", Chr + "Bandit_Boss/Bandit_Boss.prefab"),
            M("m_v_ronin", Chr + "Ronin/Ronin.prefab"),
            M("m_v_necromancer", Chr + "Necromancer/Necromancer.prefab"),
            M("m_v_merchant", Chr + "Merchant/Merchant.prefab"),
            M("m_v_dark_merchant", Chr + "Dark_Merchant/Dark_Merchant.prefab"),
            M("m_v_pilgrim", Chr + "Pilgrim/Pilgrim.prefab"),

            // 함정
            M("m_spike", "Assets/ArtLib/Pack/Trap/WoodenSpike/Wooden_Spike.prefab"),
            M("m_trap_spike_plate", Chr + "Props/Trap_SpikePlate.fbx"),   // VARCO 가시 함정 판 (구멍 9개)
            M("m_trap_spikes", Chr + "Props/Trap_Spikes.fbx"),             // VARCO 창살 (판 아래 숨었다가 솟음)
            M("m_fire_trap", Chr + "Props/Trap_FirePlate.fbx"),            // VARCO 불 함정 판
            M("m_lever", Chr + "Props/Lever.glb"),                          // VARCO 레버 (9k tri로 줄임)
            M("m_trapdoor", Chr + "Props/TrapDoor.glb"),                    // VARCO 함정문
            M("m_watchtower", Chr + "Props/WatchTower.glb"),                // VARCO 감시탑
            M("m_barricade", Chr + "Props/Barricade.glb"),                  // VARCO 엉성한 나무 벽
            // VARCO 아이템 모델 ("m_" + 아이템 id): 손에 든 장비 · 던진 것 · 쓴 소모품
            M("m_i_potion", Chr + "Props/Items/potion.glb"),
            M("m_i_mana", Chr + "Props/Items/mana.glb"),
            M("m_i_swift", Chr + "Props/Items/swift.glb"),
            M("m_i_bandage", Chr + "Props/Items/bandage.glb"),
            M("m_i_dagger", Chr + "Props/Items/dagger.glb"),
            M("m_i_sword", Chr + "Props/Items/sword.glb"),
            M("m_i_shield", Chr + "Props/Items/shield.glb"),
            M("m_i_axe", Chr + "Props/Items/axe.glb"),
            M("m_i_firebomb", Chr + "Props/Items/firebomb.glb"),
            M("m_i_oilbomb", Chr + "Props/Items/oilbomb.glb"),
            M("m_i_frostbomb", Chr + "Props/Items/frostbomb.glb"),
            M("m_i_shuriken", Chr + "Props/Items/shuriken.glb"),
            M("m_i_fire_arrow", Chr + "Props/Items/fire_arrow.glb"),
            M("m_i_poison_arrow", Chr + "Props/Items/poison_arrow.glb"),
            M("m_i_bastard", Chr + "Props/Items/bastard.glb"),
            M("m_i_mace", Chr + "Props/Items/mace.glb"),
            M("m_i_kn_sword", Chr + "Props/Items/kn_sword.glb"),
            M("m_i_kn_shield", Chr + "Props/Items/kn_shield.glb"),
            M("m_i_vamp_blade", Chr + "Props/Items/vamp_blade.glb"),
            M("m_i_venom_dagger", Chr + "Props/Items/venom_dagger.glb"),
            M("m_i_bow", Chr + "Weapons/Ranger_Bow.fbx"),
            M("m_i_warhammer", Chr + "Props/Items/warhammer.glb"),
            M("m_i_tower_shield", Chr + "Props/Items/tower_shield.glb"),
            M("m_i_lucky_charm", Chr + "Props/Items/lucky_charm.glb"),
            M("m_i_elixir", Chr + "Props/Items/elixir.glb"),
            M("m_i_fury", Chr + "Props/Items/fury.glb"),
            M("m_i_smoke", Chr + "Props/Items/smoke.glb"),
            M("m_i_ironskin", Chr + "Props/Items/ironskin.glb"),
            // 방 테마 (VARCO): 장식물 · 벽 · 바닥, 낭떠러지 가장자리
            M("m_theme_crypt", Chr + "Props/Theme_CryptProp.fbx"),
            M("m_theme_plague", Chr + "Props/Theme_PlagueProp.fbx"),
            M("m_theme_slime", Chr + "Props/Theme_SlimeProp.fbx"),
            M("m_theme_vampire", Chr + "Props/Theme_VampireProp.fbx"),
            M("m_tw_crypt", Chr + "Props/ThemeWall_Crypt.fbx"),
            M("m_tw_plague", Chr + "Props/ThemeWall_Plague.fbx"),
            M("m_tw_slime", Chr + "Props/ThemeWall_Slime.fbx"),
            M("m_tw_vampire", Chr + "Props/ThemeWall_Vampire.fbx"),
            M("m_tf_crypt", Chr + "Props/ThemeFloor_Crypt.fbx"),
            M("m_tf_plague", Chr + "Props/ThemeFloor_Plague.fbx"),
            M("m_tf_slime", Chr + "Props/ThemeFloor_Slime.fbx"),
            M("m_tf_vampire", Chr + "Props/ThemeFloor_Vampire.fbx"),
            M("m_cliff_edge", Chr + "Props/Cliff_Edge.fbx"),
            M("m_trap_poison", Chr + "Props/Trap_PoisonSwamp.fbx"),   // VARCO 독 늪
            M("m_torch", Chr + "Props/Torch.fbx"),                    // VARCO 손 횃불
            M("m_gold_mine", Chr + "Props/GoldMine.fbx"),             // VARCO 금광

            // 건물 / 오브젝트
            M("m_altar", Chr + "Props/Altar.fbx"),
            M("m_wagon", Chr + "Props/Wagon.fbx"),
            M("m_angel", "Assets/ArtLib/Pack/Building/Enemy/Angel/Angel.prefab"),
            M("m_heart", Env + "Structure/Heart_in_glass/Heart_in_glass.prefab"),
            M("m_statue", Env + "Structure/Santa_Muerte_statue/Santa_Muerte_statue.prefab"),
            M("m_chest", "Assets/ArtLib/Pack/Interact Object/Chest/Chest.prefab"),
            M("m_torch", "Assets/ArtLib/Pack/Environment/Prop/Torch/Torch.prefab"),
            M("kit", Env + "Structure/Modular_Dungeon_Kit/Modular_Dungeon_Kit.prefab"),
            M("m_gem", SF + "Props/DownJam/DownJam.glb"),
            M("m_torch_item", SF + "Props/Torch/torch.glb"),
            M("m_sword_1h", "Assets/Plugins/Model/Daniel Mistage/Stylized Fantasy Armory/Prefabs/Weapons and Shields/Swords/Sword.001.prefab"),   // 전사 무기 전환: 한 손 검
            M("m_sword_2h", "Assets/Plugins/Model/Daniel Mistage/Stylized Fantasy Armory/Prefabs/Weapons and Shields/Broadswords/Broadsword.001.prefab"),   // 기사 · 성기사 무기 전환: 두 손 검
            M("m_axe_2h", "Assets/Plugins/Model/Daniel Mistage/Stylized Fantasy Armory/Prefabs/Weapons and Shields/Axes/Axe2.001.prefab"),   // 도적 무기 전환: 양손 도끼
            M("m_arrow", "Assets/Plugins/Model/Floreswa/Prefabs/Arrow_Broadhead.prefab"),   // 궁수 화살 (발사체)
            M("m_interior", SF + "Props/Fantasy Interior/fantasy_interior_items.glb"),   // 방 장식 (Art.SpawnPart로 부분만)
            M("m_portal", SF + "Structures/Portal/Potal.glb"),
            M("m_stairs", SF + "Structures/Stairs/dungeon_stairs_type_2.glb"),

            // 이펙트
            M("vfx_dust", PP + "Fire & Explosion Effects/Prefabs/DustExplosion.prefab"),
            M("vfx_explosion", PP + "Fire & Explosion Effects/Prefabs/SmallExplosion.prefab"),
            M("vfx_big_explosion", PP + "Fire & Explosion Effects/Prefabs/BigExplosion.prefab"),
            M("vfx_fireball", PP + "Fire & Explosion Effects/Prefabs/FireBall.prefab"),
            M("vfx_poison", PP + "Smoke & Steam Effects/Prefabs/PoisonGas.prefab"),
            M("vfx_poison_small", PP + "Smoke & Steam Effects/Prefabs/PoisonGas.prefab"),
            M("vfx_lightning", PP + "Misc Effects/Prefabs/ElectricalSparks.prefab"),
            M("vfx_summon", PP + "Fire & Explosion Effects/Prefabs/EnergyExplosion.prefab"),
            M("vfx_buff", Fire + "Magic fire pro yellow.prefab"),
            M("vfx_holy", Fire + "Magic fire pro yellow.prefab"),
            M("vfx_arcane", Fire + "Magic fire pro blue.prefab"),
            M("vfx_arcane_idle", Fire + "Magic fire pro blue.prefab"),
            M("vfx_curse", Fire + "Magic fire pro red.prefab"),
            M("vfx_fire_small", PP + "Fire & Explosion Effects/Prefabs/TinyFlames.prefab"),
            M("vfx_flames", PP + "Fire & Explosion Effects/Prefabs/MediumFlames.prefab"),
            M("vfx_flamethrower", PP + "Fire & Explosion Effects/Prefabs/FlameThrower.prefab"),
            M("vfx_goop", PP + "Goop Effects/Prefabs/GoopSprayEffect.prefab"),
            M("vfx_stone", PP + "Weapon Effects/Prefabs/StoneImpacts.prefab"),
            M("vfx_sand", PP + "Weapon Effects/Prefabs/SandImpacts.prefab"),

            // glTF 몬스터 애니메이션 (제네릭: 그 모델 전용, "파일#클립 이름")
            G(Worm, "Idle"), G(Worm, "RUN"), G(Worm, "ATTACK"), G(Worm, "WOUND_1"), G(Worm, "DEATH"),
            G(ZombieG, "Idle"), G(ZombieG, "Walk_InPlace"), G(ZombieG, "Attack"), G(ZombieG, "FallingBack"),
            G(Slime, "Idle"), G(Slime, "Walk"), G(Slime, "Attack1"), G(Slime, "Attack2"), G(Slime, "Pulse"), G(Slime, "Damage"), G(Slime, "Death"),
            G(Bat, "ArmatureAction"),
            G(SpiderlingG, "Idle"), G(SpiderlingG, "Walk"), G(SpiderlingG, "Attack"), G(SpiderlingG, "Hit"), G(SpiderlingG, "Death"),
            G(CentipedeG, "Idle"), G(CentipedeG, "Walk"), G(CentipedeG, "Attack"), G(CentipedeG, "Hit"), G(CentipedeG, "Death"),
            G(BossSpiderG, "Idle"), G(BossSpiderG, "Walk"), G(BossSpiderG, "Attack"), G(BossSpiderG, "Hit"), G(BossSpiderG, "Death"),

            // VARCO 해골 군단 동작 (휴머노이드)
            V(SkSoldier + "Idle"), V(SkSoldier + "Walk"), V(SkSoldier + "Attack"), V(SkSoldier + "Hit"), V(SkSoldier + "Death"),
            V(SkArcher + "Idle"), V(SkArcher + "Walk"), V(SkArcher + "Shoot"), V(SkArcher + "Hit"), V(SkArcher + "Death"),
            V(SkMage + "Idle"), V(SkMage + "Walk"), V(SkMage + "Attack"), V(SkMage + "Cast"), V(SkMage + "Hit"), V(SkMage + "Death"),
            V(SkWraith + "Idle"), V(SkWraith + "Walk"), V(SkWraith + "Curse"), V(SkWraith + "SoulPull"), V(SkWraith + "Hit"), V(SkWraith + "Death"),
            V(SkKnight + "Idle"), V(SkKnight + "Walk"), V(SkKnight + "Attack"), V(SkKnight + "ShieldBash"), V(SkKnight + "Hit"), V(SkKnight + "Death"),
            // VARCO 케릭터 동작
            V(VZombie + "Idle"), V(VZombie + "Walk"), V(VZombie + "Attack"), V(VZombie + "Infect"), V(VZombie + "Hit"), V(VZombie + "Death"),
            V(VGhoul + "Idle"), V(VGhoul + "Walk"), V(VGhoul + "Attack"), V(VGhoul + "Hit"), V(VGhoul + "Death"),
            V(VMatron + "Idle"), V(VMatron + "Walk"), V(VMatron + "Attack"), V(VMatron + "Drain"), V(VMatron + "Summon"), V(VMatron + "Hit"), V(VMatron + "Death"),
            V(VPlague + "Idle"), V(VPlague + "Walk"), V(VPlague + "Attack"), V(VPlague + "Infect"), V(VPlague + "Hit"), V(VPlague + "Death"),
            V(VBZombie + "Idle"), V(VBZombie + "Walk"), V(VBZombie + "Attack"), V(VBZombie + "Smash"), V(VBZombie + "Hit"), V(VBZombie + "Death"),
            V(VGoblin + "Idle"), V(VGoblin + "Walk"), V(VGoblin + "Hit"), V(VGoblin + "Death"),
            V(VKnight + "Idle"), V(VKnight + "Walk"), V(VKnight + "Attack"), V(VKnight + "ShieldBash"), V(VKnight + "Hit"), V(VKnight + "Death"),
            V(VArcher + "Idle"), V(VArcher + "Walk"), V(VArcher + "Shoot"), V(VArcher + "Hit"), V(VArcher + "Death"),
            V(VPaladin + "Idle"), V(VPaladin + "Walk"), V(VPaladin + "Attack"), V(VPaladin + "ShieldBash"), V(VPaladin + "Holy"), V(VPaladin + "Hit"), V(VPaladin + "Death"),
            V(VQuest + "Idle"), V(VQuest + "Walk"), V(VQuest + "Hit"), V(VQuest + "Death"),
            V(VBandit + "Idle"), V(VBandit + "Walk"), V(VBandit + "Stab"), V(VBandit + "Shoot"), V(VBandit + "Hit"), V(VBandit + "Death"),
            V(VBerserker + "Idle"), V(VBerserker + "Walk"), V(VBerserker + "Attack"), V(VBerserker + "Whirlwind"), V(VBerserker + "Hit"), V(VBerserker + "Death"),
            V(VRogue + "Idle"), V(VRogue + "Walk"), V(VRogue + "Stab"), V(VRogue + "Slash"), V(VRogue + "Hit"), V(VRogue + "Death"),
            V(VAssassin + "Idle"), V(VAssassin + "Walk"), V(VAssassin + "Stab"), V(VAssassin + "Combo"), V(VAssassin + "Hit"), V(VAssassin + "Death"),
            V(VBanditBoss + "Idle"), V(VBanditBoss + "Walk"), V(VBanditBoss + "Attack"), V(VBanditBoss + "Smash"), V(VBanditBoss + "Hit"), V(VBanditBoss + "Death"),
            V(VRonin + "Idle"), V(VRonin + "Walk"), V(VRonin + "Attack"), V(VRonin + "Whirlwind"), V(VRonin + "Hit"), V(VRonin + "Death"),
            V(VNecro + "Idle"), V(VNecro + "Walk"), V(VNecro + "Cast"), V(VNecro + "Summon"), V(VNecro + "Hit"), V(VNecro + "Death"),
            V(VMerchant + "Idle"), V(VMerchant + "Walk"), V(VMerchant + "Hit"), V(VMerchant + "Death"),
            V(VDarkMerchant + "Idle"), V(VDarkMerchant + "Walk"), V(VDarkMerchant + "Hit"), V(VDarkMerchant + "Death"),
            V(VPilgrim + "Idle"), V(VPilgrim + "Walk"), V(VPilgrim + "Pray"), V(VPilgrim + "Hit"), V(VPilgrim + "Death"),
            V(SkLord + "Idle"), V(SkLord + "Walk"), V(SkLord + "Attack"), V(SkLord + "Magic"), V(SkLord + "Summon"), V(SkLord + "Hit"), V(SkLord + "Death"),

            V(SwapSheathe), V(SwapDraw), V(SwapSword), V(SwapBow), V(SwapStaff), V(SwapDagger),

            // DoubleL 스킬 동작 (AbilityAnims에서 스킬별로 연결)
            D(DlStab), D(DlPoison), D(DlHook), D(DlSlashA), D(DlSlashB), D(DlHolyBurst), D(DlBash),
            D(DlBowA), D(DlBowB), D(DlSmash), D(DlCrouch), D(DlJump), D(DlGuardHit),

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

            // 방어 · 경계 태세 (Stances)
            C(GuardShield), C(GuardGreat), C(GuardBow), C(GuardStaff), C(GuardDagger),
            C(AlertShield), C(AlertGreat), C(AlertBow), C(AlertStaff),
        };

        const string GuardShield = "Warior(Paladin)/Battle/Block/sword and shield block idle.fbx";
        const string GuardGreat = "Great Warior/Battle/Block/great sword blocking (3).fbx";
        const string GuardBow = "Archer/Order/standing block.fbx";
        const string GuardStaff = "Magician/Battle/Block/Standing Block Idle.fbx";
        const string GuardDagger = "Warior(Paladin)/Crouch/sword and shield crouch block idle.fbx";
        const string AlertShield = "Warior(Paladin)/Move/sword and shield idle (4).fbx";
        const string AlertGreat = "Great Warior/Move/great sword idle (2).fbx";
        const string AlertBow = "Archer/Move/standing idle 02 looking.fbx";
        const string AlertStaff = "Magician/Move/Standing Idle 03.fbx";

        /// <summary>든 무기별 태세 동작: 방어 (hold = 막은 채 멈춰 있을 지점, 음수면 반복 재생), 경계, 앉아 쉬는 자세.</summary>
        public static readonly Dictionary<GearKind, (string guard, float hold, string alert, RestPose rest)> Stances = new Dictionary<GearKind, (string, float, string, RestPose)>
        {
            [GearKind.Shield] = (GuardShield, -1f, AlertShield, RestPose.Blade),
            [GearKind.Great] = (GuardGreat, 0.05f, AlertGreat, RestPose.Blade),
            [GearKind.Bow] = (GuardBow, 0.5f, AlertBow, RestPose.Bow),
            [GearKind.Staff] = (GuardStaff, -1f, AlertStaff, RestPose.Staff),
            [GearKind.Holy] = (GuardStaff, -1f, AlertStaff, RestPose.Pray),
            [GearKind.Dagger] = (GuardDagger, -1f, DlKey(DlCrouch), RestPose.Crouch),
        };

        /// <summary>무기 종류별 넣기 · 뽑기 동작 (Back = 거꾸로 재생, Time = 초). 종류는 Unit.SwapKind.</summary>
        public static readonly Dictionary<WeaponCat, ((string Clip, bool Back, float Time) Sheathe, (string Clip, bool Back, float Time) Draw)> SwapMoves = new()
        {
            [WeaponCat.Blade] = ((SwapSword, false, 0.6f), (SwapSword, true, 0.6f)),          // 왼쪽 허리 칼집
            [WeaponCat.Greatsword] = ((SwapSheathe, false, 0.6f), (SwapDraw, false, 0.6f)),   // 어깨 너머 등
            [WeaponCat.Bow] = ((SwapBow, true, 0.6f), (SwapBow, false, 0.75f)),               // 화살통에서 화살을 꺼내 시위에 건다
            [WeaponCat.Staff] = ((SwapStaff, true, 0.75f), (SwapStaff, false, 1f)),           // 머리 위로 돌려 앞에 세운다
            [WeaponCat.Dagger] = ((SwapDagger, true, 0.4f), (SwapDagger, false, 0.5f)),       // 허리 뒤에서 낮게
        };

        const string DodgeClip = "Archer/Archive/standing dodge backward.fbx";

        const string DlStab = "One Hand Up/Attack_A/OneHand_Up_Attack_1_InPlace.fbx";
        const string DlSlashB = "One Hand Up/Attack_A/OneHand_Up_Attack_2_InPlace.fbx";
        const string DlSlashA = "One Hand Up/Attack_A/InPlace/OneHand_Up_Attack_A_1_InPlace.fbx";
        const string DlPoison = "One Hand Up/Attack_A/InPlace/OneHand_Up_Attack_A_2_InPlace.fbx";
        const string DlBash = "One Hand Up/Attack_B/InPlace/OneHand_Up_Attack_B_1_InPlace.fbx";
        const string DlHook = "One Hand Up/Attack_B/InPlace/OneHand_Up_Attack_B_2_InPlace.fbx";
        const string DlHolyBurst = "One Hand Up/Attack_B/InPlace/OneHand_Up_Attack_B_3_InPlace.fbx";
        const string DlBowA = "Bow/Attack A/Bow_Attack_A_1_All.fbx";
        const string DlBowB = "Bow/Attack B/Bow_Attack_B_1_All.fbx";
        const string DlSmash = "Enemy Attack/InPlace/Enemy_Attack_1_InPlace.fbx";
        const string DlCrouch = "One Hand Up/Movement/Crouch/Idle/Idle/OneHand_Up_Crouch_Idle_1.fbx";
        const string DlJump = "One Hand Up/Jump/InPlace/OneHand_Up_Jump_B_InPlace.fbx";
        const string DlGuardHit = "One Hand Up/Sheild/Hit/InPlace/OneHand_Up_Shield_Block_Hit_1_InPlace.fbx";

        /// <summary>활 쏘는 동작에서 시위를 다 당겼다가 놓는 순간 (클립 길이 비율, 두 손 사이 거리로 잰 값).</summary>
        public static readonly Dictionary<string, float> BowRelease = new Dictionary<string, float> { ["a_v_archer"] = 0.84f, ["a_skel_archer"] = 0.6f };

        /// <summary>DoubleL 클립 키 (= "DL/" + 상대 경로).</summary>
        public static string DlKey(string rel) => "DL/" + rel;

        /// <summary>
        /// 스킬별 동작 (DoubleL). 키 = "애니메이션 세트:스킬 Id" (그 세트를 쓰는 유닛만) 또는 "스킬 Id" (휴머노이드 유닛 모두).
        /// "세트:guard_hit" = 방어 태세에서 맞을 때 (방패 막기). 없으면 세트의 기본 동작 (Attack/Special/Cast).
        /// </summary>
        public static readonly Dictionary<string, string> AbilityAnims = new Dictionary<string, string>
        {
            // 검과 방패 (성기사 · 성기사단)
            ["a_swordshield:slash"] = DlSlashA,
            ["a_swordshield:holy_burst"] = DlHolyBurst,
            ["a_swordshield:guard_hit"] = DlGuardHit,
            // 해골 병사 · 해골 기사: 한손 베기 / 방패 강타
            ["a_skeleton:slash"] = DlSlashB,
            ["a_skeleton:shield_bash"] = DlBash,
            // VARCO 케릭터: 같은 종류 스킬이 둘인 경우 (값 = VARCO 동작 키, "Assets/"로 시작)
            ["a_v_paladin:shield_bash"] = VPaladin + "ShieldBash",
            ["a_v_bandit:stab"] = VBandit + "Stab",
            ["a_v_bandit:shoot"] = VBandit + "Shoot",
            // 단검류 VARCO 케릭터: 아래 공용 DoubleL 단검 동작 대신 자기 동작 (갈고리 · 함정 · 은신은 공용 그대로)
            ["a_v_rogue:stab"] = VRogue + "Stab",
            ["a_v_rogue:poison_blade"] = VRogue + "Slash",
            ["a_v_assassin:stab"] = VAssassin + "Stab",
            ["a_v_assassin:poison_blade"] = VAssassin + "Combo",
            ["a_v_bandit_boss:poison_blade"] = VBanditBoss + "Smash",
            ["a_v_rogue:shoot"] = VArcher + "Shoot",   // 활을 든 도적
            ["a_v_necro:curse_bolt"] = VNecro + "Cast",
            ["a_v_necro:raise_skeleton"] = VNecro + "Summon",
            // 활 (궁수 · 도적단 궁수)
            ["a_archer:shoot"] = DlBowA,
            ["a_archer:spread_shot"] = DlBowB,
            // 단검류 (도적 · 견습 · 그림자 암살자)
            ["stab"] = DlStab,
            ["poison_blade"] = DlPoison,
            ["hook"] = DlHook,
            ["set_trap"] = DlCrouch,
            ["vanish"] = DlJump,
            // 크게 내려찍기 (오크 족장 · 전쟁군주 · 추적자)
            ["orc_smash"] = DlSmash,
            ["abyss_smash"] = DlSmash,
        };

        /// <summary>주워 든 무기의 일반 공격 동작: (무기 종류, 양손 장비인가) → 동작 키. 직업 기본 무기는 쓰지 않는다 (세트의 자기 동작).</summary>
        public static readonly Dictionary<(WeaponCat cat, bool two), string> WeaponAnims = new Dictionary<(WeaponCat, bool), string>
        {
            [(WeaponCat.Blade, false)] = DlKey(DlSlashA),
            [(WeaponCat.Dagger, false)] = DlKey(DlStab),
            [(WeaponCat.Blunt, false)] = DlKey(DlSlashB),
            [(WeaponCat.Greatsword, true)] = "Great Warior/Battle/Attack/great sword attack 1.fbx",
            [(WeaponCat.Axe, true)] = "Great Warior/Battle/Attack/great sword attack 2.fbx",
            [(WeaponCat.Blunt, true)] = DlKey(DlSmash),
        };

        /// <summary>에디터가 Humanoid로 바꿔야 하는 DoubleL 파일 (상대 경로).</summary>
        public static IEnumerable<string> DoubleLFiles
        {
            get
            {
                var seen = new HashSet<string>();
                foreach (var kv in AbilityAnims) if (!kv.Value.StartsWith("Assets/") && seen.Add(kv.Value)) yield return kv.Value;
            }
        }

        /// <summary>추가 동작: 회피, 치명타 피격 (기절할 때도 치명타 피격 동작을 쓴다). 없으면 코드 동작/일반 피격으로 대체.</summary>
        public static readonly Dictionary<string, string[]> AnimExtras = new Dictionary<string, string[]>
        {
            ["a_greatsword"] = new[] { DodgeClip, "Great Warior/React/great sword impact Critical Damaged.fbx" },
            ["a_swordshield"] = new[] { DodgeClip, "Warior(Paladin)/React/sword and shield impact Critical Damaged.fbx" },
            ["a_archer"] = new[] { DodgeClip, "Archer/React/standing react small from front Critical Damaged.fbx" },
            ["a_mage"] = new[] { DodgeClip, "Magician/React/Standing React Critical Damaged From Front.fbx" },
            ["a_priest"] = new[] { DodgeClip, "Magician/React/Standing React Critical Damaged From Front.fbx" },
            ["a_skeleton"] = new[] { DodgeClip, "Archer/React/standing react small from front Critical Damaged.fbx" },
            ["a_skel_soldier"] = new[] { DodgeClip, SkSoldier + "Hit" },
            ["a_skel_archer"] = new[] { DodgeClip, SkArcher + "Hit" },
            ["a_skel_mage"] = new[] { DodgeClip, SkMage + "Hit" },
            ["a_wraith"] = new[] { DodgeClip, SkWraith + "Hit" },
            ["a_bone_knight"] = new[] { DodgeClip, SkKnight + "Hit" },
            ["a_wraith_lord"] = new[] { DodgeClip, SkLord + "Hit" },
            ["a_v_zombie"] = new[] { DodgeClip, VZombie + "Hit" },
            ["a_v_ghoul"] = new[] { DodgeClip, VGhoul + "Hit" },
            ["a_v_matron"] = new[] { DodgeClip, VMatron + "Hit" },
            ["a_v_plague"] = new[] { DodgeClip, VPlague + "Hit" },
            ["a_v_boss_zombie"] = new[] { DodgeClip, VBZombie + "Hit" },
            ["a_v_goblin"] = new[] { DodgeClip, VGoblin + "Hit" },
            ["a_v_knight"] = new[] { DodgeClip, VKnight + "Hit" },
            ["a_v_archer"] = new[] { DodgeClip, VArcher + "Hit" },
            ["a_v_paladin"] = new[] { DodgeClip, VPaladin + "Hit" },
            ["a_v_quest"] = new[] { DodgeClip, VQuest + "Hit" },
            ["a_v_bandit"] = new[] { DodgeClip, VBandit + "Hit" },
            ["a_v_berserker"] = new[] { DodgeClip, VBerserker + "Hit" },
            ["a_v_rogue"] = new[] { DodgeClip, VRogue + "Hit" },
            ["a_v_assassin"] = new[] { DodgeClip, VAssassin + "Hit" },
            ["a_v_bandit_boss"] = new[] { DodgeClip, VBanditBoss + "Hit" },
            ["a_v_ronin"] = new[] { DodgeClip, VRonin + "Hit" },
            ["a_v_necro"] = new[] { DodgeClip, VNecro + "Hit" },
            ["a_v_merchant"] = new[] { DodgeClip, VMerchant + "Hit" },
            ["a_v_dark_merchant"] = new[] { DodgeClip, VDarkMerchant + "Hit" },
            ["a_v_pilgrim"] = new[] { DodgeClip, VPilgrim + "Hit" },
            ["a_zombie"] = new[] { DodgeClip, "Zombi/React/zombie reaction Critical Damaged.fbx" },
            ["a_vampire"] = new[] { DodgeClip, "Zombi/React/zombie reaction Critical Damaged.fbx" },
        };

        /// <summary>애니메이션 세트: Idle, Move, Attack, Special, Cast, Hit, Death 순서 (Anim 폴더 기준 상대 경로, glTF는 "파일#클립"). null = 없음.</summary>
        public static readonly Dictionary<string, string[]> AnimSets = new Dictionary<string, string[]>
        {
            ["a_worm"] = new[] { Worm + "#Idle", Worm + "#RUN", Worm + "#ATTACK", Worm + "#ATTACK", Worm + "#ATTACK", Worm + "#WOUND_1", Worm + "#DEATH" },
            ["a_ghoul"] = new[]
            {
                ZombieG + "#Idle", ZombieG + "#Walk_InPlace", ZombieG + "#Attack", ZombieG + "#Attack",
                ZombieG + "#Attack", null, ZombieG + "#FallingBack",
            },
            ["a_slime"] = new[]
            {
                Slime + "#Idle", Slime + "#Walk", Slime + "#Attack1", Slime + "#Attack2",
                Slime + "#Pulse", Slime + "#Damage", Slime + "#Death",
            },
            ["a_spiderling"] = new[] { SpiderlingG + "#Idle", SpiderlingG + "#Walk", SpiderlingG + "#Attack", SpiderlingG + "#Attack", SpiderlingG + "#Attack", SpiderlingG + "#Hit", SpiderlingG + "#Death" },
            ["a_boss_centipede"] = new[] { CentipedeG + "#Idle", CentipedeG + "#Walk", CentipedeG + "#Attack", CentipedeG + "#Attack", CentipedeG + "#Attack", CentipedeG + "#Hit", CentipedeG + "#Death" },
            ["a_boss_spider"] = new[] { BossSpiderG + "#Idle", BossSpiderG + "#Walk", BossSpiderG + "#Attack", BossSpiderG + "#Attack", BossSpiderG + "#Attack", BossSpiderG + "#Hit", BossSpiderG + "#Death" },
            ["a_bat"] = new[] { Bat + "#ArmatureAction", Bat + "#ArmatureAction", null, null, null, null, null },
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
            // VARCO 해골 군단: 동작 파일 = "<몬스터>@<동작>.fbx"
            ["a_skel_soldier"] = new[] { SkSoldier + "Idle", SkSoldier + "Walk", SkSoldier + "Attack", SkSoldier + "Attack", SkSoldier + "Attack", SkSoldier + "Hit", SkSoldier + "Death" },
            ["a_skel_archer"] = new[] { SkArcher + "Idle", SkArcher + "Walk", SkArcher + "Shoot", SkArcher + "Shoot", SkArcher + "Shoot", SkArcher + "Hit", SkArcher + "Death" },
            ["a_skel_mage"] = new[] { SkMage + "Idle", SkMage + "Walk", SkMage + "Attack", SkMage + "Cast", SkMage + "Cast", SkMage + "Hit", SkMage + "Death" },
            ["a_wraith"] = new[] { SkWraith + "Idle", SkWraith + "Walk", SkWraith + "Curse", SkWraith + "SoulPull", SkWraith + "SoulPull", SkWraith + "Hit", SkWraith + "Death" },
            ["a_bone_knight"] = new[] { SkKnight + "Idle", SkKnight + "Walk", SkKnight + "Attack", SkKnight + "ShieldBash", SkKnight + "Attack", SkKnight + "Hit", SkKnight + "Death" },
            // 망령 군주: 기본 공격이 저주탄(투사체)이라 마법 동작, 영혼 끌기 = 소환 동작
            ["a_wraith_lord"] = new[] { SkLord + "Idle", SkLord + "Walk", SkLord + "Magic", SkLord + "Summon", SkLord + "Attack", SkLord + "Hit", SkLord + "Death" },
            // VARCO 케릭터 동작
            ["a_v_zombie"] = new[] { VZombie + "Idle", VZombie + "Walk", VZombie + "Attack", VZombie + "Infect", VZombie + "Infect", VZombie + "Hit", VZombie + "Death" },
            ["a_v_ghoul"] = new[] { VGhoul + "Idle", VGhoul + "Walk", VGhoul + "Attack", VGhoul + "Attack", VGhoul + "Attack", VGhoul + "Hit", VGhoul + "Death" },
            ["a_v_matron"] = new[] { VMatron + "Idle", VMatron + "Walk", VMatron + "Attack", VMatron + "Drain", VMatron + "Summon", VMatron + "Hit", VMatron + "Death" },
            ["a_v_plague"] = new[] { VPlague + "Idle", VPlague + "Walk", VPlague + "Attack", VPlague + "Infect", VPlague + "Infect", VPlague + "Hit", VPlague + "Death" },
            ["a_v_boss_zombie"] = new[] { VBZombie + "Idle", VBZombie + "Walk", VBZombie + "Attack", VBZombie + "Smash", VBZombie + "Smash", VBZombie + "Hit", VBZombie + "Death" },
            ["a_v_goblin"] = new[] { VGoblin + "Idle", VGoblin + "Walk", null, null, null, VGoblin + "Hit", VGoblin + "Death" },
            ["a_v_knight"] = new[] { VKnight + "Idle", VKnight + "Walk", VKnight + "Attack", VKnight + "ShieldBash", VKnight + "Attack", VKnight + "Hit", VKnight + "Death" },
            ["a_v_archer"] = new[] { VArcher + "Idle", VArcher + "Walk", VArcher + "Shoot", VArcher + "Shoot", VArcher + "Shoot", VArcher + "Hit", VArcher + "Death" },
            ["a_v_paladin"] = new[] { VPaladin + "Idle", VPaladin + "Walk", VPaladin + "Attack", VPaladin + "Holy", VPaladin + "Holy", VPaladin + "Hit", VPaladin + "Death" },
            ["a_v_quest"] = new[] { VQuest + "Idle", VQuest + "Walk", null, null, null, VQuest + "Hit", VQuest + "Death" },
            ["a_v_bandit"] = new[] { VBandit + "Idle", VBandit + "Walk", VBandit + "Stab", VBandit + "Shoot", VBandit + "Shoot", VBandit + "Hit", VBandit + "Death" },
            ["a_v_berserker"] = new[] { VBerserker + "Idle", VBerserker + "Walk", VBerserker + "Attack", VBerserker + "Whirlwind", VBerserker + "Whirlwind", VBerserker + "Hit", VBerserker + "Death" },
            ["a_v_rogue"] = new[] { VRogue + "Idle", VRogue + "Walk", VRogue + "Stab", VRogue + "Slash", VRogue + "Slash", VRogue + "Hit", VRogue + "Death" },
            ["a_v_assassin"] = new[] { VAssassin + "Idle", VAssassin + "Walk", VAssassin + "Stab", VAssassin + "Combo", VAssassin + "Combo", VAssassin + "Hit", VAssassin + "Death" },
            ["a_v_bandit_boss"] = new[] { VBanditBoss + "Idle", VBanditBoss + "Walk", VBanditBoss + "Attack", VBanditBoss + "Smash", VBanditBoss + "Smash", VBanditBoss + "Hit", VBanditBoss + "Death" },
            ["a_v_ronin"] = new[] { VRonin + "Idle", VRonin + "Walk", VRonin + "Attack", VRonin + "Whirlwind", VRonin + "Whirlwind", VRonin + "Hit", VRonin + "Death" },
            ["a_v_necro"] = new[] { VNecro + "Idle", VNecro + "Walk", VNecro + "Cast", VNecro + "Summon", VNecro + "Cast", VNecro + "Hit", VNecro + "Death" },
            ["a_v_merchant"] = new[] { VMerchant + "Idle", VMerchant + "Walk", null, null, null, VMerchant + "Hit", VMerchant + "Death" },
            ["a_v_dark_merchant"] = new[] { VDarkMerchant + "Idle", VDarkMerchant + "Walk", null, null, null, VDarkMerchant + "Hit", VDarkMerchant + "Death" },
            ["a_v_pilgrim"] = new[] { VPilgrim + "Idle", VPilgrim + "Walk", null, VPilgrim + "Pray", VPilgrim + "Pray", VPilgrim + "Hit", VPilgrim + "Death" },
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
        static Item D(string rel) => new Item(DlKey(rel), DL + rel, Kind.Clip);
        /// <summary>glTF 안의 클립: 키 = 경로 = "파일#클립 이름".</summary>
        static Item G(string file, string clip) => new Item(file + "#" + clip, file + "#" + clip, Kind.Clip);
        /// <summary>VARCO 동작 파일 (클립 하나): 키 = 확장자 뺀 전체 경로, 파일 = 키 + ".fbx".</summary>
        static Item V(string pathNoExt) => new Item(pathNoExt, pathNoExt + ".fbx", Kind.Clip);
        /// <summary>
        /// 아직 VARCO 동작을 못 만든 케릭터용: 키는 자기 동작 이름 그대로 두고, 파일만 해골 동작을 빌려 쓴다
        /// (모두 휴머노이드라 리타겟됨). 자기 동작 FBX가 들어오면 VF(...)를 V(키)로 바꾸기만 하면 된다.
        /// </summary>
        static Item VF(string pathNoExt, string fallbackNoExt) => new Item(pathNoExt, fallbackNoExt + ".fbx", Kind.Clip);
    }
}
