using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 탐험대 입장: 소환할 칸에서 가까운 던전 벽이 문처럼 열리고, 유닛이 걸어 들어온 뒤 닫힌다.
    /// 규칙상 유닛은 처음부터 소환한 칸에 있다 (걸어오는 것은 보이는 모습뿐). 입장 중에 명령을 받으면 바로 그 칸에 선다.
    /// </summary>
    public class EntranceSystem
    {
        readonly GameManager gm;
        public EntranceSystem(GameManager gm) { this.gm = gm; }

        /// <summary>한 턴에 유닛 카드로 부를 수 있는 수.</summary>
        public const int MaxPerTurn = 3;

        /// <summary>이번 턴에 유닛 카드로 부른 수.</summary>
        public int UsedThisTurn { get; internal set; }
        public bool CanEnter => UsedThisTurn < MaxPerTurn;

        const int SearchTiles = 6;                 // 이 거리 안에 벽이 없으면 마법진으로 소환
        const float OpenTime = 0.5f, CloseTime = 0.4f, WalkTime = 0.26f, OpenAngle = 100f;
        const float Frame = 1f / 16f;              // 모델 동작과 같은 끊김

        readonly HashSet<WallSeg> open = new HashSet<WallSeg>();

        internal void ClearState() { open.Clear(); UsedThisTurn = 0; }

        /// <summary>카드로 부른 유닛의 등장. 열 만한 벽이 없으면 예전 마법진.</summary>
        internal void Enter(Unit u, Color circle)
        {
            var path = new List<Vector2Int>();
            var door = FindDoor(u, path, true) ?? FindDoor(u, path, false);   // 다른 유닛을 비켜 가는 길 먼저
            if (door == null) { gm.FxSystem.Summon(GameManager.GridToWorld(u.Pos), circle, u); return; }
            u.Entering = true;
            gm.StartCoroutine(WalkIn(u, door, path));
        }

        /// <summary>소환한 칸에서 걸어서 가장 가까운 벽. path = 벽 앞 칸부터 소환한 칸까지.</summary>
        WallSeg FindDoor(Unit u, List<Vector2Int> path, bool avoidUnits)
        {
            var from = new Dictionary<Vector2Int, Vector2Int> { [u.Pos] = u.Pos };
            var dist = new Dictionary<Vector2Int, int> { [u.Pos] = 0 };
            var queue = new Queue<Vector2Int>();
            queue.Enqueue(u.Pos);
            var look = Quaternion.Euler(0f, gm.BoardBuilder.camYaw, 0f) * Vector3.forward;
            WallSeg best = null;
            var bestAt = u.Pos;
            int bestScore = int.MaxValue;
            while (queue.Count > 0)
            {
                var p = queue.Dequeue();
                int d = dist[p];
                foreach (var dir in BoardBuilder.Dirs)
                {
                    var q = p + dir;
                    if (gm.Map.InBounds(q) && gm.Map.Get(q) == TileType.Wall)
                    {
                        var seg = SegAt(q, BoardBuilder.WorldDir(-dir));
                        if (seg == null || seg.Torch != null || open.Contains(seg)) continue;
                        if (gm.Map.WallTorches.TryGetValue(p, out var hung) && hung == dir) continue;
                        // 카메라 앞쪽 벽은 낮게 잘려 문처럼 보이지 않는다: 비슷한 거리면 뒤쪽 벽
                        int score = d + (Vector3.Dot(seg.Normal, look) > 0.1f ? 3 : 0);
                        if (score < bestScore) { bestScore = score; best = seg; bestAt = p; }
                    }
                    else if (d < SearchTiles && !dist.ContainsKey(q) && gm.Map.IsPassable(q, u.Flying) && !Blocked(q, u.Flying, avoidUnits))
                    {
                        dist[q] = d + 1;
                        from[q] = p;
                        queue.Enqueue(q);
                    }
                }
            }
            if (best == null) return null;
            for (var p = bestAt; ; p = from[p]) { path.Add(p); if (p == u.Pos) break; }
            return best;
        }

        bool Blocked(Vector2Int p, bool flying, bool avoidUnits) => gm.UnitAtLayer(p, flying) is Unit o && (avoidUnits || o.IsBuilding);

        WallSeg SegAt(Vector2Int wall, Vector3 normal)
        {
            var cell = gm.FloorSystem.CellOf(wall);
            if (cell == null) return null;
            foreach (var s in gm.BoardBuilder.wallSegs)
                if (!s.Extra && s.Cell == cell && s.Holder != null && Vector3.Dot(s.Normal, normal) > 0.9f) return s;
            return null;
        }

        IEnumerator WalkIn(Unit u, WallSeg door, List<Vector2Int> path)
        {
            open.Add(door);
            var holder = door.Holder;
            var shut = holder.position;
            var side = Vector3.Cross(Vector3.up, door.Normal);
            var hinge = shut + side * 0.5f;        // 벽 한쪽 끝을 축으로, 벽 안쪽으로 열린다
            void Swing(float k)
            {
                if (holder == null) return;
                var rot = Quaternion.Euler(0f, -OpenAngle * k, 0f);
                holder.position = hinge + rot * (shut - hinge);
                holder.rotation = rot;
            }

            var first = GameManager.GridToWorld(path[0]);
            var outside = first - door.Normal;     // 벽 칸 안쪽
            u.SetHidden(true);
            u.transform.position = outside;
            u.FaceTowards(first);
            // 문 안쪽 어둠에서 새어 나오는 불빛
            var glow = Gfx.PointLight(gm.root, outside + Vector3.up * 0.7f, new Color(1f, 0.6f, 0.3f), 2.4f, 0f);
            AudioManager.Sfx(Sounds.ChestOpen, 0.6f);
            Dust(shut, door.Normal);
            for (float t = 0f; t < 1f; t += Frame / OpenTime)
            {
                Swing(Mathf.SmoothStep(0f, 1f, t));
                if (glow != null) glow.intensity = 2.2f * t;
                yield return new WaitForSeconds(Frame);
            }
            Swing(1f);

            if (Walking(u))
            {
                u.SetHidden(false);
                u.SetMoving(true);
                var at = outside;
                foreach (var step in path)
                {
                    var to = GameManager.GridToWorld(step);
                    if (!Walking(u)) break;
                    u.FaceTowards(to);
                    for (float t = 0f; t < 1f && Walking(u);)
                    {
                        t = Mathf.Min(1f, t + Time.deltaTime / WalkTime);
                        u.transform.position = Vector3.Lerp(at, to, t);
                        yield return null;
                    }
                    at = to;
                }
            }
            if (u != null) u.EndEntrance();

            for (float t = 1f; t > 0f; t -= Frame / CloseTime)
            {
                Swing(t * t);
                if (glow != null) glow.intensity = 2.2f * t;
                yield return new WaitForSeconds(Frame);
            }
            Swing(0f);
            if (glow != null) UnityEngine.Object.Destroy(glow.gameObject);
            open.Remove(door);
            if (holder == null) yield break;       // 그사이 벽이 부서졌다
            AudioManager.Sfx(Sounds.BuildingBreak, 0.35f);
            Dust(shut, door.Normal);
        }

        static bool Walking(Unit u) => u != null && !u.Dead && u.Entering;

        /// <summary>벽돌 부스러기 몇 조각만 떨어진다 (문을 가리지 않게).</summary>
        void Dust(Vector3 at, Vector3 room) => gm.StartCoroutine(gm.FxSystem.Chips(new Vector3(at.x, GameManager.FloorY + 0.3f, at.z) + room * 0.15f, room * 0.4f, 7));
    }
}
