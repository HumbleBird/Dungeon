using UnityEngine;

namespace DungeonDice
{
    /// <summary>업적. PlayerPrefs에 저장되어 판이 바뀌어도 유지된다. 메뉴의 업적 창에서 확인.</summary>
    public static class Achievements
    {
        public class Def
        {
            public string Id, Name, Desc;
            public string CounterKey;   // 누적형이면 카운터 키
            public int Goal;
        }

        public static readonly Def[] All =
        {
            new Def { Id = "first_blood", Name = "첫 피", Desc = "몬스터를 처음으로 처치" },
            new Def { Id = "slayer", Name = "학살자", Desc = "몬스터 누적 100마리 처치", CounterKey = "ach.c.kills", Goal = 100 },
            new Def { Id = "crit", Name = "급소 사냥꾼", Desc = "치명타 누적 20회", CounterKey = "ach.c.crits", Goal = 20 },
            new Def { Id = "disarm", Name = "손재주", Desc = "함정 누적 5개 해제", CounterKey = "ach.c.disarm", Goal = 5 },
            new Def { Id = "treasure", Name = "보물 사냥꾼", Desc = "보물상자 획득" },
            new Def { Id = "boss", Name = "족장 사냥", Desc = "던전 보스 처치" },
            new Def { Id = "clear", Name = "던전 정복자", Desc = "던전 클리어" },
            new Def { Id = "speedrun", Name = "질풍", Desc = "25턴 안에 던전 클리어" },
            new Def { Id = "quest", Name = "의뢰 해결사", Desc = "퀘스트 완료" },
            new Def { Id = "builder", Name = "건축가", Desc = "한 판에 건물 5채 건설" },
            new Def { Id = "nest", Name = "둥지 소탕", Desc = "몬스터 둥지 파괴" },
            new Def { Id = "stalker", Name = "심연을 넘어", Desc = "심연의 추적자 처치" },
            new Def { Id = "merchant", Name = "단골 손님", Desc = "떠돌이 상인에게서 카드 구매" },
            new Def { Id = "recruit", Name = "길동무", Desc = "떠돌이 검객 영입" },
            new Def { Id = "bribe", Name = "평화주의자", Desc = "도적에게 통행료를 내고 지나가기" },
        };

        /// <summary>방금 달성한 업적 (화면 알림용).</summary>
        public static Def Recent { get; private set; }
        public static float RecentTime { get; private set; } = -100f;

        public static bool Has(string id) => PlayerPrefs.GetInt("ach." + id, 0) == 1;

        public static int UnlockedCount
        {
            get
            {
                int n = 0;
                foreach (var d in All) if (Has(d.Id)) n++;
                return n;
            }
        }

        public static int Counter(Def d) => d.CounterKey == null ? 0 : PlayerPrefs.GetInt(d.CounterKey, 0);

        /// <summary>켜져 있으면 업적을 기록하지 않는다 (테스트 씬).</summary>
        public static bool Suppressed;

        public static void Unlock(string id)
        {
            if (Suppressed || Has(id)) return;
            Def def = null;
            foreach (var d in All) if (d.Id == id) def = d;
            if (def == null) return;
            PlayerPrefs.SetInt("ach." + id, 1);
            PlayerPrefs.Save();
            Recent = def;
            RecentTime = Time.unscaledTime;
            AudioManager.Sfx(Sounds.ChestOpen, 0.6f);
        }

        static void Count(string id)
        {
            if (Suppressed) return;
            Def def = null;
            foreach (var d in All) if (d.Id == id) def = d;
            if (def == null) return;
            int n = PlayerPrefs.GetInt(def.CounterKey, 0) + 1;
            PlayerPrefs.SetInt(def.CounterKey, n);
            if (n >= def.Goal) Unlock(id);
        }

        public static void AddKill() { Unlock("first_blood"); Count("slayer"); }
        public static void AddCrit() => Count("crit");
        public static void AddDisarm() => Count("disarm");
    }
}
