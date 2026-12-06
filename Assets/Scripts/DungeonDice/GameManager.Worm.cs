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
    public partial class GameManager
    {
        int wormNext;                 // 다음 웜이 지나가는 턴 (그 턴의 적 턴 시작)
        int wormCount;                // 이번 판에 나타난 수
        bool wormPlanned;             // 자리가 정해져 예고 중
        int wormFloor, wormDepth;     // 맨 위층 · 뚫는 층 경계 수 (맨 아래층 = wormFloor - wormDepth)
        bool wormUp;                  // 아래에서 위로 올라감 (false = 위에서 아래로)
        readonly List<Vector2Int> wormPath = new List<Vector2Int>();   // [0] = 몸 왼쪽 아래 칸 (wormFloor 기준 월드 칸)
        readonly List<GameObject> wormMarkers = new List<GameObject>();
        static Material wormMat;

        int WormBottom => wormFloor - wormDepth;
        Vector2Int WormCol => wormPath.Count > 0 ? wormPath[0] : default;

        /// <summary>예고 중이면 남은 턴 (1 = 이번 턴이 끝나면). 아니면 0.</summary>
        public int WormTurnsLeft => wormPlanned ? Mathf.Max(1, wormNext - Turn + 1) : 0;
        /// <summary>예고 라벨을 띄울 칸: 지금 보고 있는 층이 웜이 지나가는 층이면 그 층의 자리.</summary>
        public Vector2Int? WormLabelTile
        {
            get
            {
                if (!wormPlanned || wormPath.Count == 0) return null;
                int vf = ViewFloor;
                if (vf < WormBottom || vf > wormFloor || !WormInRange(vf)) return null;
                return Map.OnFloor(WormCol, vf);
            }
        }
        public int WormCount => wormCount;
        public int WormNextTurn => wormNext;

        bool WormAllowed => GenTuning.WormOn && Map != null && Map.MultiFloor && !EventsBlockedByTest;

        void ResetWorm()
        {
            GenTuning.Load();
            wormCount = 0;
            wormPlanned = false;
            wormPath.Clear();
            ClearWormMarkers();
            wormNext = Random.Range(GenTuning.WormMinGap, GenTuning.WormMaxGap + 1);
        }

        /// <summary>내 턴 시작: 때가 되면 자리를 정해 예고한다.</summary>
        void WormTurnStart()
        {
            if (!WormAllowed || wormCount >= GenTuning.WormMax || IsOver) return;
            if (!wormPlanned && Turn >= wormNext - GenTuning.WormWarn + 1)
            {
                if (!PlanWorm()) { wormNext = Turn + Random.Range(GenTuning.WormMinGap, GenTuning.WormMaxGap + 1); return; }
                AnnounceWorm();
            }
            else if (wormPlanned)
            {
                int left = WormTurnsLeft;
                AddLog(left <= 1 ? "<color=#ff7a4a>거대 웜이 이번 턴이 끝나면 솟구칩니다! 붉은 자리에서 벗어나세요.</color>"
                                 : $"<color=#ffaa6a>거대 웜: {left}턴 뒤 {WormFloorsText()}을(를) 세로로 뚫고 지나감</color>");
            }
        }

        /// <summary>뚫리는 층 (이어지는 층들). 예: "B1 · 1F · 2F".</summary>
        string WormFloorsText()
        {
            var names = new List<string>();
            for (int k = WormBottom; k <= wormFloor; k++) if (WormInRange(k)) names.Add(Map.FloorName(k));
            if (!wormUp) names.Reverse();
            return string.Join(" · ", names);
        }

        void AnnounceWorm()
        {
            int left = WormTurnsLeft;
            ShowAlert("거대 웜", $"땅이 울립니다… {left}턴 뒤 거대 웜이 {WormFloorsText()}을(를) 세로로 뚫고 지나갑니다.\n붉은 자리의 모든 것은 부서지고, 층마다 바닥에 구멍이 뚫립니다.");
            AddLog($"<color=#ff8a4a>땅울림! 거대 웜이 {left}턴 뒤 {WormFloorsText()}을(를) 뚫고 지나갑니다 (모든 층의 같은 자리). 붉은 자리에서 벗어나세요.</color>");
            Shake(0.3f);
            AudioManager.Sfx(Sounds.WallBreak, 0.4f);
        }

        /// <summary>적 턴 시작: 때가 된 웜이 지나간다.</summary>
        IEnumerator WormEnemyPhase()
        {
            if (!wormPlanned || Turn < wormNext || IsOver) yield break;
            yield return WormStrike();
            wormPlanned = false;
            wormCount++;
            wormNext = Turn + Random.Range(GenTuning.WormMinGap, GenTuning.WormMaxGap + 1);
        }

        // ── 자리 정하기 ───────────────────────────────────
        // 층마다 같은 좌표의 2×2를 세로로 지나간다.
        // - 범위(wormRangeMask): 그 2×2 네 칸이 모두 본진에서 걸어갈 수 있는 바닥인 층. 그 밖의 층(바위 속 등)은 모습만 보임.
        // - 연결(wormHoleMask): 범위인 층 바로 아래층도 범위면, 위층 칸을 구멍으로 뚫어 두 층을 잇는다.
        // - 구멍 때문에 그 층의 계단 · 본진 · 보스룸 · 보물 사이의 유일한 길이 끊기면 그 자리는 고르지 않는다.
        // - 연결되는 층이 하나도 없으면(최소 2개 층이 이어져야 함) 웜은 나오지 않는다.
        int wormRangeMask, wormHoleMask;

        bool WormInRange(int k) => (wormRangeMask & (1 << k)) != 0;
        bool WormHole(int k) => (wormHoleMask & (1 << k)) != 0;

        /// <summary>몸 한 칸(왼쪽 아래 기준)이 덮는 칸들.</summary>
        IEnumerable<Vector2Int> WormBody(Vector2Int c)
        {
            int s = GenTuning.WormSize;
            for (int dx = 0; dx < s; dx++)
            for (int dy = 0; dy < s; dy++)
                yield return c + new Vector2Int(dx, dy);
        }

        /// <summary>몸이 덮는 칸들 (wormFloor 기준 좌표).</summary>
        HashSet<Vector2Int> WormSwath()
        {
            var set = new HashSet<Vector2Int>();
            if (wormPath.Count > 0) foreach (var p in WormBody(WormCol)) set.Add(p);
            return set;
        }

        /// <summary>한 층의 한 칸을 웜이 건드려도 되는가: 걸어갈 수 있는 바닥이고, 본진 주변 · 보스룸 · 계단 · 보물이 아님.</summary>
        bool WormTileOk(Vector2Int q, Dictionary<Vector2Int, int> reach)
        {
            int k = Map.FloorOf(q);
            if (k < 0) return false;
            var fr = Map.FloorRects[k];
            if (q.x <= fr.xMin || q.y <= fr.yMin || q.x >= fr.xMax - 1 || q.y >= fr.yMax - 1) return false;
            if (!Map.IsGround(q) || !reach.ContainsKey(q)) return false;   // 본진에서 걸어갈 수 없는 칸
            if (Map.FloorOf(Map.Portal) == k && Chebyshev(q, Map.Portal) <= 3) return false;
            if (Map.BossRoom.Contains(q) || Map.Links.ContainsKey(q) || Map.Get(q) == TileType.Spawn) return false;
            foreach (var d in Dirs) if (Map.Links.ContainsKey(q + d)) return false;
            if (q == Map.Treasure && !TreasureTaken) return false;
            foreach (var u in Units) if (u.Pos == q && (u.Def.IsPortal || u.Def.IsWagon)) return false;
            return true;
        }

        /// <summary>층 k의 중요한 지점: 계단 · 본진 · 보스룸 가운데 · 보물.</summary>
        List<Vector2Int> FloorKeyPoints(int k)
        {
            var list = new List<Vector2Int>();
            foreach (var l in Map.Links.Keys) if (Map.FloorOf(l) == k) list.Add(l);
            if (Map.FloorOf(Map.Portal) == k) list.Add(Map.Portal);
            var bc = new Vector2Int(Map.BossRoom.x + Map.BossRoom.width / 2, Map.BossRoom.y + Map.BossRoom.height / 2);
            if (Map.FloorOf(bc) == k && Map.IsGround(bc)) list.Add(bc);
            if (!TreasureTaken && Map.FloorOf(Map.Treasure) == k) list.Add(Map.Treasure);
            return list;
        }

        /// <summary>층 k 안에서만(계단을 건너지 않고) start에서 닿는 중요한 지점 수. blocked 칸은 지나갈 수 없음.</summary>
        int KeyPointsReached(int k, Vector2Int start, List<Vector2Int> keys, HashSet<Vector2Int> blocked)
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
                    if (seen.Contains(n) || (blocked != null && blocked.Contains(n)) || !Map.IsGround(n) || Map.FloorOf(n) != k) continue;
                    seen.Add(n);
                    q.Enqueue(n);
                }
            }
            int n2 = 0;
            foreach (var p in keys) if (seen.Contains(p)) n2++;
            return n2;
        }

        /// <summary>층 k에 구멍(blocked)을 뚫어도 그 층의 계단 · 본진 · 보스룸 사이 길이 끊기지 않는가 (유일한 길이면 false).</summary>
        bool HoleKeepsPaths(int k, HashSet<Vector2Int> blocked)
        {
            var keys = FloorKeyPoints(k);
            foreach (var start in keys)
            {
                if (blocked.Contains(start) || !Map.IsGround(start)) continue;
                if (KeyPointsReached(k, start, keys, blocked) < KeyPointsReached(k, start, keys, null)) return false;
            }
            return true;
        }

        /// <summary>
        /// 이 좌표(맨 위층 기준 왼쪽 아래)로 웜 계획을 세워 본다: 층마다 범위 · 연결을 정한다.
        /// 연결되는 층 쌍이 하나도 없거나, 구멍이 유일한 길을 끊으면 false.
        /// </summary>
        bool TryWormColumn(Vector2Int col, Dictionary<Vector2Int, int> reach)
        {
            int range = 0, hole = 0;
            for (int k = WormBottom; k <= wormFloor; k++)
            {
                bool ok = true;
                foreach (var p in WormBody(col))
                {
                    var q = Map.OnFloor(p, k);
                    if (!Map.FloorRects[k].Contains(q) || !WormTileOk(q, reach)) { ok = false; break; }
                }
                if (ok) range |= 1 << k;
            }
            for (int k = WormBottom + 1; k <= wormFloor; k++)
                if ((range & (1 << k)) != 0 && (range & (1 << (k - 1))) != 0) hole |= 1 << k;
            if (hole == 0) return false;   // 최소 2개 층이 이어져야 등장
            for (int k = WormBottom + 1; k <= wormFloor; k++)
            {
                if ((hole & (1 << k)) == 0) continue;
                var blocked = new HashSet<Vector2Int>();
                foreach (var p in WormBody(col)) blocked.Add(Map.OnFloor(p, k));
                if (!HoleKeepsPaths(k, blocked)) return false;   // 계단을 잇는 길이 하나뿐인 곳은 제외
            }
            wormRangeMask = range;
            wormHoleMask = hole;
            return true;
        }

        bool PlanWorm(int forceTurnsLeft = -1)
        {
            wormPath.Clear();
            ClearWormMarkers();
            if (Map.FloorCount < 2) return false;
            // 범위: 아래층부터 WormDepth개 경계 (기본 = 맨 아래부터 맨 위까지 모든 층)
            int span = Mathf.Clamp(GenTuning.WormDepth, 1, Map.FloorCount - 1);
            var reach = Map.DistancesFrom(Map.Portal);
            var players = Units.FindAll(x => x.Controllable && !x.Dead && !x.IsBuilding);
            for (int attempt = 0; attempt < 200; attempt++)
            {
                int bottom = Random.Range(0, Map.FloorCount - span);
                wormFloor = bottom + span;
                wormDepth = span;
                Vector2Int local;
                // 아군 근처(같은 좌표의 다른 층 포함)를 자주 노린다
                if (players.Count > 0 && Random.value < 0.6f)
                    local = Map.Local(players[Random.Range(0, players.Count)].Pos) + new Vector2Int(Random.Range(-5, 6), Random.Range(-5, 6));
                else
                {
                    var fr0 = Map.FloorRects[wormFloor];
                    local = new Vector2Int(Random.Range(2, fr0.width - 3), Random.Range(2, fr0.height - 3));
                }
                var col = Map.FloorRects[wormFloor].position + local;
                if (!TryWormColumn(col, reach)) continue;
                wormPath.Clear();
                wormPath.Add(col);
                wormUp = Random.value < 0.5f;
                wormNext = forceTurnsLeft >= 0 ? Turn + forceTurnsLeft : Mathf.Max(wormNext, Turn);
                wormPlanned = true;
                BuildWormMarkers();
                return true;
            }
            wormPath.Clear();
            return false;
        }

        // ── 예고 표시 ─────────────────────────────────────
        /// <summary>범위인 층에만 붉은 표시 (모습만 보이는 층은 표시 없음).</summary>
        void BuildWormMarkers()
        {
            ClearWormMarkers();
            if (root == null) return;
            var mat = SilMat(ref wormMat, new Color(1f, 0.3f, 0.1f, 0.4f));
            foreach (var top in WormSwath())
            {
                for (int k = wormFloor; k >= WormBottom; k--)
                {
                    if (!WormInRange(k)) continue;
                    var q = Map.OnFloor(top, k);
                    var m = Gfx.Prim(PrimitiveType.Cube, root, GridToWorld(q) + Vector3.up * 0.06f, new Vector3(0.92f, 0.03f, 0.92f), Color.white, false, 0f, "WormWarn");
                    var r = m.GetComponent<Renderer>();
                    r.sharedMaterial = mat;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    var col = m.GetComponent<Collider>();
                    if (col != null) Destroy(col);
                    wormMarkers.Add(m);
                }
            }
        }

        void ClearWormMarkers()
        {
            foreach (var m in wormMarkers) if (m != null) Destroy(m);
            wormMarkers.Clear();
        }

        /// <summary>예고 표시 깜빡임 (남은 턴이 적을수록 빠르게).</summary>
        void UpdateWormMarkers()
        {
            if (wormMarkers.Count == 0 || wormMat == null) return;
            int left = WormTurnsLeft;
            float speed = left <= 1 ? 7f : left == 2 ? 4f : 2f;
            wormMat.color = new Color(1f, 0.3f, 0.1f, 0.28f + 0.2f * (0.5f + 0.5f * Mathf.Sin(Time.time * speed)));
        }

        // ── 지나가기 (층 단위, 세로) ──────────────────────
        IEnumerator WormStrike()
        {
            var swath = WormSwath();
            ClearWormMarkers();
            if (swath.Count == 0 || wormPath.Count == 0) yield break;

            int bottom = WormBottom;
            // 아군이 범위인 층에 있으면 카메라가 웜을 따라 층을 옮긴다
            bool watch = false;
            foreach (var u in Units)
            {
                if (!u.Controllable || u.Dead) continue;
                if (WormInRange(Map.FloorOf(u.Pos))) { watch = true; break; }
            }
            AddLog($"<color=#ff6a3a>거대 웜이 {WormFloorsText()}을(를) 세로로 뚫고 지나갑니다!</color>");
            AudioManager.Sfx(Sounds.WallBreak, 0.9f);
            Shake(0.5f);

            float s = GenTuning.WormSize;
            var off = new Vector3((s - 1) / 2f, 0f, -(s - 1) / 2f);
            var col = WormCol;
            for (int i = 0; i <= wormDepth; i++)
            {
                int k = wormUp ? bottom + i : wormFloor - i;
                bool inRange = WormInRange(k);
                var center = GridToWorld(Map.OnFloor(col, k)) + off;
                // 카메라: 범위인 층만 따라간다 (바위 속 층은 지금 보고 있을 때만 모습이 보임)
                if (watch && inRange)
                {
                    JumpCamera(Map.OnFloor(col, k));
                    yield return new WaitForSeconds(0.15f);
                }
                bool shown = inRange || ViewFloor == k;
                // 몸: 바닥을 뚫고 솟구쳤다가(올라갈 때) / 천장에서 떨어져 바닥을 뚫고 사라짐(내려갈 때)
                var segs = new List<Transform>();
                if (shown)
                    for (int j = 0; j < 6; j++)
                    {
                        float sc = 1f - j * 0.07f;
                        var c = j == 0 ? new Color(0.55f, 0.25f, 0.22f) : new Color(0.62f - j * 0.03f, 0.4f, 0.36f);
                        var go = Gfx.Prim(PrimitiveType.Sphere, root, center + Vector3.down * 5f, new Vector3(s * 0.95f * sc, s * 0.8f * sc, s * 0.95f * sc), c, false, j == 0 ? 0.4f : 0f, "WormSeg");
                        var cl = go.GetComponent<Collider>();
                        if (cl != null) Destroy(cl);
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
                        Art.Vfx("vfx_dust", center, 1f, 2f, root);
                        Shake(0.35f);
                        AudioManager.Sfx(Sounds.WallBreak, 0.7f);
                    }
                    yield return null;
                }
                if (!dug && inRange) foreach (var p in swath) DigWormTile(p, k);
                foreach (var sg in segs) if (sg != null) Destroy(sg.gameObject);
                if (IsOver) break;
            }

            ApplyWallVisibility();
            fogDirty = true;
            minimapDirty = true;
            UpdateFog();
            synDirty = true;
            AddLog($"<color=#ffaa6a>거대 웜이 지나간 자리에 층을 잇는 구멍이 생겼습니다. 떨어지면 층마다 최대 체력 {GenTuning.FallPctPerFloor}% 피해 · 밧줄(특수▶)로 오르내리기 AP {GenTuning.RopeAp}/층</color>");
            CheckVictory();
            yield return new WaitForSeconds(0.3f);
        }

        /// <summary>범위인 층의 한 칸: 그 자리의 모든 것을 부수고, 아래층과 이어지는 층이면 구멍(뚫린 층)으로.</summary>
        void DigWormTile(Vector2Int top, int k)
        {
            var q = Map.OnFloor(top, k);
            foreach (var u in Units.ToArray())
            {
                if (u.Dead || u.Pos != q) continue;
                if (u.Def.Boss) { DealDamage(u, Mathf.Max(1, u.MaxHp * 3 / 10), "거대 웜"); continue; }
                if (u.IsBuilding) u.Depleted = true;   // 망가짐 단계 없이 바로 사라짐
                if (Seen(u) || u.IsPlayer) AddPopup(u, "웜에 삼켜짐!", new Color(1f, 0.45f, 0.3f));
                u.Hp = 0;
                Kill(u);
            }
            if (Map.Traps.Remove(q)) { playerTraps.Remove(q); if (trapObjects.TryGetValue(q, out var tg) && tg != null) Destroy(tg); trapObjects.Remove(q); }
            Map.Items.Remove(q);
            if (Map.Gimmicks.Remove(q) && gimmickObjects.TryGetValue(q, out var gg) && gg != null) Destroy(gg);
            gimmickObjects.Remove(q);

            Map.WormDug.Add(q);   // 굴착 자국 (구멍 · 다져진 바닥)
            if (WormHole(k))
            {
                Map.Set(q, TileType.Pit);
                Map.Voids.Add(q);
            }
            RebuildCellAround(q);
        }

        /// <summary>칸과 그 옆 벽 칸의 외형을 다시 짓는다 (벽 부수기와 같은 방식).</summary>
        void RebuildCellAround(Vector2Int p)
        {
            var list = new List<Vector2Int> { p };
            foreach (var d in Dirs) if (Map.InBounds(p + d) && Map.Get(p + d) != TileType.Floor) list.Add(p + d);
            foreach (var q in list)
            {
                var old = cells[q.x, q.y];
                if (old != null)
                {
                    wallSegs.RemoveAll(sg => sg.Cell == old);
                    old.gameObject.SetActive(false);
                    Destroy(old.gameObject);
                }
                BuildCell(q, null);
                if (Map.Voids.Contains(q)) BuildVoidGlow(q);
                BuildWormDug(q);
            }
        }

        // ── 밧줄 ─────────────────────────────────────────
        /// <summary>
        /// 밧줄로 갈 곳. 아래: 옆의 구멍으로 내려가 맨 아래 착지 칸 · 위: 머리 위가 뚫려 있으면 그 구멍 맨 위층 가장자리.
        /// levels = 오르내리는 층 수 (AP = RopeAp × levels).
        /// </summary>
        Vector2Int? RopeTarget(Unit u, out bool up, out int levels)
        {
            up = false; levels = 0;
            if (u == null || Map == null || !Map.MultiFloor || u.Flying || u.IsBuilding) return null;
            int f = Map.FloorOf(u.Pos);
            // 위로: 머리 위 칸이 구멍
            int k = f + 1;
            while (k < Map.FloorCount && Map.Voids.Contains(Map.OnFloor(u.Pos, k))) { k++; levels++; }
            if (levels > 0)
            {
                var hole = Map.OnFloor(u.Pos, k - 1);
                var spot = FreeSpotNear(hole, 3, false);
                if (spot.HasValue && Map.FloorOf(spot.Value) == k - 1) { up = true; return spot; }
                levels = 0;
            }
            // 아래로: 옆 칸이 구멍
            var v = AdjacentVoid(u);
            if (!v.HasValue) return null;
            var below = v.Value;
            levels = 0;
            while (Map.Voids.Contains(below) && Map.FloorOf(below) > 0) { below = Map.OnFloor(below, Map.FloorOf(below) - 1); levels++; }
            if (levels == 0) return null;
            if (IsFreeTile(below, false)) return below;
            var s2 = FreeSpotNear(below, 3, false);
            return s2.HasValue && Map.FloorOf(s2.Value) == Map.FloorOf(below) ? s2 : null;
        }

        bool CanRope(Unit u, out string why)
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

        string RopeDesc(Unit u)
        {
            var t = RopeTarget(u, out bool up, out int levels);
            if (!t.HasValue) return "밧줄";
            return $"밧줄로 {(up ? "올라가기" : "내려가기")} → {Map.FloorName(Map.FloorOf(t.Value))} ({levels}층) — AP {GenTuning.RopeAp * levels}, 피해 없음";
        }

        public void RopeSelected()
        {
            var u = Selected;
            if (!CanControl || u == null || !u.Controllable) return;
            if (!CanRope(u, out var why)) { AddLog($"{u.Def.Name}: {why}"); return; }
            StartCoroutine(PlayerAction(RopeRoutine(u)));
        }

        IEnumerator RopeRoutine(Unit u)
        {
            var t = RopeTarget(u, out bool up, out int levels);
            if (!t.HasValue) yield break;
            // 밧줄을 거는 구멍 (위층 칸): 내려갈 때는 옆 구멍, 올라갈 때는 머리 위 구멍들 중 맨 위
            Vector2Int? hole = null;
            if (up) { int f0 = Map.FloorOf(u.Pos); hole = Map.OnFloor(u.Pos, f0 + levels); }
            else hole = AdjacentVoid(u);
            if (hole.HasValue) AttachRope(hole.Value);
            u.Ap -= GenTuning.RopeAp * levels;
            u.ActionsThisTurn.Add(up ? "밧줄 오르기" : "밧줄 내리기");
            MarkActed(u);
            CancelOrder(u, OrderKind.Move);
            var s0 = u.transform.localScale;
            var start = u.transform.position;
            // 밧줄을 타고 사라졌다가 다른 층에 나타난다
            for (float x = 0f; x < 1f; x += Time.deltaTime / 0.35f)
            {
                u.transform.position = start + Vector3.up * ((up ? 1.2f : -1.2f) * x);
                u.transform.localScale = s0 * (1f - x * 0.6f);
                yield return null;
            }
            bool follow = u.IsPlayer && Selected == u;
            u.Pos = t.Value;
            var end = GridToWorld(t.Value);
            if (follow) JumpCamera(t.Value);
            for (float x = 0f; x < 1f; x += Time.deltaTime / 0.3f)
            {
                u.transform.position = end + Vector3.up * ((up ? -0.8f : 0.8f) * (1f - x));
                u.transform.localScale = s0 * (0.4f + x * 0.6f);
                yield return null;
            }
            u.transform.position = end;
            u.transform.localScale = s0;
            AddPopup(u, up ? "밧줄 오르기" : "밧줄 내리기", new Color(0.85f, 0.75f, 0.5f));
            AddLog($"{u.Def.Name}: 밧줄로 {Map.FloorName(Map.FloorOf(t.Value))}에 {(up ? "올라갔습니다" : "내려갔습니다")}.");
            if (u.IsPlayer) { fogDirty = true; UpdateFog(); synDirty = true; }
            OnEnterTile(u, t.Value);
        }

        // ── 개발자 ───────────────────────────────────────
        /// <summary>개발자: 웜 예고 (WormWarn턴 뒤 지나감).</summary>
        public void DevWormWarn()
        {
            if (Map == null || !Map.MultiFloor) { AddLog("[개발자] 거대 웜은 다층 던전에서만 나옵니다."); return; }
            if (!PlanWorm(GenTuning.WormWarn - 1)) { AddLog("[개발자] 웜이 지나갈 길을 찾지 못했습니다."); return; }
            AnnounceWorm();
        }

        /// <summary>개발자: 웜이 지금 바로 지나감 (예고 중이면 그 길로).</summary>
        public void DevWormNow()
        {
            if (Map == null || !Map.MultiFloor) { AddLog("[개발자] 거대 웜은 다층 던전에서만 나옵니다."); return; }
            if (!CanControl) return;
            if (!wormPlanned && !PlanWorm(0)) { AddLog("[개발자] 웜이 지나갈 길을 찾지 못했습니다."); return; }
            StartCoroutine(PlayerAction(DevWormRoutine()));
        }

        IEnumerator DevWormRoutine()
        {
            yield return WormStrike();
            wormPlanned = false;
            wormCount++;
            wormNext = Turn + Random.Range(GenTuning.WormMinGap, GenTuning.WormMaxGap + 1);
        }

        // ── 저장 ─────────────────────────────────────────
        void SaveWorm(GameSave s)
        {
            s.wormNext = wormNext; s.wormCount = wormCount; s.wormPlanned = wormPlanned;
            s.wormFloor = wormFloor; s.wormDepth = wormDepth; s.wormUp = wormUp;
            s.wormRange = wormRangeMask; s.wormHole = wormHoleMask;
            s.wormPath = new List<Vector2Int>(wormPath);
        }

        void RestoreWorm(GameSave s)
        {
            ClearWormMarkers();
            wormCount = s.wormCount;
            wormNext = s.wormNext > 0 ? s.wormNext : Turn + Random.Range(GenTuning.WormMinGap, GenTuning.WormMaxGap + 1);
            wormPlanned = s.wormPlanned && s.wormPath != null && s.wormPath.Count > 0;
            wormFloor = Mathf.Clamp(s.wormFloor, 1, Mathf.Max(1, Map.FloorCount - 1));
            wormDepth = Mathf.Clamp(s.wormDepth, 1, wormFloor);
            wormUp = s.wormUp;
            wormRangeMask = s.wormRange; wormHoleMask = s.wormHole;
            if (wormHoleMask == 0) wormPlanned = false;   // 예전 저장: 다음 턴에 다시 정함
            wormPath.Clear();
            if (wormPlanned) { wormPath.AddRange(s.wormPath); BuildWormMarkers(); }
        }
    }
}
