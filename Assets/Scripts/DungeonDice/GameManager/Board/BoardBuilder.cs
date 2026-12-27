using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DungeonDice
{
    /// <summary>보드(바닥, 벽, 장식, 오브젝트) 생성과 카메라.</summary>
    public class BoardBuilder
    {
        readonly GameManager gm;
        public BoardBuilder(GameManager gm) { this.gm = gm; }

        // ── 카메라 (직교 투영 쿼터뷰, 던전 중심 기준 90도 단위 회전) ──
        internal const float CamPitch = 30f;
        internal const float CamDistance = 30f;
        internal const float CamStartYaw = 45f;               // 쿼터뷰: 대각선에서 내려다봄
        internal const float CamRotateStep = 90f;
        internal const int CamRotateFrames = 6;               // 90도를 15도씩 6단계로 끊어서 회전 (픽셀 느낌)
        internal const float CamRotateStepTime = 1f / 30f;
        internal const float MinOrtho = 3.5f, MaxOrtho = 16f;
        /// <summary>ProPixelizer 저해상도 타깃의 세로 픽셀 수. 작을수록 픽셀이 굵어진다 (개발자 창에서 조정).</summary>
        public static int PixelResolution => GenTuning.PixelRes;

        internal const float WallHeight = 1.35f;
        internal const float LowWallHeight = 0.35f;
        internal const float WallThickness = 0.22f;

        internal static readonly Vector2Int[] Dirs = { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };
        internal static readonly string[] WallKits = { "Wall", "Wall2", "Wall3" };   // Wall4는 가운데가 뚫린 창문 벽이라 제외

        /// <summary>하이라이트 타일이 바닥에서 떠 있는 높이 (바닥과 겹쳐 깜빡이지 않도록).</summary>
        internal const float OverlayLift = 0.06f;

        internal Transform[,] cells;          // 칸별 외형 루트 (보이지 않는 벽 내부 칸은 null)
        internal Color[,] cellTint;           // 칸별 기본 색 (보스룸 바닥은 붉게)
        internal bool kitFloor;
        internal readonly Dictionary<Vector2Int, GameObject> boardObjects = new Dictionary<Vector2Int, GameObject>();
        internal readonly Dictionary<Vector2Int, Transform[]> spikeParts = new Dictionary<Vector2Int, Transform[]>();
        internal float shake;
        internal readonly List<WallSeg> wallSegs = new List<WallSeg>();
        internal GameObject selectionRing;
        internal List<string> wallKitCache;
        internal readonly Dictionary<Vector2Int, WallSeg> doorSegs = new Dictionary<Vector2Int, WallSeg>();

        /// <summary>VARCO 납골당 키트 메시의 앞면 방향 (+1 = 메시 +Z가 앞). 벽 장식이 바닥 반대쪽을 보면 -1로.</summary>
        internal const float CryptFront = 1f;
        /// <summary>테마 벽 모델의 장식 면 방향 (반대로 보이면 -1).</summary>
        internal const float ThemeWallFront = 1f;

        /// <summary>
        /// 모델을 size 상자에 맞춰 늘려 세운다 (center 위치, 바닥 높이 bottomY, yaw 회전). 모델이 없으면 null.
        /// 모델 축: x = 너비, y = 높이, z = 두께.
        /// </summary>
        internal GameObject ThemePiece(string key, Transform parent, Vector3 size, Vector3 center, float bottomY, float yaw)
        {
            var prefab = key != null ? Art.Get<GameObject>(key) : null;
            if (prefab == null) return null;
            var pivot = new GameObject(key).transform;
            pivot.SetParent(parent, false);
            pivot.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var go = UnityEngine.Object.Instantiate(prefab, pivot, false);
            Art.Prepare(go);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) { UnityEngine.Object.Destroy(pivot.gameObject); return null; }
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            var s = new Vector3(size.x / Mathf.Max(0.0001f, b.size.x), size.y / Mathf.Max(0.0001f, b.size.y), size.z / Mathf.Max(0.0001f, b.size.z));
            var ls = pivot.lossyScale;   // 부모(벽 홀더) 크기는 상쇄
            go.transform.localScale = new Vector3(s.x / ls.x, s.y / ls.y, s.z / ls.z);
            go.transform.localPosition = new Vector3(-b.center.x * s.x / ls.x, -b.min.y * s.y / ls.y, -b.center.z * s.z / ls.z);
            pivot.SetPositionAndRotation(new Vector3(center.x, bottomY, center.z), Quaternion.Euler(0f, yaw, 0f));
            return pivot.gameObject;
        }
        internal const float PillarSize = 0.3f;

        internal Vector3 camTarget;
        internal Vector3? camHome;            // 적의 턴에 적을 비추러 가기 전의 자리 (직접 움직이면 잊는다)
        internal Vector3? camPan;             // 부드러운 카메라 이동 목표 (주사위 굴릴 때)
        internal float orthoSize = 6.5f;
        internal readonly Dictionary<Vector2Int, GameObject> trapObjects = new Dictionary<Vector2Int, GameObject>();
        internal float camYaw;
        internal bool camRotating;

        public float CameraYaw => camYaw;

        internal static Vector3 WorldDir(Vector2Int d) => new Vector3(d.x, 0f, -d.y);
        internal static Vector3 CellCenter(Vector2Int p) => new Vector3(p.x, 0f, -p.y);

        /// <summary>이전 판의 보드 참조를 모두 비운다 (NewGame에서 호출).</summary>
        internal void ClearBoardState()
        {
            cells = null;
            cellTint = null;
            boardObjects.Clear();
            spikeParts.Clear();
            trapObjects.Clear();
            wallSegs.Clear();
            selectionRing = null;
            gm.OrderSystem.groupRings.Clear();
            camPan = null;
            gm.InputController.hoverTile = null;
            gm.InputController.hoverUnit = null;
            shake = 0f;
            gm.FloorSystem.gimmickObjects.Clear();
            gm.FloorSystem.gimmickLights.Clear();
            gm.FloorSystem.OffscreenBattleFloor = -1;
            gm.FloorSystem.viewFloor = 0;
            gm.FogSystem.ClearHighlightMesh();
            gm.FogSystem.ClearFog();
        }

        internal void BuildBoard()
        {
            int w = gm.Map.Width, h = gm.Map.Height;
            cells = new Transform[w, h];
            cellTint = new Color[w, h];
            boardObjects.Clear();
            spikeParts.Clear();
            wallSegs.Clear();
            floorTiles.Clear();
            gm.FogSystem.InitFog();

            kitFloor = Art.HasKit("CryptFloor") || Art.HasKit("Tile1");
            doorSegs.Clear();
            GameManager.FloorY = kitFloor ? 0.1f : 0f;

            var center = new Vector3((w - 1) / 2f, 0f, -(h - 1) / 2f);
            Gfx.Prim(PrimitiveType.Cube, gm.root, center + new Vector3(0, -0.3f, 0), new Vector3(w + 8, 0.1f, h + 8),
                new Color(0.03f, 0.025f, 0.03f), false, 0f, "Ground");

            var torchSpots = new List<WallSeg>();
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                BuildCell(new Vector2Int(x, y), torchSpots);

            // 던전이 어두워져 벽 횃불은 기본으로 없다 (유닛이 횃불을 들거나 벽에 걸어 밝힌다)
            gm.SurroundingsBuilder.BuildSurroundings();   // 맵 바깥 풍경 (동굴 바닥, 바위, 기둥, 수정, 용암 틈, 화로)
            BuildChest();
            BuildEscape();
            foreach (var kv in gm.Map.Items) BuildItem(kv.Key, kv.Value);
            foreach (var kv in gm.Map.Traps) BuildTrap(kv.Key, kv.Value);
            gm.FloorSystem.BuildBoardExtras();    // 계단 · 순간이동 문양 · 뚫린 층 · 기믹
            gm.PropSystem.BuildRoomProps();      // 방 장식 (통 · 상자 · 책장 · 식탁 · 뼈 · 기둥 …) — 보기만, 길을 막지 않음
            gm.FogSystem.BuildHighlightMesh();

            selectionRing = Gfx.Prim(PrimitiveType.Cylinder, gm.root, Vector3.zero, new Vector3(0.98f, 0.006f, 0.98f),
                new Color(1f, 0.9f, 0.3f), false, 2f, "SelectionRing");
            selectionRing.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            selectionRing.SetActive(false);
        }

        /// <summary>
        /// 칸 하나의 외형(벽/바닥/낭떠러지)을 만든다. 클릭 판정은 콜라이더 대신 바닥 평면 계산으로 한다.
        /// 큰 맵을 위해 바닥과 맞닿지 않은 벽 내부 칸은 아무것도 만들지 않는다.
        /// 처음에는 꺼져 있고, 시야 시스템이 탐험한 칸만 켠다.
        /// </summary>
        internal void BuildCell(Vector2Int p, List<WallSeg> torchSpots)
        {
            int x = p.x, y = p.y;
            cells[x, y] = null;
            var type = gm.Map.Get(p);
            cellTint[x, y] = type == TileType.Wall ? Color.white : gm.Map.BossRoom.Contains(p) ? BossFloorTint : RoomThemes.FloorTint[(int)gm.Map.ThemeAt(p)];

            if (type == TileType.Wall)
            {
                bool exposed = false;
                foreach (var d in Dirs) if (gm.Map.IsWalkable(p + d)) { exposed = true; break; }
                if (!exposed) return;
            }

            var cell = new GameObject("Cell").transform;
            cell.SetParent(gm.root, false);
            cell.position = CellCenter(p);
            cells[x, y] = cell;
            cell.gameObject.SetActive(false);
            gm.FogSystem.MarkFogCellDirty(p);

            if (type == TileType.Wall)
            {
                BuildWallCell(p, cell, torchSpots);
                return;
            }

            if (type == TileType.Pit)
            {
                // 바닥 없는 칸: 칠흑 같은 구멍 + 가장자리 아래로 내려가는 어두운 벽면
                Gfx.Prim(PrimitiveType.Cube, cell, new Vector3(0, -0.6f, 0), new Vector3(1f, 0.1f, 1f), new Color(0.005f, 0.004f, 0.01f), false, 0f, "Abyss");
                foreach (var d in Dirs)
                {
                    if (!gm.Map.IsGround(p + d)) continue;
                    var wd = WorldDir(d);
                    bool alongX = d.y != 0;
                    // VARCO 절벽: 바닥 판 아래로 바위가 떨어지는 기둥 → 가장자리를 따라 납작하게 늘려 바위 벽면으로
                    var cliff = new GameObject("Cliff").transform;
                    cliff.SetParent(cell, false);
                    cliff.position = CellCenter(p) + wd * 0.4f + Vector3.up * (GameManager.FloorY - 0.75f);
                    cliff.rotation = Quaternion.LookRotation(wd);
                    cliff.localScale = new Vector3(1.9f, 1f, 0.45f);
                    if (Art.SpawnModel("m_cliff_edge", cliff, 0.75f, 0f, Color.white) != null) continue;
                    UnityEngine.Object.Destroy(cliff.gameObject);
                    var size = alongX ? new Vector3(1f, 0.55f, 0.06f) : new Vector3(0.06f, 0.55f, 1f);
                    Gfx.Prim(PrimitiveType.Cube, cell, wd * 0.47f + Vector3.up * (GameManager.FloorY - 0.3f), size, new Color(0.09f, 0.08f, 0.08f), false, 0f, "Ledge");
                }
            }
            else
            {
                BuildFloor(p, cell, kitFloor);
                if (gm.Map.Decor.TryGetValue(p, out var deco)) BuildDecor(p, cell, deco);
                BuildDoor(p);
            }
        }

        internal static readonly Color BossFloorTint = new Color(1f, 0.62f, 0.55f);

        /// <summary>벽을 부숴 바닥으로 만든다. 주변 벽 칸은 새로 드러난 면을 위해 다시 짓는다.</summary>
        internal void BreakWall(Vector2Int p)
        {
            if (!gm.Map.IsBreakable(p)) return;
            gm.Map.Set(p, TileType.Floor);
            RebuildCellsAround(p);

            var pos = GameManager.GridToWorld(p);
            Art.Vfx("vfx_dust", pos, 0.6f, 2f, gm.root);
            AudioManager.Sfx(Sounds.WallBreak, 0.7f);
            Shake(0.25f);
            gm.StartCoroutine(Debris(pos));
        }

        /// <summary>칸 p의 종류가 바뀐 뒤 (벽 ↔ 바닥) p와 맞닿은 벽 칸을 다시 짓는다.</summary>
        internal void RebuildCellsAround(Vector2Int p)
        {
            var rebuild = new List<Vector2Int> { p };
            foreach (var d in Dirs) if (gm.Map.Get(p + d) == TileType.Wall && gm.Map.InBounds(p + d)) rebuild.Add(p + d);
            foreach (var q in rebuild)
            {
                var old = cells[q.x, q.y];
                if (old != null)
                {
                    wallSegs.RemoveAll(sg => sg.Cell == old);
                    old.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(old.gameObject);
                }
                BuildCell(q, null);
            }
            RefreshStructureAround(p);
            ApplyWallVisibility();
            gm.FogSystem.minimapDirty = true;
        }

        /// <summary>벽 파편: 작은 돌덩이들이 튀었다가 바닥에 잔해로 남는다.</summary>
        internal IEnumerator Debris(Vector3 at)
        {
            Art.VfxDir("vfx_stone", at + Vector3.up * 0.3f, Vector3.up, 0.6f, 1.5f, gm.root);
            var parts = new List<(Transform t, Vector3 v)>();
            for (int i = 0; i < 7; i++)
            {
                float g = Random.Range(0.18f, 0.3f);
                var go = Gfx.Prim(PrimitiveType.Cube, gm.root, at + Vector3.up * 0.6f, Vector3.one * Random.Range(0.08f, 0.17f),
                    new Color(g, g * 0.88f, g * 0.8f), false, 0f, "Rubble");
                go.transform.rotation = Random.rotation;
                var v = new Vector3(Random.Range(-1.6f, 1.6f), Random.Range(2f, 3.6f), Random.Range(-1.6f, 1.6f));
                parts.Add((go.transform, v));
            }
            for (float t = 0; t < 0.7f; t += Time.deltaTime)
            {
                for (int i = 0; i < parts.Count; i++)
                {
                    var (tr, v) = parts[i];
                    if (tr == null) yield break;
                    v.y -= 12f * Time.deltaTime;
                    var np = tr.position + v * Time.deltaTime;
                    if (np.y < GameManager.FloorY + 0.04f) { np.y = GameManager.FloorY + 0.04f; v = Vector3.zero; }
                    tr.position = np;
                    parts[i] = (tr, v);
                }
                yield return null;
            }
        }

        public void Shake(float amount) { if (FeelSystem.ScreenShake) shake = Mathf.Max(shake, amount); }

        /// <summary>테마 장식물: 방 안쪽(벽이 아닌 쪽)을 보게 세운다.</summary>
        internal void BuildDecor(Vector2Int p, Transform cell, RoomTheme theme)
        {
            if (DungeonMap.IsCamp(theme, out var camp)) { gm.CampSystem.BuildBig(p, cell, camp); return; }
            var holder = new GameObject("Decor").transform;
            holder.SetParent(cell, false);
            holder.position = CellCenter(p) + Vector3.up * GameManager.FloorY;
            var face = Vector3.zero;
            foreach (var d in Dirs) if (gm.Map.IsGround(p + d)) face += WorldDir(d);
            if (face.sqrMagnitude > 0.01f) holder.rotation = Quaternion.LookRotation(face.normalized);
            if (Art.SpawnModel(RoomThemes.PropKey[(int)theme], holder, 0f, 0.9f, Color.white) == null) UnityEngine.Object.Destroy(holder.gameObject);
        }

        // 칸별 바닥 타일 (독 늪처럼 바닥을 대신하는 함정이 있으면 숨긴다)
        internal readonly Dictionary<Vector2Int, List<GameObject>> floorTiles = new Dictionary<Vector2Int, List<GameObject>>();

        internal void SetFloorTileVisible(Vector2Int p, bool on)
        {
            if (floorTiles.TryGetValue(p, out var list))
                foreach (var g in list) if (g != null) g.SetActive(on);
        }

        internal void BuildFloor(Vector2Int p, Transform cell, bool kitFloor)
        {
            var tiles = floorTiles[p] = new List<GameObject>();
            int seed = p.x * 73856093 ^ p.y * 19349663;
            var floorTheme = gm.Map.ThemeAt(p);
            if (floorTheme != RoomTheme.None && ThemePiece(RoomThemes.FloorKey[(int)floorTheme], cell, new Vector3(1f, 0.12f, 1f), CellCenter(p), GameManager.FloorY - 0.12f, (Mathf.Abs(seed) % 4) * 90f) is GameObject tf)
            {
                tiles.Add(tf);
                cellTint[p.x, p.y] = Color.white;   // 테마 바닥 모델이 있으면 색조 대신 모델로
                foreach (var r in tf.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            else if (kitFloor)
            {
                bool crypt = Art.HasKit("CryptFloor");
                var piece = crypt ? Art.KitRandom("CryptFloor", seed) : Art.KitRandom(gm.Map.Get(p) == TileType.Spawn ? "Tile2" : "Tile1", seed);
                if (piece == null) piece = Art.KitRandom("Tile1", seed);
                // 납골당 바닥은 본진 전용 타일이 없어 모닥불에 그을린 따뜻한 색으로 구분
                if (crypt && gm.Map.Get(p) == TileType.Spawn) cellTint[p.x, p.y] = new Color(1.12f, 0.92f, 0.74f);
                var go = Art.BuildKitPiece(piece, cell);
                Art.FitBox(go, new Vector3(1.0f, 0.12f, 1.0f), CellCenter(p), GameManager.FloorY - 0.12f, (Mathf.Abs(seed) % 4) * 90f);
                go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                tiles.Add(go);
                // 마름모 무늬 타일을 칸의 절반쯤에 얹어 바닥이 단조롭지 않게 (바로 밑 정사각형 타일이 모서리를 메운다)
                if (crypt && Mathf.Abs(seed / 7) % 2 == 0 && Art.KitRandom("CryptFloorInlay", seed) is KitPiece inlay)
                {
                    var top = Art.BuildKitPiece(inlay, cell);
                    Art.FitBox(top, new Vector3(1.0f, 0.12f, 1.0f), CellCenter(p), GameManager.FloorY - 0.105f, (Mathf.Abs(seed / 3) % 4) * 90f);
                    top.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    tiles.Add(top);
                }
            }
            else
            {
                float v = ((seed & 0xff) / 255f - 0.5f) * 0.05f + ((p.x + p.y) % 2 == 0 ? 0.015f : -0.015f);
                var c = gm.Map.Get(p) == TileType.Spawn ? new Color(0.42f, 0.33f, 0.25f) : new Color(0.36f + v, 0.34f + v, 0.33f + v);
                tiles.Add(Gfx.Prim(PrimitiveType.Cube, cell, new Vector3(0, -0.05f, 0), new Vector3(0.96f, 0.1f, 0.96f), c, false, 0f, "Floor"));
            }
        }

        internal List<string> AvailableWallKits()
        {
            if (wallKitCache == null)
            {
                wallKitCache = new List<string>();
                foreach (var k in WallKits) if (Art.HasKit(k)) wallKitCache.Add(k);
            }
            return wallKitCache;
        }

        internal void BuildWallCell(Vector2Int p, Transform cell, List<WallSeg> torchSpots)
        {
            int seed = Mathf.Abs(p.x * 92837111 ^ p.y * 689287499);
            foreach (var d in Dirs)
            {
                if (!gm.Map.IsWalkable(p + d)) continue;
                var wd = WorldDir(d);
                var center = CellCenter(p) + wd * (0.5f - WallThickness / 2f);
                bool edgeAlongX = d.y != 0;
                var size = edgeAlongX ? new Vector3(1f, WallHeight, WallThickness) : new Vector3(WallThickness, WallHeight, 1f);

                // 높이 조절용 홀더 (바닥 y=0 기준으로 y 스케일)
                var holder = new GameObject("Wall").transform;
                holder.SetParent(cell, false);
                holder.position = new Vector3(center.x, 0f, center.z);

                KitPiece piece = null;
                var kits = AvailableWallKits();
                int pick = Mathf.Abs(seed + d.x * 3 + d.y * 7);
                bool crypt = Art.HasKit("CryptWall");
                var wallTheme = gm.Map.ThemeAt(p + d);
                if (wallTheme != RoomTheme.None && ThemePiece(RoomThemes.WallKey[(int)wallTheme], holder, new Vector3(1f, WallHeight, WallThickness),
                        center, 0f, Quaternion.LookRotation(wd * ThemeWallFront).eulerAngles.y) != null)
                {
                    // 테마 벽 (VARCO): 장식 면이 방 쪽
                }
                else if (crypt)
                {
                    // 납골당 벽: 장식 면이 바닥 쪽을 보게
                    var go = Art.BuildKitPiece(Art.KitRandom("CryptWall", pick), holder);
                    Art.FitBox(go, size, center, 0f, Quaternion.LookRotation(wd * CryptFront).eulerAngles.y);
                }
                else if (kits.Count > 0)
                    piece = Art.KitRandom(kits[pick % kits.Count], pick / kits.Count);

                if (piece != null)
                {
                    var go = Art.BuildKitPiece(piece, holder);
                    var mb = piece.Mesh.bounds;
                    bool meshLongX = mb.size.x > mb.size.z;
                    float yaw = meshLongX == edgeAlongX ? 0f : 90f;
                    Art.FitBox(go, size, center, 0f, yaw);
                }
                else if (!crypt && wallTheme == RoomTheme.None)
                {
                    float v = ((seed % 100) / 100f - 0.5f) * 0.06f;
                    var go = Gfx.Prim(PrimitiveType.Cube, holder, Vector3.zero, size, new Color(0.27f + v, 0.23f + v, 0.21f + v), false);
                    go.transform.position = center + Vector3.up * (WallHeight / 2f);
                }

                var seg = new WallSeg { Holder = holder, Normal = wd, Cell = cell };
                wallSegs.Add(seg);
                torchSpots?.Add(seg);
            }
            BuildPillars(p, cell);
        }

        // ── 납골당 키트: 모서리 기둥 · 통로 입구 아치 ─────────
        internal bool IsExposedWall(Vector2Int p)
        {
            if (gm.Map.Get(p) != TileType.Wall) return false;
            foreach (var d in Dirs) if (gm.Map.IsWalkable(p + d)) return true;
            return false;
        }

        /// <summary>
        /// 벽 칸 p의 네 모서리 중 벽이 꺾이는 곳(안쪽/바깥 모서리)과 곧은 벽 3칸마다 기둥을 세운다.
        /// 한 모서리를 둘러싼 벽 칸 중 맨 처음 보이는 칸만 세워 겹치지 않게 한다.
        /// </summary>
        internal void BuildPillars(Vector2Int p, Transform cell)
        {
            if (!Art.HasKit("CryptPillar")) return;
            for (int cy = 0; cy <= 1; cy++)
            for (int cx = 0; cx <= 1; cx++)
            {
                var k = new Vector2Int(p.x + cx, p.y + cy);           // 모서리: 칸 (k.x-1, k.y-1) ~ (k.x, k.y) 사이
                Vector2Int? owner = null;
                int walk = 0;
                var s = Vector2.zero;                                 // 벽 쪽으로 향하는 방향 (격자 좌표)
                for (int j = -1; j <= 0; j++)
                for (int i = -1; i <= 0; i++)
                {
                    var q = new Vector2Int(k.x + i, k.y + j);
                    var off = new Vector2(i + 0.5f, j + 0.5f);       // 모서리 → 칸 중심
                    if (gm.Map.IsWalkable(q)) { walk++; s -= off; }
                    else
                    {
                        s += off;
                        if (owner == null && IsExposedWall(q)) owner = q;
                    }
                }
                if (owner != p || walk == 0 || walk == 4) continue;
                bool straight = walk == 2 && (s.x == 0f || s.y == 0f);
                if (straight && (k.x + k.y) % 3 != 0) continue;

                // 벽 두께의 반만큼 벽 쪽으로 밀어 양쪽 벽 끝을 덮는다
                float sx = s.x > 0f ? 1f : s.x < 0f ? -1f : 0f;
                float sy = s.y > 0f ? 1f : s.y < 0f ? -1f : 0f;
                var pos = new Vector3(k.x - 0.5f + sx * WallThickness / 2f, 0f, -(k.y - 0.5f + sy * WallThickness / 2f));
                var holder = new GameObject("Wall").transform;
                holder.SetParent(cell, false);
                holder.position = pos;
                int seed = Mathf.Abs(k.x * 73856093 ^ k.y * 19349663);
                var go = Art.BuildKitPiece(Art.KitRandom("CryptPillar", seed), holder);
                Art.FitBox(go, new Vector3(PillarSize, WallHeight + 0.1f, PillarSize), pos, 0f, (seed % 4) * 90f);
                var normal = new Vector3(-sx, 0f, sy);               // 바닥 쪽
                wallSegs.Add(new WallSeg { Holder = holder, Normal = normal.sqrMagnitude > 0f ? normal.normalized : Vector3.zero, Cell = cell, Extra = true });
            }
        }

        internal bool InRoom(Vector2Int p)
        {
            foreach (var r in gm.Map.Rooms) if (r.Contains(p)) return true;
            return false;
        }

        /// <summary>한 칸 너비 통로가 방으로 들어가는 자리(바닥 칸 p)에 뾰족 아치(쇠창살을 올려 둔 문)를 세운다.</summary>
        internal void BuildDoor(Vector2Int p)
        {
            if (doorSegs.TryGetValue(p, out var old))
            {
                wallSegs.Remove(old);
                if (old.Holder != null) UnityEngine.Object.Destroy(old.Holder.gameObject);
                doorSegs.Remove(p);
            }
            var cell = cells[p.x, p.y];
            if (cell == null || !Art.HasKit("CryptDoor") || !gm.Map.IsGround(p) || InRoom(p)) return;
            foreach (var d in Dirs)
            {
                var side = new Vector2Int(d.y, d.x);
                if (gm.Map.Get(p + side) != TileType.Wall || gm.Map.Get(p - side) != TileType.Wall) continue;
                if (!gm.Map.IsWalkable(p + d) || !gm.Map.IsWalkable(p - d) || !InRoom(p + d)) continue;

                var wd = WorldDir(d);
                var center = CellCenter(p) + wd * (0.5f - WallThickness / 2f);
                bool edgeAlongX = d.y != 0;
                float w = 1f + WallThickness * 1.2f, h = WallHeight * 1.12f, t = WallThickness * 1.3f;
                var size = edgeAlongX ? new Vector3(w, h, t) : new Vector3(t, h, w);
                var holder = new GameObject("Wall").transform;
                holder.SetParent(cell, false);
                holder.position = new Vector3(center.x, 0f, center.z);
                var go = Art.BuildKitPiece(Art.KitRandom("CryptDoor", 0), holder);
                Art.FitBox(go, size, center, 0f, Quaternion.LookRotation(wd * CryptFront).eulerAngles.y);
                // 통로 쪽에서 방을 내려다볼 때 방을 가리면 낮춘다
                var seg = new WallSeg { Holder = holder, Normal = wd, Cell = cell, Extra = true };
                wallSegs.Add(seg);
                doorSegs[p] = seg;
                return;
            }
        }

        /// <summary>칸이 바뀐 뒤 (벽 부수기 · 바닥 붕괴 · 웜) 주변 기둥과 문을 다시 맞춘다.</summary>
        internal void RefreshStructureAround(Vector2Int p)
        {
            for (int y = p.y - 2; y <= p.y + 2; y++)
            for (int x = p.x - 2; x <= p.x + 2; x++)
            {
                var q = new Vector2Int(x, y);
                if (!gm.Map.InBounds(q)) continue;
                var cell = cells[x, y];
                if (gm.Map.Get(q) == TileType.Wall)
                {
                    if (cell == null) continue;
                    foreach (var sg in wallSegs)
                        if (sg.Extra && sg.Cell == cell && sg.Holder != null) UnityEngine.Object.Destroy(sg.Holder.gameObject);
                    wallSegs.RemoveAll(sg => sg.Extra && sg.Cell == cell);
                    BuildPillars(q, cell);
                }
                else BuildDoor(q);
                gm.FogSystem.MarkFogCellDirty(q);
            }
        }

        /// <summary>카메라 방향에 따라 앞쪽(바닥을 가리는) 벽은 낮추고, 그 벽의 횃불은 숨긴다.</summary>
        internal void ApplyWallVisibility()
        {
            var f = Quaternion.Euler(0f, camYaw, 0f) * Vector3.forward;
            float low = LowWallHeight / WallHeight;
            foreach (var s in wallSegs)
            {
                if (s.Holder == null) continue;
                bool front = Vector3.Dot(s.Normal, f) > 0.1f;
                s.Holder.localScale = new Vector3(1f, front ? low : 1f, 1f);
                if (s.Torch != null) s.Torch.SetActive(!front);
            }
        }

        internal void BuildTorches(List<WallSeg> spots)
        {
            int count = Mathf.Clamp(gm.Map.PlayArea / 90, 26, 120);
            for (int i = 0; i < count && spots.Count > 0; i++)
            {
                int idx = Random.Range(0, spots.Count);
                var seg = spots[idx];
                spots.RemoveAt(idx);
                // 너무 가까운 횃불은 건너뜀
                spots.RemoveAll(s => (s.Holder.position - seg.Holder.position).sqrMagnitude <= 9f);

                var wd = seg.Normal;
                var torch = new GameObject("Torch").transform;
                torch.SetParent(seg.Cell, false);   // 벽이 부서지면 같이 사라짐
                torch.position = seg.Holder.position + wd * (WallThickness / 2f + 0.04f) + Vector3.up * 0.7f;
                torch.rotation = Quaternion.LookRotation(wd);

                // 횃불 모델 (Prop/Torch). 없으면 막대기.
                Vector3 flamePos;
                var model = Art.SpawnModel("m_torch", torch, 0.5f, 0.3f, Color.white);
                if (model != null) flamePos = TorchTip(model);
                else
                {
                    Gfx.Prim(PrimitiveType.Cube, torch, new Vector3(0, 0.15f, 0.05f), new Vector3(0.06f, 0.3f, 0.06f),
                        new Color(0.3f, 0.2f, 0.1f), false);
                    flamePos = torch.position + Vector3.up * 0.32f + wd * 0.05f;
                }

                if (Art.Vfx("vfx_fire_small", flamePos, 0.18f, 0f, torch) == null)
                    Gfx.Prim(PrimitiveType.Sphere, torch, torch.InverseTransformPoint(flamePos), Vector3.one * 0.08f,
                        new Color(1f, 0.55f, 0.15f), false, 4f, "Flame");

                var l = Gfx.PointLight(torch, torch.InverseTransformPoint(flamePos) + Vector3.forward * 0.25f,
                    new Color(1f, 0.58f, 0.28f), 5.5f, 3f);
                torch.gameObject.AddComponent<TorchFlicker>().Target = l;
                seg.Torch = torch.gameObject;
            }
        }

        /// <summary>횃불 모델에서 불이 붙을 위치 (막대 부분의 꼭대기).</summary>
        internal static Vector3 TorchTip(GameObject model)
        {
            Bounds b = default;
            bool any = false;
            foreach (var r in model.GetComponentsInChildren<Renderer>())
            {
                if (!r.name.ToLowerInvariant().Contains("torch_2")) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            if (!any && !Art.TryBounds(model, out b)) return model.transform.position + Vector3.up * 0.4f;
            return new Vector3(b.center.x, b.max.y, b.center.z);
        }

        /// <summary>목표 보물상자: 크고, 금빛 불꽃이 피어오른다.</summary>
        internal void BuildChest()
        {
            var holder = new GameObject("Treasure").transform;
            holder.SetParent(cells[gm.Map.Treasure.x, gm.Map.Treasure.y], false);
            holder.position = GameManager.GridToWorld(gm.Map.Treasure);
            holder.rotation = Quaternion.Euler(0, 180f, 0);
            if (Art.SpawnModel("m_chest", holder, 0.62f, 0.85f, Color.white) == null)
            {
                Gfx.Prim(PrimitiveType.Cube, holder, new Vector3(0, 0.2f, 0), new Vector3(0.6f, 0.4f, 0.45f), new Color(0.45f, 0.26f, 0.1f), false);
                Gfx.Prim(PrimitiveType.Cube, holder, new Vector3(0, 0.46f, 0), new Vector3(0.64f, 0.14f, 0.49f), new Color(1f, 0.8f, 0.2f), false, 0.6f);
            }
            Art.Vfx("vfx_buff", holder.position + Vector3.up * 0.7f, 0.15f, 0f, holder);
            Gfx.PointLight(holder, new Vector3(0, 0.9f, 0), new Color(1f, 0.85f, 0.4f), 3f, 2.2f);
            boardObjects[gm.Map.Treasure] = holder.gameObject;
        }

        static readonly Color EscapeBlue = new Color(0.35f, 0.65f, 1f);

        /// <summary>탈출구: 벽에 문 + 그 옆 파란 횃불 + 바닥의 푸른 원. 닿으면 탈출 (GameManager.TryEscape).</summary>
        internal void BuildEscape()
        {
            var p = gm.Map.Escape;
            if (p.x < 0 || !gm.Map.IsGround(p)) return;
            var cell = cells[p.x, p.y];
            var holder = new GameObject("Escape").transform;
            holder.SetParent(cell, false);
            holder.localPosition = Vector3.zero;
            Vector2Int wall = Vector2Int.up;
            foreach (var d in Dirs) if (gm.Map.Get(p + d) == TileType.Wall) { wall = d; break; }
            var wd = WorldDir(wall);
            var side = Vector3.Cross(Vector3.up, wd);   // 벽을 따라 옆으로
            var door = new GameObject("Door").transform;
            door.SetParent(holder, false);
            door.localPosition = wd * (0.5f - WallThickness / 2f - 0.02f) + Vector3.up * GameManager.FloorY;
            door.localRotation = Quaternion.LookRotation(-wd);
            if (Art.SpawnModel("ck_door", door, 1.05f, 0.9f, Color.white) == null)
            {
                Gfx.Prim(PrimitiveType.Cube, door, new Vector3(0, 0.5f, 0), new Vector3(0.62f, 1f, 0.1f), new Color(0.2f, 0.14f, 0.1f), false);
                Gfx.Prim(PrimitiveType.Cube, door, new Vector3(0, 0.5f, -0.02f), new Vector3(0.5f, 0.9f, 0.1f), new Color(0.32f, 0.22f, 0.14f), false);
            }
            var torch = new GameObject("BlueTorch").transform;
            torch.SetParent(holder, false);
            torch.localPosition = wd * (0.5f - WallThickness / 2f - 0.06f) + side * 0.4f + Vector3.up * (GameManager.FloorY + 0.7f);
            Gfx.Prim(PrimitiveType.Cylinder, torch, new Vector3(0, -0.12f, 0), new Vector3(0.05f, 0.14f, 0.05f), new Color(0.25f, 0.2f, 0.18f), false, 0f, "Stick");
            Gfx.Prim(PrimitiveType.Sphere, torch, new Vector3(0, 0.08f, 0), Vector3.one * 0.13f, EscapeBlue, false, 5f, "Flame");
            var l = Gfx.PointLight(torch, new Vector3(0, 0.1f, 0) - wd * 0.2f, EscapeBlue, 5.5f, 3f);
            torch.gameObject.AddComponent<TorchFlicker>().Target = l;
            Gfx.Prim(PrimitiveType.Cylinder, holder, new Vector3(0, GameManager.FloorY + 0.02f, 0), new Vector3(0.8f, 0.01f, 0.8f), new Color(EscapeBlue.r, EscapeBlue.g, EscapeBlue.b, 1f), false, 1.2f, "EscapeRing");
        }

        /// <summary>일반 상자(따뜻한 빛) / 저주 상자(보랏빛, 붉은 불꽃).</summary>
        internal void BuildItem(Vector2Int p, ItemType type)
        {
            var holder = new GameObject(type.ToString()).transform;
            holder.SetParent(cells[p.x, p.y], false);
            gm.FogSystem.MarkFogCellDirty(p);   // 나중에 생긴 사물도 그 칸의 밝기로 다시 칠한다
            holder.position = GameManager.GridToWorld(p);
            holder.rotation = Quaternion.Euler(0, Random.Range(0, 4) * 90f + 20f, 0);

            // 다운잼 결정/조각: 보석 모델 (없으면 아래 도형)
            if ((type == ItemType.GemShard || type == ItemType.Gem) &&
                Art.SpawnModel("m_gem", holder, type == ItemType.Gem ? 0.45f : 0.2f, type == ItemType.Gem ? 0.5f : 0.3f, Color.white) != null)
            {
                var gc = new Color(0.72f, 0.45f, 1f);
                int seed2 = Mathf.Abs(p.x * 7919 + p.y * 104729);
                if (type == ItemType.Gem) Gfx.PointLight(holder, new Vector3(0, 0.6f, 0), gc, 2f, 1.4f);
                else if (seed2 % 3 == 0) Gfx.PointLight(holder, new Vector3(0, 0.4f, 0), gc, 1.2f, 0.8f);
                boardObjects[p] = holder.gameObject;
                return;
            }
            if (type == ItemType.GemShard)
            {
                // 다운잼 조각: 바닥에 박힌 작은 보라색 조각 2~3개 (빛은 무더기마다 하나만 켜지게 드물게)
                var shardCol = new Color(0.68f, 0.42f, 0.98f);
                int seed = Mathf.Abs(p.x * 7919 + p.y * 104729);
                int cnt = 2 + seed % 2;
                for (int i = 0; i < cnt; i++)
                {
                    float a = (seed % 360 + i * 137f) * Mathf.Deg2Rad;
                    float r = 0.08f + 0.1f * ((seed >> (i + 2)) & 1);
                    float h = 0.12f + 0.05f * i;
                    var s = Gfx.Prim(PrimitiveType.Cube, holder, new Vector3(Mathf.Cos(a) * r, h * 0.4f, Mathf.Sin(a) * r),
                        new Vector3(0.07f, h, 0.07f), shardCol, false, 1.2f, "Shard");
                    s.transform.localRotation = Quaternion.Euler(Mathf.Sin(a) * 25f, a * Mathf.Rad2Deg, Mathf.Cos(a) * 25f);
                }
                if (seed % 3 == 0) Gfx.PointLight(holder, new Vector3(0, 0.4f, 0), shardCol, 1.2f, 0.8f);
                boardObjects[p] = holder.gameObject;
                return;
            }
            if (type == ItemType.Gem)
            {
                // 다운잼 결정: 바닥에서 솟은 보라색 수정 몇 개
                var gemCol = new Color(0.72f, 0.45f, 1f);
                for (int i = 0; i < 3; i++)
                {
                    float a = i * 120f * Mathf.Deg2Rad;
                    float h = i == 0 ? 0.42f : 0.28f;
                    var shard = Gfx.Prim(PrimitiveType.Cube, holder, new Vector3(Mathf.Cos(a) * (i == 0 ? 0f : 0.12f), h * 0.45f, Mathf.Sin(a) * (i == 0 ? 0f : 0.12f)),
                        new Vector3(0.11f, h, 0.11f), gemCol, false, 1.4f, "Shard");
                    shard.transform.localRotation = Quaternion.Euler(Mathf.Sin(a) * 18f, 45f + i * 30f, Mathf.Cos(a) * 18f);
                }
                Gfx.PointLight(holder, new Vector3(0, 0.6f, 0), gemCol, 2f, 1.4f);
                boardObjects[p] = holder.gameObject;
                return;
            }
            if (type == ItemType.Torch)
            {
                // 버려진 횃불: 바닥에 누운 횃불 모델 (없으면 막대) + 꺼져 가는 불씨
                var tm = Art.SpawnModel("m_torch_item", holder, 0.5f, 0.5f, Color.white);
                if (tm != null)
                {
                    // 눕힌다: 모델을 세운 채 맞춘 뒤 옆으로 90도 (바닥에 닿게 다시 내림)
                    var pivot = new GameObject("Lying").transform;
                    pivot.SetParent(holder, false);
                    tm.transform.SetParent(pivot, true);
                    pivot.localRotation = Quaternion.Euler(0f, 0f, 90f);
                    if (Art.TryBounds(tm, out var tb)) pivot.position += Vector3.up * (holder.position.y - tb.min.y);
                    Vector3 tip = Art.TryBounds(tm, out tb) ? holder.InverseTransformPoint(new Vector3(tb.min.x, tb.center.y, tb.center.z)) : Vector3.zero;
                    var tel = Gfx.PointLight(holder, tip + Vector3.up * 0.25f, new Color(1f, 0.5f, 0.2f), 1.6f, 1.1f);
                    Gfx.Prim(PrimitiveType.Sphere, holder, tip, Vector3.one * 0.045f, new Color(1f, 0.45f, 0.12f), false, 3f, "Ember");
                    holder.gameObject.AddComponent<TorchFlicker>().Target = tel;
                    boardObjects[p] = holder.gameObject;
                    return;
                }
                var stick = Gfx.Prim(PrimitiveType.Cylinder, holder, new Vector3(0, 0.05f, 0), new Vector3(0.06f, 0.2f, 0.06f), new Color(0.35f, 0.22f, 0.1f), false, 0f, "Stick");
                stick.transform.localRotation = Quaternion.Euler(90f, (p.x * 37 + p.y * 53) % 180, 0f);
                var tipPos = stick.transform.localPosition + stick.transform.localRotation * Vector3.up * 0.2f;
                Gfx.Prim(PrimitiveType.Sphere, holder, tipPos, new Vector3(0.09f, 0.07f, 0.09f), new Color(0.15f, 0.1f, 0.08f), false, 0f, "Char");
                Gfx.Prim(PrimitiveType.Sphere, holder, tipPos + Vector3.up * 0.03f, Vector3.one * 0.045f, new Color(1f, 0.45f, 0.12f), false, 3f, "Ember");
                var el = Gfx.PointLight(holder, tipPos + Vector3.up * 0.25f, new Color(1f, 0.5f, 0.2f), 1.6f, 1.1f);
                holder.gameObject.AddComponent<TorchFlicker>().Target = el;
                boardObjects[p] = holder.gameObject;
                return;
            }
            if (type == ItemType.Herb)
            {
                // 약초: 작은 풀덤불 + 빛나는 꽃 (캠프 약초원)
                var leaf = new Color(0.25f, 0.62f, 0.25f);
                for (int i = 0; i < 5; i++)
                {
                    float a = i * 72f * Mathf.Deg2Rad;
                    var blade = Gfx.Prim(PrimitiveType.Cube, holder, new Vector3(Mathf.Cos(a) * 0.1f, 0.12f, Mathf.Sin(a) * 0.1f),
                        new Vector3(0.06f, 0.24f, 0.06f), leaf, false, 0f, "Leaf");
                    blade.transform.localRotation = Quaternion.Euler(Mathf.Sin(a) * 25f, i * 72f, Mathf.Cos(a) * 25f);
                }
                Gfx.Prim(PrimitiveType.Sphere, holder, new Vector3(0, 0.27f, 0), Vector3.one * 0.11f, new Color(0.6f, 1f, 0.55f), false, 1.6f, "Bloom");
                Gfx.PointLight(holder, new Vector3(0, 0.6f, 0), new Color(0.5f, 1f, 0.5f), 1.8f, 1.2f);
                boardObjects[p] = holder.gameObject;
                return;
            }

            bool cursed = type == ItemType.CursedChest;
            var tint = cursed ? new Color(0.5f, 0.3f, 0.65f) : Color.white;
            if (Art.SpawnModel("m_chest", holder, 0.42f, 0.6f, tint) == null)
            {
                Gfx.Prim(PrimitiveType.Cube, holder, new Vector3(0, 0.16f, 0), new Vector3(0.48f, 0.32f, 0.36f),
                    cursed ? new Color(0.25f, 0.12f, 0.3f) : new Color(0.45f, 0.26f, 0.1f), false);
                Gfx.Prim(PrimitiveType.Cube, holder, new Vector3(0, 0.36f, 0), new Vector3(0.52f, 0.1f, 0.4f),
                    cursed ? new Color(0.6f, 0.2f, 0.8f) : new Color(1f, 0.8f, 0.2f), false, 0.6f);
            }
            if (cursed)
            {
                Art.Vfx("vfx_curse", holder.position + Vector3.up * 0.45f, 0.1f, 0f, holder);
                Gfx.PointLight(holder, new Vector3(0, 0.8f, 0), new Color(0.65f, 0.25f, 1f), 2.2f, 1.8f);
            }
            else Gfx.PointLight(holder, new Vector3(0, 0.8f, 0), new Color(1f, 0.8f, 0.4f), 2f, 1.5f);
            boardObjects[p] = holder.gameObject;
        }

        // ── 함정 ──────────────────────────────────────────
        internal void BuildTrap(Vector2Int p, TrapType type)
        {
            var holder = new GameObject("Trap_" + type).transform;
            holder.SetParent(cells[p.x, p.y], false);
            gm.FogSystem.MarkFogCellDirty(p);
            holder.position = GameManager.GridToWorld(p);
            trapObjects[p] = holder.gameObject;

            if (type == TrapType.Spike && Art.SpawnModel("m_trap_spike_plate", holder, 0f, 0.92f, Color.white) is GameObject plate)
            {
                // VARCO 판 (두께 0.15 → 바닥 위로 0.05만 나오게 묻음) + 판 아래 숨긴 창살 (밟으면 SpikeRiseVarco만큼 솟음)
                Art.FitKeepRoot(plate, "m_trap_spike_plate", 0f, 0.92f);
                SinkTo(plate, holder, 0.05f);
                var pivot = new GameObject("Spikes").transform;
                pivot.SetParent(holder, false);
                pivot.localPosition = Vector3.up * -0.52f;
                var spikes = Art.SpawnModel("m_trap_spikes", pivot, 0.5f, 0f, Color.white);
                if (spikes != null) Art.FitKeepRoot(spikes, "m_trap_spikes", 0.5f, 0f);
                spikeParts[p] = spikes != null ? new[] { pivot } : new Transform[0];
                Gfx.PointLight(holder, new Vector3(0, 0.5f, 0), new Color(1f, 0.35f, 0.25f), 1.3f, 0.7f);
            }
            else if (type == TrapType.Spike)
            {
                var model = Art.SpawnModel("m_spike", holder, 0.32f, 0.85f, Color.white);
                if (model != null)
                {
                    foreach (var a in model.GetComponentsInChildren<Animator>(true)) a.enabled = false;
                    // 가시만 바닥 아래로 숨겨 두고, 밟으면 솟아오르게 한다
                    var spikes = new List<Transform>();
                    foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                    {
                        var n = r.name.ToLowerInvariant();
                        if (n.Contains("spike") && !n.Contains("floor") && !n.Contains("base")) spikes.Add(r.transform);
                    }
                    foreach (var t in spikes) t.position += Vector3.down * 0.22f;
                    spikeParts[p] = spikes.ToArray();
                }
                else
                {
                    Gfx.Prim(PrimitiveType.Cube, holder, new Vector3(0, 0.02f, 0), new Vector3(0.8f, 0.04f, 0.8f), new Color(0.2f, 0.17f, 0.14f), false);
                    var spikes = new List<Transform>();
                    for (int i = 0; i < 4; i++)
                    {
                        var sp = Gfx.Prim(PrimitiveType.Cube, holder, new Vector3((i % 2 - 0.5f) * 0.4f, -0.1f, (i / 2 - 0.5f) * 0.4f),
                            new Vector3(0.07f, 0.3f, 0.07f), new Color(0.6f, 0.6f, 0.62f), false);
                        spikes.Add(sp.transform);
                    }
                    spikeParts[p] = spikes.ToArray();
                }
                Gfx.PointLight(holder, new Vector3(0, 0.5f, 0), new Color(1f, 0.35f, 0.25f), 1.3f, 0.7f);
            }
            else
            {
                // 독 늪 (VARCO): 바닥 위로 0.05만 나오게 묻음
                // 늪은 오목해서 수면이 바닥 타일보다 낮다 → 이 칸의 바닥 타일을 숨기고 늪이 칸을 꽉 채우게
                if (Art.SpawnModel("m_trap_poison", holder, 0f, 1f, Color.white) is GameObject swamp)
                {
                    Art.FitKeepRoot(swamp, "m_trap_poison", 0f, 1f);
                    SinkTo(swamp, holder, 0.02f);
                    SetFloorTileVisible(p, false);
                }
                else
                {
                    var q = Gfx.Prim(PrimitiveType.Quad, holder, new Vector3(0, 0.015f, 0), new Vector3(0.8f, 0.8f, 1f), new Color(0.25f, 0.75f, 0.2f), false, 0.8f, "Poison");
                    q.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                }
                Gfx.PointLight(holder, new Vector3(0, 0.5f, 0), new Color(0.4f, 1f, 0.3f), 1.4f, 0.9f);
            }
        }

        /// <summary>바닥 판 모델을 묻어 윗면이 바닥에서 above만큼만 나오게 한다.</summary>
        internal static void SinkTo(GameObject go, Transform holder, float above)
        {
            float top = float.MinValue;
            foreach (var r in go.GetComponentsInChildren<Renderer>()) top = Mathf.Max(top, r.bounds.max.y);
            if (top > float.MinValue) go.transform.position += Vector3.down * Mathf.Max(0f, top - holder.position.y - above);
        }

        internal void AnimateSpike(Vector2Int p)
        {
            if (spikeParts.TryGetValue(p, out var parts)) gm.StartCoroutine(SpikeRoutine(parts));
        }

        internal IEnumerator SpikeRoutine(Transform[] parts)
        {
            float rise = parts.Length > 0 && parts[0] != null && parts[0].name == "Spikes" ? 0.38f : 0.22f;   // VARCO 창살은 판 아래 깊이 숨어 있음
            var basePos = new Vector3[parts.Length];
            for (int i = 0; i < parts.Length; i++) if (parts[i] != null) basePos[i] = parts[i].position;
            // 0.06초 만에 솟고, 0.5초 유지, 천천히 내려감 (8fps 단계)
            float[] curve = { 0.5f, 1f, 1f, 1f, 1f, 1f, 0.75f, 0.5f, 0.25f, 0f };
            foreach (var k in curve)
            {
                for (int i = 0; i < parts.Length; i++)
                    if (parts[i] != null) parts[i].position = basePos[i] + Vector3.up * (rise * k);
                yield return new WaitForSeconds(1f / 8f);
            }
        }

        /// <summary>함정 제거 (해제 성공).</summary>
        internal void RemoveTrap(Vector2Int p)
        {
            gm.Map.Traps.Remove(p);
            gm.InteractSystem.playerTraps.Remove(p);
            spikeParts.Remove(p);
            SetFloorTileVisible(p, true);
            if (trapObjects.TryGetValue(p, out var go) && go != null) UnityEngine.Object.Destroy(go);
            trapObjects.Remove(p);
            gm.FogSystem.minimapDirty = true;
        }

        internal void RemoveBoardObject(Vector2Int p)
        {
            if (boardObjects.TryGetValue(p, out var go) && go != null) UnityEngine.Object.Destroy(go);
            boardObjects.Remove(p);
        }

        // ── 카메라 ────────────────────────────────────────
        internal Vector3 MapCenter => new Vector3((gm.Map.Width - 1) / 2f, 0f, -(gm.Map.Height - 1) / 2f);

        internal void FrameCamera()
        {
            // 맵이 크므로 본진 제단을 화면 중앙에
            camTarget = gm.Map != null ? CellCenter(gm.Map.Portal) : MapCenter;
            gm.FloorSystem.viewFloor = gm.Map != null ? Mathf.Max(0, gm.Map.FloorOf(gm.Map.Portal)) : 0;
            orthoSize = 6.5f;
            camYaw = CamStartYaw;
            camRotating = false;
            ApplyCamera();
            ApplyWallVisibility();
        }

        /// <summary>카메라를 던전 중심 기준으로 90도 회전. dir = -1(왼쪽) / +1(오른쪽).</summary>
        public void RotateCamera(int dir)
        {
            if (camRotating || gm.Map == null) return;
            gm.StartCoroutine(RotateCameraRoutine(dir));
        }

        internal IEnumerator RotateCameraRoutine(int dir)
        {
            camRotating = true;
            float startYaw = camYaw;
            // 지금 보고 있는 화면 중앙을 축으로 회전 (큰 맵에서 보던 곳을 잃지 않도록)
            var pivot = camTarget;
            var offset = Vector3.zero;
            float stepAngle = CamRotateStep / CamRotateFrames;
            for (int i = 1; i <= CamRotateFrames; i++)
            {
                float a = dir * stepAngle * i;
                camYaw = startYaw + a;
                camTarget = pivot + Quaternion.Euler(0f, a, 0f) * offset;
                ApplyCamera();
                if (i == CamRotateFrames / 2) ApplyWallVisibility();   // 중간쯤에서 벽 높이 전환
                yield return new WaitForSeconds(CamRotateStepTime);
            }
            // 쿼터뷰 각도(45 + 90n)에 정확히 맞춤
            camYaw = Mathf.Repeat(Mathf.Round((camYaw - CamStartYaw) / CamRotateStep) * CamRotateStep + CamStartYaw, 360f);
            camTarget = pivot + Quaternion.Euler(0f, dir * CamRotateStep, 0f) * offset;
            ApplyCamera();
            ApplyWallVisibility();
            camRotating = false;
            gm.RunSaveSystem.SaveCameraYaw();
        }

        internal void UpdateCamera()
        {
            if (gm.Cam == null || gm.Map == null) return;
            var kb = Keyboard.current;
            var move = Vector3.zero;
            if (!gm.InputController.UiBlocksKeys && !gm.DayNightSystem.cinematic)   // 메뉴가 열려 있거나 연출 중이면 카메라 키 무시
            {
                if (KeyBinds.Held(KeyAct.CamUp) || (kb != null && kb.upArrowKey.isPressed)) move.z += 1;
                if (KeyBinds.Held(KeyAct.CamDown) || (kb != null && kb.downArrowKey.isPressed)) move.z -= 1;
                if (KeyBinds.Held(KeyAct.CamLeft) || (kb != null && kb.leftArrowKey.isPressed)) move.x -= 1;
                if (KeyBinds.Held(KeyAct.CamRight) || (kb != null && kb.rightArrowKey.isPressed)) move.x += 1;
                if (KeyBinds.Pressed(KeyAct.RotateLeft)) RotateCamera(1);    // Z/C 방향 교체
                if (KeyBinds.Pressed(KeyAct.RotateRight)) RotateCamera(-1);
            }
            // 화면 기준 이동 (카메라 회전 반영). 직접 움직이면 자동 이동은 취소
            if (move != Vector3.zero) camPan = camHome = null;
            if (camPan.HasValue)
            {
                camTarget = Vector3.Lerp(camTarget, camPan.Value, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 9f));
                if ((camTarget - camPan.Value).sqrMagnitude < 0.0004f) { camTarget = camPan.Value; camPan = null; }
            }
            camTarget += Quaternion.Euler(0f, camYaw, 0f) * move * (7f * Time.unscaledDeltaTime * orthoSize / 6.5f);
            // 터치: 끌기 = 이동, 두 손가락 벌리기/오므리기 = 확대/축소
            TouchInput.Tick();
            if (TouchInput.Active && !gm.DayNightSystem.cinematic && !gm.InputController.UiBlocksKeys && !gm.InputController.TouchOnUi)
            {
                if (TouchInput.PanDelta != Vector2.zero)
                {
                    float k = 2f * gm.Cam.orthographicSize / Mathf.Max(1, Screen.height);
                    var d = TouchInput.PanDelta * k;
                    camTarget -= Quaternion.Euler(0f, camYaw, 0f) * new Vector3(d.x, 0f, d.y / Mathf.Max(0.3f, Mathf.Sin(CamPitch * Mathf.Deg2Rad)));
                    camPan = camHome = null;
                }
                if (Mathf.Abs(TouchInput.PinchDelta) > 0.01f)
                    orthoSize = Mathf.Clamp(orthoSize - TouchInput.PinchDelta * 0.02f, MinOrtho, MaxOrtho);
            }
            camTarget.x = Mathf.Clamp(camTarget.x, -1f, gm.Map.Width);
            camTarget.z = Mathf.Clamp(camTarget.z, -gm.Map.Height, 1f);
            gm.FloorSystem.ClampCameraToFloor();   // 다층: 한 번에 한 층만 (다른 층으로는 바로 넘어감)

            var mouse = Mouse.current;
            if (mouse != null && !gm.ui.IsPointerOverUI() && !gm.DayNightSystem.cinematic)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f) orthoSize = Mathf.Clamp(orthoSize - Mathf.Sign(scroll) * 0.75f, MinOrtho, MaxOrtho);
            }
            ApplyCamera();
        }

        internal void ApplyCamera()
        {
            var rot = Quaternion.Euler(CamPitch, camYaw, 0f);
            gm.Cam.orthographic = true;
            gm.Cam.orthographicSize = orthoSize * (1f - gm.FeelSystem.pZoom);   // 타격 줌 펀치
            gm.Cam.transform.rotation = rot;
            var jitter = Vector3.zero;
            if (shake > 0f)
            {
                jitter = rot * new Vector3(Random.Range(-1f, 1f), Random.Range(-1f, 1f), 0f) * (shake * 0.25f);
                shake = Mathf.Max(0f, shake - Time.unscaledDeltaTime);   // 히트스톱 중에도 흔들림 유지
            }
            gm.Cam.transform.position = camTarget + jitter - rot * Vector3.forward * CamDistance;
        }
    }

    /// <summary>벽 한 면. 카메라 쪽을 가리면 낮춘다.</summary>
    internal class WallSeg
    {
        public Transform Holder;
        public Vector3 Normal;      // 벽에서 바닥 쪽으로 향하는 방향
        public GameObject Torch;
        public Transform Cell;
        public bool Extra;          // 기둥 · 문 (주변 칸이 바뀌면 따로 다시 세움)
    }
}
