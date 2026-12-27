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
    public class FogSystem
    {
        readonly GameManager gm;
        public FogSystem(GameManager gm) { this.gm = gm; }

        internal const byte FogUnknown = 0, FogExplored = 1, FogVisible = 2;
        internal const float ExploredDim = 0.36f;
        /// <summary>한 번이라도 시야 안에 있었던 칸. 아니면(가장자리 · 웨이브 흔적으로만 드러남) 바닥 무늬 없이 평평하게 칠한다.</summary>
        internal bool[,] everSeen;

        internal byte[,] fog;              // 현재 칸 상태
        internal byte[,] fogApplied;       // 외형에 마지막으로 적용한 상태 (255 = 다시 적용 필요)
        internal readonly List<Vector2Int> visibleTiles = new List<Vector2Int>();
        internal readonly List<Vector2Int> spawnTiles = new List<Vector2Int>();
        internal readonly List<Renderer> fogRenderers = new List<Renderer>();
        internal readonly List<Renderer> fogTmp = new List<Renderer>();
        internal MaterialPropertyBlock fogMpb;
        internal int fogSourceHash;
        internal bool fogDirty;

        public Texture2D Minimap { get; internal set; }
        internal Color32[] minimapPixels;
        internal bool minimapDirty;

        internal void InitFog()
        {
            int w = gm.Map.Width, h = gm.Map.Height;
            fog = new byte[w, h];
            everSeen = new bool[w, h];
            fogApplied = new byte[w, h];
            for (int x = 0; x < w; x++)
            for (int y = 0; y < h; y++) fogApplied[x, y] = 255;
            visibleTiles.Clear();
            spawnTiles.Clear();
            for (int x = 0; x < w; x++)
            for (int y = 0; y < h; y++)
                if (gm.Map.Get(new Vector2Int(x, y)) == TileType.Spawn) spawnTiles.Add(new Vector2Int(x, y));
            fogMpb = new MaterialPropertyBlock();
            fogSourceHash = 0;
            fogDirty = true;

            if (Minimap != null) UnityEngine.Object.Destroy(Minimap);
            Minimap = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            minimapPixels = new Color32[w * h];
            minimapDirty = true;
        }

        internal void ClearFog()
        {
            fog = null;
            fogApplied = null;
            fogObjColors.Clear();
            fogObjLights.Clear();
            visibleTiles.Clear();
            spawnTiles.Clear();
        }

        /// <summary>칸 외형이 새로 만들어졌을 때 (보드 생성, 벽 파괴) 시야 상태를 다시 적용하도록 표시.</summary>
        internal void MarkFogCellDirty(Vector2Int p)
        {
            if (fogApplied == null) return;
            fogApplied[p.x, p.y] = 255;
            fogDirty = true;
            minimapDirty = true;
        }

        public bool IsVisible(Vector2Int p) => fog != null && gm.Map.InBounds(p) && fog[p.x, p.y] == FogVisible;
        public bool IsExplored(Vector2Int p) => fog != null && gm.Map.InBounds(p) && fog[p.x, p.y] != FogUnknown;
        public bool IsVisibleWorld(Vector3 w) => IsVisible(new Vector2Int(Mathf.RoundToInt(w.x), Mathf.RoundToInt(-w.z)));

        /// <summary>화면에 보여야 하는 유닛인가 (아군은 항상, 적은 시야 안일 때만).</summary>
        public bool Seen(Unit u) => u != null && (u.IsPlayer || SeenAt(u, u.Pos));
        bool SeenAt(Unit u, Vector2Int p) => IsVisible(p) && !((u.Stance == Stance.Ambush || u.Stealthed) && !PlayerAdjacent(p));
        /// <summary>그리기용: 걷는 중이면 몸이 지금 있는 칸도 본다 (Pos는 한 걸음이 끝나야 바뀌어서, 시야로 걸어 들어오는 적이 실루엣으로 보였다).</summary>
        internal bool SeenNow(Unit u) => Seen(u) || (u != null && SeenAt(u, new Vector2Int(Mathf.RoundToInt(u.transform.position.x), Mathf.RoundToInt(-u.transform.position.z))));

        internal bool PlayerAdjacent(Vector2Int p)
        {
            foreach (var x in gm.Units) if (x.IsPlayer && !x.IsBuilding && !x.Dead && GameManager.Chebyshev(x.Pos, p) <= 1) return true;
            return false;
        }

        /// <summary>횃불 시야 반경 (광원이 0보다 큰 거리: 100 → 75 → 50 → 25).</summary>
        internal const int TorchSight = 3;

        internal int SightOf(Unit u)
        {
            int s = u.Def.IsPortal ? Database.SightPortal : u.IsBuilding ? Database.SightBuilding : u.Flying ? Database.SightFlying : Database.SightUnit;
            if (gm.DayNightSystem.IsNight && u.IsPlayer) s = Mathf.Max(2, s - (u.Def.IsPortal ? 1 : Database.NightSightPenalty));   // 밤: 아군 시야 감소
            return s;
        }

        internal void UpdateFog()
        {
            if (fog == null) return;

            // 시야 원천(아군 위치)이 바뀌었을 때만 다시 계산
            int hash = gm.DevTools.DevReveal ? 99991 : 17;
            hash = hash * 31 + gm.DayNightSystem.revealSpots.Count * 7 + (gm.DayNightSystem.IsNight ? 3 : 0);
            hash = hash * 31 + gm.RunEventSystem.EventFogHash();   // 상인/도적단 주변, 습격 중인 상인의 방
            foreach (var u in gm.Units)
                if (!u.Dead && (u.IsPlayer || u.HasTorch)) hash = hash * 31 + u.Pos.x * 1009 + u.Pos.y * 7 + (u.HasTorch ? 5 : 0);
            hash = hash * 31 + gm.Map.WallTorches.Count;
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

        internal void RecomputeVision()
        {
            int w = gm.Map.Width, h = gm.Map.Height;
            foreach (var p in visibleTiles)
                if (fog[p.x, p.y] == FogVisible) fog[p.x, p.y] = FogExplored;
            visibleTiles.Clear();

            if (gm.DevTools.DevReveal)
            {
                // 개발자 모드: 맵 전체가 보임
                for (int x = 0; x < w; x++)
                for (int y = 0; y < h; y++) { fog[x, y] = FogVisible; visibleTiles.Add(new Vector2Int(x, y)); }
                minimapDirty = true;
                return;
            }

            // 연출: 잠시 밝히는 곳 (보스 각성, 추적자 출현)
            foreach (var s in gm.DayNightSystem.revealSpots)
                for (int dx = -s.r; dx <= s.r; dx++)
                for (int dy = -s.r; dy <= s.r; dy++)
                {
                    var t = s.p + new Vector2Int(dx, dy);
                    if (!gm.Map.InBounds(t) || fog[t.x, t.y] == FogVisible || dx * dx + dy * dy > s.r * s.r + s.r) continue;
                    fog[t.x, t.y] = FogVisible;
                    visibleTiles.Add(t);
                }

            gm.RunEventSystem.RevealEventTiles();

            // 시야 = 횃불이 밝히는 곳 (든 횃불 · 벽 횃불 · 본진 제단). 횃불이 없는 유닛은 주변 1칸만 어둡게 보인다
            var sources = new List<(Vector2Int p, int r)>();
            foreach (var u in gm.Units)
            {
                if (u.Dead) continue;
                if (u.HasTorch) sources.Add((u.Pos, TorchSight));
                else if (u.IsPlayer) sources.Add((u.Pos, 1));   // 횃불이 없으면 어둠 속 1칸만
            }
            if (gm.PortalUnit != null && !gm.PortalUnit.Dead) sources.Add((gm.PortalUnit.Pos, TorchSight));
            foreach (var kv in gm.Map.WallTorches) if (fog[kv.Key.x, kv.Key.y] != FogUnknown) sources.Add((kv.Key, TorchSight));   // 아직 못 본 방의 횃불은 시야를 밝히지 않음
            foreach (var (src, r) in sources)
            {
                for (int dx = -r; dx <= r; dx++)
                for (int dy = -r; dy <= r; dy++)
                {
                    var t = src + new Vector2Int(dx, dy);
                    if (gm.Map.InBounds(t) && gm.Map.FloorOf(t) != gm.Map.FloorOf(src)) continue;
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
                    if (!gm.Map.InBounds(t) || fog[t.x, t.y] != FogUnknown || gm.Map.FloorOf(t) != gm.Map.FloorOf(v)) continue;
                    if (gm.Map.Get(v) == TileType.Wall) continue;   // 벽 너머로는 번지지 않음
                    edge.Add(t);
                }
            foreach (var t in edge) { fog[t.x, t.y] = FogExplored; MarkFogCellDirty(t); }
            gm.FloorSystem.RevealLinkEnds();   // 계단/문양 반대편은 '탐험함'
            minimapDirty = true;
        }

        /// <summary>두 칸 사이에 벽이 없는가 (끝 칸이 벽이어도 그 벽 자체는 보인다). 낭떠러지는 시야를 막지 않는다.</summary>
        internal bool LineOfSight(Vector2Int a, Vector2Int b)
        {
            int n = Mathf.Max(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y));
            for (int i = 1; i < n; i++)
            {
                float k = (float)i / n;
                var p = new Vector2Int(Mathf.RoundToInt(Mathf.Lerp(a.x, b.x, k)), Mathf.RoundToInt(Mathf.Lerp(a.y, b.y, k)));
                if (gm.Map.Get(p) == TileType.Wall) return false;
            }
            return true;
        }

        /// <summary>상태가 바뀐 칸만 외형을 켜고 끄거나 어둡게 한다.</summary>
        internal void ApplyFogToCells()
        {
            int w = gm.Map.Width, h = gm.Map.Height;
            UpdateLightGrid();
            for (int x = 0; x < w; x++)
            for (int y = 0; y < h; y++)
            {
                byte st = fog[x, y];
                // 적용 상태 = 시야 상태 + 광원 단계(5 단위): 둘 중 하나가 바뀌면 다시 칠한다
                int lv = lightGrid != null ? lightGrid[x, y] : GenTuning.LightAmbient;
                if (st == FogVisible) everSeen[x, y] = true;
                bool flat = st == FogExplored && !everSeen[x, y];   // 무늬(마름모 장식 등)만 어둠 속에 떠 보이지 않게
                byte key = (byte)(st * 21 + lv / 5 + (flat ? 200 : 0));
                if (fogApplied[x, y] == key) continue;
                fogApplied[x, y] = key;
                var cell = gm.BoardBuilder.cells[x, y];
                if (cell == null) continue;
                if (st == FogUnknown) { cell.gameObject.SetActive(false); continue; }
                cell.gameObject.SetActive(true);

                var tint = gm.BoardBuilder.cellTint[x, y] * LightTint(lv / 5 * 5);
                var c = st == FogVisible ? tint : tint * ExploredDim;
                c.a = 1f;
                // 상자 · 함정 · 보석 같은 사물도 지형과 같은 밝기로 (기억 속 칸이면 자체 빛과 반짝임도 끔)
                var objTint = LightTint(lv / 5 * 5) * (st == FogVisible ? 1f : ExploredDim);
                objTint.a = 1f;
                ApplyFogToObjects(cell, objTint, st == FogVisible ? Mathf.Clamp01(objTint.maxColorComponent) : 0f);

                fogRenderers.Clear();
                foreach (Transform ch in cell)
                {
                    if (IsTerrainPart(ch.name))
                    {
                        // GetComponentsInChildren(…, list)는 목록을 비우고 채우므로 따로 모아 붙인다 (바닥 + 장식이 함께 어두워지게)
                        ch.GetComponentsInChildren(true, fogTmp);
                        fogRenderers.AddRange(fogTmp);
                    }
                }
                foreach (var r in fogRenderers)
                {
                    if (c == Color.white && !flat) { r.SetPropertyBlock(null); continue; }
                    fogMpb.Clear();
                    fogMpb.SetColor("_BaseColor", flat ? c * 0.45f : c);
                    if (flat) fogMpb.SetTexture("_BaseMap", Texture2D.whiteTexture);
                    r.SetPropertyBlock(fogMpb);
                }
            }
        }

        internal static bool IsTerrainPart(string n) => n == "Kit" || n == "Floor" || n == "Wall" || n == "Abyss" || n == "Ledge" || n == "Deco";

        // 사물의 원래 색 · 발광 (재질마다 2칸) / 원래 빛 세기. 처음 칠할 때 기억해 두고 매번 그 값에 곱한다
        internal readonly Dictionary<Renderer, Color[]> fogObjColors = new Dictionary<Renderer, Color[]>();
        internal readonly Dictionary<Light, float> fogObjLights = new Dictionary<Light, float>();
        internal readonly List<Light> fogLightTmp = new List<Light>();

        internal void ApplyFogToObjects(Transform cell, Color tint, float lightK)
        {
            foreach (Transform ch in cell)
            {
                // 횃불(벽 · 제단 · 바닥에 떨어진 것)은 광원이라 그대로 둔다
                if (IsTerrainPart(ch.name) || ch.GetComponentInChildren<TorchFlicker>(true) != null) continue;
                ch.GetComponentsInChildren(true, fogTmp);
                foreach (var r in fogTmp)
                {
                    if (r is ParticleSystemRenderer) { r.enabled = lightK > 0f; continue; }
                    var mats = r.sharedMaterials;
                    if (!fogObjColors.TryGetValue(r, out var orig))
                    {
                        orig = new Color[mats.Length * 2];
                        for (int i = 0; i < mats.Length; i++)
                        {
                            var m = mats[i];
                            if (m == null) continue;
                            r.GetPropertyBlock(fogMpb, i);   // 저주 상자처럼 Art.Tint로 칠한 색이 있으면 그게 원래 색
                            orig[i * 2] = fogMpb.HasColor("_BaseColor") ? fogMpb.GetColor("_BaseColor") : m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
                            orig[i * 2 + 1] = m.HasProperty("_EmissionColor") ? m.GetColor("_EmissionColor") : Color.black;
                        }
                        fogObjColors[r] = orig;
                    }
                    for (int i = 0; i < mats.Length && i * 2 < orig.Length; i++)
                    {
                        if (mats[i] == null) continue;
                        r.GetPropertyBlock(fogMpb, i);
                        fogMpb.SetColor("_BaseColor", orig[i * 2] * tint);
                        fogMpb.SetColor("_EmissionColor", orig[i * 2 + 1] * tint);
                        r.SetPropertyBlock(fogMpb, i);
                    }
                }
                ch.GetComponentsInChildren(true, fogLightTmp);
                foreach (var l in fogLightTmp)
                {
                    if (!fogObjLights.TryGetValue(l, out var i0)) fogObjLights[l] = i0 = l.intensity;
                    l.intensity = i0 * lightK;
                }
            }
        }

        // ── 광원 밝기 (칸) ─────────────────────────────────
        // 광원 100 = 밝음(살짝 따뜻한 빛), 50 = 중간, 0 = 어두움. 수치는 LightAt과 같은 규칙 (횃불 칸 100, 1칸마다 -25, 겹치면 합의 80%).
        internal int[,] lightGrid;
        internal int lightGridHash = int.MinValue;

        internal static Color LightTint(int light)
        {
            float k = Mathf.Clamp01(light / 100f);
            float v = Mathf.Lerp(0.35f, 1.1f, k);
            var warm = Color.Lerp(Color.white, new Color(1f, 0.86f, 0.66f), Mathf.Clamp01((light - 50) / 50f));
            return new Color(warm.r * v, warm.g * v, warm.b * v, 1f);
        }

        /// <summary>광원(횃불 · 제단 · 횃불 든 유닛)이 바뀌었을 때만 칸별 광원 표를 다시 만든다.</summary>
        internal void UpdateLightGrid()
        {
            if (gm.Map == null) return;
            gm.ItemSystem.CollectLights();
            int hash = 17 + GenTuning.LightAmbient;
            foreach (var p in gm.ItemSystem.lightSrc) hash = hash * 31 + p.x * 1009 + p.y;
            int w = gm.Map.Width, hgt = gm.Map.Height;
            if (lightGrid != null && hash == lightGridHash && lightGrid.GetLength(0) == w && lightGrid.GetLength(1) == hgt) return;
            lightGridHash = hash;
            if (lightGrid == null || lightGrid.GetLength(0) != w || lightGrid.GetLength(1) != hgt) lightGrid = new int[w, hgt];
            var n = new int[w, hgt];
            var sum = new int[w, hgt];
            var best = new int[w, hgt];
            foreach (var s in gm.ItemSystem.lightSrc)
            {
                int f = gm.Map.FloorOf(s);
                for (int dx = -3; dx <= 3; dx++)
                for (int dy = -3; dy <= 3; dy++)
                {
                    var q = new Vector2Int(s.x + dx, s.y + dy);
                    if (!gm.Map.InBounds(q) || gm.Map.FloorOf(q) != f) continue;
                    int v = 100 - 25 * Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy));
                    if (v <= 0) continue;
                    n[q.x, q.y]++; sum[q.x, q.y] += v; best[q.x, q.y] = Mathf.Max(best[q.x, q.y], v);
                }
            }
            for (int x = 0; x < w; x++)
            for (int y = 0; y < hgt; y++)
            {
                int c = n[x, y];
                int lit = c == 0 ? 0 : c == 1 ? best[x, y] : Mathf.Min(100, Mathf.RoundToInt(sum[x, y] * 0.8f));
                lightGrid[x, y] = Mathf.Max(GenTuning.LightAmbient, lit);
            }
        }

        internal void ApplyFogToUnits()
        {
            foreach (var u in gm.Units)
            {
                if (u.IsPlayer) { if (BossGimmickSystem.IsSwallowed(u)) u.SetHidden(true); continue; }   // 슬라임 뱃속
                // 방해물/망가진 건물은 지형처럼 한 번 탐험한 곳이면 계속 보인다
                u.SetHidden(u.IsNeutral ? !IsExplored(u.Pos) : !SeenNow(u) && !u.AttackReveal);
            }
        }

        // ── 미니맵 (양피지 위에 먹으로 그린 색) ───────────
        internal static readonly Color32 MmUnknown = new Color32(0, 0, 0, 0);
        internal static readonly Color32 MmWall = new Color32(43, 29, 16, 235);
        internal static readonly Color32 MmFloor = new Color32(150, 128, 92, 150);
        internal static readonly Color32 MmPit = new Color32(16, 10, 6, 255);
        internal static readonly Color32 MmSpawn = new Color32(74, 96, 112, 235);
        internal static readonly Color32 MmBoss = new Color32(128, 48, 30, 225);
        internal static readonly Color32 MmChest = new Color32(214, 152, 46, 255);
        internal static readonly Color32 MmCursed = new Color32(116, 70, 122, 255);
        internal static readonly Color32 MmTrap = new Color32(158, 50, 30, 255);
        internal static readonly Color32 MmHerb = new Color32(92, 116, 44, 255);
        internal static readonly Color32 MmGem = new Color32(112, 84, 140, 255);
        internal static readonly Color32 MmStairs = new Color32(58, 92, 108, 255);
        internal static readonly Color32 MmTeleport = new Color32(104, 70, 130, 255);
        internal static readonly Color32 MmTorch = new Color32(206, 104, 32, 255);
        internal static readonly Color32 MmVent = new Color32(196, 84, 24, 255);
        internal static readonly Color32 MmFountain = new Color32(58, 104, 128, 255);

        /// <summary>가 보지 않은 곳을 '탐험함'으로 밝힌다 (보물 표시).</summary>
        internal void RevealArea(Vector2Int c, int r)
        {
            for (int x = c.x - r; x <= c.x + r; x++)
            for (int y = c.y - r; y <= c.y + r; y++)
                if (gm.Map.InBounds(new Vector2Int(x, y)) && fog[x, y] == FogUnknown) { fog[x, y] = FogExplored; everSeen[x, y] = true; }
            fogDirty = minimapDirty = true;
        }

        internal void RebuildMinimap()
        {
            minimapDirty = false;
            if (Minimap == null) return;
            int w = gm.Map.Width, h = gm.Map.Height;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var p = new Vector2Int(x, y);
                byte st = fog[x, y];
                Color32 c;
                if (st == FogUnknown) c = MmUnknown;
                else
                {
                    switch (gm.Map.Get(p))
                    {
                        case TileType.Wall: c = MmWall; break;
                        case TileType.Pit: c = MmPit; break;
                        case TileType.Spawn: c = MmSpawn; break;
                        default: c = gm.Map.BossRoom.Contains(p) ? MmBoss : gm.Map.ThemeAt(p) is var th && th != RoomTheme.None ? RoomThemes.Minimap[(int)th] : MmFloor; break;
                    }
                    if (gm.Map.Items.TryGetValue(p, out var it)) c = it == ItemType.Chest ? MmChest : it == ItemType.Torch ? MmTorch : it == ItemType.Herb ? MmHerb : it == ItemType.Gem || it == ItemType.GemShard ? MmGem : MmCursed;
                    else if (p == gm.Map.Treasure && !gm.TreasureTaken) c = MmChest;
                    else if (gm.Map.Traps.ContainsKey(p)) c = MmTrap;
                    else if (gm.Map.LinkKinds.TryGetValue(p, out var lk)) c = lk == LinkKind.Teleport ? MmTeleport : MmStairs;
                    else if (gm.Map.Gimmicks.TryGetValue(p, out var gk) && gk != GimmickType.Crumble) c = gk == GimmickType.FireVent ? MmVent : MmFountain;
                    if (st == FogExplored) c = new Color32((byte)(c.r * 0.72f), (byte)(c.g * 0.72f), (byte)(c.b * 0.72f), c.a);
                }
                minimapPixels[(h - 1 - y) * w + x] = c;   // 텍스처는 아래가 0행
            }
            Minimap.SetPixels32(minimapPixels);
            Minimap.Apply(false);
        }

        /// <summary>미니맵 클릭: 그 칸으로 카메라 이동.</summary>
        public void LookAtTile(Vector2Int p)
        {
            if (gm.Map == null) return;
            p.x = Mathf.Clamp(p.x, 0, gm.Map.Width - 1);
            p.y = Mathf.Clamp(p.y, 0, gm.Map.Height - 1);
            gm.BoardBuilder.camTarget = BoardBuilder.CellCenter(p);
            gm.BoardBuilder.camPan = gm.BoardBuilder.camHome = null;
            gm.BoardBuilder.ApplyCamera();
        }

        /// <summary>카메라를 부드럽게 그 칸으로 옮긴다 (주사위 굴릴 때). comeBack이면 적의 턴이 끝날 때 원래 자리로 돌아온다.</summary>
        public void PanCameraTo(Vector2Int p, bool comeBack = false)
        {
            if (gm.Map == null) return;
            // 다층: 적의 턴에 다른 층의 적을 비추려고 층을 왔다 갔다 하지 않는다 (대신 "▲ 2F 교전 중" 알림)
            if (gm.Map.MultiFloor && gm.Phase == GamePhase.Enemy && gm.Map.NearestFloor(p) != gm.FloorSystem.viewFloor) { gm.FloorSystem.NoteBattleAt(p); return; }
            gm.BoardBuilder.camHome = comeBack ? gm.BoardBuilder.camHome ?? gm.BoardBuilder.camPan ?? gm.BoardBuilder.camTarget : (Vector3?)null;
            gm.BoardBuilder.camPan = BoardBuilder.CellCenter(p);
        }

        public Vector2Int CameraTile => new Vector2Int(Mathf.RoundToInt(gm.BoardBuilder.camTarget.x), Mathf.RoundToInt(-gm.BoardBuilder.camTarget.z));
        public float CameraOrtho => gm.BoardBuilder.orthoSize;

        // ── 하이라이트 메시 ───────────────────────────────
        internal Mesh hlFillMesh, hlFrameMesh;
        internal readonly List<Vector3> hlVerts = new List<Vector3>();
        internal readonly List<Color> hlCols = new List<Color>();
        internal readonly List<Vector2> hlUvs = new List<Vector2>();
        internal readonly List<int> hlTris = new List<int>();

        internal void BuildHighlightMesh()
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

        internal void MakeMeshObject(string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(gm.root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        internal void ClearHighlightMesh()
        {
            if (hlFillMesh != null) UnityEngine.Object.Destroy(hlFillMesh);
            if (hlFrameMesh != null) UnityEngine.Object.Destroy(hlFrameMesh);
            hlFillMesh = hlFrameMesh = null;
        }

        internal void RebuildHighlightMesh(Dictionary<Vector2Int, Color> colors, HashSet<Vector2Int> frames, Dictionary<(Vector2Int wall, Vector2Int floor), Color> walls)
        {
            if (hlFillMesh == null) return;
            FillQuads(hlFillMesh, colors, null, walls, false, 0f);
            FillQuads(hlFrameMesh, null, frames, walls, true, 0.004f);
        }

        internal void FillQuads(Mesh mesh, Dictionary<Vector2Int, Color> colors, HashSet<Vector2Int> frames, Dictionary<(Vector2Int wall, Vector2Int floor), Color> walls, bool wallFrame, float extra)
        {
            hlVerts.Clear(); hlCols.Clear(); hlUvs.Clear(); hlTris.Clear();
            const float half = 0.47f;
            void Quad(Vector2Int p, Color c)
            {
                if (!gm.Map.InBounds(p) || gm.Map.Get(p) == TileType.Wall || !IsExplored(p)) return;
                float y = (gm.Map.Get(p) == TileType.Pit ? -0.25f : GameManager.FloorY) + BoardBuilder.OverlayLift + extra;
                var o = BoardBuilder.CellCenter(p);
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
            // 벽 칸: 방 쪽 벽면에 세운 네모. 카메라 앞쪽의 낮은 벽은 벽면이 보이지 않으니 윗면에 눕힌다.
            void Face(Vector3 a, Vector3 up, Vector3 right, Color c)
            {
                int i = hlVerts.Count;
                hlVerts.Add(a); hlVerts.Add(a + up); hlVerts.Add(a + up + right); hlVerts.Add(a + right);
                hlUvs.Add(new Vector2(0, 0)); hlUvs.Add(new Vector2(0, 1)); hlUvs.Add(new Vector2(1, 1)); hlUvs.Add(new Vector2(1, 0));
                for (int k = 0; k < 4; k++) hlCols.Add(c);
                hlTris.Add(i); hlTris.Add(i + 1); hlTris.Add(i + 2);
                hlTris.Add(i); hlTris.Add(i + 2); hlTris.Add(i + 3);
            }
            if (walls != null && walls.Count > 0)
            {
                var look = Quaternion.Euler(0f, gm.BoardBuilder.camYaw, 0f) * Vector3.forward;
                foreach (var kv in walls)
                {
                    if (!IsExplored(kv.Key.wall)) continue;
                    var n = BoardBuilder.WorldDir(kv.Key.floor - kv.Key.wall);
                    var right = Vector3.Cross(n, Vector3.up);   // 방에서 벽을 볼 때 오른쪽
                    var edge = BoardBuilder.CellCenter(kv.Key.wall) + n * 0.5f - right * half;
                    var c = wallFrame ? Color.white : kv.Value;
                    if (Vector3.Dot(n, look) > 0.1f)
                        Face(edge + Vector3.up * (BoardBuilder.LowWallHeight + 0.03f + extra), -n * (2f * half), right * (2f * half), c);
                    else
                        Face(edge + n * (0.05f + extra) + Vector3.up * (GameManager.FloorY + 0.04f), Vector3.up * (BoardBuilder.WallHeight - GameManager.FloorY - 0.08f), right * (2f * half), c);
                }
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
