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
        public bool Seen(Unit u) => u != null && (u.IsPlayer || (IsVisible(u.Pos) && !((u.Stance == Stance.Ambush || u.Stealthed) && !PlayerAdjacent(u.Pos))));

        bool PlayerAdjacent(Vector2Int p)
        {
            foreach (var x in Units) if (x.IsPlayer && !x.IsBuilding && !x.Dead && Chebyshev(x.Pos, p) <= 1) return true;
            return false;
        }

        /// <summary>횃불 시야 반경 (광원이 0보다 큰 거리: 100 → 75 → 50 → 25).</summary>
        const int TorchSight = 3;

        int SightOf(Unit u)
        {
            int s = u.Def.IsPortal ? Database.SightPortal : u.IsBuilding ? Database.SightBuilding : u.Flying ? Database.SightFlying : Database.SightUnit;
            if (IsNight && u.IsPlayer) s = Mathf.Max(2, s - (u.Def.IsPortal ? 1 : Database.NightSightPenalty));   // 밤: 아군 시야 감소
            return s;
        }

        void UpdateFog()
        {
            if (fog == null) return;

            // 시야 원천(아군 위치)이 바뀌었을 때만 다시 계산
            int hash = DevReveal ? 99991 : 17;
            hash = hash * 31 + revealSpots.Count * 7 + (IsNight ? 3 : 0);
            hash = hash * 31 + EventFogHash();   // 상인/도적단 주변, 습격 중인 상인의 방
            foreach (var u in Units)
                if (!u.Dead && (u.IsPlayer || u.HasTorch)) hash = hash * 31 + u.Pos.x * 1009 + u.Pos.y * 7 + (u.HasTorch ? 5 : 0);
            hash = hash * 31 + Map.WallTorches.Count;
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

            if (DevReveal)
            {
                // 개발자 모드: 맵 전체가 보임
                for (int x = 0; x < w; x++)
                for (int y = 0; y < h; y++) { fog[x, y] = FogVisible; visibleTiles.Add(new Vector2Int(x, y)); }
                minimapDirty = true;
                return;
            }

            // 연출: 잠시 밝히는 곳 (보스 각성, 추적자 출현)
            foreach (var s in revealSpots)
                for (int dx = -s.r; dx <= s.r; dx++)
                for (int dy = -s.r; dy <= s.r; dy++)
                {
                    var t = s.p + new Vector2Int(dx, dy);
                    if (!Map.InBounds(t) || fog[t.x, t.y] == FogVisible || dx * dx + dy * dy > s.r * s.r + s.r) continue;
                    fog[t.x, t.y] = FogVisible;
                    visibleTiles.Add(t);
                }

            RevealEventTiles();

            // 시야 = 횃불이 밝히는 곳 (든 횃불 · 벽 횃불 · 본진 제단). 횃불이 없는 유닛은 주변 1칸만 어둡게 보인다
            var sources = new List<(Vector2Int p, int r)>();
            foreach (var u in Units)
            {
                if (u.Dead) continue;
                if (u.HasTorch) sources.Add((u.Pos, TorchSight));
                else if (u.IsPlayer) sources.Add((u.Pos, 1));   // 횃불이 없으면 어둠 속 1칸만
            }
            if (PortalUnit != null && !PortalUnit.Dead) sources.Add((PortalUnit.Pos, TorchSight));
            foreach (var kv in Map.WallTorches) sources.Add((kv.Key, TorchSight));
            foreach (var (src, r) in sources)
            {
                for (int dx = -r; dx <= r; dx++)
                for (int dy = -r; dy <= r; dy++)
                {
                    var t = src + new Vector2Int(dx, dy);
                    if (Map.InBounds(t) && Map.FloorOf(t) != Map.FloorOf(src)) continue;
                    if (t.x < 0 || t.y < 0 || t.x >= w || t.y >= h) continue;
                    if (fog[t.x, t.y] == FogVisible) continue;
                    if (!LineOfSight(src, t)) continue;
                    fog[t.x, t.y] = FogVisible;
                    visibleTiles.Add(t);
                }
            }
            // 시야 가장자리 +1칸: 아직 모르는 곳이면 어둡게(탐험함) 보여 경계가 뚝 끊기지 않게 한다 (그 칸의 적은 안 보임)
            var edge = new List<Vector2Int>();
            foreach (var v in visibleTiles)
                for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    var t = v + new Vector2Int(dx, dy);
                    if (!Map.InBounds(t) || fog[t.x, t.y] != FogUnknown || Map.FloorOf(t) != Map.FloorOf(v)) continue;
                    if (Map.Get(v) == TileType.Wall) continue;   // 벽 너머로는 번지지 않음
                    edge.Add(t);
                }
            foreach (var t in edge) { fog[t.x, t.y] = FogExplored; MarkFogCellDirty(t); }
            RevealLinkEnds();   // 계단/문양 반대편은 '탐험함'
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
                // 방해물/망가진 건물은 지형처럼 한 번 탐험한 곳이면 계속 보인다
                u.SetHidden(u.IsNeutral ? !IsExplored(u.Pos) : !Seen(u));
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
        static readonly Color32 MmHerb = new Color32(90, 230, 90, 255);
        static readonly Color32 MmGem = new Color32(200, 140, 255, 255);
        static readonly Color32 MmStairs = new Color32(120, 220, 255, 255);
        static readonly Color32 MmTeleport = new Color32(190, 120, 255, 255);
        static readonly Color32 MmTorch = new Color32(255, 150, 60, 255);
        static readonly Color32 MmVent = new Color32(255, 120, 40, 255);
        static readonly Color32 MmFountain = new Color32(90, 190, 255, 255);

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
                    if (Map.Items.TryGetValue(p, out var it)) c = it == ItemType.Chest ? MmChest : it == ItemType.Torch ? MmTorch : it == ItemType.Herb ? MmHerb : it == ItemType.Gem || it == ItemType.GemShard ? MmGem : MmCursed;
                    else if (p == Map.Treasure && !TreasureTaken) c = MmChest;
                    else if (Map.Traps.ContainsKey(p)) c = MmTrap;
                    else if (Map.LinkKinds.TryGetValue(p, out var lk)) c = lk == LinkKind.Teleport ? MmTeleport : MmStairs;
                    else if (Map.Gimmicks.TryGetValue(p, out var gk) && gk != GimmickType.Crumble) c = gk == GimmickType.FireVent ? MmVent : MmFountain;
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
            camPan = null;
            ApplyCamera();
        }

        /// <summary>카메라를 부드럽게 그 칸으로 옮긴다 (주사위 굴릴 때).</summary>
        public void PanCameraTo(Vector2Int p)
        {
            if (Map == null) return;
            // 다층: 적의 턴에 다른 층의 적을 비추려고 층을 왔다 갔다 하지 않는다 (대신 "▲ 2F 교전 중" 알림)
            if (Map.MultiFloor && Phase == GamePhase.Enemy && Map.NearestFloor(p) != viewFloor) { NoteBattleAt(p); return; }
            camPan = CellCenter(p);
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
