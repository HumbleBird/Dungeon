using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>Wall: 벽 (오크가 부술 수 있음, 외곽 제외) / Floor: 바닥 / Spawn: 소환 구역 / Pit: 바닥 없는 낭떠러지 (공중 유닛만 통과)</summary>
    public enum TileType { Wall, Floor, Spawn, Pit }

    /// <summary>Chest: 일반 상자 (카드 + 골드) / CursedChest: 저주 상자 (시련을 버티면 영구 강화)</summary>
    public enum ItemType { Chest, CursedChest, Herb, Gem, GemShard, Torch }

    /// <summary>Fire는 예전 저장 호환용 (불러오면 불 함정 기믹 = FireVent로 바뀜).</summary>
    public enum TrapType { Spike, Poison, Fire }

    /// <summary>방 테마: 한 계열 몬스터만 나오고, 함정 · 바닥 색도 그 테마를 따른다.</summary>
    /// <summary>야영지의 큰 물건 (길을 막는다). Decor에는 CampBase를 더한 값으로 넣어 함께 저장한다.</summary>
    public enum CampKind { Tent, Supplies, LeanTo, Table }

    public enum RoomTheme { None, Crypt, Plague, Slime, Vampire, Bandit }

    public static class RoomThemes
    {
        public const int Count = 6;   // None 포함
        public static readonly string[] Names = { "", "납골당", "역병 무덤", "점액 동굴", "흡혈 성소", "도적 소굴" };
        public static readonly string[] Desc = { "", "해골들이 잠들지 못하는 곳 (가시 함정)", "썩은 시체가 들끓는 곳 (독 늪)", "점액이 고인 동굴 (독 늪)", "피를 바치던 성소 (불 함정)", "도적들이 훔친 물건을 쌓아 둔 곳 (가시 함정, 맞으면 골드를 빼앗김)" };
        static readonly string[][] Pool =
        {
            null,
            new[] { "skeleton", "skeleton", "skel_archer", "skel_mage" },
            new[] { "ghoul", "zombie", "zombie" },
            new[] { "slime" },
            new[] { "wraith", "bat", "bat" },
            new[] { "bandit" },
        };
        static readonly string[][] Bosses = { null, new[] { "bone_knight" }, new[] { "ghoul_matron", "plague_lord" }, new[] { "king_slime" }, new[] { "wraith_lord" }, new[] { "bandit_boss" } };
        static readonly TrapType[] TrapOf = { TrapType.Spike, TrapType.Spike, TrapType.Poison, TrapType.Poison, TrapType.Spike, TrapType.Spike };
        /// <summary>이 테마 방의 함정은 불 함정(분사구 기믹)으로 깐다.</summary>
        public static bool FireRoom(RoomTheme t) => t == RoomTheme.Vampire;
        public static readonly Color[] FloorTint =
        {
            Color.white, new Color(0.82f, 0.86f, 1.05f), new Color(0.78f, 1f, 0.68f), new Color(0.7f, 1f, 0.82f), new Color(1.05f, 0.66f, 0.7f), new Color(1.05f, 0.88f, 0.7f),
        };
        public static readonly Color32[] Minimap =
        {
            new Color32(0, 0, 0, 0), new Color32(150, 160, 200, 255), new Color32(110, 150, 80, 255), new Color32(90, 170, 120, 255), new Color32(170, 70, 90, 255), new Color32(170, 130, 80, 255),
        };

        public static string Pick(RoomTheme t) { var a = Pool[(int)t]; return a[Random.Range(0, a.Length)]; }
        public static string Boss(RoomTheme t) { var a = Bosses[(int)t]; return a[Random.Range(0, a.Length)]; }
        public static TrapType Trap(RoomTheme t) => TrapOf[(int)t];
        /// <summary>테마 장식물 · 벽 · 바닥 모델 키.</summary>
        public static readonly string[] PropKey = { null, "m_theme_crypt", "m_theme_plague", "m_theme_slime", "m_theme_vampire", "m_v_crate" };   // 도적 소굴: 훔친 물건 상자
        public static readonly string[] WallKey = { null, "m_tw_crypt", "m_tw_plague", "m_tw_slime", "m_tw_vampire", null };
        public static readonly string[] FloorKey = { null, "m_tf_crypt", "m_tf_plague", "m_tf_slime", "m_tf_vampire", null };
    }

    /// <summary>칸과 칸을 잇는 연결: 계단(층 사이) / 순간이동 문양(같은 층의 먼 두 방).</summary>
    public enum LinkKind { StairsUp, StairsDown, Teleport }

    /// <summary>
    /// 던전 기믹.
    /// FireVent: 불 함정 (3턴 주기: 잠잠 → 달아오름(경고) → 분출, 그 위의 유닛에게 화염 피해)
    /// Crumble: 무너지는 바닥 (밟으면 금이 가고, 금 간 바닥을 떠나면 무너져 낭떠러지가 됨)
    /// Fountain: 회복의 샘 (아군이 밟으면 체력 회복 + 독 해제, 한 번 쓰면 몇 턴 동안 마름)
    /// </summary>
    public enum GimmickType { FireVent, Crumble, Fountain, Lever, TrapDoor }

    /// <summary>
    /// 절차적으로 생성되는 던전 맵. 방 여러 개를 복도로 잇고, 일부 방에 낭떠러지를 판다.
    /// 본진(소환 구역)은 한쪽 구석 방, 보스룸은 반대편 구석, 보물은 본진에서 가장 먼 일반 방에 놓인다.
    ///
    /// 다층 던전: 층들을 한 격자 안에 넓은 벽(FloorGap)을 사이에 두고 나란히 놓는다 (층 사이 벽은 부술 수 없음).
    /// 층과 층은 계단 링크(Links)로만 이어지므로, 기존의 2D 좌표/길찾기/시야 로직이 그대로 동작한다.
    /// 본진과 보스룸은 각각 무작위 층 (같은 층일 수도 있음). 단층은 FloorCount == 1 (예전과 같음).
    /// </summary>
    public class DungeonMap
    {
        public const int MinSize = 42, MaxSize = 66;            // 단층 크기
        public const int MultiMinSize = 30, MultiMaxSize = 40;  // (예전 값) 다층의 층 크기는 이제 GenTuning.FloorSide(층 수)
        public const int FloorGap = 48;                         // 층 사이 간격 (카메라에 옆 층이 보이지 않을 만큼)

        public int Width { get; private set; }
        public int Height { get; private set; }
        public Vector2Int Treasure { get; private set; }
        public Vector2Int Portal { get; private set; }
        /// <summary>탈출구 (문 + 파란 횃불): 아군 유닛 하나만 닿아도 던전에서 탈출한다. 본진이 없는 층의 계단에서 먼 구석. 없으면 x &lt; 0.</summary>
        public Vector2Int Escape { get; private set; } = new Vector2Int(-1, -1);
        /// <summary>보스(오크 족장 · 보스 슬라임 …)가 잠들어 있는 방. 플레이어 유닛이 들어오면 보스 전투 시작.</summary>
        public RectInt BossRoom { get; private set; }
        public Vector2Int BossSpawn { get; private set; }
        /// <summary>(유닛 Id, 위치)</summary>
        public readonly List<KeyValuePair<string, Vector2Int>> EnemySpawns = new List<KeyValuePair<string, Vector2Int>>();
        public readonly Dictionary<Vector2Int, ItemType> Items = new Dictionary<Vector2Int, ItemType>();
        public readonly Dictionary<Vector2Int, TrapType> Traps = new Dictionary<Vector2Int, TrapType>();
        /// <summary>방해물 (유닛 Id, 위치): 복도의 임시 벽, 방 벽가의 임시 상자. 중립 유닛으로 생성된다.</summary>
        public readonly List<KeyValuePair<string, Vector2Int>> Obstacles = new List<KeyValuePair<string, Vector2Int>>();
        /// <summary>NPC (유닛 Id, 위치): 상인, 의뢰인, 검객, 순례자. 중립 유닛으로 생성된다.</summary>
        public readonly List<KeyValuePair<string, Vector2Int>> Npcs = new List<KeyValuePair<string, Vector2Int>>();
        /// <summary>방 목록 (0 = 보스룸). 전초 기지 건설, 빈 방 기습 판정에 쓴다.</summary>
        public readonly List<RectInt> Rooms = new List<RectInt>();
        /// <summary>테마가 붙은 방 (Rooms 번호 → 테마).</summary>
        public readonly Dictionary<int, RoomTheme> RoomThemeOf = new Dictionary<int, RoomTheme>();
        /// <summary>테마 방 구석의 장식물 칸 (바닥은 그려지지만 못 지나감).</summary>
        public readonly Dictionary<Vector2Int, RoomTheme> Decor = new Dictionary<Vector2Int, RoomTheme>();
        public RoomTheme ThemeAt(Vector2Int p) { int r = RoomAt(p); return r >= 0 && RoomThemeOf.TryGetValue(r, out var t) ? t : RoomTheme.None; }
        public int SpawnRoom { get; private set; } = -1;

        // ── 다층 / 링크 / 기믹 ────────────────────────────
        public int FloorCount { get; private set; } = 1;
        /// <summary>층마다 격자 안의 영역 (0 = 맨 아래층 B1).</summary>
        public RectInt[] FloorRects { get; private set; }
        /// <summary>계단/순간이동 문양: 양쪽 칸이 서로를 가리킨다. 길찾기에서 옆 칸처럼 1걸음으로 친다.</summary>
        public readonly Dictionary<Vector2Int, Vector2Int> Links = new Dictionary<Vector2Int, Vector2Int>();
        public readonly Dictionary<Vector2Int, LinkKind> LinkKinds = new Dictionary<Vector2Int, LinkKind>();
        /// <summary>뚫린 층: 위층의 구멍(낭떠러지). 떨어지면 아래층 같은 자리로 내려간다.</summary>
        public readonly HashSet<Vector2Int> Voids = new HashSet<Vector2Int>();
        /// <summary>거대 웜이 파고 지나간 칸 (구멍 · 다져진 바닥 모두). 굴착 자국 외형.</summary>
        public readonly HashSet<Vector2Int> WormDug = new HashSet<Vector2Int>();
        /// <summary>밧줄이 걸린 구멍 칸 (위층 쪽). 밧줄 외형이 위층 구멍 가장자리와 아래층 착지 칸에 남는다.</summary>
        public readonly HashSet<Vector2Int> Ropes = new HashSet<Vector2Int>();
        /// <summary>벽에 건 횃불: 바닥 칸 → 벽 방향.</summary>
        public readonly Dictionary<Vector2Int, Vector2Int> WallTorches = new Dictionary<Vector2Int, Vector2Int>();
        public readonly Dictionary<Vector2Int, GimmickType> Gimmicks = new Dictionary<Vector2Int, GimmickType>();
        /// <summary>기믹 상태: 화염 분사구 = 주기 오프셋(0~2), 무너지는 바닥 = 1이면 금 감, 샘 = 남은 마름 턴.</summary>
        public readonly Dictionary<Vector2Int, int> GimmickState = new Dictionary<Vector2Int, int>();

        public bool MultiFloor => FloorCount > 1;
        /// <summary>실제로 놀 수 있는 넓이 (층 사이 간격 제외). 콘텐츠 수량 계산용.</summary>
        public int PlayArea
        {
            get
            {
                int a = 0;
                foreach (var r in FloorRects) a += r.width * r.height;
                return a;
            }
        }

        /// <summary>칸이 속한 층 (층 사이 간격이면 -1).</summary>
        public int FloorOf(Vector2Int p)
        {
            if (FloorRects == null || FloorRects.Length == 1) return 0;
            for (int i = 0; i < FloorRects.Length; i++) if (FloorRects[i].Contains(p)) return i;
            return -1;
        }

        /// <summary>월드 x 좌표 기준 가장 가까운 층 (카메라가 어느 층을 보는지).</summary>
        public int NearestFloor(Vector2 grid)
        {
            if (FloorCount == 1) return 0;
            int best = 0;
            float bd = float.MaxValue;
            for (int i = 0; i < FloorRects.Length; i++)
            {
                var r = FloorRects[i];
                float dx = grid.x < r.xMin ? r.xMin - grid.x : grid.x > r.xMax - 1 ? grid.x - (r.xMax - 1) : 0f;
                float dy = grid.y < r.yMin ? r.yMin - grid.y : grid.y > r.yMax - 1 ? grid.y - (r.yMax - 1) : 0f;
                float d = dx + dy;
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        /// <summary>층 이름: B1, 1F, 2F … (단층이면 빈 문자열).</summary>
        public string FloorName(int f) => FloorCount <= 1 || f < 0 ? "" : f == 0 ? "B1" : $"{f}F";

        /// <summary>층 안의 지역 좌표 (층 왼쪽 위 = 0,0). 방향 비교용.</summary>
        public Vector2Int Local(Vector2Int p)
        {
            int f = FloorOf(p);
            return f < 0 ? p : p - FloorRects[f].position;
        }

        /// <summary>다른 층의 같은 자리.</summary>
        public Vector2Int OnFloor(Vector2Int p, int floor) => Local(p) + FloorRects[Mathf.Clamp(floor, 0, FloorCount - 1)].position;

        public bool IsStairs(Vector2Int p) => LinkKinds.TryGetValue(p, out var k) && k != LinkKind.Teleport;
        public bool IsTeleport(Vector2Int p) => LinkKinds.TryGetValue(p, out var k) && k == LinkKind.Teleport;

        /// <summary>층 사이 계단 쌍 (아래층 칸, 위층 칸).</summary>
        public readonly List<(Vector2Int lo, Vector2Int hi)> StairPairs = new List<(Vector2Int, Vector2Int)>();

        /// <summary>
        /// 층을 고려한 거리: 같은 층이면 맨해튼, 다른 층이면 계단을 거쳐 가는 거리 (계단 1걸음).
        /// AI가 다른 층의 목표를 쫓을 때 계단 쪽으로 가게 한다.
        /// </summary>
        public int FloorDist(Vector2Int a, Vector2Int b)
        {
            if (FloorCount == 1) return Manhattan(a, b);
            int fa = FloorOf(a), fb = FloorOf(b);
            if (fa == fb || fa < 0 || fb < 0) return Manhattan(a, b);
            int best = 100000;
            foreach (var (lo, hi) in StairPairs)
            {
                if (fb > fa && FloorOf(lo) == fa) best = Mathf.Min(best, Manhattan(a, lo) + 1 + FloorDist(hi, b));
                else if (fb < fa && FloorOf(hi) == fa) best = Mathf.Min(best, Manhattan(a, hi) + 1 + FloorDist(lo, b));
            }
            return best;
        }

        /// <summary>a에서 b(다른 층)로 가려면 먼저 들러야 할 이 층의 계단. 같은 층이면 null.</summary>
        public Vector2Int? StairToward(Vector2Int a, Vector2Int b)
        {
            int fa = FloorOf(a), fb = FloorOf(b);
            if (FloorCount == 1 || fa == fb || fa < 0 || fb < 0) return null;
            Vector2Int? best = null;
            int bd = int.MaxValue;
            foreach (var (lo, hi) in StairPairs)
            {
                Vector2Int mine, other;
                if (fb > fa && FloorOf(lo) == fa) { mine = lo; other = hi; }
                else if (fb < fa && FloorOf(hi) == fa) { mine = hi; other = lo; }
                else continue;
                int d = Manhattan(a, mine) + 1 + FloorDist(other, b);
                if (d < bd) { bd = d; best = mine; }
            }
            return best;
        }

        /// <summary>칸이 속한 방 번호 (복도면 -1).</summary>
        public int RoomAt(Vector2Int p)
        {
            for (int i = 0; i < Rooms.Count; i++) if (Rooms[i].Contains(p)) return i;
            return -1;
        }

        TileType[,] tiles;

        static readonly Vector2Int[] Dirs = { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };

        // ── 질의 ──────────────────────────────────────────
        public bool InBounds(Vector2Int p) => p.x >= 0 && p.y >= 0 && p.x < Width && p.y < Height;
        public TileType Get(Vector2Int p) => InBounds(p) ? tiles[p.x, p.y] : TileType.Wall;
        public void Set(Vector2Int p, TileType t) { if (InBounds(p)) tiles[p.x, p.y] = t; }

        /// <summary>벽이 아닌 칸 (낭떠러지 포함). 스킬 대상/범위 판정용.</summary>
        public bool IsWalkable(Vector2Int p) => Get(p) != TileType.Wall;
        /// <summary>바닥이 있는 칸 (지상 유닛이 설 수 있음).</summary>
        public bool IsGround(Vector2Int p) { var t = Get(p); return (t == TileType.Floor || t == TileType.Spawn) && !Decor.ContainsKey(p); }
        /// <summary>해당 유닛 종류가 지나갈 수 있는 칸. 공중 유닛은 낭떠러지 위로 날 수 있다.</summary>
        public bool IsPassable(Vector2Int p, bool flying) => flying ? IsWalkable(p) : IsGround(p);
        /// <summary>부술 수 있는 벽 (층의 외곽 벽과 층 사이 벽은 제외).</summary>
        public bool IsBreakable(Vector2Int p)
        {
            if (Get(p) != TileType.Wall) return false;
            int f = FloorOf(p);
            if (f < 0) return false;
            var r = FloorRects[f];
            return p.x > r.xMin && p.y > r.yMin && p.x < r.xMax - 1 && p.y < r.yMax - 1;
        }

        /// <summary>계단/순간이동 링크의 반대편 (없으면 false).</summary>
        public bool TryLink(Vector2Int p, out Vector2Int q) => Links.TryGetValue(p, out q);

        // ── 거대 웜 자리 ───────────────────────────────────
        /// <summary>
        /// 거대 웜이 세로로 지나갈 수 있는 자리가 한 곳이라도 있는가 (GameManager.TryWormColumn과 같은 기준, 맵만 보고).
        /// 위아래 두 층의 같은 좌표에 몸(WormSize×WormSize)이 모두 본진에서 걸어갈 수 있는 바닥이고,
        /// 본진 근처 · 보스룸 · 계단(과 그 옆) · 보물이 아니며, 위층에 구멍을 뚫어도 그 층의 계단 · 본진 · 보스룸 · 보물 사이 길이 끊기지 않아야 한다.
        /// </summary>
        public bool HasWormColumn()
        {
            if (FloorCount < 2) return true;
            int s = Mathf.Max(1, GenTuning.WormSize);
            var reach = DistancesFrom(Portal);
            for (int k = 1; k < FloorCount; k++)
            {
                var up = FloorRects[k];
                var keys = WormKeyPoints(k);
                for (int lx = 1; lx + s < up.width; lx++)
                for (int ly = 1; ly + s < up.height; ly++)
                {
                    bool ok = true;
                    var blocked = new HashSet<Vector2Int>();
                    for (int dx = 0; dx < s && ok; dx++)
                    for (int dy = 0; dy < s && ok; dy++)
                    {
                        var local = new Vector2Int(lx + dx, ly + dy);
                        for (int f = k - 1; f <= k && ok; f++)
                        {
                            var q = FloorRects[f].position + local;
                            ok = FloorRects[f].Contains(q) && WormTileOk(q, f, reach);
                        }
                        if (ok) blocked.Add(up.position + local);
                    }
                    if (!ok) continue;
                    if (WormHoleKeepsPaths(k, keys, blocked)) return true;
                }
            }
            return false;
        }

        bool WormTileOk(Vector2Int q, int k, Dictionary<Vector2Int, int> reach)
        {
            var fr = FloorRects[k];
            if (q.x <= fr.xMin || q.y <= fr.yMin || q.x >= fr.xMax - 1 || q.y >= fr.yMax - 1) return false;
            if (!IsGround(q) || !reach.ContainsKey(q)) return false;
            if (FloorOf(Portal) == k && Mathf.Max(Mathf.Abs(q.x - Portal.x), Mathf.Abs(q.y - Portal.y)) <= 3) return false;
            if (BossRoom.Contains(q) || Links.ContainsKey(q) || Get(q) == TileType.Spawn || q == Treasure) return false;
            foreach (var d in Dirs) if (Links.ContainsKey(q + d)) return false;
            return true;
        }

        List<Vector2Int> WormKeyPoints(int k)
        {
            var list = new List<Vector2Int>();
            foreach (var l in Links.Keys) if (FloorOf(l) == k) list.Add(l);
            if (FloorOf(Portal) == k) list.Add(Portal);
            var bc = new Vector2Int(BossRoom.x + BossRoom.width / 2, BossRoom.y + BossRoom.height / 2);
            if (FloorOf(bc) == k && IsGround(bc)) list.Add(bc);
            if (FloorOf(Treasure) == k) list.Add(Treasure);
            return list;
        }

        bool WormHoleKeepsPaths(int k, List<Vector2Int> keys, HashSet<Vector2Int> blocked)
        {
            foreach (var start in keys)
            {
                if (blocked.Contains(start) || !IsGround(start)) continue;
                if (KeysReached(k, start, keys, blocked) < KeysReached(k, start, keys, null)) return false;
            }
            return true;
        }

        int KeysReached(int k, Vector2Int start, List<Vector2Int> keys, HashSet<Vector2Int> blocked)
        {
            var seen = new HashSet<Vector2Int> { start };
            var q = new Queue<Vector2Int>();
            q.Enqueue(start);
            while (q.Count > 0)
            {
                var c = q.Dequeue();
                foreach (var d in Dirs)
                {
                    var n = c + d;
                    if (seen.Contains(n) || (blocked != null && blocked.Contains(n)) || !IsGround(n) || FloorOf(n) != k) continue;
                    seen.Add(n);
                    q.Enqueue(n);
                }
            }
            int r = 0;
            foreach (var p in keys) if (seen.Contains(p)) r++;
            return r;
        }

        // ── 생성 ──────────────────────────────────────────
        /// <summary>
        /// 판 구성: 1~5층 중 무작위 (가중치는 GenTuning.FloorW, 개발자 창 → 생성).
        /// 층이 많을수록 층 하나를 작게 만들어 한 판이 목표 시간(기본 30분)을 넘지 않게 한다.
        /// </summary>
        public static DungeonMap CreateRandom(int floors = 0)
        {
            GenTuning.Load();   // 몬스터 수 · 함정 수 · 몬스터 구성 · 층 (개발자 창 → 생성)
            if (floors <= 0) floors = GenTuning.RollFloors();
            floors = Mathf.Clamp(floors, 1, 5);
            // 만들기 어려우면 층을 하나씩 줄여 다시.
            // 거대 웜이 켜져 있으면 웜이 지나갈 수 있는 자리(위아래 두 층이 이어지는 기둥)가 한 곳 이상 있는 맵만 쓴다.
            for (int fl = floors; fl > 1; fl--)
            {
                var side = GenTuning.FloorSide(fl);
                DungeonMap noWorm = null;
                for (int attempt = 0; attempt < 40; attempt++)
                {
                    var mm = GenerateMulti(fl, side);
                    if (mm == null) continue;
                    if (!GenTuning.WormOn || mm.HasWormColumn()) return mm;
                    if (noWorm == null) noWorm = mm;
                }
                if (noWorm != null)
                {
                    Debug.LogWarning("[DungeonMap] 웜이 지나갈 자리가 있는 맵을 만들지 못해 그대로 사용");
                    return noWorm;
                }
            }
            var s1 = GenTuning.FloorSide(1);
            int lo = Mathf.Clamp(s1.x, MinSize, MaxSize), hi = Mathf.Clamp(s1.y, lo, MaxSize);
            for (int attempt = 0; attempt < 20; attempt++)
            {
                var m = Generate(Random.Range(lo, hi + 1), Random.Range(lo, hi + 1));
                if (m != null) return m;
            }
            return Generate(MinSize, MinSize, true);
        }

        static DungeonMap Generate(int w, int h, bool force = false)
        {
            var m = new DungeonMap { Width = w, Height = h, tiles = new TileType[w, h] };   // 전부 벽(0)
            m.FloorRects = new[] { new RectInt(0, 0, w, h) };
            m.FloorCount = 1;

            // 본진 구석과 그 반대편 (보스룸)
            var corner = new Vector2Int(Random.value < 0.5f ? 0 : w - 1, Random.value < 0.5f ? 0 : h - 1);
            var rooms = m.LayoutFloor(m.FloorRects[0], corner, true, true, force, out int spawnRoom);
            if (rooms == null) return null;
            return m.Populate(rooms, 0, spawnRoom, force) ? m : null;
        }

        /// <summary>
        /// 다층 던전: 층마다 따로 방/복도를 만들고 계단으로 잇는다.
        /// 본진 층 · 보스 층은 무작위. 본진 층에서 멀어질수록 적이 강해진다.
        /// </summary>
        static DungeonMap GenerateMulti(int floors, Vector2Int side)
        {
            var sizes = new Vector2Int[floors];
            int totalW = 0, maxH = 0;
            for (int i = 0; i < floors; i++)
            {
                sizes[i] = new Vector2Int(Random.Range(side.x, side.y + 1), Random.Range(side.x, side.y + 1));
                totalW += sizes[i].x;
                maxH = Mathf.Max(maxH, sizes[i].y);
            }
            totalW += FloorGap * (floors - 1);
            var m = new DungeonMap { Width = totalW, Height = maxH, tiles = new TileType[totalW, maxH], FloorCount = floors };
            m.FloorRects = new RectInt[floors];
            int x0 = 0;
            for (int i = 0; i < floors; i++)
            {
                m.FloorRects[i] = new RectInt(x0, 0, sizes[i].x, sizes[i].y);
                x0 += sizes[i].x + FloorGap;
            }

            // 본진 구석 (지역 좌표). 층마다 같은 구석 기준이라 위층 보스룸은 반대편 구석에 놓인다.
            var cornerLocal = new Vector2Int(Random.value < 0.5f ? 0 : 1, Random.value < 0.5f ? 0 : 1);
            var all = new List<RectInt>();
            var floorRooms = new List<List<RectInt>>();
            int spawnRoom = -1, bossRoomIdx = -1;
            // 본진 층과 보스 층은 각각 무작위 (같은 층일 수도 있음)
            int portalFloor = Random.Range(0, floors);
            int bossFloor = Random.value < GenTuning.BossSameFloorPct / 100f ? portalFloor : (portalFloor + Random.Range(1, floors)) % floors;
            for (int f = 0; f < floors; f++)
            {
                var fr = m.FloorRects[f];
                var corner = new Vector2Int(fr.x + cornerLocal.x * (fr.width - 1), fr.y + cornerLocal.y * (fr.height - 1));
                bool portal = f == portalFloor, boss = f == bossFloor;
                var rooms = m.LayoutFloor(fr, corner, portal, boss, false, out int sr);
                if (rooms == null) return null;
                floorRooms.Add(rooms);
                if (boss) bossRoomIdx = all.Count;        // LayoutFloor: 보스가 있으면 0번이 보스룸
                if (portal) spawnRoom = all.Count + sr;
                all.AddRange(rooms);
            }
            // 보스룸을 0번으로 (Rooms[0] = 보스룸 규칙)
            if (bossRoomIdx != 0)
            {
                var b = all[bossRoomIdx];
                all.RemoveAt(bossRoomIdx);
                all.Insert(0, b);
                if (spawnRoom < bossRoomIdx) spawnRoom++;
            }

            // 계단: 층 k ↔ k+1. 위층 방의 한 칸과 아래층 같은 자리를 잇는다 (아래층에 바닥이 없으면 작은 방을 파고 복도로 연결).
            for (int f = 0; f + 1 < floors; f++)
            {
                int pairs = Random.value < 0.55f ? 2 : 1;
                if (!m.PlaceStairs(f, floorRooms[f], floorRooms[f + 1], all, pairs)) return null;
            }
            return m.Populate(all, 0, spawnRoom, false) ? m : null;
        }

        /// <summary>
        /// 층 하나의 방/복도. area 안에만 판다. boss면 반환 목록의 0번이 보스룸.
        /// portal이면 corner에 가장 가까운 방에 본진(소환 구역)을 만들고 spawnRoom에 그 번호를 돌려준다.
        /// </summary>
        List<RectInt> LayoutFloor(RectInt area, Vector2Int corner, bool portal, bool boss, bool force, out int spawnRoom)
        {
            spawnRoom = -1;
            int w = area.width, h = area.height, ax = area.x, ay = area.y;
            int lfarX = corner.x - ax == 0 ? w - 1 : 0, lfarY = corner.y - ay == 0 ? h - 1 : 0;
            var rooms = new List<RectInt>();
            if (boss)
            {
                int bw = Random.Range(12, 16), bh = Random.Range(10, 13), off = 7;
                if (MultiFloor) { bw = Random.Range(10, 13); bh = Random.Range(8, 11); off = 5; }
                int bx = lfarX == 0 ? Random.Range(2, off) : w - bw - Random.Range(2, off);
                int by = lfarY == 0 ? Random.Range(2, off) : h - bh - Random.Range(2, off);
                rooms.Add(new RectInt(ax + bx, ay + by, bw, bh));
            }

            // 일반 방 (넓이에 비례)
            int target = Mathf.Clamp(w * h / 140, MultiFloor ? 7 : 14, 72);
            for (int i = 0; i < target * 60 && rooms.Count < target; i++)
            {
                int rw = Random.Range(4, 11), rh = Random.Range(4, 9);
                var r = new RectInt(ax + Random.Range(1, w - rw - 1), ay + Random.Range(1, h - rh - 1), rw, rh);
                bool overlap = false;
                foreach (var o in rooms)
                    if (new RectInt(o.x - 2, o.y - 2, o.width + 4, o.height + 4).Overlaps(r)) { overlap = true; break; }
                if (!overlap) rooms.Add(r);
            }
            if (rooms.Count < target / 2 && !force) return null;
            if (rooms.Count < 3) return null;
            foreach (var r in rooms) Carve(r, TileType.Floor);

            // 복도: 최소 신장 트리 + 고리 몇 개
            var connected = new List<int> { 0 };
            var rest = new List<int>();
            for (int i = 1; i < rooms.Count; i++) rest.Add(i);
            while (rest.Count > 0)
            {
                int bi = -1, bj = -1, bd = int.MaxValue;
                foreach (int a in connected)
                foreach (int b in rest)
                {
                    int d = Dist(rooms[a], rooms[b]);
                    if (d < bd) { bd = d; bi = a; bj = b; }
                }
                Corridor(Center(rooms[bi]), Center(rooms[bj]));
                connected.Add(bj);
                rest.Remove(bj);
            }
            for (int i = 0; i < rooms.Count / 5 + 2; i++)
            {
                int a = Random.Range(0, rooms.Count), b = Random.Range(0, rooms.Count);
                if (a != b && Dist(rooms[a], rooms[b]) < 24) Corridor(Center(rooms[a]), Center(rooms[b]));
            }

            if (portal)
            {
                // 본진: 시작 구석에 가장 가까운 방 (보스룸 제외)
                int first = boss ? 1 : 0;
                int sr = first;
                for (int i = first + 1; i < rooms.Count; i++)
                    if (Manhattan(Center(rooms[i]), corner) < Manhattan(Center(rooms[sr]), corner)) sr = i;
                spawnRoom = sr;
                var spr = rooms[sr];
                Portal = Center(spr);
                for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    var p = Portal + new Vector2Int(dx, dy);
                    if (spr.Contains(p)) Set(p, TileType.Spawn);
                }
            }
            return rooms;
        }

        /// <summary>층 f와 f+1 사이 계단 n쌍. 아래층의 입구(본진/내려오는 계단)에서 먼 자리를 고른다.</summary>
        const int MinStairFromBase = 15;

        bool PlaceStairs(int f, List<RectInt> lower, List<RectInt> upper, List<RectInt> allRooms, int n)
        {
            // 아래층 입구: 0층은 본진, 그 위는 내려오는 계단
            var entries = new List<Vector2Int>();
            if (FloorOf(Portal) == f) entries.Add(Portal);
            foreach (var (lo, hi) in StairPairs) if (FloorOf(hi) == f) entries.Add(hi);
            var lowerRect = FloorRects[f];
            var cands = new List<(Vector2Int up, int score)>();
            foreach (var r in upper)
            {
                if (allRooms.Count > 0 && r.Equals(allRooms[0])) continue;   // 보스룸 제외
                for (int k = 0; k < 6; k++)
                {
                    var up = new Vector2Int(Random.Range(r.x + 1, r.xMax - 1), Random.Range(r.y + 1, r.yMax - 1));
                    if (Get(up) != TileType.Floor || Links.ContainsKey(up)) continue;
                    var down = OnFloor(up, f);
                    if (!lowerRect.Contains(down) || down.x <= lowerRect.xMin + 1 || down.y <= lowerRect.yMin + 1 ||
                        down.x >= lowerRect.xMax - 2 || down.y >= lowerRect.yMax - 2) continue;
                    if (Get(down) == TileType.Spawn || Links.ContainsKey(down)) continue;
                    // 본진(3x3) 가장자리에서 최소 MinStairFromBase칸 (체비쇼프 거리 ≤ 실제 걸음 수라 걸어서도 그 이상)
                    // 본진이 위층이면 내려가는 계단 쪽(up)이 본진 방에 놓일 수 있어 같이 본다
                    var atBase = FloorOf(Portal) == f ? down : up;
                    if (FloorOf(Portal) == FloorOf(atBase) && Chebyshev(Portal, atBase) - 1 < MinStairFromBase) continue;
                    int score = int.MaxValue;
                    foreach (var e in entries) score = Mathf.Min(score, Manhattan(e, down));
                    foreach (var (lo, hi) in StairPairs) if (FloorOf(lo) == f) score = Mathf.Min(score, Manhattan(lo, down) * 2);   // 계단끼리는 떨어뜨림
                    cands.Add((up, score));
                }
            }
            if (cands.Count == 0) return false;
            cands.Sort((a, b) => b.score.CompareTo(a.score));
            int made = 0;
            var usedUp = new List<Vector2Int>();
            for (int i = 0; i < cands.Count && made < n; i++)
            {
                // 상위 후보 중 무작위 (항상 같은 자리가 되지 않도록)
                int pick = Mathf.Min(cands.Count - 1, i + Random.Range(0, Mathf.Min(4, cands.Count - i)));
                var up = cands[pick].up;
                if (usedUp.Exists(u => Manhattan(u, up) < 10)) continue;
                var down = OnFloor(up, f);
                if (Get(down) != TileType.Floor)
                {
                    bool spawnNear = false;
                    foreach (var q in new RectInt(down.x - 1, down.y - 1, 3, 3).allPositionsWithin) if (Get(q) == TileType.Spawn || Links.ContainsKey(q)) spawnNear = true;
                    if (spawnNear) continue;
                    // 아래층에 작은 방을 파고 가장 가까운 방과 복도로 잇는다
                    var room = new RectInt(down.x - 1, down.y - 1, 3, 3);
                    Carve(room, TileType.Floor);
                    RectInt near = lower[0];
                    int nd = int.MaxValue;
                    foreach (var r in lower)
                    {
                        int d = Manhattan(Center(r), down);
                        if (d < nd) { nd = d; near = r; }
                    }
                    Corridor(down, Center(near));
                }
                Links[down] = up; Links[up] = down;
                LinkKinds[down] = LinkKind.StairsUp;
                LinkKinds[up] = LinkKind.StairsDown;
                StairPairs.Add((down, up));
                usedUp.Add(up);
                made++;
            }
            return made > 0;
        }

        /// <summary>
        /// 방/복도가 다 파인 뒤의 공통 단계: 낭떠러지, 뚫린 층, 보물/보스, 적, 둥지, 도적, NPC, 상자, 함정, 기믹, 방해물.
        /// rooms[bossRoom]이 보스룸, rooms[spawnRoom]이 본진 방.
        /// </summary>
        const int NpcMinGap = 24;   // shortcut: 길 거리 근사 (방 2개 + 복도), 방이 아주 크면 더 늘릴 것

        /// <summary>탈출구 자리: 본진 층이 아닌 층(다층일 때)의 벽가 칸 중 계단(단층이면 본진)에서 가장 먼 곳, 구석이면 가산.</summary>
        Vector2Int PickEscape(List<RectInt> rooms, List<int> order, int treasureRoom, HashSet<Vector2Int> used, Dictionary<Vector2Int, int> dist)
        {
            var best = new Vector2Int(-1, -1);
            float bestScore = -1f;
            int sf = FloorOf(Portal);
            var dirs = new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };
            for (int pass = 0; pass < 2 && best.x < 0; pass++)
            foreach (int i in order)
            {
                var r = rooms[i];
                if (i == treasureRoom || (pass == 0 && MultiFloor && FloorOf(new Vector2Int(r.x, r.y)) == sf)) continue;
                foreach (var p in r.allPositionsWithin)
                {
                    if (Get(p) != TileType.Floor || used.Contains(p) || Links.ContainsKey(p) || Gimmicks.ContainsKey(p)) continue;
                    int walls = 0;
                    foreach (var d in dirs) if (Get(p + d) == TileType.Wall) walls++;
                    if (walls == 0) continue;
                    float s = 9999f;
                    int f = FloorOf(p);
                    foreach (var l in Links.Keys) if (FloorOf(l) == f) s = Mathf.Min(s, Mathf.Abs(l.x - p.x) + Mathf.Abs(l.y - p.y));
                    if (s > 9998f) s = dist.TryGetValue(p, out var dd) ? dd : 0;
                    s += walls >= 2 ? 3f : 0f;
                    if (s > bestScore) { bestScore = s; best = p; }
                }
            }
            return best;
        }

        // ── 야영지 (본진 방) ──────────────────────────────
        const int CampBase = 100;
        public static bool IsCamp(RoomTheme decor, out CampKind kind) { kind = (CampKind)((int)decor - CampBase); return (int)decor >= CampBase; }

        /// <summary>처음 카메라에서 볼 때 모닥불 뒤쪽인가 (키 큰 물건이 불을 가리지 않게).</summary>
        internal bool BackSide(Vector2Int fromPortal) => fromPortal.x - fromPortal.y > 0;

        /// <summary>야영지 물건을 놓을 수 있는 칸: 본진 방에서 모닥불 2~3칸 거리의 빈 바닥 (방 입구 · 계단 옆은 비운다).</summary>
        internal List<Vector2Int> CampSpots()
        {
            var list = new List<Vector2Int>();
            int room = RoomAt(Portal);
            if (room < 0) return list;
            for (int dy = -3; dy <= 3; dy++)
            for (int dx = -3; dx <= 3; dx++)
            {
                if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) < 2) continue;
                var p = Portal + new Vector2Int(dx, dy);
                if (Get(p) != TileType.Floor || RoomAt(p) != room || Decor.ContainsKey(p) || Links.ContainsKey(p) || Gimmicks.ContainsKey(p) || p == Treasure || p == Escape) continue;
                bool mouth = false;
                foreach (var d in Dirs) if (Links.ContainsKey(p + d) || (IsWalkable(p + d) && RoomAt(p + d) != room)) { mouth = true; break; }
                if (!mouth) list.Add(p);
            }
            return list;
        }

        /// <summary>천막 · 보급품 · 지도 탁자를 모닥불 둘레에 놓는다. 어디로도 길이 끊기지 않는 자리만 쓴다. taken = 비워 둘 칸 (불러올 때 유닛 자리).</summary>
        internal void PlaceCamp(HashSet<Vector2Int> taken = null)
        {
            foreach (var t in Decor.Values) if (IsCamp(t, out _)) return;   // 이미 있음
            int reach = GroundDistances(Portal).Count;
            foreach (var kind in new[] { CampKind.Tent, CampKind.Supplies, CampKind.LeanTo, CampKind.Table })
            {
                var spots = CampSpots();
                spots.RemoveAll(p => Items.ContainsKey(p) || Traps.ContainsKey(p) || WallTorches.ContainsKey(p) || (taken != null && taken.Contains(p)));
                if (spots.Count < 8) return;   // 좁은 방: 움직일 자리를 남긴다
                var score = new Dictionary<Vector2Int, float>();
                foreach (var p in spots)
                {
                    var o = p - Portal;
                    float s = Random.value * 1.5f - Mathf.Max(Mathf.Abs(o.x), Mathf.Abs(o.y)) + (BackSide(o) ? 2f : 0f);
                    if (Mathf.Abs(o.x) == Mathf.Abs(o.y)) s += 0.7f;
                    foreach (var d in Dirs) { if (Get(p + d) == TileType.Wall) s += 0.8f; if (Decor.ContainsKey(p + d)) s -= 2.5f; }
                    score[p] = s;
                }
                spots.Sort((a, b) => score[b].CompareTo(score[a]));
                foreach (var p in spots)
                {
                    Decor[p] = (RoomTheme)(CampBase + (int)kind);
                    if (GroundDistances(Portal).Count == reach - 1) { reach--; break; }
                    Decor.Remove(p);   // 길이 끊긴다
                }
            }
        }

        bool Populate(List<RectInt> rooms, int bossRoom, int spawnRoom, bool force)
        {
            int area = PlayArea;
            BossRoom = rooms[bossRoom];
            Rooms.AddRange(rooms);
            SpawnRoom = spawnRoom;

            // 본진에서의 거리로 방 정렬 (보스룸, 본진 방 제외)
            var dist = GroundDistances(Portal);
            if (!dist.ContainsKey(Center(BossRoom)) && !force) return false;
            var order = new List<int>();
            for (int i = 0; i < rooms.Count; i++) if (i != spawnRoom && i != bossRoom) order.Add(i);
            if (order.Count == 0) return false;
            order.Sort((a, b) => RoomDist(dist, rooms[b]).CompareTo(RoomDist(dist, rooms[a])));   // 먼 방부터
            int treasureRoom = order[0];

            // 낭떠러지: 큰 방 안쪽에 구덩이 (연결이 끊기면 되돌림)
            int pits = 0, maxPits = Mathf.Max(4, area / 700);
            foreach (int i in Shuffled(order))
            {
                if (pits >= maxPits) break;
                var r = rooms[i];
                if (i == treasureRoom || r.width < 6 || r.height < 5) continue;
                int pw = Random.Range(2, Mathf.Min(5, r.width - 3)), ph = Random.Range(1, Mathf.Min(4, r.height - 3) + 1);
                var pr = new RectInt(Random.Range(r.x + 1, r.xMax - pw), Random.Range(r.y + 1, r.yMax - ph), pw, ph);
                if (TryDig(pr)) pits++;
            }

            // 뚫린 층: 위층 방 안쪽에 아래층이 내려다보이는 구멍 (아래층 같은 자리가 바닥일 때만)
            if (MultiFloor)
            {
                for (int f = 1; f < FloorCount; f++)
                {
                    int voids = 0;
                    foreach (int i in Shuffled(order))
                    {
                        if (voids >= 2) break;
                        var r = rooms[i];
                        if (FloorOf(new Vector2Int(r.x, r.y)) != f || i == treasureRoom || r.width < 6 || r.height < 5) continue;
                        int pw = Random.Range(2, 4), ph = 2;
                        var pr = new RectInt(Random.Range(r.x + 1, r.xMax - pw), Random.Range(r.y + 1, r.yMax - ph), pw, ph);
                        bool below = true;
                        foreach (var p in pr.allPositionsWithin)
                        {
                            var q = OnFloor(p, f - 1);
                            if (Get(q) != TileType.Floor || Links.ContainsKey(q)) { below = false; break; }
                        }
                        if (!below || !TryDig(pr)) continue;
                        voids++;
                    }
                }
                // 이미 판 낭떠러지 중 아래층에 바닥이 있는 칸도 뚫린 층
                for (int x = 0; x < Width; x++)
                for (int y = 0; y < Height; y++)
                {
                    var p = new Vector2Int(x, y);
                    int f = FloorOf(p);
                    if (f <= 0 || Get(p) != TileType.Pit) continue;
                    if (IsGround(OnFloor(p, f - 1))) Voids.Add(p);
                }
            }

            // 보물 / 보스
            var used = new HashSet<Vector2Int>();
            for (int dx = -3; dx <= 3; dx++)
            for (int dy = -3; dy <= 3; dy++) used.Add(Portal + new Vector2Int(dx, dy));   // 본진 주변은 비움
            foreach (var l in Links.Keys) used.Add(l);                                     // 계단 칸은 비움
            PlaceCamp();

            Treasure = FreeTileIn(rooms[treasureRoom], used, true);
            var boss = Center(BossRoom);
            if (Treasure.x < 0 || !IsGround(boss) || Links.ContainsKey(boss)) return false;
            used.Add(Treasure);
            used.Add(boss);
            Escape = PickEscape(rooms, order, treasureRoom, used, dist);
            if (Escape.x >= 0) foreach (var d in new[] { Vector2Int.zero, Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right }) used.Add(Escape + d);
            BossSpawn = boss;
            string bossId = Database.PickBoss();   // 보스: 후보 중 무작위
            EnemySpawns.Add(new KeyValuePair<string, Vector2Int>(bossId, boss));

            // 보스룸 호위병: 보스 계열 (슬라임 보스 → 슬라임, 그 밖 → 해골 궁수 1 + 해골 2)
            for (int k = 0; k < 3; k++)
            {
                var p = FreeTileIn(BossRoom, used, true);
                if (p.x < 0) break;
                used.Add(p);
                EnemySpawns.Add(new KeyValuePair<string, Vector2Int>(bossId == "boss_slime" ? "slime" : bossId == "boss_spider" ? "spiderling" : k == 0 ? "skel_archer" : "skeleton", p));
            }

            // 일반 적: 멀수록 강한 적, 방 일부는 비어 있음
            float maxD = Mathf.Max(1f, RoomDist(dist, rooms[treasureRoom]));
            var emptyRooms = new List<int>();
            // 테마 방: 층마다 ThemeMin~ThemeMax개 (보물 방 · 본진 근처 제외). 층마다 테마 하나, 층끼리는 겹치지 않음
            var themeOrder = new List<int>();
            for (int k = 1; k < RoomThemes.Count; k++) themeOrder.Add(k);
            themeOrder = Shuffled(themeOrder);
            for (int f = 0; f < FloorCount; f++)
            {
                var floorTheme = (RoomTheme)themeOrder[f % themeOrder.Count];
                int want = Random.Range(GenTuning.ThemeMin, GenTuning.ThemeMax + 1);
                foreach (int i in Shuffled(order))
                {
                    if (want <= 0) break;
                    var r = rooms[i];
                    if (i == treasureRoom || FloorOf(new Vector2Int(r.x, r.y)) != f || RoomDist(dist, r) / maxD < 0.2f) continue;
                    RoomThemeOf[i] = floorTheme;
                    want--;
                }
            }
            foreach (int i in order)
            {
                var r = rooms[i];
                float t = RoomDist(dist, r) / maxD;               // 0(가까움) ~ 1(멂)
                bool themed = RoomThemeOf.TryGetValue(i, out var theme);
                if (!themed && i != treasureRoom && Random.value < GenTuning.EmptyRoomPct / 100f) { emptyRooms.Add(i); continue; }
                // 수: 방 크기 + 본진에서 멀수록 조금씩 늘어남 (가까운 방 1~2, 먼 방 3~5) × 몬스터 수 배율
                float baseCount = 1f + r.width * r.height / 45f + t * 2.6f + Random.Range(-0.4f, 0.6f);
                int count = Mathf.Clamp(Mathf.RoundToInt(baseCount * GenTuning.MonsterPct / 100f * Database.Pressure), GenTuning.MonsterPct > 0 ? 1 : 0, GenTuning.MaxPerRoom);
                if (count <= 0) { emptyRooms.Add(i); continue; }
                if (t < 0.2f) count = Mathf.Min(count, 2);         // 본진 근처는 약하게
                if (themed) count = Mathf.Clamp(Mathf.RoundToInt(count * GenTuning.ThemeMonsterPct / 100f), 1, GenTuning.MaxPerRoom + 2);
                foreach (var id in themed ? ThemeSquad(theme, t, count) : RoomSquad(t, count))
                {
                    var p = FreeTileIn(r, used, false);
                    if (p.x < 0) break;
                    used.Add(p);
                    EnemySpawns.Add(new KeyValuePair<string, Vector2Int>(id, p));
                }
            }
            // 보물 방의 수호자
            var guard = FreeTileIn(rooms[treasureRoom], used, false);
            if (guard.x >= 0) { used.Add(guard); EnemySpawns.Add(new KeyValuePair<string, Vector2Int>("vampire", guard)); }

            // 몬스터 둥지: 본진에서 어느 정도 떨어진 방 (멀수록 강한 몬스터를 낳는다)
            int nests = Mathf.Clamp(area / 1800, 2, 6);
            foreach (int i in Shuffled(order))
            {
                if (nests <= 0) break;
                if (i == treasureRoom || RoomDist(dist, rooms[i]) / maxD < 0.25f) continue;
                var p = FreeTileIn(rooms[i], used, true);
                if (p.x < 0) continue;
                used.Add(p);
                EnemySpawns.Add(new KeyValuePair<string, Vector2Int>("nest", p));
                nests--;
            }

            // 도적 무리 (적대 NPC): 두목 + 부하
            int bandits = Mathf.Clamp(area / 3500, 1, 2);
            foreach (int i in Shuffled(order))
            {
                if (bandits <= 0) break;
                float t = RoomDist(dist, rooms[i]) / maxD;
                if (i == treasureRoom || t < 0.2f || t > 0.85f) continue;
                var p = FreeTileIn(rooms[i], used, true);
                if (p.x < 0) continue;
                used.Add(p);
                EnemySpawns.Add(new KeyValuePair<string, Vector2Int>("bandit_boss", p));
                for (int k = 0; k < 2; k++)
                {
                    var q = FreeTileIn(rooms[i], used, false);
                    if (q.x < 0) break;
                    used.Add(q);
                    EnemySpawns.Add(new KeyValuePair<string, Vector2Int>("bandit", q));
                }
                bandits--;
            }

            // 우호 NPC: 적이 없는 방에 (없으면 아무 방)
            // 떠돌이 상인은 판 도중(5~15턴) 이벤트로 나타난다 (GameManager.Events)
            // 상인 1명은 항상, 나머지는 판마다 종류와 수가 달라진다
            var npcIds = new List<string> { "merchant" };
            var pool = new List<(string id, int max, float w)>
            {
                ("questgiver", 2, 1f), ("ronin", 2, 0.7f), ("pilgrim", 2, 0.8f), ("dark_merchant", 1, 0.6f),
                ("gambler", 1, 0.7f), ("cursed_altar", 1, 0.7f), ("captive", 1, 0.7f), ("vault", 1, 0.7f),
            };
            int extra = Random.Range(3, 6) + (area > 6000 ? 1 : 0);
            var taken = new Dictionary<string, int>();
            for (int k = 0; k < extra; k++)
            {
                float tot = 0f;
                foreach (var e in pool) if (taken.GetValueOrDefault(e.id) < e.max) tot += e.w;
                if (tot <= 0f) break;
                float r = Random.value * tot;
                foreach (var e in pool)
                {
                    if (taken.GetValueOrDefault(e.id) >= e.max) continue;
                    r -= e.w;
                    if (r > 0f) continue;
                    taken[e.id] = taken.GetValueOrDefault(e.id) + 1;
                    npcIds.Add(e.id);
                    break;
                }
            }
            var npcRooms = Shuffled(emptyRooms);
            foreach (int i in Shuffled(order)) if (!npcRooms.Contains(i)) npcRooms.Add(i);
            int ni = 0;
            var npcRoomIdx = new List<int>();
            foreach (int i in npcRooms)
            {
                if (ni >= npcIds.Count) break;
                if (i == treasureRoom || RoomDist(dist, rooms[i]) / maxD < 0.08f) continue;
                // NPC끼리는 방 2개 이상 떨어뜨림 (길로 NpcMinGap칸 이상)
                var fromHere = GroundDistances(Center(rooms[i]));
                bool close = false;
                foreach (int o in npcRoomIdx) if (fromHere.Count > 0 && RoomDist(fromHere, rooms[o]) < NpcMinGap) { close = true; break; }
                if (close) continue;
                var p = FreeTileIn(rooms[i], used, true);
                if (p.x < 0) continue;
                used.Add(p);
                npcRoomIdx.Add(i);
                // NPC 방에는 몬스터를 두지 않는다
                EnemySpawns.RemoveAll(e => rooms[i].Contains(e.Value));
                Npcs.Add(new KeyValuePair<string, Vector2Int>(npcIds[ni++], p));
            }

            // 상자 (본진 방, 보스룸 제외)
            int chests = Mathf.RoundToInt(Mathf.Clamp(area / 400, 6, 25) * GenTuning.ChestCountPct / 100f),
                cursed = Mathf.RoundToInt(Mathf.Clamp(area / 1200, 2, 8) * GenTuning.CursedCountPct / 100f);
            foreach (int i in Shuffled(order))
            {
                if (chests <= 0 && cursed <= 0) break;
                var p = FreeTileIn(rooms[i], used, true);
                if (p.x < 0) continue;
                used.Add(p);
                if (cursed > 0 && (chests <= 0 || Random.value < 0.3f)) { Items[p] = ItemType.CursedChest; cursed--; }
                else { Items[p] = ItemType.Chest; chests--; }
            }

            // 함정: 방과 복도의 바닥에 흩뿌림 (본진 주변/보스룸 제외, 연속 배치 피함)
            int traps = Mathf.RoundToInt(Mathf.Clamp(area / 110, 12, 90) * GenTuning.TrapPct / 100f);
            for (int i = 0; i < traps * 60 && traps > 0; i++)
            {
                var p = RandomTile();
                if (Get(p) != TileType.Floor || used.Contains(p) || Traps.ContainsKey(p) || BossRoom.Contains(p)) continue;
                bool near = false;
                foreach (var d in Dirs) if (Traps.ContainsKey(p + d)) near = true;
                if (near) continue;
                float roll = Random.value * 100f;
                Traps[p] = roll < GenTuning.SpikeSharePct ? TrapType.Spike : TrapType.Poison;
                var th = ThemeAt(p);
                if (th != RoomTheme.None) PlaceThemeTrap(p, th);
                used.Add(p);
                traps--;
            }
            foreach (var kv in RoomThemeOf)
                for (int k = 0; k < GenTuning.ThemeTraps; k++)
                {
                    var p = FreeTileIn(rooms[kv.Key], used, true);
                    if (p.x < 0) break;
                    used.Add(p);
                    PlaceThemeTrap(p, kv.Value);
                }

            PlaceGimmicks(rooms, bossRoom, spawnRoom, treasureRoom, used, dist, maxD);

            // 테마 장식물: 테마 방의 안쪽 구석 (벽 두 면에 붙은 칸 → 막아도 길이 끊기지 않음)
            foreach (var kv in RoomThemeOf)
            {
                var r = rooms[kv.Key];
                int n = GenTuning.ThemeDecor;
                foreach (var c in Shuffled(new List<Vector2Int> { new Vector2Int(r.x, r.y), new Vector2Int(r.xMax - 1, r.y), new Vector2Int(r.x, r.yMax - 1), new Vector2Int(r.xMax - 1, r.yMax - 1) }))
                {
                    if (n <= 0) break;
                    if (Get(c) != TileType.Floor || used.Contains(c) || Traps.ContainsKey(c) || Items.ContainsKey(c) || Links.ContainsKey(c) || Gimmicks.ContainsKey(c) || c == Treasure) continue;
                    int walls = 0, open = 0;
                    foreach (var d in Dirs) { if (Get(c + d) == TileType.Wall) walls++; else if (IsGround(c + d)) open++; }
                    if (walls != 2 || open != 2) continue;   // 문 · 복도 입구 자리는 막지 않음
                    Decor[c] = kv.Value;
                    used.Add(c);
                    n--;
                }
            }

            // 방해물: 곧은 복도에는 임시 벽, 방 안 벽가에는 임시 상자 (서로 붙여 놓지 않음 — 부숴서 지나갈 수 있음)
            var inRoom = new HashSet<Vector2Int>();
            foreach (var r in rooms) foreach (var p in r.allPositionsWithin) inRoom.Add(p);
            var obstacleSet = new HashSet<Vector2Int>();
            int obstacles = DungeonDice.Database.ObstacleCount(area);
            for (int i = 0; i < obstacles * 60 && obstacles > 0; i++)
            {
                var p = RandomTile();
                if (Get(p) != TileType.Floor || used.Contains(p) || BossRoom.Contains(p) || Items.ContainsKey(p)) continue;
                bool corridor = !inRoom.Contains(p);
                if (corridor)
                {
                    bool ns = IsGround(p + Vector2Int.up) && IsGround(p + Vector2Int.down) &&
                              !IsWalkable(p + Vector2Int.left) && !IsWalkable(p + Vector2Int.right);
                    bool ew = IsGround(p + Vector2Int.left) && IsGround(p + Vector2Int.right) &&
                              !IsWalkable(p + Vector2Int.up) && !IsWalkable(p + Vector2Int.down);
                    if (!ns && !ew) continue;
                }
                else
                {
                    bool nearWall = false;
                    foreach (var d in Dirs) if (Get(p + d) == TileType.Wall) nearWall = true;
                    if (!nearWall) continue;
                }
                bool crowded = false;
                for (int dx = -1; dx <= 1 && !crowded; dx++)
                for (int dy = -1; dy <= 1 && !crowded; dy++)
                    if (obstacleSet.Contains(p + new Vector2Int(dx, dy))) crowded = true;
                if (crowded) continue;
                obstacleSet.Add(p);
                used.Add(p);
                Obstacles.Add(new KeyValuePair<string, Vector2Int>(corridor ? "barricade" : "crate", p));
                obstacles--;
            }
            return true;
        }

        /// <summary>구덩이를 판다. 바닥 연결이 끊기면 되돌리고 false.</summary>
        bool TryDig(RectInt pr)
        {
            var backup = new List<Vector2Int>();
            foreach (var p in pr.allPositionsWithin)
            {
                if (Get(p) != TileType.Floor || Links.ContainsKey(p)) return false;
                backup.Add(p);
            }
            foreach (var p in backup) Set(p, TileType.Pit);
            if (!AllGroundConnected()) { foreach (var p in backup) Set(p, TileType.Floor); return false; }
            return true;
        }

        /// <summary>층 안의 무작위 칸 (층 사이 간격 제외).</summary>
        Vector2Int RandomTile()
        {
            var r = FloorRects[FloorRects.Length == 1 ? 0 : Random.Range(0, FloorRects.Length)];
            return new Vector2Int(Random.Range(r.xMin + 1, r.xMax - 1), Random.Range(r.yMin + 1, r.yMax - 1));
        }

        /// <summary>기믹: 화염 분사구 · 무너지는 바닥 · 회복의 샘 · 순간이동 문양.</summary>
        void PlaceGimmicks(List<RectInt> rooms, int bossRoom, int spawnRoom, int treasureRoom, HashSet<Vector2Int> used,
            Dictionary<Vector2Int, int> dist, float maxD)
        {
            int area = PlayArea;
            bool Free(Vector2Int p) => Get(p) == TileType.Floor && !used.Contains(p) && !Traps.ContainsKey(p) && !Items.ContainsKey(p) &&
                                       !Gimmicks.ContainsKey(p) && !Links.ContainsKey(p) && !BossRoom.Contains(p);
            float T(Vector2Int p) => dist.TryGetValue(p, out int d) ? d / maxD : 0f;

            // 화염 분사구: 복도와 방에 흩어져 있고, 둘씩 붙어 있기도 하다 (주기가 서로 어긋남)
            int vents = Mathf.Clamp(area / 600, 3, 8);
            for (int i = 0; i < vents * 80 && vents > 0; i++)
            {
                var p = RandomTile();
                if (!Free(p) || T(p) < 0.15f) continue;
                bool near = false;
                foreach (var g in Gimmicks.Keys) if (Manhattan(g, p) < 5) { near = true; break; }
                if (near) continue;
                int phase = Random.Range(0, 3);
                Gimmicks[p] = GimmickType.FireVent; GimmickState[p] = phase; used.Add(p); vents--;
                // 옆에 하나 더 (다음 박자)
                foreach (var d in Shuffled4())
                {
                    var q = p + d;
                    if (!Free(q) || Random.value < 0.5f) continue;
                    Gimmicks[q] = GimmickType.FireVent; GimmickState[q] = (phase + 1) % 3; used.Add(q);
                    break;
                }
            }

            // 무너지는 바닥: 큰 방 안쪽에만 (한 칸이 무너져도 길이 끊기지 않게)
            int crumbles = Mathf.Clamp(area / 400, 4, 14);
            foreach (int i in Shuffled(Range(rooms.Count)))
            {
                if (crumbles <= 0) break;
                if (i == bossRoom || i == spawnRoom) continue;
                var r = rooms[i];
                if (r.width < 5 || r.height < 5) continue;
                int n = Random.Range(1, 4);
                for (int k = 0; k < 10 && n > 0 && crumbles > 0; k++)
                {
                    var p = new Vector2Int(Random.Range(r.x + 1, r.xMax - 1), Random.Range(r.y + 1, r.yMax - 1));
                    if (!Free(p)) continue;
                    bool near = false;
                    foreach (var g in Gimmicks) if (g.Value == GimmickType.Crumble && Chebyshev(g.Key, p) < 2) near = true;
                    if (near) continue;
                    Gimmicks[p] = GimmickType.Crumble; GimmickState[p] = 0; used.Add(p);
                    n--; crumbles--;
                }
            }

            // 레버: 당기면 다른 방의 가시 천장이 떨어진다 (적을 몰아넣고 당기는 함정). 상태 = 목표 칸 번호 + 1, 당기면 0
            int levers = Mathf.Clamp(area / 1500, 1, 3);
            for (int tries = 0; tries < 60 && levers > 0; tries++)
            {
                int a = Random.Range(0, rooms.Count), b = Random.Range(0, rooms.Count);
                if (a == b || a == bossRoom || a == spawnRoom || b == spawnRoom) continue;
                var lp = FreeTileIn(rooms[a], used, true);
                var tc = Center(rooms[b]);
                if (lp.x < 0 || FloorOf(lp) != FloorOf(tc) || Manhattan(lp, tc) < 8 || Get(tc) != TileType.Floor) continue;
                Gimmicks[lp] = GimmickType.Lever; GimmickState[lp] = tc.y * Width + tc.x + 1; used.Add(lp);
                levers--;
            }

            // 함정문: 밟으면 아래층으로 떨어진다 (아래층 같은 자리가 바닥일 때만 — 낭떠러지 위에는 두지 않음)
            int doors = FloorCount > 1 ? Mathf.Clamp(area / 1800, 1, 3) : 0;
            for (int tries = 0; tries < 120 && doors > 0; tries++)
            {
                var r = rooms[Random.Range(0, rooms.Count)];
                var p = new Vector2Int(Random.Range(r.x + 1, r.xMax - 1), Random.Range(r.y + 1, r.yMax - 1));
                int f = FloorOf(p);
                if (f <= 0 || !Free(p) || T(p) < 0.2f) continue;
                var below = OnFloor(p, f - 1);
                if (!IsGround(below) || Voids.Contains(below) || Traps.ContainsKey(below) || Links.ContainsKey(below)) continue;
                Gimmicks[p] = GimmickType.TrapDoor; GimmickState[p] = 0; used.Add(p);
                doors--;
            }

            // 회복의 샘: 중간쯤 거리의 방
            int fountains = Mathf.Clamp(area / 2200, 1, 3);
            foreach (int i in Shuffled(Range(rooms.Count)))
            {
                if (fountains <= 0) break;
                if (i == bossRoom || i == spawnRoom || i == treasureRoom) continue;
                var c = Center(rooms[i]);
                float t = T(c);
                if (t < 0.25f || t > 0.85f) continue;
                if (!Free(c)) continue;
                Gimmicks[c] = GimmickType.Fountain; GimmickState[c] = 0; used.Add(c);
                fountains--;
            }

            // 순간이동 문양: 같은 층의 서로 먼 두 방을 잇는다 (지름길)
            int pads = Mathf.Clamp(area / 2400, 1, 2);
            for (int tries = 0; tries < 40 && pads > 0; tries++)
            {
                int a = Random.Range(0, rooms.Count), b = Random.Range(0, rooms.Count);
                if (a == b || a == bossRoom || b == bossRoom || a == spawnRoom || b == spawnRoom) continue;
                var pa = FreeTileIn(rooms[a], used, true);
                var pb = FreeTileIn(rooms[b], used, true);
                if (pa.x < 0 || pb.x < 0 || FloorOf(pa) != FloorOf(pb)) continue;
                if (!dist.TryGetValue(pa, out int da) || !dist.TryGetValue(pb, out int db)) continue;
                var fromA = GroundDistances(pa);
                if (!fromA.TryGetValue(pb, out int walk) || walk < 22) continue;   // 걸어서 22칸 이상 떨어진 두 방
                if (Gimmicks.ContainsKey(pa) || Gimmicks.ContainsKey(pb)) continue;
                Links[pa] = pb; Links[pb] = pa;
                LinkKinds[pa] = LinkKind.Teleport; LinkKinds[pb] = LinkKind.Teleport;
                used.Add(pa); used.Add(pb);
                pads--;
            }
        }

        static List<int> Range(int n)
        {
            var l = new List<int>(n);
            for (int i = 0; i < n; i++) l.Add(i);
            return l;
        }

        static Vector2Int[] Shuffled4()
        {
            var a = (Vector2Int[])Dirs.Clone();
            for (int i = a.Length - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (a[i], a[j]) = (a[j], a[i]);
            }
            return a;
        }

        public static string PickEnemy(float t)
        {
            float r = Random.value;
            if (t < 0.4f) return r < 0.37f ? "ghoul" : r < 0.6f ? "zombie" : r < 0.82f ? "slime" : "bat";
            if (t < 0.75f) return r < 0.25f ? "skeleton" : r < 0.44f ? "skel_archer" : r < 0.54f ? "skel_mage" : r < 0.66f ? "zombie" : r < 0.78f ? "slime" : r < 0.91f ? "wraith" : "bat";
            return r < 0.27f ? "skeleton" : r < 0.47f ? "skel_archer" : r < 0.62f ? "skel_mage" : r < 0.82f ? "wraith" : "zombie";
        }

        /// <summary>바닥 칸까지의 걸음 수 (from에서 BFS, 계단/순간이동 포함).</summary>
        public Dictionary<Vector2Int, int> DistancesFrom(Vector2Int from) => GroundDistances(from);

        // ── 저장 / 불러오기 ───────────────────────────────
        public MapSave ToSave()
        {
            var s = new MapSave { w = Width, h = Height, tiles = new int[Width * Height],
                portal = Portal, treasure = Treasure, escape = Escape, bossSpawn = BossSpawn, bossRoom = R(BossRoom), spawnRoom = SpawnRoom };
            for (int x = 0; x < Width; x++)
            for (int y = 0; y < Height; y++) s.tiles[y * Width + x] = (int)tiles[x, y];
            foreach (var r in Rooms) s.rooms.Add(R(r));
            foreach (var kv in Items) s.items.Add(new PosVal { p = kv.Key, v = (int)kv.Value });
            foreach (var kv in Traps) s.traps.Add(new PosVal { p = kv.Key, v = (int)kv.Value });
            foreach (var kv in RoomThemeOf) s.roomThemes.Add(new PosVal { p = new Vector2Int(kv.Key, 0), v = (int)kv.Value });
            foreach (var kv in Decor) s.decor.Add(new PosVal { p = kv.Key, v = (int)kv.Value });
            s.floors = FloorCount;
            foreach (var r in FloorRects) s.floorRects.Add(R(r));
            foreach (var kv in Links) s.links.Add(new LinkSave { a = kv.Key, b = kv.Value, kind = (int)LinkKinds[kv.Key] });
            foreach (var (lo, hi) in StairPairs) s.stairPairs.Add(new LinkSave { a = lo, b = hi });
            foreach (var v in Voids) s.voids.Add(v);
            foreach (var v in WormDug) s.wormDug.Add(v);
            foreach (var v in Ropes) s.ropes.Add(v);
            foreach (var kv in WallTorches) s.wallTorches.Add(new LinkSave { a = kv.Key, b = kv.Value });
            foreach (var kv in Gimmicks) s.gimmicks.Add(new PosVal { p = kv.Key, v = (int)kv.Value, s = GimmickState.TryGetValue(kv.Key, out int st) ? st : 0 });
            return s;
        }

        /// <summary>
        /// 한 방의 몬스터 구성. 첫 자리는 전체 비율(일반/등급/룸 보스/에어리어 보스/황금 고블린)로 뽑고,
        /// 나머지는 방 유형에 따라 섞는다:
        /// - 무리: 일반 여러 마리
        /// - 혼성: 정예(희귀 이상) 1 · 보통(고급) 1 · 나머지 일반
        /// - 정예대: 정예 1 + 보통 여럿 (먼 방에서만)
        /// 룸 보스는 방마다 하나까지.
        /// </summary>
        static List<string> RoomSquad(float t, int count)
        {
            var list = new List<string>();
            string first = TacticsSystem.PickMonster(t, true);
            bool boss = System.Array.IndexOf(Database.RoomBosses, first) >= 0 || System.Array.IndexOf(Database.AreaBosses, first) >= 0;
            list.Add(first);
            if (first == "gold_goblin") return list;   // 황금 고블린은 혼자

            float r = Random.value;
            int kind = boss ? 0                                    // 보스 방: 부하는 일반
                : t < 0.3f ? (r < 0.65f ? 0 : 1)                   // 가까운 방: 대부분 무리
                : t < 0.65f ? (r < 0.4f ? 0 : r < 0.85f ? 1 : 2)
                : (r < 0.25f ? 0 : r < 0.65f ? 1 : 2);             // 먼 방: 혼성/정예대가 흔함
            bool elite = false, mid = false;
            for (int i = 1; i < count; i++)
            {
                string id = PickEnemy(t);
                int g = 0;
                if (kind == 1)
                {
                    if (!elite) { g = EliteGrade(t); elite = true; }
                    else if (!mid) { g = 1; mid = true; }
                }
                else if (kind == 2) g = !elite ? EliteGrade(t) : 1;
                if (kind == 2 && !elite) elite = true;
                list.Add(g > 0 ? id + "@" + g : id);
            }
            return list;
        }

        /// <summary>테마 방의 함정: 흡혈 성소는 불 함정(분사구 기믹, 주기 무작위), 나머지는 테마 함정.</summary>
        void PlaceThemeTrap(Vector2Int p, RoomTheme th)
        {
            Traps.Remove(p);
            if (RoomThemes.FireRoom(th)) { Gimmicks[p] = GimmickType.FireVent; GimmickState[p] = Random.Range(0, 3); }
            else Traps[p] = RoomThemes.Trap(th);
        }

        /// <summary>테마 방 몬스터: ThemeBossPct 확률로 테마 보스 1 + 나머지는 테마 계열 (멀수록 등급이 잦다).</summary>
        static List<string> ThemeSquad(RoomTheme th, float t, int count)
        {
            var list = new List<string>();
            if (t >= 0.35f && Random.value * 100f < GenTuning.ThemeBossPct) list.Add(RoomThemes.Boss(th));
            while (list.Count < count)
            {
                string id = RoomThemes.Pick(th);
                list.Add(Random.value < 0.2f + t * 0.35f ? id + "@" + (Random.value < 0.65f ? 1 : EliteGrade(t)) : id);
            }
            return list;
        }

        /// <summary>정예 등급: 희귀(2) ~ 영웅(3), 멀수록 영웅이 잦다.</summary>
        static int EliteGrade(float t) => Random.value < 0.25f + t * 0.4f ? 3 : 2;

        public static DungeonMap FromSave(MapSave s)
        {
            var m = new DungeonMap { Width = s.w, Height = s.h, tiles = new TileType[s.w, s.h] };
            for (int x = 0; x < s.w; x++)
            for (int y = 0; y < s.h; y++) m.tiles[x, y] = (TileType)s.tiles[y * s.w + x];
            m.Portal = s.portal; m.Treasure = s.treasure; m.Escape = s.escape; m.BossSpawn = s.bossSpawn;
            m.BossRoom = new RectInt((int)s.bossRoom.x, (int)s.bossRoom.y, (int)s.bossRoom.z, (int)s.bossRoom.w);
            m.SpawnRoom = s.spawnRoom;
            foreach (var r in s.rooms) m.Rooms.Add(new RectInt((int)r.x, (int)r.y, (int)r.z, (int)r.w));
            foreach (var it in s.items) m.Items[it.p] = (ItemType)it.v;
            foreach (var t in s.traps)
            {
                if ((TrapType)t.v == TrapType.Fire) { m.Gimmicks[t.p] = GimmickType.FireVent; m.GimmickState[t.p] = 0; }   // 예전 불 함정 → 분사구
                else m.Traps[t.p] = (TrapType)t.v;
            }
            if (s.roomThemes != null) foreach (var t in s.roomThemes) m.RoomThemeOf[t.p.x] = (RoomTheme)t.v;
            if (s.decor != null) foreach (var t in s.decor) m.Decor[t.p] = (RoomTheme)t.v;
            if (s.floors > 1 && s.floorRects != null && s.floorRects.Count == s.floors)
            {
                m.FloorCount = s.floors;
                m.FloorRects = new RectInt[s.floors];
                for (int i = 0; i < s.floors; i++) { var r = s.floorRects[i]; m.FloorRects[i] = new RectInt((int)r.x, (int)r.y, (int)r.z, (int)r.w); }
            }
            else
            {
                m.FloorCount = 1;
                m.FloorRects = new[] { new RectInt(0, 0, s.w, s.h) };
            }
            if (s.links != null) foreach (var l in s.links) { m.Links[l.a] = l.b; m.LinkKinds[l.a] = (LinkKind)l.kind; }
            if (s.stairPairs != null) foreach (var l in s.stairPairs) m.StairPairs.Add((l.a, l.b));
            if (s.voids != null) foreach (var v in s.voids) m.Voids.Add(v);
            if (s.wormDug != null) foreach (var v in s.wormDug) m.WormDug.Add(v);
            if (s.ropes != null) foreach (var v in s.ropes) m.Ropes.Add(v);
            if (s.wallTorches != null) foreach (var l in s.wallTorches) m.WallTorches[l.a] = l.b;
            if (s.gimmicks != null) foreach (var g in s.gimmicks) { m.Gimmicks[g.p] = (GimmickType)g.v; m.GimmickState[g.p] = g.s; }
            return m;
        }

        static Vector4 R(RectInt r) => new Vector4(r.x, r.y, r.width, r.height);

        // ── 생성 도우미 ───────────────────────────────────
        void Carve(RectInt r, TileType t)
        {
            foreach (var p in r.allPositionsWithin) Set(p, t);
        }

        /// <summary>L자 복도. 30% 확률로 2칸 폭.</summary>
        void Corridor(Vector2Int a, Vector2Int b)
        {
            bool wide = Random.value < 0.3f;
            bool hFirst = Random.value < 0.5f;
            var corner = hFirst ? new Vector2Int(b.x, a.y) : new Vector2Int(a.x, b.y);
            Line(a, corner, wide);
            Line(corner, b, wide);
        }

        void Line(Vector2Int a, Vector2Int b, bool wide)
        {
            var p = a;
            var step = new Vector2Int(System.Math.Sign(b.x - a.x), System.Math.Sign(b.y - a.y));
            while (true)
            {
                if (Get(p) == TileType.Wall) Set(p, TileType.Floor);
                if (wide)
                {
                    var q = p + (step.x != 0 ? Vector2Int.up : Vector2Int.right);
                    if (IsBreakable(q)) Set(q, TileType.Floor);
                }
                if (p == b) break;
                p += step;
            }
        }

        /// <summary>방 안의 빈 바닥 칸 (벽 쪽 테두리 선호 안 함). 없으면 (-1,-1).</summary>
        Vector2Int FreeTileIn(RectInt r, HashSet<Vector2Int> used, bool preferInner)
        {
            var list = new List<Vector2Int>();
            var innerList = new List<Vector2Int>();
            foreach (var p in r.allPositionsWithin)
            {
                if (Get(p) != TileType.Floor || used.Contains(p) || Traps.ContainsKey(p) || Links.ContainsKey(p) || Gimmicks.ContainsKey(p)) continue;
                list.Add(p);
                if (p.x > r.x && p.y > r.y && p.x < r.xMax - 1 && p.y < r.yMax - 1) innerList.Add(p);
            }
            if (preferInner && innerList.Count > 0) list = innerList;
            if (list.Count == 0) return new Vector2Int(-1, -1);
            return list[Random.Range(0, list.Count)];
        }

        Dictionary<Vector2Int, int> GroundDistances(Vector2Int from)
        {
            var d = new Dictionary<Vector2Int, int> { [from] = 0 };
            var q = new Queue<Vector2Int>();
            q.Enqueue(from);
            while (q.Count > 0)
            {
                var c = q.Dequeue();
                foreach (var dir in Dirs)
                {
                    var n = c + dir;
                    if (!IsGround(n) || d.ContainsKey(n)) continue;
                    d[n] = d[c] + 1;
                    q.Enqueue(n);
                }
                if (Links.TryGetValue(c, out var l) && IsGround(l) && !d.ContainsKey(l))
                {
                    d[l] = d[c] + 1;
                    q.Enqueue(l);
                }
            }
            return d;
        }

        bool AllGroundConnected()
        {
            var d = GroundDistances(Portal);
            for (int x = 0; x < Width; x++)
            for (int y = 0; y < Height; y++)
                if (IsGround(new Vector2Int(x, y)) && !d.ContainsKey(new Vector2Int(x, y))) return false;
            return true;
        }

        static int RoomDist(Dictionary<Vector2Int, int> dist, RectInt r)
        {
            int best = int.MaxValue;
            foreach (var p in r.allPositionsWithin) if (dist.TryGetValue(p, out var d) && d < best) best = d;
            return best == int.MaxValue ? 0 : best;
        }

        static Vector2Int Center(RectInt r) => new Vector2Int(r.x + r.width / 2, r.y + r.height / 2);
        static int Dist(RectInt a, RectInt b) => Manhattan(Center(a), Center(b));
        static int Manhattan(Vector2Int a, Vector2Int b) => Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y);
        static int Chebyshev(Vector2Int a, Vector2Int b) => Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y));

        static List<T> Shuffled<T>(List<T> src)
        {
            var l = new List<T>(src);
            for (int i = l.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (l[i], l[j]) = (l[j], l[i]);
            }
            return l;
        }
    }
}
