using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 시야 (스타크래프트식 전장의 안개).
    /// - 한 번도 못 본 칸: 완전히 검게 (외형을 꺼 둠)
    /// - 본 적 있지만 지금은 안 보이는 칸: 지형/상자는 어둡게 보이고, 적은 보이지 않음
    /// - 지금 보이는 칸: 아군 유닛/건물의 시야 반경 안이고 벽에 가리지 않은 칸
    /// 미니맵 텍스처도 여기서 갱신한다.
    /// </summary>
    public partial class GameManager
    {
        const byte FogUnknown = 0, FogExplored = 1, FogVisible = 2;
        const float ExploredDim = 0.36f;

        byte[,] fog;              // 현재 칸 상태
        byte[,] fogApplied;       // 외형에 마지막으로 적용한 상태 (255 = 다시 적용 필요)
        readonly List<Vector2Int> visibleTiles = new List<Vector2Int>();
        readonly List<Vector2Int> spawnTiles = new List<Vector2Int>();
        readonly List<Renderer> fogRenderers = new List<Renderer>();
        MaterialPropertyBlock fogMpb;
        int fogSourceHash;
        bool fogDirty;

        public Texture2D Minimap { get; private set; }
        Color32[] minimapPixels;
        bool minimapDirty;

        void InitFog()
        {
            int w = Map.Width, h = Map.Height;
            fog = new byte[w, h];
            fogApplied = new byte[w, h];
            for (int x = 0; x < w; x++)
            for (int y = 0; y < h; y++) fogApplied[x, y] = 255;
            visibleTiles.Clear();
            spawnTiles.Clear();
            for (int x = 0; x < w; x++)
            for (int y = 0; y < h; y++)
                if (Map.Get(new Vector2Int(x, y)) == TileType.Spawn) spawnTiles.Add(new Vector2Int(x, y));
            fogMpb = new MaterialPropertyBlock();
            fogSourceHash = 0;
            fogDirty = true;

            if (Minimap != null) Destroy(Minimap);
            Minimap = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            minimapPixels = new Color32[w * h];
            minimapDirty = true;
        }

        void ClearFog()
        {
            fog = null;
            fogApplied = null;
            visibleTiles.Clear();
            spawnTiles.Clear();
        }

        /// <summary>칸 외형이 새로 만들어졌을 때 (보드 생성, 벽 파괴) 시야 상태를 다시 적용하도록 표시.</summary>
        void MarkFogCellDirty(Vector2Int p)
        {
            if (fogApplied == null) return;
            fogApplied[p.x, p.y] = 255;
            fogDirty = true;
            minimapDirty = true;
        }

        public bool IsVisible(Vector2Int p) => fog != null && Map.InBounds(p) && fog[p.x, p.y] == FogVisible;
        public bool IsExplored(Vector2Int p) => fog != null && Map.InBounds(p) && fog[p.x, p.y] != FogUnknown;
        public bool IsVisibleWorld(Vector3 w) => IsVisible(new Vector2Int(Mathf.RoundToInt(w.x), Mathf.RoundToInt(-w.z)));

        /// <summary>화면에 보여야 하는 유닛인가 (아군은 항상, 적은 시야 안일 때만).</summary>
        public bool Seen(Unit u) => u != null && (u.IsPlayer || (IsVisible(u.Pos) && !(u.Stance == Stance.Ambush && !PlayerAdjacent(u.Pos))));

        bool PlayerAdjacent(Vector2Int p)
        {
            foreach (var x in Units) if (x.IsPlayer && !x.IsBuilding && !x.Dead && Chebyshev(x.Pos, p) <= 1) return true;
            return false;
        }

        static int SightOf(Unit u)
        {
            if (u.Def.IsPortal) return Database.SightPortal;
            if (u.IsBuilding) return Database.SightBuilding;
            return u.Flying ? Database.SightFlying : Database.SightUnit;
        }

        void UpdateFog()
        {
            if (fog == null) return;

            // 시야 원천(아군 위치)이 바뀌었을 때만 다시 계산
            int hash = 17;
            foreach (var u in Units)
                if (u.IsPlayer && !u.Dead) hash = hash * 31 + u.Pos.x * 1009 + u.Pos.y * 7 + SightOf(u);
            if (hash != fogSourceHash || fogDirty)
            {
                fogSourceHash = hash;
                fogDirty = false;
                RecomputeVision();
            }
            ApplyFogToCells();
            ApplyFogToUnits();
            if (minimapDirty) RebuildMinimap();
        }

        void RecomputeVision()
        {
            int w = Map.Width, h = Map.Height;
            foreach (var p in visibleTiles)
                if (fog[p.x, p.y] == FogVisible) fog[p.x, p.y] = FogExplored;
            visibleTiles.Clear();

            foreach (var u in Units)
            {
                if (!u.IsPlayer || u.Dead) continue;
                int r = SightOf(u);
                for (int dx = -r; dx <= r; dx++)
                for (int dy = -r; dy <= r; dy++)
                {
                    if (dx * dx + dy * dy > r * r + r) continue;
                    var t = u.Pos + new Vector2Int(dx, dy);
                    if (t.x < 0 || t.y < 0 || t.x >= w || t.y >= h) continue;
                    if (fog[t.x, t.y] == FogVisible) continue;
                    if (!LineOfSight(u.Pos, t)) continue;
                    fog[t.x, t.y] = FogVisible;
                    visibleTiles.Add(t);
                }
            }
            minimapDirty = true;
        }

        /// <summary>두 칸 사이에 벽이 없는가 (끝 칸이 벽이어도 그 벽 자체는 보인다). 낭떠러지는 시야를 막지 않는다.</summary>
        bool LineOfSight(Vector2Int a, Vector2Int b)
        {
            int n = Mathf.Max(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y));
            for (int i = 1; i < n; i++)
            {
                float k = (float)i / n;
                var p = new Vector2Int(Mathf.RoundToInt(Mathf.Lerp(a.x, b.x, k)), Mathf.RoundToInt(Mathf.Lerp(a.y, b.y, k)));
                if (Map.Get(p) == TileType.Wall) return false;
            }
            return true;
        }

        /// <summary>상태가 바뀐 칸만 외형을 켜고 끄거나 어둡게 한다.</summary>
        void ApplyFogToCells()
        {
            int w = Map.Width, h = Map.Height;
            for (int x = 0; x < w; x++)
            for (int y = 0; y < h; y++)
            {
                byte st = fog[x, y];
                if (fogApplied[x, y] == st) continue;
                fogApplied[x, y] = st;
                var cell = cells[x, y];
                if (cell == null) continue;
                if (st == FogUnknown) { cell.gameObject.SetActive(false); continue; }
                cell.gameObject.SetActive(true);

                var tint = cellTint[x, y];
                var c = st == FogVisible ? tint : tint * ExploredDim;
                c.a = 1f;
                fogRenderers.Clear();
                foreach (Transform ch in cell)
                {
                    // 지형만 어둡게 (상자/함정/횃불은 자체 색을 유지)
                    var n = ch.name;
                    if (n == "Kit" || n == "Floor" || n == "Wall" || n == "Abyss" || n == "Ledge")
                        ch.GetComponentsInChildren(true, fogRenderers);
                }
                foreach (var r in fogRenderers)
                {
                    if (c == Color.white) { r.SetPropertyBlock(null); continue; }
                    fogMpb.Clear();
                    fogMpb.SetColor("_BaseColor", c);
                    r.SetPropertyBlock(fogMpb);
                }
            }
        }

        void ApplyFogToUnits()
        {
            foreach (var u in Units)
            {
                if (u.IsPlayer) continue;
                u.SetHidden(!Seen(u));
            }
        }

        // ── 미니맵 ────────────────────────────────────────
        static readonly Color32 MmUnknown = new Color32(0, 0, 0, 255);
        static readonly Color32 MmWall = new Color32(58, 50, 46, 255);
        static readonly Color32 MmFloor = new Color32(120, 114, 108, 255);
        static readonly Color32 MmPit = new Color32(10, 8, 18, 255);
        static readonly Color32 MmSpawn = new Color32(70, 110, 200, 255);
        static readonly Color32 MmBoss = new Color32(150, 60, 45, 255);
        static readonly Color32 MmChest = new Color32(240, 200, 80, 255);
        static readonly Color32 MmCursed = new Color32(190, 100, 255, 255);
        static readonly Color32 MmTrap = new Color32(200, 80, 60, 255);

        void RebuildMinimap()
        {
            minimapDirty = false;
            if (Minimap == null) return;
            int w = Map.Width, h = Map.Height;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var p = new Vector2Int(x, y);
                byte st = fog[x, y];
                Color32 c;
                if (st == FogUnknown) c = MmUnknown;
                else
                {
                    switch (Map.Get(p))
                    {
                        case TileType.Wall: c = MmWall; break;
                        case TileType.Pit: c = MmPit; break;
                        case TileType.Spawn: c = MmSpawn; break;
                        default: c = Map.BossRoom.Contains(p) ? MmBoss : MmFloor; break;
                    }
                    if (Map.Items.TryGetValue(p, out var it)) c = it == ItemType.Chest ? MmChest : MmCursed;
                    else if (p == Map.Treasure && !TreasureTaken) c = MmChest;
                    else if (Map.Traps.ContainsKey(p)) c = MmTrap;
                    if (st == FogExplored) c = new Color32((byte)(c.r * 0.5f), (byte)(c.g * 0.5f), (byte)(c.b * 0.5f), 255);
                }
                minimapPixels[(h - 1 - y) * w + x] = c;   // 텍스처는 아래가 0행
            }
            Minimap.SetPixels32(minimapPixels);
            Minimap.Apply(false);
        }

        /// <summary>미니맵 클릭: 그 칸으로 카메라 이동.</summary>
        public void LookAtTile(Vector2Int p)
        {
            if (Map == null) return;
            p.x = Mathf.Clamp(p.x, 0, Map.Width - 1);
            p.y = Mathf.Clamp(p.y, 0, Map.Height - 1);
            camTarget = CellCenter(p);
            ApplyCamera();
        }

        public Vector2Int CameraTile => new Vector2Int(Mathf.RoundToInt(camTarget.x), Mathf.RoundToInt(-camTarget.z));
        public float CameraOrtho => orthoSize;

        // ── 하이라이트 메시 ───────────────────────────────
        Mesh hlFillMesh, hlFrameMesh;
        readonly List<Vector3> hlVerts = new List<Vector3>();
        readonly List<Color> hlCols = new List<Color>();
        readonly List<Vector2> hlUvs = new List<Vector2>();
        readonly List<int> hlTris = new List<int>();

        void BuildHighlightMesh()
        {
            hlFillMesh = new Mesh { name = "Highlights" };
            hlFillMesh.MarkDynamic();
            hlFrameMesh = new Mesh { name = "HighlightFrames" };
            hlFrameMesh.MarkDynamic();

            var fillMat = Gfx.TransparentMat(Color.white);
            var frameMat = Gfx.TransparentMat(new Color(1f, 1f, 1f, 0.95f));
            frameMat.mainTexture = UiTex.TileFrame;
            frameMat.renderQueue = 3001;
            MakeMeshObject("HighlightFill", hlFillMesh, fillMat);
            MakeMeshObject("HighlightFrame", hlFrameMesh, frameMat);
        }

        void MakeMeshObject(string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        void ClearHighlightMesh()
        {
            if (hlFillMesh != null) Destroy(hlFillMesh);
            if (hlFrameMesh != null) Destroy(hlFrameMesh);
            hlFillMesh = hlFrameMesh = null;
        }

        void RebuildHighlightMesh(Dictionary<Vector2Int, Color> colors, HashSet<Vector2Int> frames)
        {
            if (hlFillMesh == null) return;
            FillQuads(hlFillMesh, colors, null, 0f);
            FillQuads(hlFrameMesh, null, frames, 0.004f);
        }

        void FillQuads(Mesh mesh, Dictionary<Vector2Int, Color> colors, HashSet<Vector2Int> frames, float extra)
        {
            hlVerts.Clear(); hlCols.Clear(); hlUvs.Clear(); hlTris.Clear();
            const float half = 0.47f;
            void Quad(Vector2Int p, Color c)
            {
                if (!Map.InBounds(p) || Map.Get(p) == TileType.Wall || !IsExplored(p)) return;
                float y = (Map.Get(p) == TileType.Pit ? -0.25f : FloorY) + OverlayLift + extra;
                var o = CellCenter(p);
                int i = hlVerts.Count;
                hlVerts.Add(new Vector3(o.x - half, y, o.z - half));
                hlVerts.Add(new Vector3(o.x - half, y, o.z + half));
                hlVerts.Add(new Vector3(o.x + half, y, o.z + half));
                hlVerts.Add(new Vector3(o.x + half, y, o.z - half));
                hlUvs.Add(new Vector2(0, 0)); hlUvs.Add(new Vector2(0, 1)); hlUvs.Add(new Vector2(1, 1)); hlUvs.Add(new Vector2(1, 0));
                for (int k = 0; k < 4; k++) hlCols.Add(c);
                hlTris.Add(i); hlTris.Add(i + 1); hlTris.Add(i + 2);
                hlTris.Add(i); hlTris.Add(i + 2); hlTris.Add(i + 3);
            }
            if (colors != null) foreach (var kv in colors) if (kv.Value.a > 0.001f) Quad(kv.Key, kv.Value);
            if (frames != null) foreach (var p in frames) Quad(p, Color.white);

            mesh.Clear();
            mesh.SetVertices(hlVerts);
            mesh.SetColors(hlCols);
            mesh.SetUVs(0, hlUvs);
            mesh.SetTriangles(hlTris, 0);
            mesh.RecalculateBounds();
        }
    }
}
