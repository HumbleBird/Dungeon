using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 다층 던전과 던전 기믹 (Docs/MultiFloor.md).
    /// - 층들은 한 격자 안에 넓은 간격을 두고 나란히 놓인다. 카메라는 한 번에 한 층만 보고(층 사이로 스크롤되지 않음),
    ///   다른 층으로 넘어갈 때는 화면이 잠깐 어두워지며 바로 옮겨 간다.
    /// - 계단 / 순간이동 문양: 길찾기에서 옆 칸처럼 1걸음. 그 칸에 서서 특수 행동(AP 1)으로도 쓸 수 있다.
    /// - 뚫린 층: 위층의 구멍으로 뛰어내리거나 밀려 떨어지면 아래층 같은 자리에 착지 (최대 체력 10% 피해).
    /// - 수직 범위 스킬: VerticalRange = 1이면 위아래 층 같은 자리에도 절반 피해.
    /// - 기믹: 화염 분사구 · 무너지는 바닥 · 회복의 샘 · 순간이동 문양.
    /// </summary>
    public partial class GameManager
    {
        // ── 카메라 / 층 보기 ──────────────────────────────
        int viewFloor;
        /// <summary>층 전환 페이드 시작 시각 (GameUI가 화면을 잠깐 어둡게 그린다).</summary>
        public float FloorFadeTime { get; private set; } = -10f;

        public int ViewFloor => Map == null ? 0 : viewFloor;
        public int FloorCount => Map == null ? 1 : Map.FloorCount;
        public string FloorName(int f) => Map == null ? "" : Map.FloorName(f);

        /// <summary>미니맵에 보여 줄 영역 (지금 보고 있는 층).</summary>
        public RectInt MinimapArea => Map == null ? new RectInt(0, 0, 1, 1) : Map.FloorRects[Mathf.Clamp(viewFloor, 0, Map.FloorCount - 1)];

        int FloorAtWorld(Vector3 w) => Map == null ? 0 : Map.NearestFloor(new Vector2(w.x, -w.z));

        /// <summary>층 탭(미니맵 위)을 누름: 그 층에서 아군이 있는 곳(없으면 계단/본진)으로 카메라를 옮긴다.</summary>
        public void ShowFloor(int f)
        {
            if (Map == null || f < 0 || f >= Map.FloorCount || f == viewFloor) return;
            Vector2Int? spot = null;
            if (Selected != null && !Selected.Dead && Map.FloorOf(Selected.Pos) == f) spot = Selected.Pos;
            if (!spot.HasValue)
                foreach (var u in Units)
                    if (u.Controllable && !u.Dead && Map.FloorOf(u.Pos) == f) { spot = u.Pos; break; }
            if (!spot.HasValue)
                foreach (var kv in Map.LinkKinds)
                    if (kv.Value != LinkKind.Teleport && Map.FloorOf(kv.Key) == f && IsExplored(kv.Key)) { spot = kv.Key; break; }
            if (!spot.HasValue)
            {
                var r = Map.FloorRects[f];
                spot = f == Map.FloorOf(Map.Portal) ? Map.Portal : new Vector2Int(r.x + r.width / 2, r.y + r.height / 2);
            }
            JumpCamera(spot.Value);
        }

        /// <summary>카메라를 다른 층으로 즉시 옮긴다 (화면이 잠깐 어두워짐).</summary>
        void JumpCamera(Vector2Int p)
        {
            camTarget = CellCenter(p);
            camPan = null;
            int f = Map.NearestFloor(p);
            if (f != viewFloor)
            {
                viewFloor = f;
                FloorFadeTime = Time.unscaledTime;
                AudioManager.Sfx(Sounds.Click, 0.35f);
                minimapDirty = true;
            }
            ApplyCamera();
        }

        /// <summary>
        /// 매 프레임 카메라 보정: 자동 이동 목표가 다른 층이면 바로 옮기고(간격을 가로질러 미끄러지지 않게),
        /// 사용자가 움직일 때는 지금 층 안에서만 움직인다.
        /// </summary>
        void ClampCameraToFloor()
        {
            if (Map == null || Map.FloorCount <= 1) { viewFloor = 0; return; }
            if (camPan.HasValue)
            {
                int pf = FloorAtWorld(camPan.Value);
                if (pf != FloorAtWorld(camTarget))
                {
                    var target = camPan.Value;
                    camTarget = target;
                    camPan = null;
                    if (pf != viewFloor) { viewFloor = pf; FloorFadeTime = Time.unscaledTime; minimapDirty = true; }
                }
                return;
            }
            int f = FloorAtWorld(camTarget);
            if (f != viewFloor) { viewFloor = f; FloorFadeTime = Time.unscaledTime; minimapDirty = true; }
            var r = Map.FloorRects[viewFloor];
            camTarget.x = Mathf.Clamp(camTarget.x, r.xMin - 1f, r.xMax);
            camTarget.z = Mathf.Clamp(camTarget.z, -r.yMax, -r.yMin + 1f);
        }

        /// <summary>다른 층(지금 보고 있지 않은 층)에서 아군이 싸우는 중이면 그 층 (없으면 -1). 화면 가장자리 알림용.</summary>
        public int OffscreenBattleFloor { get; private set; } = -1;
        public float OffscreenBattleTime { get; private set; } = -10f;

        void NoteBattleAt(Vector2Int p)
        {
            if (Map == null || Map.FloorCount <= 1) return;
            int f = Map.FloorOf(p);
            if (f < 0 || f == viewFloor) return;
            OffscreenBattleFloor = f;
            OffscreenBattleTime = Time.unscaledTime;
            battleSpot = p;
        }

        Vector2Int battleSpot;
        public void GoToOffscreenBattle()
        {
            if (OffscreenBattleFloor < 0) return;
            JumpCamera(battleSpot);
            OffscreenBattleFloor = -1;
        }

        // ── 계단 / 순간이동 / 뛰어내리기 ──────────────────
        /// <summary>유닛이 서 있는 칸의 링크 (계단/문양). 링크 끝이 막혀 있으면 null.</summary>
        Vector2Int? LinkExit(Unit u)
        {
            if (u == null || Map == null || !Map.TryLink(u.Pos, out var q)) return null;
            if (IsFreeTile(q, u.Flying) || (UnitAtLayer(q, u.Flying) == null && Map.IsPassable(q, u.Flying))) return q;
            return null;
        }

        string LinkActionName(Unit u)
        {
            if (u == null || !Map.LinkKinds.TryGetValue(u.Pos, out var k)) return null;
            return k == LinkKind.StairsUp ? "올라가기" : k == LinkKind.StairsDown ? "내려가기" : "순간이동";
        }

        bool CanUseLink(Unit u, out string why)
        {
            why = null;
            if (u == null || !Map.TryLink(u.Pos, out _)) { why = "계단이나 순간이동 문양 위에 서 있어야 합니다"; return false; }
            if (!u.Rolled) { why = "먼저 주사위를 굴리세요"; return false; }
            if (u.Stance != Stance.None) { why = "일반 태세에서만 쓸 수 있습니다"; return false; }
            if (u.Ap < Database.StairsAp) { why = $"AP {Database.StairsAp}이(가) 필요합니다"; return false; }
            if (!LinkExit(u).HasValue) { why = "건너편이 막혀 있습니다"; return false; }
            return true;
        }

        /// <summary>특수 행동: 계단 오르내리기 / 순간이동 (AP 1, 이동 횟수와 별개).</summary>
        public void UseLinkSelected()
        {
            var u = Selected;
            if (!CanControl || u == null || !u.Controllable) return;
            if (!CanUseLink(u, out var why)) { AddLog($"{u.Def.Name}: {why}"); return; }
            StartCoroutine(PlayerAction(UseLinkRoutine(u)));
        }

        IEnumerator UseLinkRoutine(Unit u)
        {
            var q = LinkExit(u);
            if (!q.HasValue) yield break;
            string name = LinkActionName(u);
            u.Ap -= Database.StairsAp;
            u.ActionsThisTurn.Add(name);
            CancelOrder(u, OrderKind.Move);
            yield return MoveAlong(u, new List<Vector2Int> { q.Value });
        }

        /// <summary>뛰어내릴 수 있는 옆 칸의 구멍 (뚫린 층).</summary>
        Vector2Int? AdjacentVoid(Unit u)
        {
            if (u == null || Map == null || Map.Voids.Count == 0 || u.Flying) return null;
            foreach (var d in Dirs)
                if (Map.Voids.Contains(u.Pos + d)) return u.Pos + d;
            return null;
        }

        bool CanJumpDown(Unit u, out string why)
        {
            why = null;
            if (!AdjacentVoid(u).HasValue) { why = "옆에 뚫린 구멍이 없습니다"; return false; }
            if (u.IsBuilding || u.Def.Boss) { why = "뛰어내릴 수 없습니다"; return false; }
            if (!u.Rolled) { why = "먼저 주사위를 굴리세요"; return false; }
            if (u.Stance != Stance.None) { why = "일반 태세에서만 뛰어내릴 수 있습니다"; return false; }
            if (u.Ap < Database.StairsAp) { why = $"AP {Database.StairsAp}이(가) 필요합니다"; return false; }
            return true;
        }

        public void JumpDownSelected()
        {
            var u = Selected;
            if (!CanControl || u == null || !u.Controllable) return;
            if (!CanJumpDown(u, out var why)) { AddLog($"{u.Def.Name}: {why}"); return; }
            StartCoroutine(PlayerAction(JumpDownRoutine(u)));
        }

        IEnumerator JumpDownRoutine(Unit u)
        {
            var v = AdjacentVoid(u);
            if (!v.HasValue) yield break;
            u.Ap -= Database.StairsAp;
            u.ActionsThisTurn.Add("뛰어내리기");
            MarkActed(u);
            CancelOrder(u, OrderKind.Move);
            u.FaceTowards(GridToWorld(v.Value));
            // 구멍 위로 한 걸음 → 떨어짐
            var from = u.transform.position;
            var to = GridToWorld(v.Value);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.2f)
            {
                u.transform.position = Vector3.Lerp(from, to, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 0.35f;
                yield return null;
            }
            u.Pos = v.Value;
            yield return FallThroughVoid(u, true);
        }

        /// <summary>
        /// 뚫린 층으로 떨어짐: 아래층 같은 자리(막혀 있으면 가장 가까운 빈 칸)에 착지, 최대 체력 10% 피해.
        /// 아래층이 없으면(그냥 낭떠러지) false.
        /// </summary>
        IEnumerator FallThroughVoid(Unit u, bool voluntary)
        {
            int f = Map.FloorOf(u.Pos);
            if (!Map.Voids.Contains(u.Pos) || f <= 0) yield break;
            if (!voluntary) yield return new WaitForSeconds(0.2f);   // 밀려나는 동작이 끝난 뒤
            if (u == null || u.Dead) yield break;
            // 아래층 같은 자리도 뚫려 있으면 (거대 웜 구멍) 더 아래로 계속 떨어진 층 수만큼 피해
            int fell = 1;
            var below = Map.OnFloor(u.Pos, f - 1);
            while (Map.Voids.Contains(below) && Map.FloorOf(below) > 0) { below = Map.OnFloor(below, Map.FloorOf(below) - 1); fell++; }
            Vector2Int land = below;
            if (!IsFreeTile(below, false) || UnitAtLayer(below, false) != null)
            {
                var s = FreeSpotNear(below, 4, false);
                if (!s.HasValue) { u.Hp = 0; Kill(u); yield break; }
                land = s.Value;
            }
            // 아래로 사라졌다가 아래층에 떨어진다
            var start = u.transform.position;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.25f)
            {
                u.transform.position = start + Vector3.down * (t * t * 1.6f);
                yield return null;
            }
            bool follow = u.IsPlayer && (Selected == u || Map.FloorOf(CameraTile) == f);
            u.Pos = land;
            u.transform.position = GridToWorld(land) + Vector3.up * 1.4f;
            if (follow) JumpCamera(land);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.18f)
            {
                u.transform.position = GridToWorld(land) + Vector3.up * (1.4f * (1f - t * t));
                yield return null;
            }
            u.transform.position = GridToWorld(land);
            Shake(0.2f);
            Art.Vfx("vfx_dust", GridToWorld(land), 0.45f, 1.5f, root);
            AudioManager.Sfx(Sounds.WallBreak, 0.45f);
            int dmg = Mathf.Max(1, Mathf.RoundToInt(u.MaxHp * GenTuning.FallPctPerFloor * fell / 100f));
            if (Seen(u)) AddPopup(u, voluntary ? (fell > 1 ? $"착지! ({fell}층)" : "착지!") : (fell > 1 ? $"추락! ({fell}층)" : "추락!"), new Color(0.85f, 0.85f, 0.9f));
            AddLog($"{u.Def.Name}이(가) {Map.FloorName(f)}에서 {Map.FloorName(Map.FloorOf(land))}(으)로 떨어졌습니다! ({fell}층 · 피해 {dmg})");
            DealDamage(u, dmg, "추락");
            if (u.IsPlayer) { fogDirty = true; UpdateFog(); synDirty = true; }
            if (!u.Dead) OnEnterTile(u, land);
        }

        /// <summary>밀치기/끌어당기기로 구멍 위에 놓인 지상 유닛: 뚫린 층이면 아래층으로, 아니면 추락사 (true = 처리함).</summary>
        bool TryVoidFall(Unit u)
        {
            if (u.Flying || !Map.Voids.Contains(u.Pos)) return false;
            StartCoroutine(FallThroughVoid(u, false));
            return true;
        }

        // ── 수직 범위 스킬 ────────────────────────────────
        /// <summary>VerticalRange 스킬: 위아래 층 같은 자리의 유닛에게 절반 피해 (해로운 효과만).</summary>
        void VerticalSplash(AbilityDef ab, Unit caster, Team team, List<Vector2Int> tiles)
        {
            if (ab.VerticalRange <= 0 || Map.FloorCount <= 1 || tiles == null || tiles.Count == 0) return;
            int dmg = 0;
            foreach (var e in ab.Effects)
                if (e.Kind == EffectKind.Damage) dmg += e.Amount + (e.AddAtk && caster != null ? EffectiveAtk(caster) : 0);
            if (dmg <= 0) return;
            dmg = Mathf.Max(1, dmg / 2);
            int f0 = Map.FloorOf(tiles[0]);
            if (f0 < 0) return;
            var hit = new HashSet<Unit>();
            for (int df = -ab.VerticalRange; df <= ab.VerticalRange; df++)
            {
                int f = f0 + df;
                if (df == 0 || f < 0 || f >= Map.FloorCount) continue;
                foreach (var t in tiles)
                {
                    var q = Map.OnFloor(t, f);
                    if (!Map.IsWalkable(q)) continue;
                    if (IsVisible(q)) Art.Vfx("vfx_dust", GridToWorld(q), 0.3f, 1.2f, root);
                    foreach (var u in UnitsAt(q))
                    {
                        if (u.Dead || u == caster || !hit.Add(u) || u.IsNpc) continue;
                        if (u.Team == team && !FriendlyFire(ab, team)) continue;
                        if (Seen(u)) AddPopup(u, df > 0 ? "▼ 아래층 여파" : "▲ 위층 여파", new Color(1f, 0.7f, 0.4f));
                        DealDamage(u, dmg, ab.Name + " (다른 층)");
                    }
                }
            }
            if (hit.Count > 0) AddLog($"<color=#ffb070>{ab.Name}의 여파가 다른 층까지 닿았습니다! ({hit.Count}명, 피해 {dmg})</color>");
        }

        // ── 시야: 계단 반대편 ─────────────────────────────
        /// <summary>계단/문양의 한쪽 끝이 보이면 반대편 칸과 그 주변은 '탐험함'이 된다 (클릭해서 길을 잡을 수 있게).</summary>
        void RevealLinkEnds()
        {
            if (Map == null || Map.Links.Count == 0) return;
            foreach (var kv in Map.Links)
            {
                if (!IsVisible(kv.Key)) continue;
                if (Map.IsTeleport(kv.Key)) continue;   // 순간이동 문양은 반대편을 미리 보여주지 않는다 (직접 가 봐야 앎)
                var o = kv.Value;
                for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    var q = o + new Vector2Int(dx, dy);
                    if (!Map.InBounds(q) || fog[q.x, q.y] != FogUnknown) continue;
                    fog[q.x, q.y] = FogExplored;
                    MarkFogCellDirty(q);
                }
            }
        }

        // ── 기믹 ──────────────────────────────────────────
        readonly Dictionary<Vector2Int, GameObject> gimmickObjects = new Dictionary<Vector2Int, GameObject>();
        readonly Dictionary<Vector2Int, Light> gimmickLights = new Dictionary<Vector2Int, Light>();

        /// <summary>불 함정(분사구) 단계: 0 잠잠, 1 달아오름(다음 턴 분출), 2 분출.</summary>
        public int VentStage(Vector2Int p) => Map != null && Map.GimmickState.TryGetValue(p, out int ph) ? (Turn + ph) % 3 : 0;

        /// <summary>적이 웬만하면 피해 다니는 칸 (함정처럼): 화염 분사구.</summary>
        bool AvoidTile(Vector2Int p) => Map.Gimmicks.TryGetValue(p, out var g) && g == GimmickType.FireVent;

        void BuildBoardExtras()
        {
            gimmickObjects.Clear();
            gimmickLights.Clear();
            foreach (var kv in Map.LinkKinds) BuildLinkVisual(kv.Key, kv.Value);
            foreach (var kv in Map.Gimmicks) BuildGimmick(kv.Key, kv.Value);
            foreach (var v in Map.Voids) BuildVoidGlow(v);
            BuildWormExtras();   // 거대 웜 굴착 자국 · 밧줄
            BuildLightExtras();  // 본진 제단 횃불 · 벽에 건 횃불
        }

        Transform CellOf(Vector2Int p) => cells != null && Map.InBounds(p) ? cells[p.x, p.y] : null;

        void BuildLinkVisual(Vector2Int p, LinkKind kind)
        {
            var cell = CellOf(p);
            if (cell == null) return;
            var holder = new GameObject("Link_" + kind).transform;
            holder.SetParent(cell, false);
            holder.position = GridToWorld(p);
            if (kind == LinkKind.Teleport)
            {
                var col = new Color(0.65f, 0.4f, 1f);
                // 순간이동 문양: 원형 받침대 모델 위에 빛나는 문양 · 수정 (받침대 모델은 바닥과 색이 비슷하고 얇아서 문양 없이는 안 보임)
                var plinth = Art.SpawnModel("m_portal", holder, 0.25f, 0.9f, new Color(0.85f, 0.75f, 1f));
                float top = plinth != null && Art.TryBounds(plinth, out var pb) ? pb.max.y - holder.position.y : 0f;
                var ring = Gfx.Prim(PrimitiveType.Cylinder, holder, new Vector3(0, top + 0.02f, 0), new Vector3(0.7f, 0.01f, 0.7f), col, false, 1.6f, "Rune");
                ring.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                Gfx.Prim(PrimitiveType.Cylinder, holder, new Vector3(0, top + 0.03f, 0), new Vector3(0.46f, 0.012f, 0.46f), new Color(0.12f, 0.06f, 0.2f), false, 0f, "RuneIn");
                for (int i = 0; i < 4; i++)
                {
                    float a = i * 90f * Mathf.Deg2Rad + 0.4f;
                    Gfx.Prim(PrimitiveType.Cube, holder, new Vector3(Mathf.Cos(a) * 0.3f, top + 0.12f, Mathf.Sin(a) * 0.3f), new Vector3(0.06f, 0.22f, 0.06f), col, false, 2f, "Shard");
                }
                Gfx.PointLight(holder, new Vector3(0, 0.6f, 0), col, 2.4f, 1.8f);
                Art.Vfx("vfx_arcane", holder.position + Vector3.up * 0.2f, 0.12f, 0f, holder);
            }
            else
            {
                // 계단: 올라가는 쪽은 돌계단, 내려가는 쪽은 아래로 파인 계단 (빛 기둥으로 멀리서도 보이게)
                bool up = kind == LinkKind.StairsUp;
                var stone = new Color(0.42f, 0.38f, 0.34f);
                // 올라가는 계단: 돌계단 모델 (없으면 도형 계단)
                var stairs = up ? Art.SpawnModel("m_stairs", holder, 0.75f, 0.95f, Color.white) : null;
                bool model = stairs != null;
                if (model) FixStairsModel(stairs, stone);
                for (int i = 0; i < 4 && !model; i++)
                {
                    float h = up ? 0.12f + i * 0.14f : 0.1f;
                    float z = -0.36f + i * 0.22f;
                    var step = Gfx.Prim(PrimitiveType.Cube, holder, new Vector3(0, up ? h / 2f : -0.05f - i * 0.12f, z),
                        new Vector3(0.8f, up ? h : 0.1f, 0.22f), up ? stone : stone * (0.8f - i * 0.12f), false, 0f, "Step");
                    step.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                if (!up)
                    Gfx.Prim(PrimitiveType.Cube, holder, new Vector3(0, -0.5f, 0.1f), new Vector3(0.85f, 0.05f, 0.85f), new Color(0.01f, 0.01f, 0.015f), false, 0f, "Hole");
                var col = up ? new Color(0.55f, 0.85f, 1f) : new Color(1f, 0.8f, 0.45f);
                var beam = Gfx.Prim(PrimitiveType.Cylinder, holder, new Vector3(0, 0.9f, 0), new Vector3(0.12f, 0.9f, 0.12f), col, false, 1.8f, "Beam");
                beam.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                Gfx.PointLight(holder, new Vector3(0, 1f, 0), col, 3f, 1.6f);
            }
            gimmickObjects[p] = holder.gameObject;
        }

        /// <summary>
        /// 돌계단 모델(glTF)은 누운 채로 들어와 X -90도로 세운다. 계단 뒤(가장 높은 쪽)는 면이 없어 뚫려 보이므로
        /// 계단 모델과 같은 머티리얼(텍스처)의 얇은 판으로 막는다.
        /// </summary>
        static void FixStairsModel(GameObject stairs, Color stone)
        {
            foreach (Transform c in stairs.transform) c.localRotation = Quaternion.Euler(-90f, 0f, 0f) * c.localRotation;
            Art.Fit(stairs, 0.75f, 0.95f);
            if (!Art.TryBounds(stairs, out var b)) return;
            var holder = stairs.transform.parent;
            var lb = new Bounds(holder.InverseTransformPoint(b.center), b.size);   // holder는 회전 없음
            const float t = 0.03f;
            float h = lb.size.y * 0.93f;   // 맨 위 디딤판 높이까지 (난간 끝은 그대로)
            var back = Gfx.Prim(PrimitiveType.Cube, holder, new Vector3(lb.center.x, lb.min.y + h / 2f, lb.max.z - t / 2f),
                new Vector3(lb.size.x * 0.98f, h, t), stone * 0.7f, false, 0f, "StairBack");
            var src = stairs.GetComponentInChildren<Renderer>();
            if (src != null && src.sharedMaterial != null) back.GetComponent<Renderer>().sharedMaterial = src.sharedMaterial;
        }

        void BuildVoidGlow(Vector2Int p)
        {
            var cell = CellOf(p);
            if (cell == null) return;
            // 뚫린 층: 구멍 아래로 아래층의 희미한 빛이 보인다
            var g = Gfx.Prim(PrimitiveType.Cube, cell, new Vector3(0, -0.55f, 0), new Vector3(0.9f, 0.02f, 0.9f), new Color(0.25f, 0.2f, 0.12f), false, 0.6f, "VoidGlow");
            g.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void BuildGimmick(Vector2Int p, GimmickType type)
        {
            var cell = CellOf(p);
            if (cell == null) return;
            if (gimmickObjects.TryGetValue(p, out var old) && old != null) Destroy(old);
            var holder = new GameObject("Gimmick_" + type).transform;
            holder.SetParent(cell, false);
            holder.position = GridToWorld(p);
            switch (type)
            {
                case GimmickType.FireVent:
                {
                    // 불 함정: VARCO 판 (두께 0.3 → 바닥 위로 0.05만), 없으면 격자
                    if (Art.SpawnModel("m_fire_trap", holder, 0f, 0.92f, Color.white) is GameObject fp)
                    {
                        Art.FitKeepRoot(fp, "m_fire_trap", 0f, 0.92f);
                        SinkTo(fp, holder, 0.05f);
                    }
                    else
                    {
                        Gfx.Prim(PrimitiveType.Cube, holder, new Vector3(0, 0.015f, 0), new Vector3(0.78f, 0.03f, 0.78f), new Color(0.12f, 0.1f, 0.09f), false, 0f, "Grate");
                        for (int i = -1; i <= 1; i++)
                            Gfx.Prim(PrimitiveType.Cube, holder, new Vector3(i * 0.22f, 0.035f, 0), new Vector3(0.06f, 0.02f, 0.66f), new Color(0.3f, 0.26f, 0.22f), false, 0f, "Bar");
                        var core = Gfx.Prim(PrimitiveType.Cube, holder, new Vector3(0, 0.02f, 0), new Vector3(0.6f, 0.01f, 0.6f), new Color(1f, 0.35f, 0.08f), false, 1.5f, "Core");
                        core.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    }
                    gimmickLights[p] = Gfx.PointLight(holder, new Vector3(0, 0.45f, 0), new Color(1f, 0.45f, 0.15f), 1.2f, 1.2f);
                    break;
                }
                case GimmickType.Crumble:
                {
                    bool cracked = Map.GimmickState.TryGetValue(p, out int st) && st > 0;
                    // 금 간 바닥: 갈라진 틈 (금이 가면 더 많아짐)
                    int n = cracked ? 5 : 2;
                    for (int i = 0; i < n; i++)
                    {
                        float a = (i * 67f + p.x * 13 + p.y * 7) % 180f;
                        var c = Gfx.Prim(PrimitiveType.Cube, holder, new Vector3(Mathf.Sin(i * 2.1f) * 0.18f, 0.012f, Mathf.Cos(i * 1.7f) * 0.18f),
                            new Vector3(0.5f - i * 0.05f, 0.01f, 0.035f), new Color(0.05f, 0.04f, 0.04f), false, 0f, "Crack");
                        c.transform.localRotation = Quaternion.Euler(0f, a, 0f);
                        c.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    }
                    if (cracked) gimmickLights[p] = Gfx.PointLight(holder, new Vector3(0, 0.3f, 0), new Color(1f, 0.55f, 0.3f), 0.8f, 0.7f);
                    break;
                }
                case GimmickType.Fountain:
                {
                    bool dry = Map.GimmickState.TryGetValue(p, out int st) && st > 0;
                    var stone = new Color(0.5f, 0.5f, 0.55f);
                    Gfx.Prim(PrimitiveType.Cylinder, holder, new Vector3(0, 0.1f, 0), new Vector3(0.8f, 0.1f, 0.8f), stone, false, 0f, "Basin");
                    Gfx.Prim(PrimitiveType.Cylinder, holder, new Vector3(0, 0.3f, 0), new Vector3(0.18f, 0.2f, 0.18f), stone, false, 0f, "Pillar");
                    var water = dry ? new Color(0.2f, 0.2f, 0.22f) : new Color(0.35f, 0.75f, 1f);
                    var w = Gfx.Prim(PrimitiveType.Cylinder, holder, new Vector3(0, 0.205f, 0), new Vector3(0.68f, 0.01f, 0.68f), water, false, dry ? 0f : 1.4f, "Water");
                    w.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    if (!dry)
                    {
                        gimmickLights[p] = Gfx.PointLight(holder, new Vector3(0, 0.8f, 0), new Color(0.45f, 0.8f, 1f), 2.4f, 1.8f);
                        Art.Vfx("vfx_heal", holder.position + Vector3.up * 0.4f, 0.1f, 0f, holder);
                    }
                    break;
                }
            }
            gimmickObjects[p] = holder.gameObject;
        }

        /// <summary>화염 분사구 빛: 달아오르면 깜빡이며 밝아짐.</summary>
        void UpdateGimmickVisuals()
        {
            if (Map == null || Map.Gimmicks.Count == 0) return;
            foreach (var kv in gimmickLights)
            {
                if (kv.Value == null || !Map.Gimmicks.TryGetValue(kv.Key, out var g) || g != GimmickType.FireVent) continue;
                int st = VentStage(kv.Key);
                float pulse = st == 1 ? 2.2f + 1.4f * Mathf.Sin(Time.time * 9f) : st == 2 ? 4f : 0.6f;
                kv.Value.intensity = pulse;
            }
        }

        /// <summary>플레이어 턴 시작: 화염 분사구 분출, 샘 회복.</summary>
        IEnumerator TickGimmicks()
        {
            if (Map == null || Map.Gimmicks.Count == 0) yield break;
            bool anySeen = false;
            foreach (var kv in new List<KeyValuePair<Vector2Int, GimmickType>>(Map.Gimmicks))
            {
                var p = kv.Key;
                if (kv.Value == GimmickType.Fountain && Map.GimmickState.TryGetValue(p, out int dry) && dry > 0)
                {
                    Map.GimmickState[p] = dry - 1;
                    if (dry - 1 == 0) { BuildGimmick(p, GimmickType.Fountain); ApplyFogTo(p); }
                    continue;
                }
                if (kv.Value != GimmickType.FireVent) continue;
                int st = VentStage(p);
                if (st != 2) continue;
                bool seen = IsVisible(p);
                if (seen)
                {
                    anySeen = true;
                    Art.Vfx("vfx_fire_small", GridToWorld(p) + Vector3.up * 0.1f, 0.5f, 1.2f, root);
                    if (Art.Vfx("vfx_flames", GridToWorld(p), 0.35f, 1.4f, root) == null)
                        Art.Vfx("vfx_fireball", GridToWorld(p) + Vector3.up * 0.3f, 0.35f, 1.2f, root);
                }
                foreach (var u in UnitsAt(p))
                {
                    if (u.Dead || u.IsBuilding || u.IsNpc) continue;
                    if (u.Flying) continue;   // 공중 유닛은 불길 위로
                    AddLog($"<color=#ff8a4a>불 함정이 {u.Def.Name}을(를) 덮쳤습니다!</color>");
                    DealDamage(u, Database.VentDamage, "불 함정", GridToWorld(p) + Vector3.down);
                    if (!u.Dead) u.Statuses.Add(new Status { Kind = StatusKind.Dot, Amount = 1, Turns = 2, Label = "화상" });
                    if (IsOver) yield break;
                }
            }
            if (anySeen) { AudioManager.Sfx(Sounds.WallBreak, 0.35f); yield return new WaitForSeconds(0.25f); }
        }

        void ApplyFogTo(Vector2Int p) { if (fogApplied != null && Map.InBounds(p)) { fogApplied[p.x, p.y] = 255; fogDirty = true; } }

        /// <summary>칸에 들어섬: 회복의 샘, 무너지는 바닥(금 감).</summary>
        void GimmickEnter(Unit u, Vector2Int p)
        {
            if (!Map.Gimmicks.TryGetValue(p, out var g)) return;
            if (g == GimmickType.Fountain)
            {
                if (!u.IsPlayer || u.IsBuilding || (Map.GimmickState.TryGetValue(p, out int dry) && dry > 0)) return;
                int cured = u.Statuses.RemoveAll(s => s.Kind == StatusKind.Dot);
                HealUnit(u, Database.FountainHeal);
                if (u.MaxMp > 0) u.Mp = Mathf.Min(u.MaxMp, u.Mp + 2);
                Map.GimmickState[p] = Database.FountainCooldown;
                BuildGimmick(p, GimmickType.Fountain);
                ApplyFogTo(p);
                Art.Vfx("vfx_heal", GridToWorld(p), 0.45f, 1.5f, root);
                AudioManager.Sfx(Sounds.ChestOpen, 0.5f);
                AddPopup(u, cured > 0 ? "회복의 샘! 정화" : "회복의 샘!", new Color(0.5f, 0.9f, 1f));
                AddLog($"{u.Def.Name}: 회복의 샘 — 체력 {Database.FountainHeal} 회복{(u.MaxMp > 0 ? " · MP 2" : "")}{(cured > 0 ? " · 지속 피해 해제" : "")} ({Database.FountainCooldown}턴 뒤 다시 차오름)");
                return;
            }
            if (g == GimmickType.Crumble && !u.Flying)
            {
                if (Map.GimmickState.TryGetValue(p, out int st) && st > 0) return;
                Map.GimmickState[p] = 1;
                BuildGimmick(p, GimmickType.Crumble);
                ApplyFogTo(p);
                if (Seen(u)) AddPopup(u, "쩌억...", new Color(0.9f, 0.75f, 0.55f));
                if (u.IsPlayer) AddLog($"<color=#e0c090>{u.Def.Name} 발밑의 바닥에 금이 갔습니다! 떠나면 무너집니다.</color>");
            }
        }

        /// <summary>칸을 떠남: 금 간 바닥이 무너져 낭떠러지가 된다.</summary>
        void GimmickLeave(Unit u, Vector2Int p)
        {
            if (u.Flying || !Map.Gimmicks.TryGetValue(p, out var g) || g != GimmickType.Crumble) return;
            if (!Map.GimmickState.TryGetValue(p, out int st) || st <= 0) return;
            if (UnitAtLayer(p, false) != null) return;   // 아직 누가 서 있음
            Map.Gimmicks.Remove(p);
            Map.GimmickState.Remove(p);
            if (gimmickObjects.TryGetValue(p, out var go) && go != null) Destroy(go);
            gimmickObjects.Remove(p);
            gimmickLights.Remove(p);
            Map.Set(p, TileType.Pit);
            if (Map.FloorOf(p) > 0 && Map.IsGround(Map.OnFloor(p, Map.FloorOf(p) - 1))) Map.Voids.Add(p);
            // 칸 외형 다시 짓기
            var old = cells[p.x, p.y];
            if (old != null) { old.gameObject.SetActive(false); Destroy(old.gameObject); }
            BuildCell(p, null);
            if (Map.Voids.Contains(p)) BuildVoidGlow(p);
            foreach (var d in Dirs)
            {
                var q = p + d;
                if (Map.Get(q) != TileType.Wall || !Map.InBounds(q)) continue;
                var oc = cells[q.x, q.y];
                if (oc != null) { wallSegs.RemoveAll(sg => sg.Cell == oc); oc.gameObject.SetActive(false); Destroy(oc.gameObject); }
                BuildCell(q, null);
            }
            RefreshStructureAround(p);
            ApplyWallVisibility();
            minimapDirty = true;
            fogDirty = true;
            if (IsVisible(p))
            {
                Art.Vfx("vfx_dust", GridToWorld(p), 0.5f, 1.5f, root);
                AudioManager.Sfx(Sounds.WallBreak, 0.5f);
                StartCoroutine(Debris(GridToWorld(p)));
                Shake(0.15f);
            }
            AddLog("<color=#e0c090>금 간 바닥이 무너져 내렸습니다!</color>");
            // 무너진 칸 위에 아이템/함정이 있었다면 떨어짐
            Map.Traps.Remove(p);
            if (Map.Items.Remove(p)) RemoveBoardObject(p);
        }

        /// <summary>마우스 설명용 칸 정보 (계단/문양/기믹).</summary>
        string GimmickTileInfo(Vector2Int p)
        {
            if (Map == null) return null;
            if (Map.LinkKinds.TryGetValue(p, out var lk))
            {
                Map.TryLink(p, out var o);
                if (lk == LinkKind.Teleport) return "순간이동 문양 — 밟고 한 걸음 더 가면(또는 특수 행동, AP 1) 짝이 되는 먼 방의 문양으로 이동. 적도 씁니다";
                return $"{(lk == LinkKind.StairsUp ? "올라가는" : "내려가는")} 계단 → {Map.FloorName(Map.FloorOf(o))} — 경로에 넣으면 1걸음, 서서 특수 행동(AP 1)으로도 오르내림";
            }
            if (Map.Voids.Contains(p)) return $"뚫린 층 — 아래층({Map.FloorName(Map.FloorOf(p) - 1)})이 내려다보입니다. 옆에서 뛰어내리기(AP 1, 층마다 최대 체력 {GenTuning.FallPctPerFloor}% 피해) / 밀려 떨어지면 아래층으로 · 밧줄로 오르내리기(AP {GenTuning.RopeAp})";
            if (!Map.Gimmicks.TryGetValue(p, out var g)) return null;
            switch (g)
            {
                case GimmickType.FireVent:
                {
                    int st = VentStage(p);
                    string when = st == 1 ? "<color=#ff7a4a>다음 턴에 분출!</color>" : st == 2 ? "<color=#ff9a6a>방금 분출함</color>" : "2턴 뒤 분출";
                    return $"<color=#ffa04a>불 함정</color> — 3턴마다 불길이 솟아 그 위의 지상 유닛에게 피해 {Database.VentDamage} + 화상. {when}";
                }
                case GimmickType.Crumble:
                    return Map.GimmickState.TryGetValue(p, out int cs) && cs > 0 ? "금 간 바닥 — 위에 선 유닛이 떠나면 무너져 낭떠러지가 됩니다" : "낡은 바닥 — 밟으면 금이 가고, 금 간 바닥은 떠나면 무너집니다";
                case GimmickType.Fountain:
                    return Map.GimmickState.TryGetValue(p, out int ds) && ds > 0 ? $"마른 샘 — {ds}턴 뒤 다시 차오름" : $"회복의 샘 — 아군이 밟으면 체력 {Database.FountainHeal} 회복 + 지속 피해 해제 (쓰면 {Database.FountainCooldown}턴 동안 마름)";
            }
            return null;
        }
    }
}
