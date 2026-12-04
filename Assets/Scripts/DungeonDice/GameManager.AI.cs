using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 적 AI. 보유 스킬 × 가능한 대상을 점수화해 가장 좋은 행동을 고르고, 쓸 스킬이 없으면 이동한다.
    /// 플레이어와 같은 Cast()를 쓰므로 새 스킬을 적에게 붙여도 자동으로 사용한다.
    /// </summary>
    public partial class GameManager
    {
        const int MaxEnemies = 18;

        IEnumerator EnemyAct(Unit e)
        {
            if (e.Def.ChargesPortal) { yield return ChargeAct(e); yield break; }
            int guard = 12;
            while (guard-- > 0 && !e.Dead && !IsOver && CountUnits(Team.Player, true) > 0)
            {
                AbilityDef bestAb = null;
                Vector2Int bestT = default;
                float bestScore = 0f;

                foreach (var id in e.Def.Abilities)
                {
                    var ab = Database.Ability(id);
                    if (ab == null || e.Ap < ab.ApCost || e.Mp < ab.MpCost) continue;
                    foreach (var t in CandidateTargets(ab, e))
                    {
                        if (!IsValidTarget(ab, e, e.Team, t)) continue;
                        float s = Score(ab, e, t);
                        if (s > bestScore + 0.01f || (Mathf.Abs(s - bestScore) <= 0.01f && bestAb != null && ab.ApCost < bestAb.ApCost))
                        {
                            bestScore = s;
                            bestAb = ab;
                            bestT = t;
                        }
                    }
                }

                if (bestAb != null && bestScore > 0f)
                {
                    yield return Cast(bestAb, e, e.Team, bestT);
                    continue;
                }

                if (e.Ap <= 0) break;
                var basic = Database.Ability(e.Def.Abilities.Length > 0 ? e.Def.Abilities[0] : null);
                var path = EnemyPath(e, basic != null ? basic.Range : 1);
                if (path.Count == 0) break;
                e.Ap -= path.Count;
                yield return MoveAlong(e, path);
            }
        }

        IEnumerable<Vector2Int> CandidateTargets(AbilityDef ab, Unit e)
        {
            switch (ab.Target)
            {
                case TargetKind.Self:
                case TargetKind.None:
                    yield return e.Pos;
                    break;
                case TargetKind.Enemy:
                    foreach (var u in Units) if (u.Team != e.Team) yield return u.Pos;
                    break;
                case TargetKind.Ally:
                case TargetKind.AllyUnit:
                    foreach (var u in Units) if (u.Team == e.Team) yield return u.Pos;
                    break;
                case TargetKind.Tile:
                    foreach (var u in Units)
                    {
                        if (u.Team == e.Team) continue;
                        yield return u.Pos;
                        foreach (var d in Dirs) yield return u.Pos + d;
                    }
                    break;
                case TargetKind.EmptyTile:
                    for (int dx = -ab.Range; dx <= ab.Range; dx++)
                    for (int dy = -ab.Range; dy <= ab.Range; dy++)
                        yield return e.Pos + new Vector2Int(dx, dy);
                    break;
            }
        }

        float Score(AbilityDef ab, Unit e, Vector2Int target)
        {
            float s = 0f;
            var tiles = AreaTiles(ab, e, e.Team, target);
            var victims = TargetsOf(ab, e.Team, target, tiles, null);
            foreach (var eff in ab.Effects)
            {
                if (eff.Kind == EffectKind.Summon)
                {
                    if (CountUnits(Team.Enemy, false) < MaxEnemies && NearestHostileDistance(e) <= 7) s += 3.5f;
                    continue;
                }
                if (eff.Affects == Affects.Self)
                {
                    if (eff.Kind == EffectKind.Heal) s += Mathf.Min(eff.Amount, e.MaxHp - e.Hp) * 0.8f;
                    continue;
                }
                foreach (var u in victims)
                {
                    if (u == null || u.Dead || !Affected(eff, u, e, e.Team)) continue;
                    s += EffectValue(eff, u, e);
                }
            }
            return s;
        }

        float EffectValue(EffectDef eff, Unit u, Unit caster)
        {
            switch (eff.Kind)
            {
                case EffectKind.Damage:
                {
                    int d = eff.Amount + (eff.AddAtk ? EffectiveAtk(caster) : 0);
                    int eh = u.Hp + u.Shield;
                    float v = Mathf.Min(d, eh) + (d >= eh ? 4f : 0f);
                    if (u.Def.IsPortal) v += 1.5f;
                    else if (u.IsBuilding) v -= 0.5f;
                    return v;
                }
                case EffectKind.Dot: return u.IsBuilding ? 0f : eff.Amount * eff.Duration * 0.5f;
                case EffectKind.Stun: return u.IsBuilding ? 0f : 2f;
                case EffectKind.Heal: return Mathf.Min(eff.Amount, u.MaxHp - u.Hp) * 0.8f;
                case EffectKind.AtkBuff: return 1f;
                case EffectKind.Shield: return eff.Amount * 0.4f;
                case EffectKind.GainAp: return 0.5f;
                case EffectKind.Regen: return eff.Amount * 0.5f;
                case EffectKind.Knockback: return 0.3f;
                default: return 0f;
            }
        }

        // ── 길찾기 ────────────────────────────────────────
        /// <summary>
        /// BFS. 같은 층(지상/공중)의 상대 유닛과 건물은 통과 불가, 같은 팀은 통과 가능.
        /// 지상 유닛은 바닥 없는 칸을 못 지나가고, 공중 유닛은 지상 유닛 위로 날아 지나갈 수 있다.
        /// </summary>
        void ComputeReach(Unit u, int maxSteps, Dictionary<Vector2Int, int> dist, Dictionary<Vector2Int, Vector2Int> parent)
        {
            dist[u.Pos] = 0;
            var q = new Queue<Vector2Int>();
            q.Enqueue(u.Pos);
            while (q.Count > 0)
            {
                var cur = q.Dequeue();
                int d = dist[cur];
                if (d >= maxSteps) continue;
                foreach (var dir in Dirs)
                {
                    var n = cur + dir;
                    if (!Map.IsPassable(n, u.Flying) || dist.ContainsKey(n)) continue;
                    var o = UnitAtLayer(n, u.Flying);
                    if (o != null && (o.Team != u.Team || o.IsBuilding)) continue;
                    dist[n] = d + 1;
                    parent[n] = cur;
                    q.Enqueue(n);
                }
            }
        }

        static List<Vector2Int> BuildPath(Vector2Int target, Dictionary<Vector2Int, Vector2Int> parent, Vector2Int start)
        {
            var path = new List<Vector2Int>();
            var cur = target;
            while (cur != start)
            {
                path.Add(cur);
                cur = parent[cur];
            }
            path.Reverse();
            return path;
        }

        int NearestHostileDistance(Vector2Int p, Team team)
        {
            int best = int.MaxValue;
            foreach (var u in Units)
                if (u.Team != team && !IsAmbushing(u)) best = Mathf.Min(best, Manhattan(p, u.Pos));
            return best;
        }

        List<Vector2Int> EnemyPath(Unit e, int range)
        {
            var dist = new Dictionary<Vector2Int, int>();
            var parent = new Dictionary<Vector2Int, Vector2Int>();
            ComputeReach(e, 24, dist, parent);   // 큰 맵: 가까운 범위만 탐색

            // 1) 공격 가능한 위치 중 가장 가까운 곳
            Vector2Int best = e.Pos;
            int bestCost = int.MaxValue;
            foreach (var kv in dist)
            {
                if (kv.Key != e.Pos && UnitAtLayer(kv.Key, e.Flying) != null) continue;
                if (NearestHostileDistance(kv.Key, e.Team) <= range && kv.Value < bestCost)
                {
                    best = kv.Key;
                    bestCost = kv.Value;
                }
            }
            if (best == e.Pos && bestCost == 0) return new List<Vector2Int>();

            // 2) 막혀 있으면 최대한 가까이
            if (bestCost == int.MaxValue)
            {
                int bestH = NearestHostileDistance(e.Pos, e.Team);
                bestCost = 0;
                foreach (var kv in dist)
                {
                    if (kv.Key == e.Pos || UnitAtLayer(kv.Key, e.Flying) != null) continue;
                    int h = NearestHostileDistance(kv.Key, e.Team);
                    if (h < bestH || (h == bestH && best != e.Pos && kv.Value < bestCost))
                    {
                        best = kv.Key;
                        bestH = h;
                        bestCost = kv.Value;
                    }
                }
            }

            if (best == e.Pos) return new List<Vector2Int>();
            var full = BuildPath(best, parent, e.Pos);
            int k = Mathf.Min(e.Ap, full.Count);
            while (k > 0 && UnitAtLayer(full[k - 1], e.Flying) != null) k--;
            return full.GetRange(0, k);
        }

        // ── 보스 오크: 소환 제단으로 돌진 ──────────────────
        /// <summary>
        /// 다른 적과 달리 어그로와 무관하게 매 턴 소환 제단으로 돌진한다.
        /// 길을 막는 벽은 부수고(AP 소모), 막아선 플레이어 유닛은 공격하며, 바닥 없는 칸은 지나가지 못한다.
        /// </summary>
        IEnumerator ChargeAct(Unit e)
        {
            var smash = Database.Ability(e.Def.Abilities[0]);
            int guard = 30;
            while (guard-- > 0 && !e.Dead && !IsOver && e.Ap > 0 && PortalUnit != null && !PortalUnit.Dead)
            {
                // 제단에 닿으면 강타
                if (Manhattan(e.Pos, PortalUnit.Pos) <= smash.Range)
                {
                    if (e.Ap < smash.ApCost) break;
                    AudioManager.Sfx(Sounds.OrcSmash, 0.8f);
                    yield return Cast(smash, e, e.Team, PortalUnit.Pos, PortalUnit);
                    continue;
                }

                // 근처에 유닛이 있으면 먼저 싸운다
                Unit adj = null, near = null;
                foreach (var u in Units)
                {
                    if (u.Team == e.Team || u.Dead || u.IsBuilding || IsAmbushing(u)) continue;
                    int d = Manhattan(e.Pos, u.Pos);
                    if (d <= smash.Range && (adj == null || u.Hp < adj.Hp)) adj = u;
                    if (d <= Database.BossEngageRange && (near == null || d < Manhattan(e.Pos, near.Pos))) near = u;
                }
                if (adj != null)
                {
                    if (e.Ap < smash.ApCost) break;
                    AudioManager.Sfx(Sounds.OrcSmash, 0.8f);
                    yield return Cast(smash, e, e.Team, adj.Pos, adj);
                    continue;
                }
                if (near != null)
                {
                    var chase = EnemyPath(e, smash.Range);
                    if (chase.Count > 0)
                    {
                        e.Ap -= chase.Count;
                        yield return MoveAlong(e, chase);
                        continue;
                    }
                }

                var path = ChargePath(e, smash.Range);
                if (path == null || path.Count == 0) break;
                var next = path[0];

                if (Map.Get(next) == TileType.Wall)
                {
                    if (e.Ap < Database.WallBreakAp) break;
                    yield return BreakWallAction(e, next);
                    continue;
                }

                var blocker = UnitAtLayer(next, false);
                if (blocker != null)
                {
                    if (blocker.Team == e.Team || e.Ap < smash.ApCost) break;   // 같은 편이 막고 있으면 대기
                    AudioManager.Sfx(Sounds.OrcSmash, 0.8f);
                    yield return Cast(smash, e, e.Team, next, blocker);
                    continue;
                }

                // 막힘 없는 바닥 구간을 AP만큼 이동
                var steps = new List<Vector2Int>();
                foreach (var t in path)
                {
                    if (steps.Count >= e.Ap || !Map.IsGround(t) || UnitAtLayer(t, false) != null) break;
                    steps.Add(t);
                }
                if (steps.Count == 0) break;
                e.Ap -= steps.Count;
                yield return MoveAlong(e, steps);
            }
        }

        IEnumerator BreakWallAction(Unit e, Vector2Int wall)
        {
            e.Ap -= Database.WallBreakAp;
            e.FaceTowards(GridToWorld(wall));
            float windup = e.PlayAction(AnimKind.Special);
            yield return new WaitForSeconds(windup);
            BreakWall(wall);
            AddPopup(e, "벽 파괴!", new Color(1f, 0.6f, 0.3f));
            AddLog($"{e.Def.Name}이(가) 벽을 부수었습니다!");
            yield return new WaitForSeconds(0.35f);
        }

        /// <summary>
        /// 오크의 돌진 경로 (다익스트라). 바닥 1, 부술 수 있는 벽 1+벽 파괴 AP, 플레이어 유닛 칸 1+공격 AP*2, 같은 편 칸 +4.
        /// 바닥 없는 칸과 외곽 벽은 지나갈 수 없다. 목표는 제단에서 range 이내의 칸.
        /// </summary>
        List<Vector2Int> ChargePath(Unit e, int range)
        {
            var goal = PortalUnit.Pos;
            var dist = new Dictionary<Vector2Int, int> { [e.Pos] = 0 };
            var parent = new Dictionary<Vector2Int, Vector2Int>();
            var open = new MinHeap();
            open.Push(e.Pos, 0);
            var closed = new HashSet<Vector2Int>();
            Vector2Int? found = null;

            while (open.Count > 0)
            {
                var cur = open.Pop();
                if (!closed.Add(cur)) continue;
                if (cur != e.Pos && Manhattan(cur, goal) <= range) { found = cur; break; }

                foreach (var d in Dirs)
                {
                    var n = cur + d;
                    if (closed.Contains(n) || n == goal) continue;
                    int cost;
                    if (Map.IsBreakable(n)) cost = 1 + Database.WallBreakAp;
                    else if (Map.IsGround(n))
                    {
                        var o = UnitAtLayer(n, false);
                        cost = o == null ? 1 : o.Team != e.Team ? 1 + 4 : 5;
                    }
                    else continue;   // 낭떠러지, 외곽 벽
                    int nd = dist[cur] + cost;
                    if (dist.TryGetValue(n, out var old) && old <= nd) continue;
                    dist[n] = nd;
                    parent[n] = cur;
                    open.Push(n, nd);
                }
            }
            if (!found.HasValue) return null;
            return BuildPath(found.Value, parent, e.Pos);
        }
    }

    /// <summary>길찾기용 최소 힙 (우선순위 = 비용).</summary>
    class MinHeap
    {
        readonly List<(Vector2Int p, int k)> a = new List<(Vector2Int, int)>();
        public int Count => a.Count;

        public void Push(Vector2Int p, int k)
        {
            a.Add((p, k));
            int i = a.Count - 1;
            while (i > 0)
            {
                int par = (i - 1) / 2;
                if (a[par].k <= a[i].k) break;
                (a[par], a[i]) = (a[i], a[par]);
                i = par;
            }
        }

        public Vector2Int Pop()
        {
            var top = a[0].p;
            a[0] = a[a.Count - 1];
            a.RemoveAt(a.Count - 1);
            int i = 0;
            while (true)
            {
                int l = i * 2 + 1, r = l + 1, m = i;
                if (l < a.Count && a[l].k < a[m].k) m = l;
                if (r < a.Count && a[r].k < a[m].k) m = r;
                if (m == i) break;
                (a[m], a[i]) = (a[i], a[m]);
                i = m;
            }
            return top;
        }
    }
}
