using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 거대 웜 (다층 던전 전용 돌발 이벤트). 층 단위로 <b>세로로</b> 움직인다.
    /// - 판마다 WormMinGap~WormMaxGap 턴마다 한 번씩, 최대 WormMax번 나타난다.
    /// - 모든 층의 같은 좌표 2×2(WormSize)를 아래→위(또는 위→아래)로 지나간다.
    /// - 그 좌표로 걸어갈 수 있는 층만 범위: 범위인 층이 위아래로 붙어 있으면 위층 칸을 구멍으로 뚫어 잇는다.
    ///   걸어갈 수 없는 층(바위 속)은 모습만 보이고 바뀌지 않는다. 이어지는 층이 최소 2개인 자리가 있어야 등장한다.
    /// - 구멍이 그 층의 계단 · 본진 · 보스룸 사이의 유일한 길을 끊는 자리는 고르지 않는다.
    /// - WormWarn턴 전부터 범위인 층의 그 자리를 붉게 표시하고, 그 턴의 적 턴 시작에 지나간다.
    ///   범위인 칸의 모든 유닛·건물·오브젝트는 파괴된다 (본진 주변 · 보스룸 · 계단 · 보물은 범위에서 빠짐).
    /// - 구멍으로 떨어지면 떨어진 층마다 최대 체력의 FallPctPerFloor% 피해. 밧줄(AP RopeAp × 층 수)로 피해 없이 오르내린다.
    /// 수치는 모두 개발자 창(F1 → 생성)에서 조절 (Data/GenTuning.cs).
    /// </summary>
    public class WormSystem
    {
        readonly GameManager gm;
        public WormSystem(GameManager gm) { this.gm = gm; }

        internal int wormNext;                 // 다음 웜이 지나가는 턴 (그 턴의 적 턴 시작)
        internal int wormCount;                // 이번 판에 나타난 수
        internal bool wormPlanned;             // 자리가 정해져 예고 중
        internal int wormFloor, wormDepth;     // 맨 위층 · 뚫는 층 경계 수 (맨 아래층 = wormFloor - wormDepth)
        internal bool wormUp;                  // 아래에서 위로 올라감 (false = 위에서 아래로)
        internal readonly List<Vector2Int> wormPath = new List<Vector2Int>();   // [0] = 몸 왼쪽 아래 칸 (wormFloor 기준 월드 칸)
        internal readonly List<GameObject> wormMarkers = new List<GameObject>();
        internal static Material wormMat;

        internal int WormBottom => wormFloor - wormDepth;
        internal Vector2Int WormCol => wormPath.Count > 0 ? wormPath[0] : default;

        /// <summary>예고 중이면 남은 턴 (1 = 이번 턴이 끝나면). 아니면 0.</summary>
        public int WormTurnsLeft => wormPlanned ? Mathf.Max(1, wormNext - gm.Turn + 1) : 0;
        /// <summary>예고 라벨을 띄울 칸: 지금 보고 있는 층이 웜이 지나가는 층이면 그 층의 자리.</summary>
        public Vector2Int? WormLabelTile
        {
            get
            {
                if (!wormPlanned || wormPath.Count == 0) return null;
                int vf = gm.FloorSystem.ViewFloor;
                if (vf < WormBottom || vf > wormFloor || !WormInRange(vf)) return null;
                return gm.Map.OnFloor(WormCol, vf);
            }
        }
        public int WormCount => wormCount;
        public int WormNextTurn => wormNext;

        internal bool WormAllowed => GenTuning.WormOn && gm.Map != null && gm.Map.MultiFloor && !gm.TestSceneSetup.EventsBlockedByTest;

        internal void ResetWorm()
        {
            GenTuning.Load();
            wormCount = 0;
            wormPlanned = false;
            wormPath.Clear();
            ClearWormMarkers();
            wormNext = Random.Range(GenTuning.WormMinGap, GenTuning.WormMaxGap + 1);
        }

        /// <summary>내 턴 시작: 때가 되면 자리를 정해 예고한다.</summary>
        internal void WormTurnStart()
        {
            if (!WormAllowed || wormCount >= GenTuning.WormMax || gm.IsOver) return;
            if (!wormPlanned && gm.Turn >= wormNext - GenTuning.WormWarn + 1)
            {
                if (!PlanWorm()) { wormNext = gm.Turn + Random.Range(GenTuning.WormMinGap, GenTuning.WormMaxGap + 1); return; }
                AnnounceWorm();
            }
            else if (wormPlanned)
            {
                int left = WormTurnsLeft;
                gm.AddLog(left <= 1 ? "<color=#ff7a4a>거대 웜이 이번 턴이 끝나면 솟구칩니다! 붉은 자리에서 벗어나세요.</color>"
                                 : $"<color=#ffaa6a>거대 웜: {left}턴 뒤 {WormFloorsText()}을(를) 세로로 뚫고 지나감</color>");
            }
        }

        /// <summary>뚫리는 층 (이어지는 층들). 예: "B1 · 1F · 2F".</summary>
        internal string WormFloorsText()
        {
            var names = new List<string>();
            for (int k = WormBottom; k <= wormFloor; k++) if (WormInRange(k)) names.Add(gm.Map.FloorName(k));
            if (!wormUp) names.Reverse();
            return string.Join(" · ", names);
        }

        internal void AnnounceWorm()
        {
            int left = WormTurnsLeft;
            gm.WorldSystem.ShowAlert("거대 웜", $"땅이 울립니다… {left}턴 뒤 거대 웜이 {WormFloorsText()}을(를) 세로로 뚫고 지나갑니다.\n붉은 자리의 모든 것은 부서지고, 층마다 바닥에 구멍이 뚫립니다.");
            gm.AddLog($"<color=#ff8a4a>땅울림! 거대 웜이 {left}턴 뒤 {WormFloorsText()}을(를) 뚫고 지나갑니다 (모든 층의 같은 자리). 붉은 자리에서 벗어나세요.</color>");
            gm.BoardBuilder.Shake(0.3f);
            AudioManager.Sfx(Sounds.WallBreak, 0.4f);
        }

        /// <summary>적 턴 시작: 때가 된 웜이 지나간다.</summary>
        internal IEnumerator WormEnemyPhase()
        {
            if (!wormPlanned || gm.Turn < wormNext || gm.IsOver) yield break;
            yield return WormStrike();
            wormPlanned = false;
            wormCount++;
            wormNext = gm.Turn + Random.Range(GenTuning.WormMinGap, GenTuning.WormMaxGap + 1);
        }

        // ── 자리 정하기 ───────────────────────────────────
        // 층마다 같은 좌표의 2×2를 세로로 지나간다.
        // - 범위(wormRangeMask): 그 2×2 네 칸이 모두 본진에서 걸어갈 수 있는 바닥인 층. 그 밖의 층(바위 속 등)은 모습만 보임.
        // - 연결(wormHoleMask): 범위인 층 바로 아래층도 범위면, 위층 칸을 구멍으로 뚫어 두 층을 잇는다.
        // - 구멍 때문에 그 층의 계단 · 본진 · 보스룸 · 보물 사이의 유일한 길이 끊기면 그 자리는 고르지 않는다.
        // - 연결되는 층이 하나도 없으면(최소 2개 층이 이어져야 함) 웜은 나오지 않는다.
        internal int wormRangeMask, wormHoleMask;

        internal bool WormInRange(int k) => (wormRangeMask & (1 << k)) != 0;
        internal bool WormHole(int k) => (wormHoleMask & (1 << k)) != 0;
        /// <summary>이 층에서 판 칸은 낭떠러지가 된다 (맨 아래층만 다져진 흙바닥으로 남음). 아래층과 이어지면 WormHole.</summary>
        internal bool WormPit(int k) => k > 0 && (wormRangeMask & (1 << k)) != 0;

        /// <summary>몸 한 칸(왼쪽 아래 기준)이 덮는 칸들.</summary>
        internal IEnumerable<Vector2Int> WormBody(Vector2Int c)
        {
            int s = GenTuning.WormSize;
            for (int dx = 0; dx < s; dx++)
            for (int dy = 0; dy < s; dy++)
                yield return c + new Vector2Int(dx, dy);
        }

        /// <summary>몸이 덮는 칸들 (wormFloor 기준 좌표).</summary>
        internal HashSet<Vector2Int> WormSwath()
        {
            var set = new HashSet<Vector2Int>();
            if (wormPath.Count > 0) foreach (var p in WormBody(WormCol)) set.Add(p);
            return set;
        }

        /// <summary>한 층의 한 칸을 웜이 건드려도 되는가: 걸어갈 수 있는 바닥이고, 본진 주변 · 보스룸 · 계단 · 보물이 아님.</summary>
        internal bool WormTileOk(Vector2Int q, Dictionary<Vector2Int, int> reach)
        {
            int k = gm.Map.FloorOf(q);
            if (k < 0) return false;
            var fr = gm.Map.FloorRects[k];
            if (q.x <= fr.xMin || q.y <= fr.yMin || q.x >= fr.xMax - 1 || q.y >= fr.yMax - 1) return false;
            if (!gm.Map.IsGround(q) || !reach.ContainsKey(q)) return false;   // 본진에서 걸어갈 수 없는 칸
            if (gm.Map.FloorOf(gm.Map.Portal) == k && GameManager.Chebyshev(q, gm.Map.Portal) <= 3) return false;
            if (gm.Map.BossRoom.Contains(q) || gm.Map.Links.ContainsKey(q) || gm.Map.Get(q) == TileType.Spawn) return false;
            foreach (var d in BoardBuilder.Dirs) if (gm.Map.Links.ContainsKey(q + d)) return false;
            if (q == gm.Map.Treasure && !gm.TreasureTaken) return false;
            foreach (var u in gm.Units) if (u.Pos == q && (u.Def.IsPortal || u.Def.IsWagon)) return false;
            return true;
        }

        /// <summary>층 k의 중요한 지점: 계단 · 본진 · 보스룸 가운데 · 보물.</summary>
        internal List<Vector2Int> FloorKeyPoints(int k)
        {
            var list = new List<Vector2Int>();
            foreach (var l in gm.Map.Links.Keys) if (gm.Map.FloorOf(l) == k) list.Add(l);
            if (gm.Map.FloorOf(gm.Map.Portal) == k) list.Add(gm.Map.Portal);
            var bc = new Vector2Int(gm.Map.BossRoom.x + gm.Map.BossRoom.width / 2, gm.Map.BossRoom.y + gm.Map.BossRoom.height / 2);
            if (gm.Map.FloorOf(bc) == k && gm.Map.IsGround(bc)) list.Add(bc);
            if (!gm.TreasureTaken && gm.Map.FloorOf(gm.Map.Treasure) == k) list.Add(gm.Map.Treasure);
            return list;
        }

        /// <summary>층 k 안에서만(계단을 건너지 않고) start에서 닿는 중요한 지점 수. blocked 칸은 지나갈 수 없음.</summary>
        internal int KeyPointsReached(int k, Vector2Int start, List<Vector2Int> keys, HashSet<Vector2Int> blocked)
        {
            var seen = new HashSet<Vector2Int> { start };
            var q = new Queue<Vector2Int>();
            q.Enqueue(start);
            while (q.Count > 0)
            {
                var c = q.Dequeue();
                foreach (var d in BoardBuilder.Dirs)
                {
                    var n = c + d;
                    if (seen.Contains(n) || (blocked != null && blocked.Contains(n)) || !gm.Map.IsGround(n) || gm.Map.FloorOf(n) != k) continue;
                    seen.Add(n);
                    q.Enqueue(n);
                }
            }
            int n2 = 0;
            foreach (var p in keys) if (seen.Contains(p)) n2++;
            return n2;
        }

        /// <summary>층 k에 구멍(blocked)을 뚫어도 그 층의 계단 · 본진 · 보스룸 사이 길이 끊기지 않는가 (유일한 길이면 false).</summary>
        internal bool HoleKeepsPaths(int k, HashSet<Vector2Int> blocked)
        {
            var keys = FloorKeyPoints(k);
            foreach (var start in keys)
            {
                if (blocked.Contains(start) || !gm.Map.IsGround(start)) continue;
                if (KeyPointsReached(k, start, keys, blocked) < KeyPointsReached(k, start, keys, null)) return false;
            }
            return true;
        }

        /// <summary>
        /// 이 좌표(맨 위층 기준 왼쪽 아래)로 웜 계획을 세워 본다: 층마다 범위 · 연결을 정한다.
        /// 연결되는 층 쌍이 하나도 없거나, 구멍이 유일한 길을 끊으면 false.
        /// </summary>
        internal bool TryWormColumn(Vector2Int col, Dictionary<Vector2Int, int> reach)
        {
            int range = 0, hole = 0;
            for (int k = WormBottom; k <= wormFloor; k++)
            {
                bool ok = true;
                foreach (var p in WormBody(col))
                {
                    var q = gm.Map.OnFloor(p, k);
                    if (!gm.Map.FloorRects[k].Contains(q) || !WormTileOk(q, reach)) { ok = false; break; }
                }
                if (ok) range |= 1 << k;
            }
            for (int k = WormBottom + 1; k <= wormFloor; k++)
                if ((range & (1 << k)) != 0 && (range & (1 << (k - 1))) != 0) hole |= 1 << k;
            if (hole == 0) return false;   // 최소 2개 층이 이어져야 등장
            for (int k = Mathf.Max(1, WormBottom); k <= wormFloor; k++)
            {
                if ((range & (1 << k)) == 0) continue;   // 낭떠러지가 될 층마다: 유일한 길을 끊지 않는가
                var blocked = new HashSet<Vector2Int>();
                foreach (var p in WormBody(col)) blocked.Add(gm.Map.OnFloor(p, k));
                if (!HoleKeepsPaths(k, blocked)) return false;   // 계단을 잇는 길이 하나뿐인 곳은 제외
            }
            wormRangeMask = range;
            wormHoleMask = hole;
            return true;
        }

        internal bool PlanWorm(int forceTurnsLeft = -1)
        {
            wormPath.Clear();
            ClearWormMarkers();
            if (gm.Map.FloorCount < 2) return false;
            // 범위: 아래층부터 WormDepth개 경계 (기본 = 맨 아래부터 맨 위까지 모든 층)
            int span = Mathf.Clamp(GenTuning.WormDepth, 1, gm.Map.FloorCount - 1);
            var reach = gm.Map.DistancesFrom(gm.Map.Portal);
            var players = gm.Units.FindAll(x => x.Controllable && !x.Dead && !x.IsBuilding);
            for (int attempt = 0; attempt < 200; attempt++)
            {
                int bottom = Random.Range(0, gm.Map.FloorCount - span);
                wormFloor = bottom + span;
                wormDepth = span;
                Vector2Int local;
                // 아군 근처(같은 좌표의 다른 층 포함)를 자주 노린다
                if (players.Count > 0 && Random.value < 0.6f)
                    local = gm.Map.Local(players[Random.Range(0, players.Count)].Pos) + new Vector2Int(Random.Range(-5, 6), Random.Range(-5, 6));
                else
                {
                    var fr0 = gm.Map.FloorRects[wormFloor];
                    local = new Vector2Int(Random.Range(2, fr0.width - 3), Random.Range(2, fr0.height - 3));
                }
                var col = gm.Map.FloorRects[wormFloor].position + local;
                if (!TryWormColumn(col, reach)) continue;
                wormPath.Clear();
                wormPath.Add(col);
                wormUp = Random.value < 0.5f;
                wormNext = forceTurnsLeft >= 0 ? gm.Turn + forceTurnsLeft : Mathf.Max(wormNext, gm.Turn);
                wormPlanned = true;
                BuildWormMarkers();
                return true;
            }
            // 무작위로 못 찾았으면 모든 자리를 훑는다 (맵 생성 때 웜 자리가 한 곳 이상 있게 만들어 둠)
            var tries = new List<(int bottom, Vector2Int local)>();
            for (int bottom = 0; bottom + span < gm.Map.FloorCount; bottom++)
            {
                var fr = gm.Map.FloorRects[bottom + span];
                for (int x = 1; x < fr.width - 1; x++)
                for (int y = 1; y < fr.height - 1; y++)
                    tries.Add((bottom, new Vector2Int(x, y)));
            }
            for (int i = tries.Count - 1; i > 0; i--) { int j = Random.Range(0, i + 1); (tries[i], tries[j]) = (tries[j], tries[i]); }
            foreach (var (bottom, local) in tries)
            {
                wormFloor = bottom + span;
                wormDepth = span;
                var col = gm.Map.FloorRects[wormFloor].position + local;
                if (!TryWormColumn(col, reach)) continue;
                wormPath.Clear();
                wormPath.Add(col);
                wormUp = Random.value < 0.5f;
                wormNext = forceTurnsLeft >= 0 ? gm.Turn + forceTurnsLeft : Mathf.Max(wormNext, gm.Turn);
                wormPlanned = true;
                BuildWormMarkers();
                return true;
            }
            wormPath.Clear();
            return false;
        }

        // ── 예고 표시 ─────────────────────────────────────
        /// <summary>범위인 층에만 붉은 표시 (모습만 보이는 층은 표시 없음).</summary>
        internal void BuildWormMarkers()
        {
            ClearWormMarkers();
            if (gm.root == null) return;
            var mat = InteractSystem.SilMat(ref wormMat, new Color(1f, 0.3f, 0.1f, 0.4f));
            foreach (var top in WormSwath())
            {
                for (int k = wormFloor; k >= WormBottom; k--)
                {
                    if (!WormInRange(k)) continue;
                    var q = gm.Map.OnFloor(top, k);
                    var m = Gfx.Prim(PrimitiveType.Cube, gm.root, GameManager.GridToWorld(q) + Vector3.up * 0.06f, new Vector3(0.92f, 0.03f, 0.92f), Color.white, false, 0f, "WormWarn");
                    var r = m.GetComponent<Renderer>();
                    r.sharedMaterial = mat;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    var col = m.GetComponent<Collider>();
                    if (col != null) UnityEngine.Object.Destroy(col);
                    wormMarkers.Add(m);
                }
            }
        }

        internal void ClearWormMarkers()
        {
            foreach (var m in wormMarkers) if (m != null) UnityEngine.Object.Destroy(m);
            wormMarkers.Clear();
        }

        /// <summary>예고 표시 깜빡임 (남은 턴이 적을수록 빠르게).</summary>
        internal void UpdateWormMarkers()
        {
            if (wormMarkers.Count == 0 || wormMat == null) return;
            int left = WormTurnsLeft;
            float speed = left <= 1 ? 7f : left == 2 ? 4f : 2f;
            wormMat.color = new Color(1f, 0.3f, 0.1f, 0.28f + 0.2f * (0.5f + 0.5f * Mathf.Sin(Time.time * speed)));
        }

        // ── 지나가기 (층 단위, 세로) ──────────────────────
        internal IEnumerator WormStrike()
        {
            var swath = WormSwath();
            ClearWormMarkers();
            if (swath.Count == 0 || wormPath.Count == 0) yield break;

            int bottom = WormBottom;
            // 아군이 범위인 층에 있으면 카메라가 웜을 따라 층을 옮긴다
            bool watch = false;
            foreach (var u in gm.Units)
            {
                if (!u.Controllable || u.Dead) continue;
                if (WormInRange(gm.Map.FloorOf(u.Pos))) { watch = true; break; }
            }
            gm.AddLog($"<color=#ff6a3a>거대 웜이 {WormFloorsText()}을(를) 세로로 뚫고 지나갑니다!</color>");
            gm.BossSystem.BigAlert("거대 웜이 깨어났다!", $"{WormFloorsText()}을(를) 세로로 뚫고 지나갑니다!");
            AudioManager.Sfx(Sounds.WallBreak, 0.9f);
            gm.BoardBuilder.Shake(0.5f);

            float s = GenTuning.WormSize;
            var off = new Vector3((s - 1) / 2f, 0f, -(s - 1) / 2f);
            var col = WormCol;
            var rig = WormRig.Spawn(gm.root, s * 0.95f);
            if (rig != null) rig.gameObject.SetActive(false);
            for (int i = 0; i <= wormDepth; i++)
            {
                int k = wormUp ? bottom + i : wormFloor - i;
                bool inRange = WormInRange(k);
                var center = GameManager.GridToWorld(gm.Map.OnFloor(col, k)) + off;
                // 카메라: 범위인 층만 따라간다 (바위 속 층은 지금 보고 있을 때만 모습이 보임)
                if (watch && inRange)
                {
                    gm.FloorSystem.JumpCamera(gm.Map.OnFloor(col, k));
                    yield return new WaitForSeconds(0.15f);
                }
                bool shown = inRange || gm.FloorSystem.ViewFloor == k;
                // 웜 모델 (Final IK 리그): 땅을 뚫고 솟구쳐 몸을 비틀며 포효한 뒤 다음 층으로
                if (rig != null)
                {
                    if (shown) yield return WormPassRig(rig, center, k, inRange, swath);
                    if (gm.IsOver) break;
                    continue;
                }
                // 모델이 없을 때: 구체 몸통. 바닥을 뚫고 솟구쳤다가(올라갈 때) / 천장에서 떨어져 바닥을 뚫고 사라짐(내려갈 때)
                var segs = new List<Transform>();
                if (shown)
                    for (int j = 0; j < 6; j++)
                    {
                        float sc = 1f - j * 0.07f;
                        var c = j == 0 ? new Color(0.55f, 0.25f, 0.22f) : new Color(0.62f - j * 0.03f, 0.4f, 0.36f);
                        var go = Gfx.Prim(PrimitiveType.Sphere, gm.root, center + Vector3.down * 5f, new Vector3(s * 0.95f * sc, s * 0.8f * sc, s * 0.95f * sc), c, false, j == 0 ? 0.4f : 0f, "WormSeg");
                        var cl = go.GetComponent<Collider>();
                        if (cl != null) UnityEngine.Object.Destroy(cl);
                        segs.Add(go.transform);
                    }
                float from = wormUp ? -3f : 6f, to = wormUp ? 6f : -3f;
                bool dug = false;
                for (float t = 0f; shown && t < 1f; t += Time.deltaTime / (inRange ? 0.7f : 0.45f))
                {
                    for (int j = 0; j < segs.Count; j++)
                    {
                        float h = Mathf.Lerp(from, to, Mathf.Clamp01(t * 1.4f - j * 0.08f));
                        segs[j].position = center + Vector3.up * h + new Vector3(Mathf.Sin(Time.time * 10f + j) * 0.08f, 0f, 0f);
                    }
                    // 머리가 바닥 높이를 지나는 순간 그 층을 뚫는다
                    if (!dug && inRange && (wormUp ? segs[0].position.y >= center.y : segs[0].position.y <= center.y))
                    {
                        dug = true;
                        foreach (var p in swath) DigWormTile(p, k);
                        gm.StartCoroutine(gm.FxSystem.DirtBurst(center, Vector3.up, 28, 1f, center.y));
                        gm.BoardBuilder.Shake(0.35f);
                        AudioManager.Sfx(Sounds.WallBreak, 0.7f);
                    }
                    yield return null;
                }
                if (!dug && inRange) foreach (var p in swath) DigWormTile(p, k);
                foreach (var sg in segs) if (sg != null) UnityEngine.Object.Destroy(sg.gameObject);
                if (gm.IsOver) break;
            }
            if (rig != null) UnityEngine.Object.Destroy(rig.gameObject);

            gm.BoardBuilder.ApplyWallVisibility();
            gm.FogSystem.fogDirty = true;
            gm.FogSystem.minimapDirty = true;
            gm.FogSystem.UpdateFog();
            gm.CombatSystem.synDirty = true;
            gm.AddLog($"<color=#ffaa6a>거대 웜이 지나간 자리에 층을 잇는 구멍이 생겼습니다. 떨어지면 층마다 최대 체력 {GenTuning.FallPctPerFloor}% 피해 · 밧줄(특수▶)로 오르내리기 AP {GenTuning.RopeAp}/층</color>");
            gm.CheckVictory();
            yield return new WaitForSeconds(0.3f);
        }

        /// <summary>
        /// 웜 모델이 한 층을 지나간다 (진행 방향 dir = 위/아래).
        /// ① 돌진: 바닥(내려갈 때는 천장) 밑에서 머리부터 솟구쳐 머리가 바닥 높이를 지나는 순간 그 층을 뚫는다.
        /// ② 포효: 범위인 층에서는 몸을 세운 채 머리를 숙여 카메라 쪽을 노려보며 입을 벌린다 (ATTACK 클립 + IK로 몸 비틀기).
        /// ③ 빠져나감: 같은 방향으로 끝까지 지나간다.
        /// 머리 목표(Goal)와 몸 위치는 8fps로 끊어 픽셀 느낌을 맞춘다.
        /// </summary>
        internal IEnumerator WormPassRig(WormRig rig, Vector3 center, int k, bool inRange, HashSet<Vector2Int> swath)
        {
            // h = 진행 방향(dir)으로 잰 머리 위치. 바닥 높이 = 0, 머리가 0을 지나는 순간 그 층을 뚫는다.
            // 올라갈 때: 바닥 밑(-1) → 솟구쳐 포효(3) → 천장 너머로.  내려갈 때: 천장(-7) → 내려와 포효(-2.5) → 바닥을 뚫고 아래로.
            var dir = wormUp ? Vector3.up : Vector3.down;
            rig.gameObject.SetActive(true);
            rig.Orient(dir);
            float L = rig.Length;
            float hStart = wormUp ? -1f : -7f, hRoar = wormUp ? 3f : -2.5f, hEnd = wormUp ? L + 6f : L + 1f;
            Vector3 PivotFor(float h) => center + dir * (h - L);
            Vector3 toCam = gm.Cam != null ? Vector3.ProjectOnPlane(gm.Cam.transform.position - center, Vector3.up).normalized : Vector3.back;
            Vector3 side = Vector3.Cross(Vector3.up, toCam);
            float Snap(float x) => Mathf.Floor(x * ModelAnimator.Fps) / ModelAnimator.Fps;
            bool dug = false;
            float lastPuff = -1f;

            void Dig(float h)
            {
                if (dug || !inRange || h < 0f) return;
                dug = true;
                foreach (var p in swath) DigWormTile(p, k);
                // 진행 방향(세로)으로 뿜는 돌 파편 + 흙먼지: 구멍 가운데와 네 귀퉁이
                float ground = Mathf.Min(center.y, center.y + dir.y);
                gm.StartCoroutine(gm.FxSystem.DirtBurst(center, dir, 34, 1.2f, ground));
                float rr = GenTuning.WormSize * 0.4f;
                foreach (var c in new[] { new Vector3(rr, 0f, rr), new Vector3(-rr, 0f, rr), new Vector3(rr, 0f, -rr), new Vector3(-rr, 0f, -rr) })
                    gm.StartCoroutine(gm.FxSystem.DirtBurst(center + c, (dir + c.normalized * 0.35f).normalized, 10, 0.8f, ground));
                gm.BoardBuilder.Shake(0.4f);
                AudioManager.Sfx(Sounds.WallBreak, 0.8f);
            }

            // 한 구간: 머리를 h0 → h1로 (ease: 0 = 일정, 1 = 감속, 2 = 가속), 꿈틀거리며 좌우로 흔든다
            IEnumerator Move(float h0, float h1, float dur, int ease)
            {
                float t0 = Time.time;
                for (float t = 0f; t < 1f;)
                {
                    t = Mathf.Min(1f, (Time.time - t0) / dur);
                    float st = t >= 1f ? 1f : Snap(t * dur) / dur;
                    float e = ease == 1 ? 1f - (1f - st) * (1f - st) : ease == 2 ? st * st : st;
                    float h = Mathf.Lerp(h0, h1, e);
                    rig.transform.position = PivotFor(h);
                    rig.Goal = center + dir * (h + 0.5f) + side * (Mathf.Sin(Snap(Time.time) * 9f) * 0.35f);
                    Dig(h);
                    // 몸이 구멍을 지나가는 동안: 구멍 가장자리에서 진행 방향으로 흙이 계속 튄다 (8fps마다)
                    if (dug && h - L < 0f && Snap(Time.time) != lastPuff)
                    {
                        lastPuff = Snap(Time.time);
                        var c = new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)).normalized * GenTuning.WormSize * 0.45f;
                        gm.StartCoroutine(gm.FxSystem.DirtBurst(center + c, dir, 6, 0.6f, center.y));
                    }
                    yield return null;
                }
            }

            rig.Weight = 1f;
            rig.transform.position = PivotFor(hStart);
            rig.Goal = center + dir * hStart;
            if (rig.Anim != null) rig.Anim.PlayMove();   // 꿈틀거림

            if (!inRange)
            {
                // 바위 속 층: 보고 있을 때 스쳐 지나가는 모습만
                yield return Move(hStart, hEnd, 0.45f, 0);
                rig.gameObject.SetActive(false);
                yield break;
            }

            yield return Move(hStart, hRoar, 0.35f, 1);

            // 포효: 몸은 세운 채 머리를 카메라 쪽으로 숙여(활처럼 휨) 좌우로 흔들며 입을 벌린다
            float roar = rig.Anim != null && rig.Anim.Clips != null ? Mathf.Clamp(rig.Anim.PlayOnce(rig.Anim.Clips.Attack), 0.5f, 0.9f) : 0.6f;
            gm.BoardBuilder.Shake(0.25f);
            float r0 = Time.time;
            for (float t = 0f; t < 1f;)
            {
                t = Mathf.Min(1f, (Time.time - r0) / roar);
                float st = Snap(t * roar) / roar;
                float lean = Mathf.Sin(st * Mathf.PI);
                float sway = Mathf.Sin(st * Mathf.PI * 3f) * 0.5f;
                rig.Goal = center + dir * hRoar + Vector3.down * (lean * 0.8f) + toCam * (lean * 1.6f) + side * sway;
                yield return null;
            }
            if (rig.Anim != null) rig.Anim.PlayMove();

            yield return Move(hRoar, hEnd, 0.35f, 2);
            Dig(0f);
            rig.gameObject.SetActive(false);
        }

        /// <summary>범위인 층의 한 칸: 그 자리의 모든 것을 부수고, 아래층과 이어지는 층이면 구멍(뚫린 층)으로.</summary>
        internal void DigWormTile(Vector2Int top, int k)
        {
            var q = gm.Map.OnFloor(top, k);
            foreach (var u in gm.Units.ToArray())
            {
                if (u.Dead || u.Pos != q) continue;
                if (u.Def.Boss) { gm.AbilitySystem.DealDamage(u, Mathf.Max(1, u.MaxHp * 3 / 10), "거대 웜"); continue; }
                if (u.IsBuilding) u.Depleted = true;   // 망가짐 단계 없이 바로 사라짐
                if (gm.FogSystem.Seen(u) || u.IsPlayer) gm.AddPopup(u, "웜에 삼켜짐!", new Color(1f, 0.45f, 0.3f));
                u.Hp = 0;
                gm.Kill(u);
            }
            if (gm.Map.Traps.Remove(q)) { gm.InteractSystem.playerTraps.Remove(q); if (gm.BoardBuilder.trapObjects.TryGetValue(q, out var tg) && tg != null) UnityEngine.Object.Destroy(tg); gm.BoardBuilder.trapObjects.Remove(q); }
            gm.Map.Items.Remove(q);
            if (gm.Map.Gimmicks.Remove(q) && gm.FloorSystem.gimmickObjects.TryGetValue(q, out var gg) && gg != null) UnityEngine.Object.Destroy(gg);
            gm.FloorSystem.gimmickObjects.Remove(q);

            gm.Map.WormDug.Add(q);   // 굴착 자국 (구멍 · 다져진 바닥)
            if (WormPit(k))
            {
                gm.Map.Set(q, TileType.Pit);
                if (WormHole(k)) gm.Map.Voids.Add(q);
            }
            RebuildCellAround(q);
        }

        /// <summary>칸과 그 옆 벽 칸의 외형을 다시 짓는다 (벽 부수기와 같은 방식).</summary>
        internal void RebuildCellAround(Vector2Int p)
        {
            var list = new List<Vector2Int> { p };
            foreach (var d in BoardBuilder.Dirs) if (gm.Map.InBounds(p + d) && gm.Map.Get(p + d) != TileType.Floor) list.Add(p + d);
            foreach (var q in list)
            {
                var old = gm.BoardBuilder.cells[q.x, q.y];
                if (old != null)
                {
                    gm.BoardBuilder.wallSegs.RemoveAll(sg => sg.Cell == old);
                    old.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(old.gameObject);
                }
                gm.BoardBuilder.BuildCell(q, null);
                if (gm.Map.Voids.Contains(q)) gm.FloorSystem.BuildVoidGlow(q);
                gm.WormFxSystem.BuildWormDug(q);
            }
            gm.BoardBuilder.RefreshStructureAround(p);
        }

        // ── 밧줄 ─────────────────────────────────────────
        /// <summary>
        /// 밧줄로 갈 곳. 아래: 옆의 구멍으로 내려가 맨 아래 착지 칸 · 위: 머리 위가 뚫려 있으면 그 구멍 맨 위층 가장자리.
        /// levels = 오르내리는 층 수 (AP = RopeAp × levels).
        /// </summary>
        internal Vector2Int? RopeTarget(Unit u, out bool up, out int levels)
        {
            up = false; levels = 0;
            if (u == null || gm.Map == null || !gm.Map.MultiFloor || u.Flying || u.IsBuilding) return null;
            int f = gm.Map.FloorOf(u.Pos);
            // 위로: 머리 위 칸이 구멍
            int k = f + 1;
            while (k < gm.Map.FloorCount && gm.Map.Voids.Contains(gm.Map.OnFloor(u.Pos, k))) { k++; levels++; }
            if (levels > 0)
            {
                var hole = gm.Map.OnFloor(u.Pos, k - 1);
                var spot = gm.WorldSystem.FreeSpotNear(hole, 3, false);
                if (spot.HasValue && gm.Map.FloorOf(spot.Value) == k - 1) { up = true; return spot; }
                levels = 0;
            }
            // 아래로: 옆 칸이 구멍
            var v = gm.FloorSystem.AdjacentVoid(u);
            if (!v.HasValue) return null;
            var below = v.Value;
            levels = 0;
            while (gm.Map.Voids.Contains(below) && gm.Map.FloorOf(below) > 0) { below = gm.Map.OnFloor(below, gm.Map.FloorOf(below) - 1); levels++; }
            if (levels == 0) return null;
            if (gm.AbilitySystem.IsFreeTile(below, false)) return below;
            var s2 = gm.WorldSystem.FreeSpotNear(below, 3, false);
            return s2.HasValue && gm.Map.FloorOf(s2.Value) == gm.Map.FloorOf(below) ? s2 : null;
        }

        internal bool CanRope(Unit u, out string why)
        {
            why = null;
            var t = RopeTarget(u, out _, out int levels);
            if (!t.HasValue) { why = "밧줄을 걸 구멍이 없습니다 (구멍 옆이나 구멍 바로 아래에서)"; return false; }
            if (u.Def.Boss) { why = "쓸 수 없습니다"; return false; }
            if (!u.Rolled) { why = "먼저 주사위를 굴리세요"; return false; }
            if (u.Stance != Stance.None) { why = "일반 태세에서만"; return false; }
            int cost = GenTuning.RopeAp * levels;
            if (u.Ap < cost) { why = $"AP {cost}이(가) 필요합니다"; return false; }
            return true;
        }

        internal string RopeDesc(Unit u)
        {
            var t = RopeTarget(u, out bool up, out int levels);
            if (!t.HasValue) return "밧줄";
            return $"밧줄로 {(up ? "올라가기" : "내려가기")} → {gm.Map.FloorName(gm.Map.FloorOf(t.Value))} ({levels}층) — AP {GenTuning.RopeAp * levels}, 피해 없음";
        }

        public void RopeSelected()
        {
            var u = gm.Selected;
            if (!gm.CanControl || u == null || !u.Controllable) return;
            if (!CanRope(u, out var why)) { gm.AddLog($"{u.Def.Name}: {why}"); return; }
            gm.StartCoroutine(gm.InputController.PlayerAction(RopeRoutine(u)));
        }

        internal IEnumerator RopeRoutine(Unit u)
        {
            var t = RopeTarget(u, out bool up, out int levels);
            if (!t.HasValue) yield break;
            // 밧줄을 거는 구멍 (위층 칸): 내려갈 때는 옆 구멍, 올라갈 때는 머리 위 구멍들 중 맨 위
            Vector2Int? hole = null;
            if (up) { int f0 = gm.Map.FloorOf(u.Pos); hole = gm.Map.OnFloor(u.Pos, f0 + levels); }
            else hole = gm.FloorSystem.AdjacentVoid(u);
            if (hole.HasValue) gm.WormFxSystem.AttachRope(hole.Value);
            u.Ap -= GenTuning.RopeAp * levels;
            u.ActionsThisTurn.Add(up ? "밧줄 오르기" : "밧줄 내리기");
            gm.InteractSystem.MarkActed(u);
            gm.OrderSystem.CancelOrder(u, OrderKind.Move);
            var s0 = u.transform.localScale;
            var start = u.transform.position;
            // 밧줄을 타고 사라졌다가 다른 층에 나타난다
            for (float x = 0f; x < 1f; x += Time.deltaTime / 0.35f)
            {
                u.transform.position = start + Vector3.up * ((up ? 1.2f : -1.2f) * x);
                u.transform.localScale = s0 * (1f - x * 0.6f);
                yield return null;
            }
            bool follow = u.IsPlayer && gm.Selected == u;
            u.Pos = t.Value;
            var end = GameManager.GridToWorld(t.Value);
            if (follow) gm.FloorSystem.JumpCamera(t.Value);
            for (float x = 0f; x < 1f; x += Time.deltaTime / 0.3f)
            {
                u.transform.position = end + Vector3.up * ((up ? -0.8f : 0.8f) * (1f - x));
                u.transform.localScale = s0 * (0.4f + x * 0.6f);
                yield return null;
            }
            u.transform.position = end;
            u.transform.localScale = s0;
            gm.AddPopup(u, up ? "밧줄 오르기" : "밧줄 내리기", new Color(0.85f, 0.75f, 0.5f));
            gm.AddLog($"{u.Def.Name}: 밧줄로 {gm.Map.FloorName(gm.Map.FloorOf(t.Value))}에 {(up ? "올라갔습니다" : "내려갔습니다")}.");
            if (u.IsPlayer) { gm.FogSystem.fogDirty = true; gm.FogSystem.UpdateFog(); gm.CombatSystem.synDirty = true; }
            gm.OnEnterTile(u, t.Value);
        }

        // ── 개발자 ───────────────────────────────────────
        /// <summary>개발자: 웜 예고 (WormWarn턴 뒤 지나감).</summary>
        public void DevWormWarn()
        {
            if (gm.Map == null || !gm.Map.MultiFloor) { gm.AddLog("[개발자] 거대 웜은 다층 던전에서만 나옵니다."); return; }
            if (!PlanWorm(GenTuning.WormWarn - 1)) { gm.AddLog("[개발자] 웜이 지나갈 길을 찾지 못했습니다."); return; }
            AnnounceWorm();
        }

        /// <summary>개발자: 웜이 지금 바로 지나감 (예고 중이면 그 길로).</summary>
        public void DevWormNow()
        {
            if (gm.Map == null || !gm.Map.MultiFloor) { gm.AddLog("[개발자] 거대 웜은 다층 던전에서만 나옵니다."); return; }
            if (!gm.CanControl) return;
            if (!wormPlanned && !PlanWorm(0)) { gm.AddLog("[개발자] 웜이 지나갈 길을 찾지 못했습니다."); return; }
            gm.StartCoroutine(gm.InputController.PlayerAction(DevWormRoutine()));
        }

        internal IEnumerator DevWormRoutine()
        {
            yield return WormStrike();
            wormPlanned = false;
            wormCount++;
            wormNext = gm.Turn + Random.Range(GenTuning.WormMinGap, GenTuning.WormMaxGap + 1);
        }

        // ── 저장 ─────────────────────────────────────────
        internal void SaveWorm(GameSave s)
        {
            s.wormNext = wormNext; s.wormCount = wormCount; s.wormPlanned = wormPlanned;
            s.wormFloor = wormFloor; s.wormDepth = wormDepth; s.wormUp = wormUp;
            s.wormRange = wormRangeMask; s.wormHole = wormHoleMask;
            s.wormPath = new List<Vector2Int>(wormPath);
        }

        internal void RestoreWorm(GameSave s)
        {
            ClearWormMarkers();
            wormCount = s.wormCount;
            wormNext = s.wormNext > 0 ? s.wormNext : gm.Turn + Random.Range(GenTuning.WormMinGap, GenTuning.WormMaxGap + 1);
            wormPlanned = s.wormPlanned && s.wormPath != null && s.wormPath.Count > 0;
            wormFloor = Mathf.Clamp(s.wormFloor, 1, Mathf.Max(1, gm.Map.FloorCount - 1));
            wormDepth = Mathf.Clamp(s.wormDepth, 1, wormFloor);
            wormUp = s.wormUp;
            wormRangeMask = s.wormRange; wormHoleMask = s.wormHole;
            if (wormHoleMask == 0) wormPlanned = false;   // 예전 저장: 다음 턴에 다시 정함
            wormPath.Clear();
            if (wormPlanned) { wormPath.AddRange(s.wormPath); BuildWormMarkers(); }
        }
    }
}
