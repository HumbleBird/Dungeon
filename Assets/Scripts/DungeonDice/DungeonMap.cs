using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>Wall: 벽 (오크가 부술 수 있음, 외곽 제외) / Floor: 바닥 / Spawn: 소환 구역 / Pit: 바닥 없는 낭떠러지 (공중 유닛만 통과)</summary>
    public enum TileType { Wall, Floor, Spawn, Pit }

    /// <summary>Chest: 일반 상자 (카드 + 골드) / CursedChest: 저주 상자 (시련을 버티면 영구 강화)</summary>
    public enum ItemType { Chest, CursedChest }

    public enum TrapType { Spike, Poison }

    /// <summary>
    /// 절차적으로 생성되는 던전 맵 (매 판 50~100 x 50~100). 방 여러 개를 복도로 잇고, 일부 방에 낭떠러지를 판다.
    /// 본진(소환 구역)은 한쪽 구석 방, 보스룸은 반대편 구석, 보물은 본진에서 가장 먼 일반 방에 놓인다.
    /// </summary>
    public class DungeonMap
    {
        public const int MinSize = 50, MaxSize = 100;

        public int Width { get; private set; }
        public int Height { get; private set; }
        public Vector2Int Treasure { get; private set; }
        public Vector2Int Portal { get; private set; }
        /// <summary>보스(오크 족장)가 잠들어 있는 방. 플레이어 유닛이 들어오면 보스 전투 시작.</summary>
        public RectInt BossRoom { get; private set; }
        public Vector2Int BossSpawn { get; private set; }
        /// <summary>(유닛 Id, 위치)</summary>
        public readonly List<KeyValuePair<string, Vector2Int>> EnemySpawns = new List<KeyValuePair<string, Vector2Int>>();
        public readonly Dictionary<Vector2Int, ItemType> Items = new Dictionary<Vector2Int, ItemType>();
        public readonly Dictionary<Vector2Int, TrapType> Traps = new Dictionary<Vector2Int, TrapType>();

        TileType[,] tiles;

        static readonly Vector2Int[] Dirs = { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };

        // ── 질의 ──────────────────────────────────────────
        public bool InBounds(Vector2Int p) => p.x >= 0 && p.y >= 0 && p.x < Width && p.y < Height;
        public TileType Get(Vector2Int p) => InBounds(p) ? tiles[p.x, p.y] : TileType.Wall;
        public void Set(Vector2Int p, TileType t) { if (InBounds(p)) tiles[p.x, p.y] = t; }

        /// <summary>벽이 아닌 칸 (낭떠러지 포함). 스킬 대상/범위 판정용.</summary>
        public bool IsWalkable(Vector2Int p) => Get(p) != TileType.Wall;
        /// <summary>바닥이 있는 칸 (지상 유닛이 설 수 있음).</summary>
        public bool IsGround(Vector2Int p) { var t = Get(p); return t == TileType.Floor || t == TileType.Spawn; }
        /// <summary>해당 유닛 종류가 지나갈 수 있는 칸. 공중 유닛은 낭떠러지 위로 날 수 있다.</summary>
        public bool IsPassable(Vector2Int p, bool flying) => flying ? IsWalkable(p) : IsGround(p);
        /// <summary>부술 수 있는 벽 (맵 외곽 벽은 제외).</summary>
        public bool IsBreakable(Vector2Int p) =>
            Get(p) == TileType.Wall && p.x > 0 && p.y > 0 && p.x < Width - 1 && p.y < Height - 1;

        // ── 생성 ──────────────────────────────────────────
        public static DungeonMap CreateRandom()
        {
            for (int attempt = 0; attempt < 20; attempt++)
            {
                var m = Generate(Random.Range(MinSize, MaxSize + 1), Random.Range(MinSize, MaxSize + 1));
                if (m != null) return m;
            }
            return Generate(MinSize, MinSize, true);
        }

        static DungeonMap Generate(int w, int h, bool force = false)
        {
            var m = new DungeonMap { Width = w, Height = h, tiles = new TileType[w, h] };   // 전부 벽(0)
            int area = w * h;

            // 본진 구석과 그 반대편 (보스룸)
            var corner = new Vector2Int(Random.value < 0.5f ? 0 : w - 1, Random.value < 0.5f ? 0 : h - 1);
            var far = new Vector2Int(w - 1 - corner.x, h - 1 - corner.y);

            // 1) 보스룸: 반대편 구석 근처의 큰 방
            var rooms = new List<RectInt>();
            {
                int bw = Random.Range(12, 16), bh = Random.Range(10, 13);
                int bx = far.x == 0 ? Random.Range(2, 7) : w - bw - Random.Range(2, 7);
                int by = far.y == 0 ? Random.Range(2, 7) : h - bh - Random.Range(2, 7);
                rooms.Add(new RectInt(bx, by, bw, bh));
            }
            const int bossRoom = 0;

            // 2) 일반 방 (맵 넓이에 비례)
            int target = Mathf.Clamp(area / 140, 14, 72);
            for (int i = 0; i < target * 60 && rooms.Count < target; i++)
            {
                int rw = Random.Range(4, 11), rh = Random.Range(4, 9);
                var r = new RectInt(Random.Range(1, w - rw - 1), Random.Range(1, h - rh - 1), rw, rh);
                bool overlap = false;
                foreach (var o in rooms)
                    if (new RectInt(o.x - 2, o.y - 2, o.width + 4, o.height + 4).Overlaps(r)) { overlap = true; break; }
                if (!overlap) rooms.Add(r);
            }
            if (rooms.Count < target / 2 && !force) return null;
            foreach (var r in rooms) m.Carve(r, TileType.Floor);

            // 3) 복도: 최소 신장 트리 + 고리 몇 개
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
                m.Corridor(Center(rooms[bi]), Center(rooms[bj]));
                connected.Add(bj);
                rest.Remove(bj);
            }
            for (int i = 0; i < rooms.Count / 5 + 2; i++)
            {
                int a = Random.Range(0, rooms.Count), b = Random.Range(0, rooms.Count);
                if (a != b && Dist(rooms[a], rooms[b]) < 24) m.Corridor(Center(rooms[a]), Center(rooms[b]));
            }

            // 4) 본진: 시작 구석에 가장 가까운 방 (보스룸 제외)
            int spawnRoom = 1;
            for (int i = 2; i < rooms.Count; i++)
                if (Manhattan(Center(rooms[i]), corner) < Manhattan(Center(rooms[spawnRoom]), corner)) spawnRoom = i;
            var sr = rooms[spawnRoom];
            m.Portal = Center(sr);
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            {
                var p = m.Portal + new Vector2Int(dx, dy);
                if (sr.Contains(p)) m.Set(p, TileType.Spawn);
            }
            m.BossRoom = rooms[bossRoom];

            // 5) 본진에서의 거리로 방 정렬 (보스룸, 본진 방 제외)
            var dist = m.GroundDistances(m.Portal);
            if (!dist.ContainsKey(Center(m.BossRoom)) && !force) return null;
            var order = new List<int>();
            for (int i = 0; i < rooms.Count; i++) if (i != spawnRoom && i != bossRoom) order.Add(i);
            order.Sort((a, b) => RoomDist(dist, rooms[b]).CompareTo(RoomDist(dist, rooms[a])));   // 먼 방부터
            int treasureRoom = order[0];

            // 6) 낭떠러지: 큰 방 안쪽에 구덩이 (연결이 끊기면 되돌림)
            int pits = 0, maxPits = Mathf.Max(4, area / 700);
            foreach (int i in Shuffled(order))
            {
                if (pits >= maxPits) break;
                var r = rooms[i];
                if (i == treasureRoom || r.width < 6 || r.height < 5) continue;
                int pw = Random.Range(2, Mathf.Min(5, r.width - 3)), ph = Random.Range(1, Mathf.Min(4, r.height - 3) + 1);
                var pr = new RectInt(Random.Range(r.x + 1, r.xMax - pw), Random.Range(r.y + 1, r.yMax - ph), pw, ph);
                var backup = new List<Vector2Int>();
                foreach (var p in pr.allPositionsWithin) backup.Add(p);
                foreach (var p in backup) m.Set(p, TileType.Pit);
                if (!m.AllGroundConnected()) { foreach (var p in backup) m.Set(p, TileType.Floor); continue; }
                pits++;
            }

            // 7) 보물 / 보스
            var used = new HashSet<Vector2Int>();
            for (int dx = -3; dx <= 3; dx++)
            for (int dy = -3; dy <= 3; dy++) used.Add(m.Portal + new Vector2Int(dx, dy));   // 본진 주변은 비움

            m.Treasure = m.FreeTileIn(rooms[treasureRoom], used, true);
            var boss = Center(m.BossRoom);
            if (m.Treasure.x < 0 || !m.IsGround(boss)) return null;
            used.Add(m.Treasure);
            used.Add(boss);
            m.BossSpawn = boss;
            m.EnemySpawns.Add(new KeyValuePair<string, Vector2Int>("orc", boss));

            // 보스룸 호위병
            for (int k = 0; k < 3; k++)
            {
                var p = m.FreeTileIn(m.BossRoom, used, true);
                if (p.x < 0) break;
                used.Add(p);
                m.EnemySpawns.Add(new KeyValuePair<string, Vector2Int>(k == 0 ? "skel_archer" : "skeleton", p));
            }

            // 8) 일반 적: 멀수록 강한 적, 방 일부는 비어 있음
            float maxD = Mathf.Max(1f, RoomDist(dist, rooms[treasureRoom]));
            foreach (int i in order)
            {
                var r = rooms[i];
                float t = RoomDist(dist, r) / maxD;               // 0(가까움) ~ 1(멂)
                if (i != treasureRoom && Random.value < 0.3f) continue;
                int count = Mathf.Clamp(Mathf.RoundToInt(r.width * r.height / 30f + t * 0.8f), 1, 3);
                if (t < 0.2f) count = 1;                           // 본진 근처는 약하게
                for (int k = 0; k < count; k++)
                {
                    var p = m.FreeTileIn(r, used, false);
                    if (p.x < 0) break;
                    used.Add(p);
                    m.EnemySpawns.Add(new KeyValuePair<string, Vector2Int>(PickEnemy(t), p));
                }
            }
            // 보물 방의 수호자
            var guard = m.FreeTileIn(rooms[treasureRoom], used, false);
            if (guard.x >= 0) { used.Add(guard); m.EnemySpawns.Add(new KeyValuePair<string, Vector2Int>("vampire", guard)); }

            // 9) 상자 (본진 방, 보스룸 제외)
            int chests = Mathf.Clamp(area / 400, 6, 25), cursed = Mathf.Clamp(area / 1200, 2, 8);
            foreach (int i in Shuffled(order))
            {
                if (chests <= 0 && cursed <= 0) break;
                var p = m.FreeTileIn(rooms[i], used, true);
                if (p.x < 0) continue;
                used.Add(p);
                if (cursed > 0 && (chests <= 0 || Random.value < 0.3f)) { m.Items[p] = ItemType.CursedChest; cursed--; }
                else { m.Items[p] = ItemType.Chest; chests--; }
            }

            // 10) 함정: 방과 복도의 바닥에 흩뿌림 (본진 주변/보스룸 제외, 연속 배치 피함)
            int traps = Mathf.Clamp(area / 110, 12, 90);
            for (int i = 0; i < traps * 60 && traps > 0; i++)
            {
                var p = new Vector2Int(Random.Range(1, w - 1), Random.Range(1, h - 1));
                if (m.Get(p) != TileType.Floor || used.Contains(p) || m.Traps.ContainsKey(p) || m.BossRoom.Contains(p)) continue;
                bool near = false;
                foreach (var d in Dirs) if (m.Traps.ContainsKey(p + d)) near = true;
                if (near) continue;
                m.Traps[p] = Random.value < 0.6f ? TrapType.Spike : TrapType.Poison;
                used.Add(p);
                traps--;
            }
            return m;
        }

        static string PickEnemy(float t)
        {
            float r = Random.value;
            if (t < 0.4f) return r < 0.45f ? "ghoul" : r < 0.75f ? "zombie" : "bat";
            if (t < 0.75f) return r < 0.3f ? "skeleton" : r < 0.55f ? "skel_archer" : r < 0.75f ? "zombie" : r < 0.9f ? "wraith" : "bat";
            return r < 0.3f ? "skeleton" : r < 0.55f ? "skel_archer" : r < 0.8f ? "wraith" : "zombie";
        }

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
                if (Get(p) != TileType.Floor || used.Contains(p) || Traps.ContainsKey(p)) continue;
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

        static List<int> Shuffled(List<int> src)
        {
            var l = new List<int>(src);
            for (int i = l.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (l[i], l[j]) = (l[j], l[i]);
            }
            return l;
        }
    }
}
