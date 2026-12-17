using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 방 장식: 방마다 주제(창고 · 서재 · 식당 · 무덤 · 무기고)를 정해 벽 쪽에 소품을 놓는다. 보스룸은 모서리 기둥과 화로.
    /// - 모델: 판타지 실내 소품(m_interior, 이름으로 부분만 꺼냄) + 던전 키트의 통 · 화로 · 기둥 · 바위.
    /// - 보기만 한다: 길을 막지 않고 광원도 아니다 (광원 수치는 횃불만).
    /// - 칸(Cell) 아래에 "Deco"로 붙어 안개 · 밝기를 바닥과 같이 받는다 (탐험 전에는 안 보임).
    /// - 계단 · 본진 · 소환 구역 · 아이템 · 함정 · 보물 · 기믹 칸과 방 입구는 비운다.
    /// - 같은 맵이면 같은 배치 (불러오기 후에도 그대로).
    /// </summary>
    public class PropSystem
    {
        readonly GameManager gm;
        public PropSystem(GameManager gm) { this.gm = gm; }

        internal static PropDef I(string node, float h, float f, bool wall = true) => new PropDef(node, null, h, f, wall);
        internal static PropDef K(string kit, float h, float f, bool wall = true) => new PropDef(null, kit, h, f, wall);

        // 주제별 소품 (앞쪽일수록 자주)
        internal static readonly PropDef[][] PropThemes =
        {
            // 창고
            new[] { K("BarrelClosed", 0.42f, 0.34f), I("Crate", 0.38f, 0.36f), K("BarrelOpen", 0.4f, 0.34f), I("Barrel", 0.42f, 0.34f), K("BarrelBroken", 0.32f, 0.36f), I("Bucket", 0.3f, 0.32f) },
            // 서재
            new[] { I("Bookshelf", 1.05f, 0.9f), I("Book", 0.08f, 0.3f, false), I("Candlestick Floor", 0.85f, 0.32f), I("Scroll", 0.1f, 0.32f, false), I("Book Open", 0.08f, 0.36f, false), I("Stool", 0.38f, 0.38f) },
            // 식당
            new[] { I("Table - Round", 0.44f, 0.6f), I("Chair", 0.62f, 0.45f), I("Table - Rectangular", 0.48f, 0.8f), I("Stool", 0.38f, 0.38f), I("Candlestick Table", 0.3f, 0.2f, false), I("Goblet", 0.16f, 0.12f, false), I("Bottle", 0.28f, 0.14f, false), I("Plate", 0.04f, 0.22f, false) },
            // 무덤
            new[] { I("Bone", 0.08f, 0.42f, false), I("Skull", 0.2f, 0.22f, false), K("Rock", 0.35f, 0.55f), K("Rock2", 0.3f, 0.5f, false), K("BarrelBroken", 0.32f, 0.36f), I("Candle 2", 0.18f, 0.1f, false) },
            // 무기고
            new[] { I("Shield", 0.5f, 0.5f), I("Sword", 0.75f, 0.6f), K("BarrelClosed", 0.42f, 0.34f), I("Crate", 0.38f, 0.36f), K("Braiser", 0.45f, 0.36f), I("Shelf", 0.7f, 0.85f) },
        };
        internal static readonly PropDef[] PropClutter = { I("Bone", 0.08f, 0.42f, false), I("Skull", 0.2f, 0.22f, false), K("Rock2", 0.22f, 0.4f, false), I("Bottle 2", 0.26f, 0.14f, false), I("Candle 2", 0.18f, 0.1f, false) };

        internal System.Random propRng;

        internal void BuildRoomProps()
        {
            if (gm.Map == null || gm.BoardBuilder.cells == null) return;
            if (Art.Get<GameObject>("m_interior") == null && !Art.HasKit("BarrelClosed")) return;   // 모델이 없으면 장식 없음
            propRng = new System.Random(gm.Map.Width * 7919 + gm.Map.Height * 104729 + gm.Map.Portal.x * 31 + gm.Map.Portal.y * 17 + gm.Map.Rooms.Count);

            var used = new HashSet<Vector2Int>();
            for (int ri = 0; ri < gm.Map.Rooms.Count; ri++)
            {
                var room = gm.Map.Rooms[ri];
                if (room.Contains(gm.Map.Portal)) continue;   // 본진 방은 깔끔하게
                bool boss = room.Overlaps(gm.Map.BossRoom);
                if (boss) { BuildBossProps(room, used); continue; }
                if (propRng.NextDouble() < 0.18) continue;  // 빈 방도 조금

                var theme = PropThemes[propRng.Next(PropThemes.Length)];
                var spots = new List<(Vector2Int p, Vector2Int wall)>();
                var open = new List<Vector2Int>();
                for (int x = room.xMin; x < room.xMax; x++)
                for (int y = room.yMin; y < room.yMax; y++)
                {
                    var p = new Vector2Int(x, y);
                    if (!PropTileOk(p, used)) continue;
                    var w = WallSideOf(p);
                    if (w.HasValue) spots.Add((p, w.Value));
                    else open.Add(p);
                }
                int area = room.width * room.height;
                int n = Mathf.Clamp(area / 12 + propRng.Next(0, 3), 2, 7);
                PropShuffle(spots);
                for (int i = 0; i < n && i < spots.Count; i++)
                {
                    // 앞쪽 소품을 더 자주: 0~len-1 중 작은 쪽으로 치우친 고르기
                    int idx = Mathf.Min(propRng.Next(theme.Length), propRng.Next(theme.Length));
                    var def = theme[idx];
                    if (PlaceProp(spots[i].p, spots[i].wall, def)) used.Add(spots[i].p);
                }
                // 바닥 잡동사니 (뼈 · 해골 · 돌 · 병 · 초)
                PropShuffle(open);
                int clutter = propRng.Next(0, 3);
                for (int i = 0; i < clutter && i < open.Count; i++)
                    if (PlaceProp(open[i], null, PropClutter[propRng.Next(PropClutter.Length)])) used.Add(open[i]);
            }
        }

        /// <summary>보스룸: 네 모서리에 기둥, 그 옆에 화로.</summary>
        internal void BuildBossProps(RectInt room, HashSet<Vector2Int> used)
        {
            // 기둥은 방 모서리 칸에 두 벽 쪽으로 붙인다 (칸 가운데 유닛과 겹치지 않게)
            var corners = new[]
            {
                new Vector2Int(room.xMin, room.yMin), new Vector2Int(room.xMax - 1, room.yMin),
                new Vector2Int(room.xMin, room.yMax - 1), new Vector2Int(room.xMax - 1, room.yMax - 1),
            };
            foreach (var c in corners)
            {
                var wx = new Vector2Int(c.x == room.xMin ? -1 : 1, 0);
                var wy = new Vector2Int(0, c.y == room.yMin ? -1 : 1);
                if (PropTileOk(c, used) && gm.Map.Get(c + wx) == TileType.Wall && gm.Map.Get(c + wy) == TileType.Wall
                    && PlaceProp(c, wx, K("Pillar", 1.5f, 0.42f), wy)) used.Add(c);
                var side = c - wy;
                if (PropTileOk(side, used) && PlaceProp(side, WallSideOf(side), K("Braiser", 0.48f, 0.36f))) used.Add(side);
            }
        }

        /// <summary>장식을 놓아도 되는 바닥 칸인가.</summary>
        internal bool PropTileOk(Vector2Int p, HashSet<Vector2Int> used)
        {
            if (!gm.Map.InBounds(p) || gm.Map.Get(p) != TileType.Floor || gm.BoardBuilder.cells[p.x, p.y] == null || used.Contains(p)) return false;
            if (gm.Map.Items.ContainsKey(p) || gm.Map.Traps.ContainsKey(p) || gm.Map.Gimmicks.ContainsKey(p) || gm.BoardBuilder.boardObjects.ContainsKey(p)) return false;
            if (p == gm.Map.Treasure || gm.Map.Links.ContainsKey(p)) return false;
            if (gm.Map.FloorOf(p) == gm.Map.FloorOf(gm.Map.Portal) && GameManager.Chebyshev(p, gm.Map.Portal) <= 2) return false;
            foreach (var d in BoardBuilder.Dirs) if (gm.Map.Links.ContainsKey(p + d)) return false;
            // 방 입구(복도와 맞닿은 칸)는 비운다
            int ri = gm.Map.RoomAt(p);
            if (ri < 0) return false;
            foreach (var d in BoardBuilder.Dirs)
            {
                var n = p + d;
                if (gm.Map.IsWalkable(n) && gm.Map.RoomAt(n) != ri) return false;
            }
            return true;
        }

        /// <summary>벽과 맞닿은 쪽 (여럿이면 하나). 없으면 null.</summary>
        internal Vector2Int? WallSideOf(Vector2Int p)
        {
            Vector2Int? found = null;
            int k = propRng.Next(4);
            for (int i = 0; i < 4; i++)
            {
                var d = BoardBuilder.Dirs[(i + k) % 4];
                if (gm.Map.Get(p + d) == TileType.Wall) { found = d; break; }
            }
            return found;
        }

        internal bool PlaceProp(Vector2Int p, Vector2Int? wall, PropDef def, Vector2Int? wall2 = null)
        {
            var cell = gm.BoardBuilder.cells[p.x, p.y];
            if (cell == null) return false;
            var holder = new GameObject("Deco").transform;
            holder.SetParent(cell, false);
            float jitter = (float)(propRng.NextDouble() * 0.5 - 0.25);
            Vector3 off;
            float yaw;
            if (wall.HasValue && def.Wall)
            {
                var wd = BoardBuilder.WorldDir(wall.Value);
                var side = Vector3.Cross(Vector3.up, wd);
                off = wd * (0.5f - def.F * 0.5f - 0.04f) + side * jitter * 0.6f;
                yaw = Quaternion.LookRotation(-wd).eulerAngles.y + (float)(propRng.NextDouble() * 16 - 8);   // 앞면이 방 쪽
            }
            else
            {
                off = new Vector3(jitter, 0f, (float)(propRng.NextDouble() * 0.5 - 0.25));
                yaw = (float)(propRng.NextDouble() * 360);
            }
            holder.localPosition = off + Vector3.up * GameManager.FloorY;
            holder.localRotation = Quaternion.Euler(0f, yaw, 0f);

            var go = def.Kit != null
                ? Art.SpawnKitProp(def.Kit, propRng.Next(1000), holder, def.H, def.F)
                : Art.SpawnPart("m_interior", def.Node, holder, def.H, def.F);
            if (go == null) { UnityEngine.Object.Destroy(holder.gameObject); return false; }
            if (wall.HasValue && def.Wall)
            {
                SnapToWall(holder, cell, BoardBuilder.WorldDir(wall.Value));
                if (wall2.HasValue) SnapToWall(holder, cell, BoardBuilder.WorldDir(wall2.Value));
            }
            foreach (var r in holder.GetComponentsInChildren<Renderer>(true))
                r.shadowCastingMode = def.H > 0.5f ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            gm.FogSystem.MarkFogCellDirty(p);
            return true;
        }

        /// <summary>소품의 실제 경계 상자를 재서 wd(벽 쪽) 방향 끝이 칸 가장자리에 닿게 민다 (칸 가운데는 유닛 자리).</summary>
        internal static void SnapToWall(Transform holder, Transform cell, Vector3 wd)
        {
            if (!Art.TryBounds(holder.gameObject, out var b)) return;
            float half = cell.TransformVector(Vector3.right * 0.5f).magnitude;
            var e = b.extents;
            float reach = Vector3.Dot(b.center - cell.position, wd) + Mathf.Abs(e.x * wd.x) + Mathf.Abs(e.y * wd.y) + Mathf.Abs(e.z * wd.z);
            holder.position += wd * (half - 0.03f - reach);
        }

        internal void PropShuffle<T>(List<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = propRng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }

    internal struct PropDef
    {
        public string Node;     // 실내 소품 노드 이름 (Kit가 null일 때)
        public string Kit;      // 던전 키트 접두어
        public float H, F;      // 높이 · 폭
        public bool Wall;       // 벽에 붙여 놓음 (아니면 칸 안 아무 데나 조금 흩뜨려)
        public PropDef(string node, string kit, float h, float f, bool wall) { Node = node; Kit = kit; H = h; F = f; Wall = wall; }
    }
}
