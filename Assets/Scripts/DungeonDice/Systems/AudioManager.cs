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
        const string KeyMaster = "vol_master", KeyBgm = "vol_bgm", KeySfx = "vol_sfx";

        static AudioManager inst;
        static readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();

        AudioSource[] bgm;           // 크로스페이드용 2개
        int active;
        float[] fade = { 0f, 0f };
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
            sfx = NewSource();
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
        /// <summary>BGM 재생. 여러 곡을 주면 순서대로 이어서 재생(반복)한다. 이미 같은 목록이면 무시.</summary>
        public static void PlayBgm(params string[] tracks)
        {
            if (tracks == null || tracks.Length == 0) return;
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
                float target = fade[i] * BgmVolume;
                s.volume = Mathf.MoveTowards(s.volume, target, dt * Mathf.Max(0.05f, BgmVolume));
                if (fade[i] <= 0f && s.isPlaying && s.volume <= 0.001f) s.Stop();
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
    }

    /// <summary>사운드 리소스 경로 모음 (Resources 기준).</summary>
    public static class Sounds
    {
        public const string TitleBgm = "Audio/BGM/Start/BGM_MainTheme_01";
        public static readonly string[] DungeonBgm =
        {
            "Audio/BGM/Stage/BGM_DungeonExplore_01",
            "Audio/BGM/Stage/BGM_DungeonExplore_02",
        };

        public const string Click = "Audio/Effect/UI/UI_Button_Click";
        public const string CardDraw = "Audio/Effect/UI/HUD/Card/Card Pointer Enter";
        public const string CardUse = "Audio/Effect/GameEntity/Unit/Archer/ArcheryPack/Loot Whoosh 1";
        public const string CardShatter = "Audio/Effect/GameEntity/Interact/Chest/Death/Wood Chest Destroyed_01";
        public const string DiceLand = "Audio/Effect/GameEntity/Common/Spawn/Wood Object Select";

        public const string ChestOpen = "Audio/Effect/GameEntity/Interact/Chest/Interact/Wood Chest Open_01";
        public const string Curse = "Audio/Effect/GameEntity/Interact/Chest/Death/Wood Chest Destroyed_03";
        public const string SpikeTrap = "Audio/Effect/GameEntity/Trap/Wooden/WoodenTrap_AttackStart_01";
        public const string PoisonTrap = "Audio/Effect/GameEntity/Trap/Poison/Posion_Trap_AttackStart_01";
        public const string WallBreak = "Audio/Effect/GameEntity/Common/Attack/Spell/Fire Ball Explosion";
        public const string Evade = "Audio/Effect/GameEntity/Common/Attack Evade/35_Miss_Evade_02";
        public const string CritHit = "Audio/Effect/GameEntity/Unit/Archer/Bow and Hammer Sound Effects/Hammer/HammerImpact1";
        public const string WoodBreak = "Audio/Effect/GameEntity/Trap/Wooden/Wooden_Trap_Destroyed_01";
        public const string BuildingBreak = "Audio/Effect/GameEntity/Building/Dungeon Core/Damage/Dungeon Core Hit";
        public const string OrcSmash = "Audio/Effect/GameEntity/Unit/Archer/Bow and Hammer Sound Effects/Hammer/Battleaxe1";
    }
}
