using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 돌발 이벤트(몬스터 웨이브 · 떠돌이 상인 · 벽 기습 · 빈 방 기습)가 언제/얼마나 일어나는지.
    /// 기본값은 Database 상수이고, 개발자 모드(F1 → 이벤트 탭)에서 바꾸면 PlayerPrefs에 저장되어 다음 판에도 유지된다.
    /// </summary>
    public static class EventTuning
    {
        public static bool WavesOn = true;
        public static int FirstWaveTurn = Database.FirstWaveTurn;
        public static int WaveInterval = Database.WaveInterval;
        public static int WaveWarnTurns = Database.WaveWarnTurns;
        public static int WaveBaseSize = Database.WaveBaseSize;
        public static int WaveMaxSize = Database.WaveMaxSize;

        public static bool MerchantOn = true;
        public static int MerchantMin = Database.MerchantEventMin;
        public static int MerchantMax = Database.MerchantEventMax;
        /// <summary>상인(도적 습격) 이벤트와 몬스터 웨이브 출현 사이 최소 턴 간격 (0 = 같은 턴도 허용).</summary>
        public static int EventGap = 2;

        public static bool WallBurstOn = true;
        /// <summary>적 턴마다 벽 기습 확률 (%).</summary>
        public static int WallBurstPct = Mathf.RoundToInt(Database.WallBurstChance * 100f);
        /// <summary>처음 들어간 빈 방에서 적이 튀어나올 확률 (%).</summary>
        public static int RoomAmbushPct = Mathf.RoundToInt(Database.RoomAmbushChance * 100f);

        static bool loaded;

        public static void Load()
        {
            if (loaded) return;
            loaded = true;
            WavesOn = PlayerPrefs.GetInt("dd.ev.waves", 1) == 1;
            FirstWaveTurn = PlayerPrefs.GetInt("dd.ev.firstWave", Database.FirstWaveTurn);
            WaveInterval = PlayerPrefs.GetInt("dd.ev.waveInterval", Database.WaveInterval);
            WaveWarnTurns = PlayerPrefs.GetInt("dd.ev.waveWarn", Database.WaveWarnTurns);
            WaveBaseSize = PlayerPrefs.GetInt("dd.ev.waveBase2", Database.WaveBaseSize);
            WaveMaxSize = PlayerPrefs.GetInt("dd.ev.waveMax2", Database.WaveMaxSize);
            MerchantOn = PlayerPrefs.GetInt("dd.ev.merchant", 1) == 1;
            MerchantMin = PlayerPrefs.GetInt("dd.ev.merchantMin", Database.MerchantEventMin);
            MerchantMax = PlayerPrefs.GetInt("dd.ev.merchantMax", Database.MerchantEventMax);
            EventGap = PlayerPrefs.GetInt("dd.ev.eventGap", 2);
            WallBurstOn = PlayerPrefs.GetInt("dd.ev.wallBurst", 1) == 1;
            WallBurstPct = PlayerPrefs.GetInt("dd.ev.wallBurstPct", Mathf.RoundToInt(Database.WallBurstChance * 100f));
            RoomAmbushPct = PlayerPrefs.GetInt("dd.ev.roomAmbushPct", Mathf.RoundToInt(Database.RoomAmbushChance * 100f));
            Clamp();
        }

        public static void Clamp()
        {
            FirstWaveTurn = Mathf.Clamp(FirstWaveTurn, 2, 60);
            WaveInterval = Mathf.Clamp(WaveInterval, 2, 40);
            WaveWarnTurns = Mathf.Clamp(WaveWarnTurns, 1, 10);
            WaveBaseSize = Mathf.Clamp(WaveBaseSize, 1, 20);
            WaveMaxSize = Mathf.Clamp(WaveMaxSize, WaveBaseSize, 30);
            MerchantMin = Mathf.Clamp(MerchantMin, 1, 60);
            MerchantMax = Mathf.Clamp(MerchantMax, MerchantMin, 80);
            EventGap = Mathf.Clamp(EventGap, 0, 10);
            WallBurstPct = Mathf.Clamp(WallBurstPct, 0, 100);
            RoomAmbushPct = Mathf.Clamp(RoomAmbushPct, 0, 100);
        }

        public static void Save()
        {
            Clamp();
            PlayerPrefs.SetInt("dd.ev.waves", WavesOn ? 1 : 0);
            PlayerPrefs.SetInt("dd.ev.firstWave", FirstWaveTurn);
            PlayerPrefs.SetInt("dd.ev.waveInterval", WaveInterval);
            PlayerPrefs.SetInt("dd.ev.waveWarn", WaveWarnTurns);
            PlayerPrefs.SetInt("dd.ev.waveBase2", WaveBaseSize);
            PlayerPrefs.SetInt("dd.ev.waveMax2", WaveMaxSize);
            PlayerPrefs.SetInt("dd.ev.merchant", MerchantOn ? 1 : 0);
            PlayerPrefs.SetInt("dd.ev.merchantMin", MerchantMin);
            PlayerPrefs.SetInt("dd.ev.merchantMax", MerchantMax);
            PlayerPrefs.SetInt("dd.ev.eventGap", EventGap);
            PlayerPrefs.SetInt("dd.ev.wallBurst", WallBurstOn ? 1 : 0);
            PlayerPrefs.SetInt("dd.ev.wallBurstPct", WallBurstPct);
            PlayerPrefs.SetInt("dd.ev.roomAmbushPct", RoomAmbushPct);
            PlayerPrefs.Save();
        }

        public static void ResetDefaults()
        {
            WavesOn = MerchantOn = WallBurstOn = true;
            FirstWaveTurn = Database.FirstWaveTurn;
            WaveInterval = Database.WaveInterval;
            WaveWarnTurns = Database.WaveWarnTurns;
            WaveBaseSize = Database.WaveBaseSize;
            WaveMaxSize = Database.WaveMaxSize;
            MerchantMin = Database.MerchantEventMin;
            MerchantMax = Database.MerchantEventMax;
            EventGap = 2;
            WallBurstPct = Mathf.RoundToInt(Database.WallBurstChance * 100f);
            RoomAmbushPct = Mathf.RoundToInt(Database.RoomAmbushChance * 100f);
            Save();
        }
    }
}
