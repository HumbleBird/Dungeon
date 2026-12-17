using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 전투 균형 보조.
    /// - 포위 한계: 수치와 방 구성은 "유닛 4명 ↔ 몬스터 1마리"를 기준으로 맞춰져 있다. 한 대상을 한 턴에 5번째 이후로
    ///   공격하는 유닛은 피해가 절반 (10명이 8방향에서 순식간에 녹이는 것을 막음). 양쪽 팀 모두 같은 규칙.
    /// - 순찰: 일부 몬스터는 한자리에 서 있지 않고 정해진 두세 곳을 오간다 (깨어나기 전까지).
    /// - 층별 강함: 다층 던전에서는 위층일수록 강하다. 같은 층에서 아무리 먼 개체도 위층 개체보다 약하다.
    /// </summary>
    public class BalanceSystem
    {
        readonly GameManager gm;
        public BalanceSystem(GameManager gm) { this.gm = gm; }

        // ── 포위 한계 ─────────────────────────────────────
        /// <summary>이번 턴(팀 단계)에 각 대상을 공격한 유닛들 (공격한 순서).</summary>
        internal readonly Dictionary<Unit, List<Unit>> hitBy = new Dictionary<Unit, List<Unit>>();

        internal void ResetGangUp() => hitBy.Clear();

        /// <summary>공격자가 이 대상의 몇 번째 공격자인지 기록하고, 한계를 넘었으면 줄어든 피해를 돌려준다.</summary>
        internal int GangUpDamage(Unit target, Unit attacker, int dmg)
        {
            if (target == null || attacker == null || attacker.Team == target.Team || target.IsBuilding || dmg <= 0) return dmg;
            if (!hitBy.TryGetValue(target, out var list)) hitBy[target] = list = new List<Unit>();
            int rank = list.IndexOf(attacker);
            if (rank < 0) { list.Add(attacker); rank = list.Count - 1; }
            if (rank < Database.GangUpLimit) return dmg;
            int reduced = Mathf.Max(1, Mathf.RoundToInt(dmg * Database.GangUpDamagePct / 100f));
            if (reduced < dmg) gm.AddPopup(target, "포위 한계", new Color(0.8f, 0.8f, 0.85f));
            return reduced;
        }

        /// <summary>GangUpDamage와 같은 계산이지만 기록하지 않는다 (피해 미리보기).</summary>
        internal int GangUpPreview(Unit target, Unit attacker, int dmg)
        {
            if (target == null || attacker == null || attacker.Team == target.Team || target.IsBuilding || dmg <= 0) return dmg;
            int rank = 0;
            if (hitBy.TryGetValue(target, out var list)) { rank = list.IndexOf(attacker); if (rank < 0) rank = list.Count; }
            if (rank < Database.GangUpLimit) return dmg;
            return Mathf.Max(1, Mathf.RoundToInt(dmg * Database.GangUpDamagePct / 100f));
        }

        /// <summary>이번 턴에 이 대상을 공격한 유닛 수 (호버 정보).</summary>
        public int AttackersThisTurn(Unit target) => target != null && hitBy.TryGetValue(target, out var l) ? l.Count : 0;

        // ── 층별 강함 (티어) ──────────────────────────────
        /// <summary>층 안에서의 거리 비율 (0 = 그 층의 입구, 1 = 그 층에서 가장 먼 곳). 단층이면 본진 기준.</summary>
        internal Dictionary<Vector2Int, float> localTier;

        /// <summary>다층: 층마다 입구(본진 층은 본진, 다른 층은 본진 쪽에서 오는 계단)에서 걸음 수를 재서 티어를 층 순서대로 쌓는다.</summary>
        internal void InitFloorTiers()
        {
            localTier = new Dictionary<Vector2Int, float>();
            if (gm.Map == null) return;
            for (int f = 0; f < gm.Map.FloorCount; f++)
            {
                var entries = new List<Vector2Int>();
                int pf = gm.Map.FloorOf(gm.Map.Portal);
                if (f == pf) entries.Add(gm.Map.Portal);
                // 본진 층보다 위층은 아래에서 올라오는 계단, 아래층은 위에서 내려오는 계단이 입구
                foreach (var (lo, hi) in gm.Map.StairPairs)
                {
                    if (f > pf && gm.Map.FloorOf(hi) == f && gm.Map.FloorOf(lo) == f - 1) entries.Add(hi);
                    if (f < pf && gm.Map.FloorOf(lo) == f && gm.Map.FloorOf(hi) == f + 1) entries.Add(lo);
                }
                if (entries.Count == 0)
                {
                    var r = gm.Map.FloorRects[f];
                    entries.Add(new Vector2Int(r.x + r.width / 2, r.y + r.height / 2));
                }
                var best = new Dictionary<Vector2Int, int>();
                foreach (var e in entries)
                    foreach (var kv in gm.Map.DistancesFrom(e))
                        if (gm.Map.FloorOf(kv.Key) == f && (!best.TryGetValue(kv.Key, out int o) || kv.Value < o)) best[kv.Key] = kv.Value;
                int max = 1;
                foreach (var d in best.Values) if (d > max) max = d;
                foreach (var kv in best) localTier[kv.Key] = kv.Value / (float)max;
            }
        }

        /// <summary>층 안 거리 비율 (0~1).</summary>
        public float LocalTierAtPos(Vector2Int p)
        {
            if (localTier != null && localTier.TryGetValue(p, out float t)) return t;
            return gm.WorldSystem.portalDist != null && gm.WorldSystem.portalDist.TryGetValue(p, out int d) ? Mathf.Clamp01(d / (float)gm.WorldSystem.maxPortalDist) : 0.5f;
        }

        /// <summary>
        /// 다층 티어: (층 + 층 안 거리 × 0.9) / (층 수 - 1 + 0.9).
        /// 2층 던전이면 B1은 0~0.47, 1F는 0.53~1 → 위층 개체는 아래층의 어떤 개체보다도 강하다.
        /// </summary>
        internal float FloorTier(Vector2Int p)
        {
            // 본진 층에서 몇 층 떨어졌는가 (본진은 어느 층에나 있을 수 있음)
            int pf = Mathf.Max(0, gm.Map.FloorOf(gm.Map.Portal));
            int f = Mathf.Abs(Mathf.Max(0, gm.Map.FloorOf(p)) - pf);
            int maxF = Mathf.Max(1, Mathf.Max(pf, gm.Map.FloorCount - 1 - pf));
            return Mathf.Clamp01((f + LocalTierAtPos(p) * 0.9f) / (maxF + 0.9f));
        }

        // ── 순찰 ──────────────────────────────────────────
        /// <summary>처음 놓인 일반 몬스터 중 일부에게 순찰 지점(지금 자리 + 같은 층의 6~12걸음 떨어진 한두 곳)을 준다.</summary>
        internal void AssignPatrols()
        {
            foreach (var e in gm.Units)
            {
                if (e.Team != Team.Enemy || e.Dead || e.IsBuilding || e.Def.Boss || e.Def.RoomBoss || e.Def.AreaBoss || e.Def.Fleer ||
                    e.IsNpc || e.Def.IsObstacle || e.WaveId > 0 || e.Def.Unstoppable) continue;
                if (Random.value >= Database.PatrolChance) continue;
                var field = gm.Map.DistancesFrom(e.Pos);
                int f = gm.Map.FloorOf(e.Pos);
                var opts = new List<Vector2Int>();
                foreach (var kv in field)
                {
                    var p = kv.Key;
                    if (kv.Value < Database.PatrolMinDist || kv.Value > Database.PatrolMaxDist) continue;
                    if (gm.Map.FloorOf(p) != f || gm.Map.BossRoom.Contains(p) || gm.Map.Get(p) == TileType.Spawn || gm.Map.Links.ContainsKey(p)) continue;
                    if (gm.Map.Gimmicks.ContainsKey(p) || !gm.AbilitySystem.IsFreeTile(p, e.Flying)) continue;
                    if (gm.WorldSystem.TierAtPos(p) < 0.2f) continue;   // 본진 바로 앞까지 오지는 않는다
                    opts.Add(p);
                }
                if (opts.Count == 0) continue;
                e.PatrolPoints = new List<Vector2Int> { e.Pos, opts[Random.Range(0, opts.Count)] };
                if (Random.value < 0.35f && opts.Count > 4)
                {
                    var third = opts[Random.Range(0, opts.Count)];
                    if (gm.Map.FloorDist(third, e.PatrolPoints[1]) >= Database.PatrolMinDist) e.PatrolPoints.Add(third);
                }
                e.PatrolIdx = 1;
            }
        }

        /// <summary>깨어나지 않은 순찰 몬스터: 다음 지점 쪽으로 몇 칸 걷는다 (주사위 없이, 함정은 피함). 걷다가 아군을 보면 깨어난다.</summary>
        internal IEnumerator PatrolStep(Unit e)
        {
            var pts = e.PatrolPoints;
            if (pts == null || pts.Count < 2) yield break;
            if (e.PatrolIdx < 0 || e.PatrolIdx >= pts.Count) e.PatrolIdx = 0;
            if (e.Pos == pts[e.PatrolIdx]) e.PatrolIdx = (e.PatrolIdx + 1) % pts.Count;
            var goal = pts[e.PatrolIdx];

            var dist = new Dictionary<Vector2Int, int>();
            var par = new Dictionary<Vector2Int, Vector2Int>();
            gm.EnemyAI.ComputeReach(e, 60, dist, par, true);
            if (!dist.ContainsKey(goal))
            {
                // 길이 막혔으면 (다른 유닛이 서 있는 등) 다음 지점으로
                e.PatrolIdx = (e.PatrolIdx + 1) % pts.Count;
                yield break;
            }
            var path = EnemyAI.BuildPath(goal, par, e.Pos);
            int k = Mathf.Min(Database.PatrolSteps, path.Count);
            while (k > 0 && gm.UnitAtLayer(path[k - 1], e.Flying) != null) k--;
            if (k <= 0) yield break;
            yield return gm.MoveAlong(e, path.GetRange(0, k));
            if (e.Dead) yield break;
            if (e.Pos == goal) e.PatrolIdx = (e.PatrolIdx + 1) % pts.Count;
            if (gm.TacticsSystem.ShouldAggro(e))
            {
                e.Aggro = true;
                gm.AddPopup(e, "!", Color.yellow);
            }
        }
    }
}
