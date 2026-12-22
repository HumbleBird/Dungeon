using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DungeonDice
{
    /// <summary>
    /// 씬 전환에도 유지되는 BGM/효과음 재생기. 볼륨(마스터/BGM/효과음)은 PlayerPrefs에 저장된다.
    /// 사용: AudioManager.PlayBgm(Sounds.DungeonBgm), AudioManager.Sfx(Sounds.CardDraw)
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        const float CrossFade = 1.2f;
        const float SfxPitch = 0.8f, SfxLowPass = 4500f;
        const string KeyMaster = "vol_master", KeyBgm = "vol_bgm", KeySfx = "vol_sfx";

        static AudioManager inst;
        static readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();

        AudioSource[] bgm;           // 크로스페이드용 2개
        int active;
        float[] fade = { 0f, 0f };    // 크로스페이드 목표 (1 = 재생, 0 = 사라짐)
        float[] level = { 0f, 0f };   // 지금 크로스페이드 정도. 음량 설정과 따로 둬서 슬라이더가 바로 먹는다
        AudioSource sfx;

        string[] playlist;
        int track;

        public static float MasterVolume
        {
            get => PlayerPrefs.GetFloat(KeyMaster, 0.8f);
            set { PlayerPrefs.SetFloat(KeyMaster, Mathf.Clamp01(value)); AudioListener.volume = MasterVolume; }
        }

        public static float BgmVolume
        {
            get => PlayerPrefs.GetFloat(KeyBgm, 0.6f);
            set => PlayerPrefs.SetFloat(KeyBgm, Mathf.Clamp01(value));
        }

        public static float SfxVolume
        {
            get => PlayerPrefs.GetFloat(KeySfx, 0.8f);
            set => PlayerPrefs.SetFloat(KeySfx, Mathf.Clamp01(value));
        }

        static AudioManager I
        {
            get
            {
                if (inst != null) return inst;
                var go = new GameObject("AudioManager");
                DontDestroyOnLoad(go);
                inst = go.AddComponent<AudioManager>();
                return inst;
            }
        }

        void Awake()
        {
            bgm = new[] { NewSource(), NewSource() };
            // 효과음: 다크 소울처럼 묵직하게 — 음높이를 낮추고(SfxPitch) 고음을 깎는다(SfxLowPass). BGM과 필터가 섞이지 않게 자식 오브젝트에 둔다
            var sg = new GameObject("Sfx"); sg.transform.SetParent(transform, false);
            sfx = sg.AddComponent<AudioSource>(); sfx.playOnAwake = false; sfx.spatialBlend = 0f; sfx.pitch = SfxPitch;
            sg.AddComponent<AudioLowPassFilter>().cutoffFrequency = SfxLowPass;
            AudioListener.volume = MasterVolume;
            SceneManager.sceneLoaded += OnSceneLoaded;
            EnsureListener();
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (inst == this) inst = null;
        }

        AudioSource NewSource()
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            return s;
        }

        void OnSceneLoaded(Scene s, LoadSceneMode m) => EnsureListener();

        /// <summary>씬에 AudioListener가 없으면 소리가 안 나므로 자신에게 붙인다.</summary>
        void EnsureListener()
        {
            var own = GetComponent<AudioListener>();
            var any = FindObjectsByType<AudioListener>();
            bool other = false;
            foreach (var l in any) if (l != own && l.enabled) { other = true; break; }
            if (!other && own == null) gameObject.AddComponent<AudioListener>();
            else if (other && own != null) Destroy(own);
        }

        public static AudioClip Clip(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (cache.TryGetValue(path, out var c)) return c;
            c = Resources.Load<AudioClip>(path);
            if (c == null) Debug.LogWarning($"[Audio] 클립을 찾을 수 없음: Resources/{path}");
            cache[path] = c;
            return c;
        }

        // ── BGM ───────────────────────────────────────────
        /// <summary>BGM 재생. 여러 곡을 주면 순서대로 이어서 재생(반복)한다. 이미 같은 목록이면 무시. 빈 목록이면 멈춘다.</summary>
        public static void PlayBgm(params string[] tracks)
        {
            if (tracks == null || tracks.Length == 0) { StopBgm(); return; }
            var m = I;
            if (m.playlist != null && string.Join("|", m.playlist) == string.Join("|", tracks)) return;
            m.playlist = tracks;
            m.track = 0;
            m.StartTrack();
        }

        public static void StopBgm()
        {
            if (inst == null) return;
            inst.playlist = null;
            inst.fade[0] = inst.fade[1] = 0f;
        }

        void StartTrack()
        {
            var clip = Clip(playlist[track]);
            if (clip == null) return;
            active = 1 - active;
            var s = bgm[active];
            s.clip = clip;
            s.loop = playlist.Length == 1;
            level[active] = 0f;
            s.volume = 0f;
            s.Play();
            fade[active] = 1f;
            fade[1 - active] = 0f;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime / CrossFade;
            for (int i = 0; i < 2; i++)
            {
                var s = bgm[i];
                level[i] = Mathf.MoveTowards(level[i], fade[i], dt);
                s.volume = level[i] * Mathf.Min(1f, BgmVolume * Sounds.BgmGain(s.clip));
                if (fade[i] <= 0f && s.isPlaying && level[i] <= 0f) s.Stop();
            }

            // 플레이리스트: 현재 곡이 끝나면 다음 곡
            if (playlist != null && playlist.Length > 1)
            {
                var s = bgm[active];
                if (s.clip != null && !s.isPlaying && fade[active] > 0f)
                {
                    track = (track + 1) % playlist.Length;
                    StartTrack();
                }
            }
        }

        // ── 효과음 ────────────────────────────────────────
        public static void Sfx(string path, float volume = 1f)
        {
            var clip = Clip(path);
            if (clip == null) return;
            I.sfx.PlayOneShot(clip, volume * SfxVolume);
        }

        static readonly Dictionary<string[], float> lastVariant = new Dictionary<string[], float>();

        /// <summary>여러 변형 중 하나를 무작위로 재생. 범위 공격처럼 한꺼번에 여러 번 부르면 한 번만 낸다.</summary>
        public static void SfxAny(string[] variants, float volume = 1f)
        {
            float now = Time.unscaledTime;
            if (lastVariant.TryGetValue(variants, out float t) && now - t < 0.08f) return;
            lastVariant[variants] = now;
            Sfx(variants[Random.Range(0, variants.Length)], volume);
        }
    }

    /// <summary>사운드 리소스 경로 모음 (Resources 기준).</summary>
    public static class Sounds
    {
        // 예전 곡은 사용 허락을 확인하지 못해 뺐다 (Assets/ArtLib/OldBGM). 새 곡은 Resources/Audio/BGM에 넣고 경로를 적는다
        // 자체 제작 곡 (numpy로 합성: 패드 · 드론 · 류트 · 종 · 북). 출처 표기 불필요
        public static readonly string[] TitleBgm = { "Audio/BGM/Gen/BGM_Title_Dark" };   // 어두운 판타지: 합창 · 금관 · 첼로 독주 · 큰 북
        public static readonly string[] CampBgm = { "Audio/BGM/Gen/BGM_Camp_Gen" };
        public static readonly string[] DungeonBgm = { "Audio/BGM/Gen/BGM_Dungeon_Dark_A", "Audio/BGM/Gen/BGM_Dungeon_Dark_B" };   // 어두운 판타지: 첼로 · 합창 · 전쟁북

        /// <summary>최종 보스전 음악. Philémon Weber (Helmet), CC-BY 4.0: 출처 표기 필수 (Resources/DungeonDice/Credits.txt).</summary>
        public const string BossBgm = "Audio/BGM/Stage/BGM_Boss_Arcanos";
        /// <summary>곡마다 녹음 크기가 달라서 맞추는 배율 (보스 곡은 던전 곡보다 약 4dB 작다).</summary>
        public static float BgmGain(AudioClip c) => c != null && c.name == "BGM_Boss_Arcanos" ? 1.6f : 1f;

        // 전투 (파일마다 녹음 크기가 달라 재생 쪽 음량으로 맞춘다)
        const string Unit = "Audio/Effect/GameEntity/Unit/", Common = "Audio/Effect/GameEntity/Common/", Chest = "Audio/Effect/GameEntity/Interact/Chest/";
        const string Bow = Unit + "Archer/Bow and Hammer Sound Effects/Bow/", Hammer = Unit + "Archer/Bow and Hammer Sound Effects/Hammer/";
        const string Buff = Common + "Attack/Spell/8_Buffs_Heals_SFX/", Cast = Common + "Attack/Spell/Casting/";
        public static readonly string[] HitFlesh = { Hammer + "HammerFlesh1", Hammer + "HammerFlesh2", Hammer + "HammerFlesh3", Hammer + "HammerFlesh4", Hammer + "HammerFlesh5" };
        public static readonly string[] HitArrow = { Bow + "BowFlesh1", Bow + "BowFlesh2", Bow + "BowFlesh3", Bow + "BowFlesh4", Bow + "BowFlesh5" };
        public static readonly string[] HitWood = { Chest + "Damage/Wood Chest Damaged_01", Chest + "Damage/Wood Chest Damaged_02", Chest + "Damage/Wood Chest Damaged_03", Chest + "Damage/Wood Chest Damaged_04" };
        public static readonly string[] HitBlocked = { Hammer + "HammerImpact2", Hammer + "HammerImpact5", Hammer + "HammerImpact6" };
        public static readonly string[] Bite = { Unit + "Zombi/Attack/Monster Bite" };
        public static readonly string[] BowShoot = { Bow + "Bow1", Bow + "Bow2", Bow + "Bow3", Bow + "Bow5", Bow + "Bow7" };
        public static readonly string[] SpellShoot = { Cast + "11L-A_light,_delicate_ma-1752655262960", Cast + "11L-A_light,_delicate_ma-1752655264435", Cast + "11L-A_light,_delicate_ma-1752655266899" };
        public static readonly string[] FireShoot = { Common + "Attack/Spell/Fire Cast" };
        public static readonly string[] Heal = { Buff + "02_Heal_02" };
        public static readonly string[] Death = { Common + "Spawn/11L-Create_a_heavy,_impa-1755156188578", Common + "Spawn/11L-Create_a_heavy,_impa-1755156189749", Common + "Spawn/11L-Create_a_heavy,_impa-1755156190502" };
        public static readonly string[] DeathBone = { Unit + "Skeleton/Skeleton_Dead_001" };
        public static readonly string[] DeathZombie = { Unit + "Zombi/Idle/Zombi Voice", Unit + "Zombi/Idle/Zombi Voice 2" };

        static readonly string[] Boom = { Common + "Attack/Spell/Fire Ball/11L-Create_a_short_1-sec-1752571727896", Common + "Attack/Spell/Fire Ball/11L-Create_a_short_1-sec-1752571728542", Common + "Attack/Spell/Fire Ball/11L-Create_a_short_1-sec-1752571729879" };
        static readonly string[] Flames = { Bow + "BowFire1", Bow + "BowFire3" };
        static readonly string[] Zap = { Common + "Attack/Spell/Fire Ball/11L-Create_a_short_1-sec-1752571726842" };
        static readonly string[] Dark = { Buff + "21_Debuff_01" };
        static readonly string[] Power = { Buff + "16_Atk_buff_04" };
        static readonly string[] Summon = { Cast + "1 Class Magic Casting" };
        static readonly string[] Venom = { "Audio/Effect/Boosted/Poison" };

        /// <summary>스킬이 닿을 때의 소리: 착탄 이펙트 종류로 고른다 (회복은 HealUnit이 낸다).</summary>
        public static readonly Dictionary<string, (string[] Clips, float Volume)> Impact = new Dictionary<string, (string[], float)>
        {
            ["vfx_explosion"] = (Boom, 0.4f), ["vfx_big_explosion"] = (Boom, 0.6f), ["vfx_flames"] = (Flames, 0.4f), ["vfx_lightning"] = (Zap, 0.4f),
            ["vfx_curse"] = (Dark, 0.9f), ["vfx_buff"] = (Power, 0.9f), ["vfx_arcane"] = (Power, 0.9f), ["vfx_summon"] = (Summon, 0.4f),
            ["vfx_poison"] = (Venom, 0.5f), ["vfx_poison_small"] = (Venom, 0.4f),
        };

        public const string Click = "Audio/Effect/UI/UI_Button_Click";
        public const string CardDraw = "Audio/Effect/UI/HUD/Card/Card Pointer Enter";
        public const string CardUse = "Audio/Effect/GameEntity/Unit/Archer/ArcheryPack/Loot Whoosh 1";
        public const string CardShatter = "Audio/Effect/GameEntity/Interact/Chest/Death/Wood Chest Destroyed_01";
        public const string DiceLand = "Audio/Effect/Boosted/DiceLand";
        public const string DiceRoll = "Audio/Effect/Dice_Roll";
        // 발소리: 걷기 동작에서 발이 땅에 닿는 순간 (ModelAnimator.Footstep). Gen = 자체 합성
        const string StepDir = "Audio/Effect/GameEntity/Common/Movement/FootStep/Rocky_ground_step";
        public static readonly string[] StepLight = { StepDir + "0", StepDir + "1", StepDir + "2", StepDir + "3", StepDir + "4", StepDir + "5", StepDir + "6", StepDir + "7" };
        public static readonly string[] StepArmor = { "Audio/Effect/Gen/StepArmor0", "Audio/Effect/Gen/StepArmor1", "Audio/Effect/Gen/StepArmor2" };
        public static readonly string[] StepBone = { "Audio/Effect/Gen/StepBone0", "Audio/Effect/Gen/StepBone1", "Audio/Effect/Gen/StepBone2" };
        public static readonly string[] StepSlime = { "Audio/Effect/Gen/StepSlime0", "Audio/Effect/Gen/StepSlime1", "Audio/Effect/Gen/StepSlime2" };
        public static readonly string[] StepHeavy = { "Audio/Effect/Gen/StepHeavy0", "Audio/Effect/Gen/StepHeavy1", "Audio/Effect/Gen/StepHeavy2" };
        public static readonly string[] MonsterBite = { "Audio/Effect/Gen/MonsterBite0", "Audio/Effect/Gen/MonsterBite1", "Audio/Effect/Gen/MonsterBite2" };   // 자체 합성: 물기 · 할퀴기 (쇳소리 없음)
        public static readonly string[] SlimeHit = { "Audio/Effect/Gen/SlimeHit_Gen" };   // 자체 합성: 묵직한 액체 타격

        public const string ChestOpen = "Audio/Effect/GameEntity/Interact/Chest/Interact/Wood Chest Open_01";
        public const string Curse = "Audio/Effect/GameEntity/Interact/Chest/Death/Wood Chest Destroyed_03";
        public const string SpikeTrap = "Audio/Effect/GameEntity/Trap/Wooden/WoodenTrap_AttackStart_01";
        public const string PoisonTrap = "Audio/Effect/GameEntity/Trap/Poison/Posion_Trap_AttackStart_01";
        public const string WallBreak = "Audio/Effect/GameEntity/Common/Attack/Spell/Fire Ball Explosion";
        public const string Evade = "Audio/Effect/Gen/Dodge_Swish";   // 휙~ (OpenGameArt "Swishes Sound Pack" artisticdude, CC0)
        public const string CritHit = "Audio/Effect/GameEntity/Unit/Archer/Bow and Hammer Sound Effects/Hammer/HammerImpact1";
        public const string WoodBreak = "Audio/Effect/GameEntity/Trap/Wooden/Wooden_Trap_Destroyed_01";
        public const string BuildingBreak = "Audio/Effect/GameEntity/Building/Dungeon Core/Damage/Dungeon Core Hit";
        public const string OrcSmash = "Audio/Effect/GameEntity/Unit/Archer/Bow and Hammer Sound Effects/Hammer/Battleaxe1";
    }
}
