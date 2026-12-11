using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>인스펙터에서 유닛 Id를 드롭다운으로 고르게 하는 표시.</summary>
    public class UnitIdAttribute : PropertyAttribute { }

    /// <summary>인스펙터에서 카드 Id를 드롭다운으로 고르게 하는 표시.</summary>
    public class CardIdAttribute : PropertyAttribute { }

    /// <summary>
    /// 몬스터 처치 보상표. Assets/Resources/DungeonDice/RewardTable.asset 을 인스펙터에서 편집한다.
    /// (없으면 에디터가 기본값으로 만들어 준다. 메뉴: DungeonDice > Reset Reward Table)
    /// 표에 없는 몬스터는 "기본 보상"을 쓴다.
    /// </summary>
    [CreateAssetMenu(menuName = "DungeonDice/Reward Table", fileName = "RewardTable")]
    public class RewardTable : ScriptableObject
    {
        [System.Serializable]
        public class Entry
        {
            [Tooltip("몬스터 (유닛 Id)")]
            [UnitId] public string monster = "ghoul";

            [Header("골드")]
            [Min(0)] public int goldMin = 0;
            [Min(0)] public int goldMax = 1;

            [Header("카드")]
            [Tooltip("카드를 줄 확률 (0~1)")]
            [Range(0f, 1f)] public float cardChance = 0.5f;
            [Min(0)] public int cardCount = 1;
            [Tooltip("비워 두면 무작위 카드. 넣으면 이 중에서 고른다")]
            [CardId] public List<string> cards = new List<string>();
            [Tooltip("켜면 턴당 보너스 카드 한도(2장)를 무시한다")]
            public bool ignoreCardLimit;

            [Header("기타")]
            [Tooltip("쓰러진 자리에 보물 상자를 떨어뜨릴 확률 (0~1)")]
            [Range(0f, 1f)] public float chestChance = 0f;
            [Tooltip("처치한 유닛의 MP 회복량")]
            [Min(0)] public int mpToKiller = 0;
        }

        [Tooltip("표에 없는 몬스터가 쓰는 보상")]
        public Entry fallback = new Entry { monster = "", goldMin = 0, goldMax = 1, cardChance = 0.5f };
        public List<Entry> entries = new List<Entry>();

        static RewardTable loaded;
        static bool tried;

        public static RewardTable Current
        {
            get
            {
                if (!tried)
                {
                    tried = true;
                    loaded = Resources.Load<RewardTable>("DungeonDice/RewardTable");
                    if (loaded == null)
                    {
                        Debug.LogWarning("[DungeonDice] RewardTable이 없어 기본 보상표를 씁니다. (메뉴: DungeonDice > Reset Reward Table)");
                        loaded = CreateDefault();
                    }
                }
                return loaded;
            }
        }

        public Entry For(string unitId)
        {
            foreach (var e in entries) if (e != null && e.monster == unitId) return e;
            // 보상표에 없는 던전 보스는 오크 족장 보상을 쓴다
            var d = Database.Unit(unitId);
            if (d != null && d.Boss && unitId != "orc") return For("orc");
            return fallback;
        }

        /// <summary>기본 보상표.</summary>
        public static RewardTable CreateDefault()
        {
            var t = CreateInstance<RewardTable>();
            t.entries = new List<Entry>
            {
                new Entry { monster = "ghoul", goldMin = 0, goldMax = 1, cardChance = 0.4f },
                new Entry { monster = "zombie", goldMin = 1, goldMax = 2, cardChance = 0.5f },
                new Entry { monster = "bat", goldMin = 0, goldMax = 1, cardChance = 0.3f, mpToKiller = 1 },
                new Entry { monster = "skeleton", goldMin = 1, goldMax = 2, cardChance = 0.5f },
                new Entry { monster = "skel_archer", goldMin = 1, goldMax = 2, cardChance = 0.5f },
                new Entry { monster = "skel_mage", goldMin = 1, goldMax = 3, cardChance = 0.6f, mpToKiller = 1 },
                new Entry { monster = "wraith", goldMin = 1, goldMax = 3, cardChance = 0.6f, mpToKiller = 2 },
                new Entry { monster = "gold_goblin", goldMin = 20, goldMax = 30, cardChance = 1f, cardCount = 2, chestChance = 1f, ignoreCardLimit = true },
                new Entry { monster = "vampire", goldMin = 5, goldMax = 8, cardChance = 1f, cardCount = 1, chestChance = 1f, ignoreCardLimit = true },
                new Entry { monster = "orc", goldMin = 15, goldMax = 15, cardChance = 1f, cardCount = 2, ignoreCardLimit = true,
                    cards = new List<string> { "c_paladin", "c_meteor", "c_timewarp", "c_knight" } },
            };
            return t;
        }
    }
}
