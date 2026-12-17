using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// - 실루엣: 시야 밖에서 보스/추적자가 벽을 부수면, 부순 자리와 그 적의 실루엣이 보인다.
    /// - 설치 미리보기: 유닛/건물 카드를 고르면 놓을 자리에 반투명 실루엣 (R로 90° 회전, 놓을 때 그 방향).
    /// - 아군 덫: 도적의 '덫 설치'. 적만 발동하고, 적은 덫을 피하지 않는다.
    /// - 상자 밀기: 옆 칸 상자를 반대편으로 민다. 힘센 유닛 AP 1, 보통 2, 성직자·궁수·마법사 계열은 불가.
    /// - 개발자: 화면 안 적 처치, 클릭한 곳에 유닛 소환.
    /// </summary>
    public class InteractSystem
    {
        readonly GameManager gm;
        public InteractSystem(GameManager gm) { this.gm = gm; }

        // ── 실루엣 공용 ───────────────────────────────────
        internal static Material silEnemyMat, silOkMat, silBuildMat, silBadMat, silWallMat;

        internal static Material SilMat(ref Material m, Color c)
        {
            if (m == null) m = Gfx.TransparentMat(c);
            return m;
        }

        /// <summary>모델 사본을 한 가지 반투명 색으로 칠한 실루엣으로 만든다.</summary>
        internal GameObject MakeSilhouette(Transform source, Material mat)
        {
            var g = UnityEngine.Object.Instantiate(source.gameObject, gm.root);
            g.name = "Silhouette";
            foreach (var mb in g.GetComponentsInChildren<MonoBehaviour>(true)) mb.enabled = false;
            foreach (var l in g.GetComponentsInChildren<Light>(true)) l.enabled = false;
            foreach (var a in g.GetComponentsInChildren<Animator>(true)) a.enabled = false;   // 복사한 순간의 자세로 고정
            foreach (var c in g.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.Destroy(c);
            foreach (var ps in g.GetComponentsInChildren<ParticleSystem>(true)) ps.gameObject.SetActive(false);
            SetSilhouetteMat(g, mat);
            return g;
        }

        internal static void SetSilhouetteMat(GameObject g, Material mat)
        {
            foreach (var r in g.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                r.enabled = true;
                var mats = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                r.sharedMaterials = mats;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }
        internal readonly Dictionary<Unit, Silhouette> silhouettes = new Dictionary<Unit, Silhouette>();
        internal readonly List<WallMark> wallMarks = new List<WallMark>();

        /// <summary>적의 실루엣을 다음 플레이어 턴이 끝날 때까지 보여 준다 (시야 밖일 때만 보임).</summary>
        internal void MarkSilhouette(Unit u)
        {
            if (u == null || u.Dead || u.IsPlayer) return;
            if (!silhouettes.TryGetValue(u, out var s))
            {
                s = new Silhouette { Go = MakeSilhouette(u.Visual, SilMat(ref silEnemyMat, new Color(0.55f, 0.15f, 0.75f, 0.5f))) };
                silhouettes[u] = s;
            }
            s.Until = gm.Turn + 1;
        }

        /// <summary>시야 밖에서 벽이 부서짐: 그 칸을 '본 적 있음'으로 바꾸고 표시를 남긴다.</summary>
        internal void MarkBrokenWall(Vector2Int p, Unit owner = null)
        {
            if (gm.FogSystem.fog == null || gm.FogSystem.IsVisible(p)) return;
            if (GenTuning.TrailLen <= 0) return;
            bool revealed = gm.FogSystem.fog[p.x, p.y] == FogSystem.FogUnknown;
            if (revealed) { gm.FogSystem.fog[p.x, p.y] = FogSystem.FogExplored; gm.FogSystem.MarkFogCellDirty(p); }
            var m = Gfx.Prim(PrimitiveType.Cube, gm.root, GameManager.GridToWorld(p) + Vector3.up * 0.05f, new Vector3(0.9f, 0.04f, 0.9f),
                Color.white, false, 0f, "BrokenWallMark");
            m.GetComponent<Renderer>().sharedMaterial = SilMat(ref silWallMat, new Color(1f, 0.35f, 0.2f, 0.45f));
            m.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var c = m.GetComponent<Collider>();
            if (c != null) UnityEngine.Object.Destroy(c);
            wallMarks.Add(new WallMark { Go = m, Until = gm.Turn + 1, Pos = p, Revealed = revealed, Owner = owner });
            // 같은 개체가 남긴 흔적은 최근 TrailLen칸까지만
            int mine = 0;
            for (int i = wallMarks.Count - 1; i >= 0; i--)
            {
                if (wallMarks[i].Owner != owner) continue;
                if (++mine > GenTuning.TrailLen) { DropWallMark(wallMarks[i]); wallMarks.RemoveAt(i); }
            }
            gm.FogSystem.minimapDirty = true;
        }

        /// <summary>흔적 하나를 지운다. 그 표시 때문에 드러났던 칸은 (지금 안 보이면) 다시 미탐험으로.</summary>
        internal void DropWallMark(WallMark w)
        {
            if (w.Go != null) UnityEngine.Object.Destroy(w.Go);
            if (w.Revealed && gm.FogSystem.fog != null && gm.Map.InBounds(w.Pos) && gm.FogSystem.fog[w.Pos.x, w.Pos.y] == FogSystem.FogExplored && !gm.FogSystem.IsVisible(w.Pos))
            {
                gm.FogSystem.fog[w.Pos.x, w.Pos.y] = FogSystem.FogUnknown;
                gm.FogSystem.MarkFogCellDirty(w.Pos);
                gm.FogSystem.minimapDirty = true;
            }
        }

        internal void UpdateSilhouettes()
        {
            gm.WormSystem.UpdateWormMarkers();
            if (silhouettes.Count > 0)
            {
                List<Unit> drop = null;
                foreach (var kv in silhouettes)
                {
                    var u = kv.Key;
                    var s = kv.Value;
                    if (u == null || u.Dead || gm.Turn > s.Until || s.Go == null)
                    {
                        (drop ??= new List<Unit>()).Add(u);
                        continue;
                    }
                    bool show = !gm.FogSystem.SeenNow(u);
                    if (s.Go.activeSelf != show) s.Go.SetActive(show);
                    if (show)
                    {
                        s.Go.transform.position = u.Visual.position;
                        s.Go.transform.rotation = u.Visual.rotation;
                        float pulse = 0.4f + 0.15f * Mathf.Sin(Time.time * 4f);
                        silEnemyMat.color = new Color(0.55f, 0.15f, 0.75f, pulse);
                    }
                }
                if (drop != null)
                    foreach (var u in drop)
                    {
                        if (silhouettes.TryGetValue(u, out var s) && s.Go != null) UnityEngine.Object.Destroy(s.Go);
                        silhouettes.Remove(u);
                    }
            }
            for (int i = wallMarks.Count - 1; i >= 0; i--)
                if (wallMarks[i].Go == null || gm.Turn > wallMarks[i].Until)
                {
                    if (wallMarks[i].Go != null) UnityEngine.Object.Destroy(wallMarks[i].Go);
                    wallMarks.RemoveAt(i);
                }
        }

        internal void ClearSilhouettes()
        {
            foreach (var s in silhouettes.Values) if (s.Go != null) UnityEngine.Object.Destroy(s.Go);
            silhouettes.Clear();
            foreach (var w in wallMarks) if (w.Go != null) UnityEngine.Object.Destroy(w.Go);
            wallMarks.Clear();
            ClearPreview();
        }

        // ── 설치 미리보기 ─────────────────────────────────
        internal GameObject previewGo;
        internal UnitDef previewDef;
        internal float placeYaw;
        internal bool previewOk;

        public float PlaceYaw => placeYaw;

        public void RotatePlacement()
        {
            placeYaw = Mathf.Repeat(placeYaw + 90f, 360f);
            AudioManager.Sfx(Sounds.Click, 0.4f);
        }

        internal void ClearPreview()
        {
            if (previewGo != null) UnityEngine.Object.Destroy(previewGo);
            previewGo = null;
            previewDef = null;
        }

        /// <summary>카드 대상 칸 위에 놓일 유닛/건물의 실루엣 (가능: 파랑/주황, 불가: 빨강).</summary>
        internal void UpdatePlacementPreview()
        {
            var card = gm.CanControl ? gm.CardSystem.SelectedCardDef : null;
            UnitDef def = null;
            if (card != null && (card.Type == CardType.Unit || card.Type == CardType.Building)) def = Database.Unit(card.Ref);
            if (def == null || !gm.InputController.hoverTile.HasValue) { if (previewGo != null) previewGo.SetActive(false); if (def == null) ClearPreview(); return; }

            if (previewDef != def)
            {
                ClearPreview();
                previewDef = def;
                var tmp = new GameObject("PreviewTmp").AddComponent<Unit>();
                tmp.Init(def, Team.Player, gm.InputController.hoverTile.Value, gm.root);
                previewGo = MakeSilhouette(tmp.Visual, SilMat(ref silOkMat, new Color(0.35f, 0.65f, 1f, 0.5f)));
                tmp.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(tmp.gameObject);
            }
            var p = gm.InputController.hoverTile.Value;
            bool ok = card.Type == CardType.Unit ? gm.CardSystem.IsSummonTile(p, def.Flying) : gm.CardSystem.IsBuildTile(p, def);
            if (ok != previewOk || !previewGo.activeSelf)
            {
                previewOk = ok;
                var mat = !ok ? SilMat(ref silBadMat, new Color(1f, 0.25f, 0.2f, 0.45f))
                    : card.Type == CardType.Building ? SilMat(ref silBuildMat, new Color(1f, 0.7f, 0.25f, 0.5f))
                    : SilMat(ref silOkMat, new Color(0.35f, 0.65f, 1f, 0.5f));
                SetSilhouetteMat(previewGo, mat);
            }
            previewGo.SetActive(true);
            float bob = def.Flying ? Unit.FlyHeight : 0f;
            previewGo.transform.position = GameManager.GridToWorld(p) + Vector3.up * (bob + 0.03f + 0.04f * Mathf.Sin(Time.time * 3f));
            var want = Quaternion.Euler(0f, placeYaw, 0f);
            previewGo.transform.rotation = Quaternion.Slerp(previewGo.transform.rotation, want, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 14f));
        }

        /// <summary>카드로 놓은 유닛/건물에 미리보기 방향을 적용.</summary>
        internal void ApplyPlaceYaw(Unit u)
        {
            if (u == null || u.Visual == null) return;
            u.Visual.rotation = Quaternion.Euler(0f, placeYaw, 0f);
        }

        // ── 아군 덫 ───────────────────────────────────────
        internal readonly HashSet<Vector2Int> playerTraps = new HashSet<Vector2Int>();
        public bool IsPlayerTrap(Vector2Int p) => playerTraps.Contains(p);

        internal void PlacePlayerTrap(Vector2Int p, Unit by)
        {
            if (!gm.AbilitySystem.IsFreeTile(p)) { gm.AddLog("덫을 놓을 수 없는 칸입니다."); return; }
            gm.Map.Traps[p] = TrapType.Spike;
            gm.BoardBuilder.BuildTrap(p, TrapType.Spike);
            playerTraps.Add(p);
            if (gm.BoardBuilder.trapObjects.TryGetValue(p, out var go) && go != null)
                foreach (var r in go.GetComponentsInChildren<Renderer>()) r.material.color = Color.Lerp(r.material.color, new Color(0.4f, 0.7f, 1f), 0.45f);
            gm.AddLog($"{(by != null ? by.Def.Name : "아군")}: 가시 덫 설치 — 적만 발동합니다.");
        }

        // ── 상자 밀기 ─────────────────────────────────────
        public bool PushMode { get; internal set; }

        /// <summary>u가 밀 수 있는 옆 칸(상하좌우) 상자들과 밀려갈 칸.</summary>
        public List<(Unit box, Vector2Int to)> PushTargets(Unit u)
        {
            var list = new List<(Unit, Vector2Int)>();
            if (u == null || u.Def.PushCost <= 0) return list;
            foreach (var d in BoardBuilder.Dirs)
            {
                var bp = u.Pos + d;
                Unit box = null;
                foreach (var o in gm.Units) if (!o.Dead && o.Pos == bp && o.Def.Pushable) { box = o; break; }
                if (box == null) continue;
                var to = bp + d;
                bool pit = gm.Map.Get(to) == TileType.Pit;
                if (pit || (gm.Map.IsGround(to) && gm.UnitAtLayer(to, false) == null && !(to == gm.Map.Treasure && !gm.TreasureTaken) && !gm.Map.Items.ContainsKey(to)))
                    list.Add((box, to));
            }
            return list;
        }

        public bool CanPush(Unit u, out string why)
        {
            why = null;
            if (u == null || !gm.ActionSystem.CanCommand(u)) { why = "명령할 수 없음"; return false; }
            if (u.Def.PushCost <= 0) { why = $"{u.Def.Name}은(는) 힘이 약해 밀 수 없음"; return false; }
            if (!u.Rolled) { why = "먼저 주사위를 굴리세요"; return false; }
            if (!gm.ActionSystem.CanAct(u)) { why = $"{ActionSystem.StanceName(u.Stance)} 중"; return false; }
            if (u.Ap < u.Def.PushCost) { why = $"AP {u.Def.PushCost} 필요"; return false; }
            if (PushTargets(u).Count == 0) { why = "옆 칸에 밀 수 있는 상자가 없음 (뒤가 막혀 있으면 불가)"; return false; }
            return true;
        }

        /// <summary>[P] 밀기: 밀 수 있는 상자가 하나면 바로, 여러 개면 고르는 모드.</summary>
        public void BeginPush()
        {
            var u = gm.Selected;
            if (!CanPush(u, out var why)) { gm.AddLog($"밀기 불가: {why}"); return; }
            var t = PushTargets(u);
            gm.InputController.ClearModes();
            if (t.Count == 1) { gm.StartCoroutine(gm.InputController.PlayerAction(PushBox(u, t[0].box, t[0].to))); return; }
            PushMode = true;
            gm.AddLog("밀 상자를 클릭하세요.");
        }

        internal void TryPushAt(Vector2Int p)
        {
            var u = gm.Selected;
            foreach (var t in PushTargets(u))
                if (t.box.Pos == p) { PushMode = false; gm.StartCoroutine(gm.InputController.PlayerAction(PushBox(u, t.box, t.to))); return; }
            gm.AddLog("옆 칸의 상자를 클릭하세요. (우클릭 취소)");
        }

        internal IEnumerator PushBox(Unit u, Unit box, Vector2Int to)
        {
            PushMode = false;
            u.Ap -= u.Def.PushCost;
            u.ActionsThisTurn.Add("상자 밀기");
            MarkActed(u);
            gm.OrderSystem.CancelOrder(u);
            u.FaceTowards(box.transform.position);
            u.PlayAction(AnimKind.Attack);
            yield return new WaitForSeconds(0.15f);
            AudioManager.Sfx(Sounds.Click, 0.7f);
            var from = box.transform.position;
            var dest = GameManager.GridToWorld(to);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.25f)
            {
                box.transform.position = Vector3.Lerp(from, dest, Mathf.SmoothStep(0, 1, t));
                yield return null;
            }
            box.transform.position = dest;
            box.Pos = to;
            gm.AddPopup(box, "밀기!", new Color(0.9f, 0.8f, 0.6f));
            if (gm.Map.Get(to) == TileType.Pit)
            {
                gm.AddLog($"{u.Def.Name}: 상자를 낭떠러지로 밀어 떨어뜨렸습니다.");
                Art.Vfx("vfx_dust", dest, 0.4f, 1.5f, gm.root);
                gm.WorldSystem.RemoveQuietly(box);
            }
            else gm.AddLog($"{u.Def.Name}: 상자 밀기 (AP {u.Def.PushCost})");
            gm.FogSystem.fogDirty = true;
            yield return new WaitForSeconds(0.1f);
        }

        // ── 개발자: 화면 안 적 처치 / 유닛 소환 ────────────
        public UnitDef DevSpawnDef { get; internal set; }
        public Team DevSpawnTeam { get; internal set; } = Team.Enemy;

        internal bool OnCameraScreen(Unit u)
        {
            if (gm.Cam == null) return false;
            var vp = gm.Cam.WorldToViewportPoint(u.transform.position + Vector3.up * 0.4f);
            return vp.z > 0f && vp.x >= 0f && vp.x <= 1f && vp.y >= 0f && vp.y <= 1f;
        }

        /// <summary>맵 위의 모든 적 처치 (보스 포함 여부 선택).</summary>
        public void DevKillAllEnemies(bool includeBoss)
        {
            int n = 0;
            foreach (var u in gm.Units.ToArray())
                if (u.Team == Team.Enemy && !u.Dead && (includeBoss || !u.Def.Boss)) { u.Hp = 0; gm.Kill(u); n++; }
            gm.AddLog($"[개발자] 맵의 적 {n}마리 처치");
            gm.CheckVictory();
        }

        /// <summary>카메라 화면 안의 적 처치. onlySeen이면 시야(안개 밖)에 보이는 적만.</summary>
        public void DevKillOnScreen(bool onlySeen)
        {
            int n = 0;
            foreach (var u in gm.Units.ToArray())
                if (u.Team == Team.Enemy && !u.Dead && !u.Def.Boss && OnCameraScreen(u) && (!onlySeen || gm.FogSystem.Seen(u))) { u.Hp = 0; gm.Kill(u); n++; }
            gm.AddLog(onlySeen ? $"[개발자] 화면에 보이는 적 {n}마리 처치" : $"[개발자] 화면 안의 적 {n}마리 처치 (안개 속 포함)");
        }

        public void DevBeginSpawn(UnitDef def, Team team)
        {
            gm.InputController.ClearModes();
            DevSpawnDef = def;
            DevSpawnTeam = team;
            gm.AddLog($"[개발자] {def.Name} ({(team == Team.Player ? "아군" : team == Team.Enemy ? "적" : "중립")}) — 소환할 칸을 클릭 (우클릭 취소)");
        }

        internal void DevSpawnAt(Vector2Int p)
        {
            var def = DevSpawnDef;
            if (def == null) return;
            if (!gm.AbilitySystem.IsFreeTile(p, def.Flying)) { gm.AddLog("[개발자] 빈 칸을 클릭하세요."); return; }
            var team = def.IsObstacle ? Team.Neutral : DevSpawnTeam;
            var u = gm.SpawnUnit(def, team, p);
            ApplyPlaceYaw(u);
            if (team == Team.Enemy) { u.Aggro = true; u.Tier = gm.WorldSystem.TierAtPos(p); }
            if (team == Team.Player && !def.IsBuilding) { u.Rolled = false; }
            if (def.Npc != NpcKind.None && team == Team.Neutral) gm.WorldSystem.InitNpc(u);
            gm.StartCoroutine(gm.AbilitySystem.PopIn(u));
            gm.AddLog($"[개발자] {def.Name} 소환");
            gm.FogSystem.fogDirty = true;
            // 계속 소환할 수 있게 모드 유지 (우클릭으로 끝)
        }

        // ── 행동 기록 (무기 전환 조건) ────────────────────
        internal bool turnStarting;

        /// <summary>이번 턴에 행동/능력치 변화가 있었음 → 무기 전환 불가.</summary>
        internal void MarkActed(Unit u)
        {
            if (u == null || turnStarting || gm.Phase != GamePhase.Player) return;
            u.ChangedThisTurn = true;
        }
    }

    // ── 시야 밖 적 실루엣 (벽 파괴) ───────────────────
    internal class Silhouette { public GameObject Go; public int Until; }
    /// <summary>시야 밖에서 부서진 벽 표시. owner별로 최근 GenTuning.TrailLen칸만 남긴다 (오래된 칸은 다시 미탐험으로).</summary>
    internal class WallMark { public GameObject Go; public int Until; public Vector2Int Pos; public bool Revealed; public Unit Owner; }
}
