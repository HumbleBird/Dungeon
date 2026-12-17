using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DungeonDice
{
    // ── 캠프(메타 진행) 저장 데이터 ───────────────────────
    [Serializable] public class CampBuildingSave { public string id; public int level; public int x, y; }
    /// <summary>판 하나가 이미 캠프로 보낸 자원.</summary>
    [Serializable] public class RunPaid { public string id; public int wood, stone, crystal; }
    [Serializable] public class LeaderDeckSave { public string leader; public List<string> cards = new List<string>(); }

    [Serializable]
    public class MetaSave
    {
        public int version = 2;   // 2: 난이도 3단계 (쉬움 0 · 보통 1 · 어려움 2)
        public int wood, stone, crystal;
        public List<CampBuildingSave> buildings = new List<CampBuildingSave>();
        public string leader = "commander";
        public List<LeaderDeckSave> decks = new List<LeaderDeckSave>();
        public int runs, wins;
        /// <summary>난이도: 0 쉬움, 1 보통, 2 어려움 (어려움에서만 다운잼 유지비).</summary>
        public int difficulty = 1;
        /// <summary>클리어한 가장 높은 난이도 + 1 (0 = 아직 없음, 2 = 보통 클리어 → 어려움 해금). 쉬움 · 보통은 처음부터 열려 있다.</summary>
        public int cleared = -1;
        /// <summary>다음 던전의 층 수 (1 = 단층, 2~3 = 다층). 0이면 아직 안 정함. 캠프에 미리 보여 주고 출정할 때 쓴다.</summary>
        public int nextFloors;
        /// <summary>최근 판들이 이미 받은 자원. 같은 판을 다시 불러와 끝내도 더 번 만큼만 준다.</summary>
        public List<RunPaid> paidRuns = new List<RunPaid>();
        /// <summary>아이템 카드가 나올 확률 (%) — 카드를 얻을 때 이 확률로 아이템 카드가 대신 나온다.</summary>
        public int itemShare = -1;
        /// <summary>아이템별 등장 가중치 (0 = 안 나옴). 없는 아이템은 기본 가중치.</summary>
        public List<ItemWeightSave> itemWeights = new List<ItemWeightSave>();
        /// <summary>가진 유물과 장착한 유물 (Relics).</summary>
        public List<string> relics = new List<string>();
        public List<string> relicsOn = new List<string>();
    }

    [System.Serializable] public class ItemWeightSave { public string id; public int w; }

    /// <summary>캠프 자원 (목재 · 석재 · 마정석).</summary>
    public struct Cost
    {
        public int Wood, Stone, Crystal;
        public Cost(int w, int s, int c) { Wood = w; Stone = s; Crystal = c; }
        public bool IsZero => Wood == 0 && Stone == 0 && Crystal == 0;
        public override string ToString()
        {
            var parts = new List<string>();
            if (Wood > 0) parts.Add($"목재 {Wood}");
            if (Stone > 0) parts.Add($"석재 {Stone}");
            if (Crystal > 0) parts.Add($"마정석 {Crystal}");
            return parts.Count > 0 ? string.Join(" · ", parts) : "무료";
        }
    }

    /// <summary>
    /// 캠프 진행 상황 (자원, 건물, 지도자, 덱). 판을 넘어 유지되며 persistentDataPath에 JSON으로 저장된다.
    /// </summary>
    public static class Meta
    {
        static MetaSave data;
        /// <summary>캠프는 슬롯마다 따로 (슬롯이 정해지지 않았으면 null: 메모리에만 둔다).</summary>
        static string PathOf => SaveSystem.CurrentSlot > 0 ? SaveSystem.CampPathOf(SaveSystem.CurrentSlot) : null;

        public static MetaSave Data
        {
            get
            {
                if (data == null) Load();
                return data;
            }
        }

        public static void Load()
        {
            try
            {
                data = File.Exists(PathOf) ? JsonUtility.FromJson<MetaSave>(File.ReadAllText(PathOf)) : null;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[DungeonDice] 캠프 저장을 읽지 못했습니다: {e.Message}");
                data = null;
            }
            if (data == null) data = new MetaSave { wood = 6, stone = 4, crystal = 0 };   // 처음 시작: 금고 하나 지을 만큼
            Normalize();
        }

        public static void Save()
        {
            if (PathOf == null) return;
            try { File.WriteAllText(PathOf, JsonUtility.ToJson(Data)); }
            catch (Exception e) { Debug.LogWarning($"[DungeonDice] 캠프 저장 실패: {e.Message}"); }
        }

        /// <summary>모닥불은 항상 중앙에, 지도자/덱이 비어 있으면 기본값.</summary>
        static void Normalize()
        {
            if (data.buildings == null) data.buildings = new List<CampBuildingSave>();
            if (data.decks == null) data.decks = new List<LeaderDeckSave>();
            data.buildings.RemoveAll(b => b == null || CampDefs.Building(b.id) == null);
            if (Building("campfire") == null)
                data.buildings.Add(new CampBuildingSave { id = "campfire", level = 1, x = CampDefs.GridSize / 2, y = CampDefs.GridSize / 2 });
            if (CampDefs.Leader(data.leader) == null || !CampDefs.LeaderUnlocked(CampDefs.Leader(data.leader))) data.leader = "commander";
            // 예전 저장: 클리어 기록이 있으면 보통은 깬 것으로 본다
            if (data.cleared < 0) data.cleared = data.wins > 0 ? 1 : 0;
            if (data.version < 2)   // 예전 저장 (보통 0 · 어려움 1): 앞에 쉬움이 생겨 한 칸씩 민다
            {
                data.difficulty += 1;
                if (data.cleared > 0) data.cleared += 1;
                data.version = 2;
            }
            data.difficulty = Mathf.Clamp(data.difficulty, 0, MaxDifficultyUnlocked);
            if (data.nextFloors <= 0) RollNextDungeon();
        }

        /// <summary>난이도 이름.</summary>
        public static readonly string[] DifficultyNames = { "쉬움", "보통", "어려움" };

        /// <summary>지금 고를 수 있는 가장 높은 난이도 (바로 아래 난이도를 깨야 열린다).</summary>
        public static int MaxDifficultyUnlocked => Mathf.Clamp(Mathf.Max(Data.cleared, 1), 0, DifficultyNames.Length - 1);
        public static bool DifficultyUnlocked(int d) => d <= MaxDifficultyUnlocked;

        /// <summary>난이도 클리어 기록. 새로 열린 난이도가 있으면 그 번호, 없으면 -1.</summary>
        public static int RecordClear(int difficulty)
        {
            int before = MaxDifficultyUnlocked;
            if (difficulty + 1 > Data.cleared) Data.cleared = difficulty + 1;
            int after = MaxDifficultyUnlocked;
            Save();
            return after > before ? after : -1;
        }

        /// <summary>다음 던전 구성(단층/다층)을 새로 정한다 (판이 끝날 때마다).</summary>
        public static void RollNextDungeon()
        {
            Data.nextFloors = GenTuning.RollFloors();
        }

        public static CampBuildingSave Building(string id)
        {
            foreach (var b in Data.buildings) if (b.id == id) return b;
            return null;
        }

        public static int Level(string id)
        {
            var b = Building(id);
            return b != null ? b.level : 0;
        }

        /// <summary>던전 자원(목재/석재/마정석)을 쓰는가. false면 획득·표시를 끄고 캠프 비용은 무료.</summary>
        public const bool ResourcesEnabled = true;

        public static bool CanAfford(Cost c) => !ResourcesEnabled || Data.wood >= c.Wood && Data.stone >= c.Stone && Data.crystal >= c.Crystal;

        public static bool Pay(Cost c)
        {
            if (!CanAfford(c)) return false;
            if (!ResourcesEnabled) return true;
            Data.wood -= c.Wood;
            Data.stone -= c.Stone;
            Data.crystal -= c.Crystal;
            return true;
        }

        /// <summary>판 보상 지급. 같은 판이 전에 받은 몫은 빼고, 실제로 준 양을 돌려준다.</summary>
        public static Cost PayRun(string runId, int wood, int stone, int crystal)
        {
            if (Data.paidRuns == null) Data.paidRuns = new List<RunPaid>();
            var p = Data.paidRuns.Find(r => r.id == runId);
            if (p == null)
            {
                p = new RunPaid { id = runId };
                Data.paidRuns.Add(p);
                if (Data.paidRuns.Count > 50) Data.paidRuns.RemoveAt(0);
            }
            var give = new Cost(Mathf.Max(0, wood - p.wood), Mathf.Max(0, stone - p.stone), Mathf.Max(0, crystal - p.crystal));
            p.wood += give.Wood; p.stone += give.Stone; p.crystal += give.Crystal;
            Add(give.Wood, give.Stone, give.Crystal);
            return give;
        }

        public static void Add(int wood, int stone, int crystal)
        {
            Data.wood += Mathf.Max(0, wood);
            Data.stone += Mathf.Max(0, stone);
            Data.crystal += Mathf.Max(0, crystal);
        }

        /// <summary>지도자의 덱 (없으면 기본 덱으로 만든다).</summary>
        /// <summary>아이템 카드 확률 (%).</summary>
        public static int ItemShare
        {
            get => Data.itemShare < 0 ? ItemDb.DefaultShare : Data.itemShare;
            set => Data.itemShare = Mathf.Clamp(value, 0, 50);
        }

        /// <summary>아이템 가중치 단계 0~5 (기본 2). 실제 가중치 = 단계/2 × 아이템 기본 가중치.</summary>
        public static int ItemWeightStep(string id)
        {
            if (Data.itemWeights != null) foreach (var w in Data.itemWeights) if (w.id == id) return w.w;
            return 2;
        }
        public static float ItemWeight(string id) => ItemWeightStep(id) / 2f;
        public static void SetItemWeight(string id, int step)
        {
            if (Data.itemWeights == null) Data.itemWeights = new List<ItemWeightSave>();
            step = Mathf.Clamp(step, 0, 5);
            foreach (var w in Data.itemWeights) if (w.id == id) { w.w = step; return; }
            Data.itemWeights.Add(new ItemWeightSave { id = id, w = step });
        }

        public static List<string> DeckOf(string leader)
        {
            foreach (var d in Data.decks)
                if (d.leader == leader) return d.cards;
            var l = CampDefs.Leader(leader);
            var nd = new LeaderDeckSave { leader = leader, cards = l != null ? new List<string>(l.StartDeck) : new List<string>() };
            Data.decks.Add(nd);
            return nd.cards;
        }

        public static void ResetDeck(string leader)
        {
            var deck = DeckOf(leader);
            deck.Clear();
            var l = CampDefs.Leader(leader);
            if (l != null) deck.AddRange(l.StartDeck);
        }
    }

    public class LeaderDef
    {
        public string Id, Name, Title, Passive;
        public string PortraitCard;       // 초상화로 쓸 카드 (카드 그림)
        public string[] Pool;             // 덱에 넣을 수 있는 카드
        public string[] StartDeck;        // 기본 덱
        public int UnlockLevel;           // 지휘 막사 레벨 (0 = 처음부터)
        public Color Color = Color.white;
    }

    public class CampBuildingDef
    {
        public string Id, Name, Desc;
        public string[] LevelDesc;        // [1] ~ [MaxLevel] 레벨별 효과
        public Cost[] Costs;              // [0] = 건설(레벨 1), [1] = 레벨 2로 강화 ...
        public string Model;
        public string Shape;              // 모델이 없을 때의 코드 외형
        public Color Color = Color.gray;
        public float Height = 1.4f;
        public bool Fixed;                // 옮기거나 새로 지을 수 없음 (모닥불)
        public int MaxLevel => Costs.Length;
        /// <summary>던전에 도움이 되는 오브젝트를 놓아 주는 건물.</summary>
        public bool DungeonHelper;
    }

    /// <summary>캠프 콘텐츠 정의: 지도자, 캠프 건물, 덱 규칙.</summary>
    public static class CampDefs
    {
        public const int GridSize = 9;           // 캠프 부지 9x9 칸
        public const int MaxCopies = 3;          // 덱에 같은 카드 최대 장수

        // 덱 규칙: 전체 가치는 MinValue ~ MaxValue, 장수는 MaxCards 이하 (작전실 레벨로 늘어남)
        public const int MinValue = 18;
        public const int BaseMaxValue = 36;
        public const int BaseMaxCards = 12;
        public const int MinCards = 6;
        public static int MaxValue => BaseMaxValue + Meta.Level("warroom") * 6;
        public static int MaxCards => BaseMaxCards + Meta.Level("warroom") * 2;

        public static readonly List<LeaderDef> Leaders = new List<LeaderDef>
        {
            new LeaderDef
            {
                Id = "commander", Name = "알도", Title = "기사단장", PortraitCard = "c_knight", Color = new Color(0.55f, 0.7f, 1f),
                Passive = "아군 유닛 최대 체력 +2",
                Pool = new[] { "c_porter", "c_warrior", "c_knight", "c_berserker", "c_archer", "c_cleric", "c_paladin", "c_mine", "c_forge", "c_tower",
                               "c_outpost", "c_hall", "c_barricade", "c_heal", "c_ward", "c_haste", "c_lightning" },
                StartDeck = new[] { "c_warrior", "c_warrior", "c_knight", "c_archer", "c_archer", "c_cleric", "c_mine", "c_tower", "c_barricade", "c_heal", "c_ward" },
            },
            new LeaderDef
            {
                Id = "archmage", Name = "세레나", Title = "대마법사", PortraitCard = "c_mage", Color = new Color(0.7f, 0.55f, 1f),
                Passive = "MP를 가진 아군 유닛의 매 턴 MP 회복 +1",
                Pool = new[] { "c_porter", "c_mage", "c_wisp", "c_cleric", "c_archer", "c_rogue", "c_mine", "c_arcane", "c_sanctuary", "c_tower", "c_barricade",
                               "c_fireball", "c_lightning", "c_poison", "c_heal", "c_haste", "c_regen", "c_meteor", "c_timewarp" },
                StartDeck = new[] { "c_mage", "c_mage", "c_wisp", "c_archer", "c_cleric", "c_mine", "c_arcane", "c_fireball", "c_lightning", "c_haste" },
            },
            new LeaderDef
            {
                Id = "shadow", Name = "카인", Title = "그림자 두령", PortraitCard = "c_rogue", Color = new Color(0.75f, 0.6f, 0.9f), UnlockLevel = 1,
                Passive = "시작 골드 +3 · 함정 해제 성공률 +20%",
                Pool = new[] { "c_porter", "c_rogue", "c_berserker", "c_archer", "c_wisp", "c_warrior", "c_mine", "c_outpost", "c_barricade", "c_tower", "c_forge",
                               "c_poison", "c_lightning", "c_haste", "c_ward", "c_fireball", "c_stealth" },
                StartDeck = new[] { "c_rogue", "c_rogue", "c_rogue", "c_berserker", "c_berserker", "c_archer", "c_mine", "c_outpost", "c_barricade", "c_barricade", "c_poison", "c_haste" },
            },
            new LeaderDef
            {
                Id = "lich", Name = "모르그", Title = "사령군주", PortraitCard = "c_necromancer", Color = new Color(0.6f, 0.9f, 0.6f), UnlockLevel = 2,
                Passive = "해골 병사 공격 +1 · 체력 +3 · 시작 손패에 '망자의 부름'",
                Pool = new[] { "c_porter", "c_necromancer", "c_rogue", "c_mage", "c_cleric", "c_wisp", "c_knight", "c_hall", "c_mine", "c_sanctuary", "c_tower",
                               "c_barricade", "c_raise", "c_poison", "c_regen", "c_lightning", "c_heal", "c_stealth" },
                StartDeck = new[] { "c_rogue", "c_rogue", "c_mage", "c_knight", "c_hall", "c_necromancer", "c_mine", "c_raise", "c_raise", "c_poison" },
            },
        };

        public static readonly List<CampBuildingDef> Buildings = new List<CampBuildingDef>
        {
            new CampBuildingDef
            {
                Id = "campfire", Name = "모닥불", Fixed = true, Shape = "campfire", Color = new Color(1f, 0.55f, 0.2f), Height = 0.8f,
                Desc = "캠프의 중심. 모닥불 레벨까지만 다른 건물을 강화할 수 있습니다.",
                LevelDesc = new[] { "", "다른 건물 최대 Lv 1", "다른 건물 최대 Lv 2", "다른 건물 최대 Lv 3" },
                Costs = new[] { new Cost(0, 0, 0), new Cost(12, 10, 2), new Cost(24, 20, 6) },
            },
            new CampBuildingDef
            {
                Id = "treasury", Name = "금고", Model = "m_chest", Shape = "chest", Color = new Color(0.85f, 0.65f, 0.25f), Height = 1.0f,
                Desc = "던전을 시작할 때 골드를 더 가지고 들어갑니다.",
                LevelDesc = new[] { "", "시작 골드 +2 · 다운잼 +3", "시작 골드 +4 · 다운잼 +6", "시작 골드 +6 · 다운잼 +9" },
                Costs = new[] { new Cost(5, 3, 0), new Cost(10, 8, 1), new Cost(18, 14, 3) },
            },
            new CampBuildingDef
            {
                Id = "training", Name = "훈련장", Shape = "dummy", Color = new Color(0.7f, 0.5f, 0.3f), Height = 1.3f,
                Desc = "유닛 카드의 등급(일반·고급·희귀·영웅·전설) 확률이 올라갑니다.",
                LevelDesc = new[] { "", "등급 확률 상승 I", "등급 확률 상승 II", "등급 확률 상승 III" },
                Costs = new[] { new Cost(6, 4, 1), new Cost(12, 10, 3), new Cost(20, 16, 6) },
            },
            new CampBuildingDef
            {
                Id = "warroom", Name = "작전실", Shape = "tent", Color = new Color(0.55f, 0.35f, 0.3f), Height = 1.3f,
                Desc = "덱에 가져갈 수 있는 최대 가치와 장수가 늘어납니다.",
                LevelDesc = new[] { "", "최대 가치 +6 · 최대 장수 +2", "최대 가치 +12 · 최대 장수 +4", "최대 가치 +18 · 최대 장수 +6" },
                Costs = new[] { new Cost(6, 3, 0), new Cost(12, 8, 2), new Cost(20, 15, 4) },
            },
            new CampBuildingDef
            {
                Id = "barracks", Name = "지휘 막사", Model = "m_statue", Shape = "tent", Color = new Color(0.4f, 0.45f, 0.6f), Height = 1.5f,
                Desc = "새 지도자를 맞이합니다.",
                LevelDesc = new[] { "", "지도자 '카인 (그림자 두령)' 해금", "지도자 '모르그 (사령군주)' 해금", "모든 지도자: 시작 손패 유닛 카드 +1" },
                Costs = new[] { new Cost(8, 6, 1), new Cost(14, 12, 4), new Cost(20, 18, 8) },
            },
            new CampBuildingDef
            {
                Id = "herbalist", Name = "약초원", Shape = "garden", Color = new Color(0.35f, 0.75f, 0.35f), Height = 0.7f, DungeonHelper = true,
                Desc = "던전 곳곳에 약초가 자랍니다. 밟으면 체력 4 회복 + 독 해제.",
                LevelDesc = new[] { "", "던전에 약초 3개", "던전에 약초 5개", "던전에 약초 8개" },
                Costs = new[] { new Cost(4, 2, 0), new Cost(8, 6, 1), new Cost(14, 10, 3) },
            },
            new CampBuildingDef
            {
                Id = "shrine", Name = "기도소", Model = "m_angel", Shape = "obelisk", Color = new Color(0.7f, 0.85f, 1f), Height = 1.6f, DungeonHelper = true,
                Desc = "던전에 축복의 비석을 세웁니다. 옆에서 말을 걸면 주변 아군 공격력 +1(3턴) · 보호막 3 (4턴마다).",
                LevelDesc = new[] { "", "던전에 축복의 비석 1개", "던전에 축복의 비석 2개", "던전에 축복의 비석 3개" },
                Costs = new[] { new Cost(5, 6, 1), new Cost(10, 12, 3), new Cost(16, 18, 6) },
            },
            new CampBuildingDef
            {
                Id = "depot", Name = "보급소", Model = "m_wagon", Shape = "crates", Color = new Color(0.6f, 0.45f, 0.25f), Height = 1.0f, DungeonHelper = true,
                Desc = "던전에 보급 상자(골드 + 카드)를 더 숨겨 둡니다.",
                LevelDesc = new[] { "", "보급 상자 +2", "보급 상자 +4", "보급 상자 +6" },
                Costs = new[] { new Cost(6, 3, 0), new Cost(10, 8, 1), new Cost(16, 12, 3) },
            },
            new CampBuildingDef
            {
                Id = "relic_vault", Name = "유물 보관소", Model = "m_chest", Shape = "chest", Color = new Color(0.55f, 0.4f, 0.75f), Height = 1.2f,
                Desc = "던전에서 찾은 유물을 장착합니다 (캠프 '유물' 탭). 레벨만큼 장착 칸이 생깁니다.",
                LevelDesc = new[] { "", "유물 1개 장착", "유물 2개 장착", "유물 3개 장착" },
                Costs = new[] { new Cost(6, 6, 1), new Cost(10, 12, 3), new Cost(16, 18, 6) },
            },
            new CampBuildingDef
            {
                Id = "watchpost", Name = "망루 작업장", Shape = "tower", Color = new Color(0.55f, 0.5f, 0.45f), Height = 2.0f, DungeonHelper = true,
                Desc = "던전 시작 시 본진 옆에 감시탑을 세우고, 몬스터 웨이브를 일찍 알아챕니다.",
                LevelDesc = new[] { "", "시작 감시탑 1개", "시작 감시탑 1개 · 웨이브 경고 +1턴", "시작 감시탑 2개 · 웨이브 경고 +1턴" },
                Costs = new[] { new Cost(8, 8, 1), new Cost(12, 14, 3), new Cost(18, 20, 6) },
            },
        };

        public static LeaderDef Leader(string id)
        {
            foreach (var l in Leaders) if (l.Id == id) return l;
            return null;
        }

        public static CampBuildingDef Building(string id)
        {
            foreach (var b in Buildings) if (b.Id == id) return b;
            return null;
        }

        public static bool LeaderUnlocked(LeaderDef l) => l != null && Meta.Level("barracks") >= l.UnlockLevel;

        /// <summary>다음 레벨 비용 (최대 레벨이면 null).</summary>
        public static Cost? NextCost(CampBuildingDef d, int level) => level < d.MaxLevel ? d.Costs[level] : (Cost?)null;

        /// <summary>강화 가능한 최대 레벨 (모닥불 레벨까지).</summary>
        public static int LevelCap(CampBuildingDef d) => d.Fixed ? d.MaxLevel : Mathf.Min(d.MaxLevel, Meta.Level("campfire"));

        /// <summary>덱 전체 가치/장수 검사. 문제가 없으면 null.</summary>
        public static string DeckProblem(List<string> deck)
        {
            int value = DeckValue(deck);
            if (deck.Count < MinCards) return $"카드가 {MinCards}장 이상 필요합니다";
            if (deck.Count > MaxCards) return $"카드는 최대 {MaxCards}장입니다";
            if (value < MinValue) return $"덱 가치가 최소 {MinValue} 이상이어야 합니다";
            if (value > MaxValue) return $"덱 가치가 최대 {MaxValue}를 넘었습니다";
            bool unit = false;
            foreach (var id in deck)
                if (Database.Cards.TryGetValue(id, out var c) && c.Type == CardType.Unit && !c.Unique) { unit = true; break; }
            if (!unit) return "일반 유닛 카드가 1장 이상 필요합니다";
            return null;
        }

        public static int DeckValue(List<string> deck)
        {
            int v = 0;
            foreach (var id in deck) if (Database.Cards.TryGetValue(id, out var c)) v += c.Value;
            return v;
        }
    }

    /// <summary>
    /// 이번 판의 설정: 지도자, 덱, 캠프 건물 효과. 캠프에서 출정할 때 만들어지고 던전이 읽는다.
    /// 던전 씬을 바로 실행하면 캠프 저장으로부터 만든다.
    /// </summary>
    public class RunConfig
    {
        static RunConfig current;
        public static RunConfig Current
        {
            get => current ??= FromMeta();
            set => current = value;
        }

        public string LeaderId;
        public List<string> Deck = new List<string>();
        /// <summary>아이템 카드 확률 (%)과 아이템별 가중치 (캠프에서 정함, 유닛·스킬·건물 카드와 따로).</summary>
        public int ItemShare = ItemDb.DefaultShare;
        public Dictionary<string, float> ItemWeights = new Dictionary<string, float>();
        /// <summary>어려움 난이도: 다운잼 유지비 / 굶주림이 켜진다. 보통에서는 다운잼이 없다.</summary>
        public bool Hard;
        /// <summary>난이도 번호 (0 쉬움, 1 보통, 2 어려움). 보통을 클리어하면 어려움이 열린다.</summary>
        public int Difficulty = 1;
        /// <summary>경험치 배율 (유물).</summary>
        public float XpMult = 1f;
        /// <summary>쉬움: 적 체력 -30% · 공격력 -1.</summary>
        public bool Easy => Difficulty == 0;
        /// <summary>던전 층 수 (0 = 무작위, 1 = 단층, 2~3 = 다층).</summary>
        public int Floors;
        /// <summary>
        /// 타임 어택 / 고난이도용 실제 시간 제한 (기본 꺼짐). 켜면 RunWarnMinutes에 경고, RunLimitMinutes에 던전이 무너지고,
        /// 보스는 BossWakeMinutes가 지나면 시간만으로도 깨어난다.
        /// </summary>
        public bool TimeAttack;

        // 지도자 효과
        public int UnitHpBonus, MpRegenBonus, DisarmBonus, SkeletonAtk, SkeletonHp, LeaderStartGold;
        public string BonusStartCard;

        // 캠프 건물 효과
        public int StartGemBonus;
        public int StartGoldBonus, GradeLuck, Herbs, Shrines, Supplies, FreeTowers, WaveWarnBonus, ExtraStartUnits;

        public LeaderDef Leader => CampDefs.Leader(LeaderId);

        public static RunConfig FromMeta() => Make(Meta.Data.leader, Meta.DeckOf(Meta.Data.leader));

        public static RunConfig Make(string leader, List<string> deck)
        {
            var r = new RunConfig { LeaderId = CampDefs.Leader(leader) != null ? leader : "commander", Hard = Meta.Data.difficulty == 2,
                Difficulty = Meta.Data.difficulty, Floors = Meta.Data.nextFloors };
            if (deck != null) r.Deck.AddRange(deck);
            r.ItemShare = Meta.ItemShare;
            foreach (var it in ItemDb.List) r.ItemWeights[it.Id] = Meta.ItemWeight(it.Id) * it.Weight;
            switch (r.LeaderId)
            {
                case "commander": r.UnitHpBonus = 2; break;
                case "archmage": r.MpRegenBonus = 1; break;
                case "shadow": r.LeaderStartGold = 3; r.DisarmBonus = 20; break;
                case "lich": r.SkeletonAtk = 1; r.SkeletonHp = 3; r.BonusStartCard = "c_raise"; break;
            }
            int lv(string id) => Meta.Level(id);
            r.StartGoldBonus = lv("treasury") * 2;
            r.StartGemBonus = lv("treasury") * 3;
            r.GradeLuck = lv("training");
            r.Herbs = new[] { 0, 3, 5, 8 }[Mathf.Clamp(lv("herbalist"), 0, 3)];
            r.Shrines = Mathf.Clamp(lv("shrine"), 0, 3);
            r.Supplies = lv("depot") * 2;
            r.FreeTowers = new[] { 0, 1, 1, 2 }[Mathf.Clamp(lv("watchpost"), 0, 3)];
            r.WaveWarnBonus = lv("watchpost") >= 2 ? 1 : 0;
            r.ExtraStartUnits = lv("barracks") >= 3 ? 1 : 0;
            Relics.ApplyEquipped(r);
            return r;
        }
    }
}
