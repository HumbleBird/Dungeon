using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 적 AI. 보유 스킬 × 가능한 대상을 점수화해 가장 좋은 행동을 고르고, 쓸 스킬이 없으면 이동한다.
    /// 플레이어와 같은 Cast()를 쓰므로 새 스킬을 적에게 붙여도 자동으로 사용한다.
    /// </summary>
    public class EnemyAI
    {
        readonly GameManager gm;
        public EnemyAI(GameManager gm) { this.gm = gm; }

        internal const int MaxEnemies = 18;

        internal IEnumerator EnemyAct(Unit e)
        {
            if (e.Def.ChargesPortal) { yield return ChargeAct(e); yield break; }
            int guard = 12;
            bool moved = false;   // 이동은 턴당 한 번
            var basic = Database.Ability(e.Abilities.Length > 0 ? e.Abilities[0] : null);
            var melee = OrderSystem.MeleeFallback(e, basic);   // 원거리 유닛만: 바로 옆 적에겐 사격 대신 단검 찌르기
            while (guard-- > 0 && !e.Dead && !gm.IsOver && gm.CountUnits(Team.Player, true) > 0)
            {
                if (e.WaveId > 0) gm.RunEventSystem.WaveLook(gm.RunEventSystem.waves.Find(x => x.Index == e.WaveId));   // 움직일 때마다 둘러본다: 찾으면 바로 무리 전체가 안다
                // 원거리 유닛: 적이 붙어 있으면 먼저 물러서서 쏜다 (물러설 곳이나 AP가 없으면 아래에서 단검 찌르기)
                int shotAp = melee != null ? gm.CombatSystem.ApCostOf(basic, e) : 0;
                if (melee != null && !moved && e.Ap > shotAp && ThreatDist(e.Pos, e.Team) < basic.MinRange)
                {
                    var back = KitePath(e, basic, e.Ap - shotAp, out bool reach);
                    if (back != null && back.Count > 0 && reach && back.Count <= e.Ap - shotAp)
                    {
                        e.Ap -= back.Count;
                        moved = true;
                        yield return gm.MoveAlong(e, back);
                        continue;
                    }
                }

                AbilityDef bestAb = null;
                Vector2Int bestT = default;
                float bestScore = 0f;

                for (int i = 0; i <= e.Abilities.Length; i++)
                {
                    var ab = i < e.Abilities.Length ? Database.Ability(e.Abilities[i]) : melee;
                    if (ab == null || e.Ap < ab.ApCost || e.Mp < ab.MpCost) continue;
                    foreach (var t in CandidateTargets(ab, e))
                    {
                        if (!gm.AbilitySystem.IsValidTarget(ab, e, e.Team, t)) continue;
                        float s = Score(ab, e, t);
                        if (s > bestScore + 0.01f || (Mathf.Abs(s - bestScore) <= 0.01f && bestAb != null && ab.ApCost < bestAb.ApCost))
                        {
                            bestScore = s;
                            bestAb = ab;
                            bestT = t;
                        }
                    }
                }

                // 웨이브가 노리는 표적이 사거리에 없으면, 눈앞의 다른 것(본진 등)을 치기 전에 먼저 표적 쪽으로 간다
                bool chase = !moved && e.Ap > 0 && bestScore < RunEventSystem.WaveFoeBonus * 0.5f && gm.RunEventSystem.WaveHunting(e);
                if (bestAb != null && bestScore > 0f && !chase)
                {
                    yield return gm.AbilitySystem.Cast(bestAb, e, e.Team, bestT);
                    continue;
                }

                if (e.Ap <= 0 || moved) break;
                // 웨이브는 본진으로, 도적단은 상인에게로 행군 (가까이 적대 유닛이 있으면 평소처럼 싸움)
                // 원거리 유닛은 쏠 수 있는 칸 중 적과 멀리 떨어진 칸으로 (쏠 AP가 남으면 가서 쏘고, 다 썼으면 물러선다)
                var path = gm.RunEventSystem.EventMovePath(e, out var march)
                           ?? (melee != null ? KitePath(e, basic, e.Ap >= shotAp ? e.Ap - shotAp : e.Ap, out _) : null)
                           ?? EnemyPath(e, basic != null ? basic.Range : 1);
                if (path.Count == 0)
                {
                    // 길이 막혔으면 앞을 가로막은 방해물을 부순다 (원거리 유닛은 바로 옆이면 단검으로)
                    var ob = march != null ? gm.RunEventSystem.MarchObstacle(e, march) : e.Aggro ? gm.ObstacleSystem.BlockingObstacle(e, basic) : null;
                    var hb = ob != null && melee != null && GameManager.RangeDist(e.Pos, ob.Pos) < basic.MinRange ? melee : basic;
                    if (ob != null && e.Ap >= hb.ApCost)
                    {
                        yield return gm.AbilitySystem.Cast(hb, e, e.Team, ob.Pos, ob);
                        continue;
                    }
                    if (chase && bestAb != null) { moved = true; continue; }   // 표적에게 갈 길이 없음: 칠 수 있는 것을 친다
                    break;
                }
                e.Ap -= path.Count;
                moved = true;
                yield return gm.MoveAlong(e, path);
            }
        }

        internal IEnumerable<Vector2Int> CandidateTargets(AbilityDef ab, Unit e)
        {
            switch (ab.Target)
            {
                case TargetKind.Self:
                case TargetKind.None:
                    yield return e.Pos;
                    break;
                case TargetKind.Enemy:
                    foreach (var u in gm.Units) if (CombatSystem.Hostile(u.Team, e.Team) && !(u.Stealthed && GameManager.RangeDist(u.Pos, e.Pos) > 1)) yield return u.Pos;
                    if (e.HuntTarget != null && !e.HuntTarget.Dead) yield return e.HuntTarget.Pos;   // 도적단: 상인
                    break;
                case TargetKind.Ally:
                case TargetKind.AllyUnit:
                    foreach (var u in gm.Units) if (u.Team == e.Team) yield return u.Pos;
                    break;
                case TargetKind.Tile:
                    foreach (var u in gm.Units)
                    {
                        if (!CombatSystem.Hostile(u.Team, e.Team)) continue;
                        yield return u.Pos;
                        foreach (var d in BoardBuilder.Dirs) yield return u.Pos + d;
                    }
                    break;
                case TargetKind.EmptyTile:
                    for (int dx = -ab.Range; dx <= ab.Range; dx++)
                    for (int dy = -ab.Range; dy <= ab.Range; dy++)
                        yield return e.Pos + new Vector2Int(dx, dy);
                    break;
            }
        }

        internal float Score(AbilityDef ab, Unit e, Vector2Int target)
        {
            float s = 0f;
            var tiles = gm.AbilitySystem.AreaTiles(ab, e, e.Team, target);
            var victims = gm.AbilitySystem.TargetsOf(ab, e.Team, target, tiles, null);
            foreach (var eff in ab.Effects)
            {
                if (eff.Kind == EffectKind.Summon)
                {
                    if (gm.CountUnits(Team.Enemy, false) < MaxEnemies && gm.NearestHostileDistance(e) <= 7) s += 3.5f;
                    continue;
                }
                if (eff.Affects == Affects.Self)
                {
                    if (eff.Kind == EffectKind.Heal) s += Mathf.Min(eff.Amount, e.MaxHp - e.Hp) * 0.8f;
                    continue;
                }
                foreach (var u in victims)
                {
                    if (u == null || u.Dead || !AbilitySystem.Affected(eff, u, e, e.Team)) continue;
                    s += EffectValue(eff, u, e);
                }
            }
            return s;
        }

        internal float EffectValue(EffectDef eff, Unit u, Unit caster)
        {
            bool hunted = caster != null && caster.HuntTarget == u;   // 도적단이 노리는 상인
            if (u.IsNeutral && !hunted) return 0f;   // 방해물은 노리지 않음 (길이 막혔을 때만 따로 부숨)
            if (hunted && eff.Kind == EffectKind.Damage) return (eff.Amount + (eff.AddAtk ? gm.EffectiveAtk(caster) : 0)) * 1.6f + 2f;
            float hit = gm.CombatSystem.HitChance(caster, u) / 100f;
            switch (eff.Kind)
            {
                case EffectKind.Damage:
                {
                    int d = eff.Amount + (eff.AddAtk ? gm.EffectiveAtk(caster) : 0);
                    int eh = u.Hp + u.Shield;
                    float v = Mathf.Min(d, eh) + (d >= eh ? 4f : 0f);
                    if (u.Def.IsPortal) v += 1.5f;
                    else if (u.IsBuilding) v -= 0.5f;
                    return v * hit + (gm.RunEventSystem.WaveFoes(caster)?.Contains(u) == true ? RunEventSystem.WaveFoeBonus : 0f);
                }
                case EffectKind.Dot: return u.IsBuilding ? 0f : eff.Amount * eff.Duration * 0.5f * hit;
                case EffectKind.Stun: return u.IsBuilding ? 0f : 2f * hit * (1f - gm.CombatSystem.StunResist(u) / 100f);
                case EffectKind.Heal: return Mathf.Min(eff.Amount, u.MaxHp - u.Hp) * 0.8f;
                case EffectKind.AtkBuff: return 1f;
                case EffectKind.Shield: return eff.Amount * 0.4f;
                case EffectKind.GainAp: return 0.5f;
                case EffectKind.Regen: return eff.Amount * 0.5f;
                // 은신: 아직 숨지 않았고 주변(3칸)에 적이 없을 때만 (그림자 암살자가 다시 숨는다)
                case EffectKind.Stealth: return u == caster && !u.Stealthed && NearestHostileDistance(u.Pos, u.Team) > 3 ? 2.5f : 0f;
                case EffectKind.Knockback: return 0.3f;
                case EffectKind.Pull: return 0.6f * hit;
                default: return 0f;
            }
        }

        // ── 길찾기 ────────────────────────────────────────
        /// <summary>
        /// BFS. 같은 층(지상/공중)의 상대 유닛과 건물은 통과 불가, 같은 팀은 통과 가능.
        /// 지상 유닛은 바닥 없는 칸을 못 지나가고, 공중 유닛은 지상 유닛 위로 날아 지나갈 수 있다.
        /// </summary>
        internal bool ghostAllies;

        internal void ComputeReach(Unit u, int maxSteps, Dictionary<Vector2Int, int> dist, Dictionary<Vector2Int, Vector2Int> parent, bool avoidTraps = false)
        {
            dist[u.Pos] = 0;
            var q = new Queue<Vector2Int>();
            q.Enqueue(u.Pos);
            while (q.Count > 0)
            {
                var cur = q.Dequeue();
                int d = dist[cur];
                if (d >= maxSteps) continue;
                for (int k = 0; k < 5; k++)
                {
                    Vector2Int n;
                    if (k < 4) n = cur + BoardBuilder.Dirs[k];
                    else if (!gm.Map.TryLink(cur, out n)) break;   // 계단 / 순간이동 문양: 1걸음
                    if (!gm.Map.IsPassable(n, u.Flying) || dist.ContainsKey(n)) continue;
                    // 조종하는 아군은 탐험한 칸으로만 길을 짠다 (안개 속 길이 화살표로 드러나지 않게)
                    if (u.Controllable && gm.FogSystem.fog != null && !gm.FogSystem.IsExplored(n)) continue;
                    if (avoidTraps && !u.Flying && gm.Map.Traps.ContainsKey(n) && !(u.Team == Team.Enemy && gm.InteractSystem.playerTraps.Contains(n))) continue;   // 적은 아군 덫을 모름
                    if (avoidTraps && !u.Flying && gm.FloorSystem.AvoidTile(n)) continue;   // 불 함정 (분사구)
                    var o = gm.UnitAtLayer(n, u.Flying);
                    // 지상 유닛은 다른 지상 유닛을 넘어 지나갈 수 없다 (공중은 공중끼리). 은신 중이면 아군 사이는 빠져나감.
                    // ghostAllies: 예약 경로를 짤 때만 움직일 아군은 비켜 준다고 본다 (실제로 걸을 때는 앞에서 멈춤)
                    // 아군이 못 보는 적(매복 · 안개 속)은 경로에서 빼지 않는다 — 막힌 칸으로 위치가 드러나지 않게. 걷다가 부딪히면 멈춘다.
                    if (o != null && u.IsPlayer && o.Team != u.Team && !o.IsBuilding && !o.IsNpc && !gm.FogSystem.Seen(o)) o = null;   // NPC는 매복하지 않는다: 안개 속에 있어도 돌아서 간다
                    if (o != null && (o.Team != u.Team || o.IsBuilding || !(TacticsSystem.CanSlipPast(u) || ghostAllies))) continue;
                    dist[n] = d + 1;
                    parent[n] = cur;
                    q.Enqueue(n);
                }
            }
        }

        internal static List<Vector2Int> BuildPath(Vector2Int target, Dictionary<Vector2Int, Vector2Int> parent, Vector2Int start)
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

        /// <summary>only가 있으면 그 유닛들만 본다 (웨이브의 표적).</summary>
        internal int NearestHostileDistance(Vector2Int p, Team team, List<Unit> only = null)
        {
            int best = int.MaxValue;
            foreach (var u in only ?? gm.Units)
                if (CombatSystem.Hostile(u.Team, team) && !TacticsSystem.HiddenFromFoes(u)) best = Mathf.Min(best, gm.Map.FloorDist(p, u.Pos));   // 다른 층은 계단을 거친 거리
            return best;
        }

        /// <summary>
        /// 적의 이동 경로. 함정은 최대한 피해 간다.
        /// 함정을 밟아야만 이번 턴에 공격할 수 있을 때는, 공격의 이득(한 방에 처치/큰 피해)이 함정 피해보다 클 때만 밟고 지나간다.
        /// </summary>
        internal List<Vector2Int> EnemyPath(Unit e, int range)
        {
            var safe = EnemyPathCore(e, range, true, out bool safeAttack);
            if (safeAttack || e.Flying || gm.Map.Traps.Count == 0) return safe;
            var risky = EnemyPathCore(e, range, false, out bool riskyAttack);
            if (!riskyAttack || risky.Count == 0) return safe;

            int trapDmg = 0;
            foreach (var p in risky)
                if (gm.Map.Traps.TryGetValue(p, out var tt))
                    trapDmg += tt == TrapType.Spike ? GenTuning.SpikeDmg : GenTuning.PoisonDmg * GenTuning.PoisonTurns;
            if (trapDmg == 0) return risky;
            if (e.Hp + e.Shield <= trapDmg) return safe;                 // 함정에 죽을 길은 가지 않는다
            float merit = AttackMeritFrom(e, risky[risky.Count - 1], e.Ap - risky.Count);
            if (merit <= trapDmg * 1.5f) return safe;                   // 이득이 없으면 돌아가거나 기다린다
            if (gm.FogSystem.Seen(e)) gm.AddPopup(e, "함정 무시!", new Color(1f, 0.6f, 0.3f));
            return risky;
        }

        /// <summary>pos에서 apLeft로 할 수 있는 가장 좋은 공격의 가치 (처치 가능하면 크게).</summary>
        internal float AttackMeritFrom(Unit e, Vector2Int pos, int apLeft)
        {
            float best = 0f;
            int atk = gm.EffectiveAtk(e);
            foreach (var id in e.Abilities)
            {
                var ab = Database.Ability(id);
                if (ab == null || apLeft < ab.ApCost || e.Mp < ab.MpCost || ab.Target == TargetKind.Ally || ab.Target == TargetKind.AllyUnit) continue;
                int dmg = 0;
                foreach (var ef in ab.Effects) if (ef.Kind == EffectKind.Damage) dmg += ef.Amount + (ef.AddAtk ? atk : 0);
                if (dmg <= 0) continue;
                int range = ab.Target == TargetKind.Self ? ab.AreaSize : ab.Range;
                foreach (var u in gm.Units)
                {
                    if (!CombatSystem.Hostile(u.Team, e.Team) || u.Dead || TacticsSystem.HiddenFromFoes(u) || GameManager.RangeDist(pos, u.Pos) > range || GameManager.RangeDist(pos, u.Pos) < ab.MinRange) continue;
                    if (ab.Range >= 2 && !gm.AbilitySystem.LineOfFire(pos, u.Pos)) continue;
                    int eh = u.Hp + u.Shield;
                    float v = Mathf.Min(dmg, eh) * gm.CombatSystem.HitChance(e, u) / 100f + (dmg >= eh ? 6f : 0f) + (u.Def.IsPortal ? 3f : 0f);
                    if (v > best) best = v;
                }
            }
            return best;
        }

        internal List<Vector2Int> EnemyPathCore(Unit e, int range, bool avoidTraps, out bool attackThisTurn)
        {
            attackThisTurn = false;
            var foes = gm.RunEventSystem.WaveFoes(e);
            var dist = new Dictionary<Vector2Int, int>();
            var parent = new Dictionary<Vector2Int, Vector2Int>();
            ComputeReach(e, 24, dist, parent, avoidTraps);   // 큰 맵: 가까운 범위만 탐색

            // 1) 공격 가능한 위치 중 가장 가까운 곳
            Vector2Int best = e.Pos;
            int bestCost = int.MaxValue;
            foreach (var kv in dist)
            {
                if (kv.Key != e.Pos && gm.UnitAtLayer(kv.Key, e.Flying) != null) continue;
                if (NearestHostileDistance(kv.Key, e.Team, foes) <= range && kv.Value < bestCost)
                {
                    best = kv.Key;
                    bestCost = kv.Value;
                }
            }
            if (best == e.Pos && bestCost == 0) { attackThisTurn = true; return new List<Vector2Int>(); }
            bool canAttackSpot = bestCost != int.MaxValue;

            // 2) 막혀 있으면 최대한 가까이
            if (bestCost == int.MaxValue)
            {
                int bestH = NearestHostileDistance(e.Pos, e.Team, foes);
                bestCost = 0;
                foreach (var kv in dist)
                {
                    if (kv.Key == e.Pos || gm.UnitAtLayer(kv.Key, e.Flying) != null) continue;
                    int h = NearestHostileDistance(kv.Key, e.Team, foes);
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
            while (k > 0 && gm.UnitAtLayer(full[k - 1], e.Flying) != null) k--;
            attackThisTurn = canAttackSpot && k == full.Count;
            return full.GetRange(0, k);
        }

        // ── 원거리 유닛: 거리 두고 쏘기 ────────────────────
        /// <summary>p에서 가장 가까운 위협(보이는 적대 유닛, 건물 제외)까지의 거리. 다른 층은 무시.</summary>
        internal int ThreatDist(Vector2Int p, Team team)
        {
            int best = int.MaxValue, f = gm.Map.FloorOf(p);
            foreach (var u in gm.Units)
                if (!u.Dead && !u.IsBuilding && CombatSystem.Hostile(u.Team, team) && !TacticsSystem.HiddenFromFoes(u) && gm.Map.FloorOf(u.Pos) == f)
                    best = Mathf.Min(best, GameManager.RangeDist(p, u.Pos));
            return best;
        }

        /// <summary>p에서 shot으로 쏠 수 있는 적이 있는가 (최소~최대 사거리, 사선 확보).</summary>
        internal bool HasShot(Unit e, Vector2Int p, AbilityDef shot)
        {
            foreach (var u in gm.RunEventSystem.WaveFoes(e) ?? gm.Units)
            {
                if (u.Dead || !CombatSystem.Hostile(u.Team, e.Team) || TacticsSystem.HiddenFromFoes(u)) continue;
                int d = GameManager.RangeDist(p, u.Pos);
                if (d >= shot.MinRange && d <= shot.Range && gm.AbilitySystem.LineOfFire(p, u.Pos)) return true;
            }
            return false;
        }

        /// <summary>
        /// 원거리 유닛의 자리 잡기: 쏠 수 있고 붙어 있는 적이 없는 칸 중
        /// budget 걸음 안이면 가장 가까운 위협과 가장 멀리 떨어진 칸, 없으면 가장 가까운 그런 칸 쪽으로.
        /// 그런 칸이 근처에 없으면 null (평소처럼 다가감). reach: 경로 끝까지 갈 수 있음.
        /// </summary>
        internal List<Vector2Int> KitePath(Unit e, AbilityDef shot, int budget, out bool reach)
        {
            reach = false;
            var dist = new Dictionary<Vector2Int, int>();
            var par = new Dictionary<Vector2Int, Vector2Int>();
            ComputeReach(e, 24, dist, par, true);
            Vector2Int best = e.Pos;
            int bestH = -1, bestC = int.MaxValue;
            bool bestNow = false;
            foreach (var kv in dist)
            {
                var p = kv.Key;
                if (p != e.Pos && gm.UnitAtLayer(p, e.Flying) != null) continue;
                int h = ThreatDist(p, e.Team);
                if (h < shot.MinRange || !HasShot(e, p, shot)) continue;
                h = Mathf.Min(h, shot.Range + 1);   // 사거리보다 더 멀리 도망갈 필요는 없음
                bool now = kv.Value <= budget;
                bool better = now != bestNow ? now
                            : now ? h > bestH || (h == bestH && kv.Value < bestC)
                            : kv.Value < bestC;
                if (better) { best = p; bestH = h; bestC = kv.Value; bestNow = now; }
            }
            if (bestC == int.MaxValue) return null;
            var full = best == e.Pos ? new List<Vector2Int>() : BuildPath(best, par, e.Pos);
            int k = Mathf.Min(e.Ap, full.Count);
            while (k > 0 && gm.UnitAtLayer(full[k - 1], e.Flying) != null) k--;
            reach = k == full.Count;
            return full.GetRange(0, k);
        }

        // ── 보스 오크: 소환 제단으로 돌진 ──────────────────
        /// <summary>
        /// 다른 적과 달리 어그로와 무관하게 매 턴 소환 제단으로 돌진한다.
        /// 길을 막는 벽은 부수고(AP 소모), 막아선 플레이어 유닛은 공격하며, 바닥 없는 칸은 지나가지 못한다.
        /// 같은 편이 막고 있으면 자리를 바꿔 지나가고, 그래도 여러 턴 다가가지 못하면 뛰어넘는다.
        /// </summary>
        internal IEnumerator ChargeAct(Unit e)
        {
            bool known = chargeProgress.TryGetValue(e.Uid, out var prog);
            bool stuck = known && prog.stall >= Database.ChargeStallTurns;
            if (stuck) yield return LeapForward(e, prog.best);
            if (e == null || e.Dead || gm.IsOver) yield break;
            int ap0 = e.Ap;
            if (e.Def.Boss) yield return gm.BossGimmickSystem.Act(e);   // 돌진 예고 · 광역 강타 · 독 웅덩이 · 삼키기
            bool fought = ap0 > 0 && e.Ap <= 0;   // 예고 동작에 AP를 다 썼으면 멈춰 선 게 아니다
            var smash = Database.Ability(e.Abilities[0]);
            bool skillUsed = e.Abilities.Length < 2;   // 전용 기술은 턴당 한 번
            int guard = 30;
            while (guard-- > 0 && !e.Dead && !gm.IsOver && e.Ap > 0 && gm.PortalUnit != null && !gm.PortalUnit.Dead)
            {
                // 제단에 닿으면 강타
                if (GameManager.RangeDist(e.Pos, gm.PortalUnit.Pos) <= smash.Range)
                {
                    fought = true;
                    if (e.Ap < smash.ApCost) break;
                    AudioManager.Sfx(Sounds.OrcSmash, 0.8f);
                    yield return gm.AbilitySystem.Cast(smash, e, e.Team, gm.PortalUnit.Pos, gm.PortalUnit);
                    continue;
                }

                // 전용 기술 (거미줄 발사 · 부화 · 갈고리 · 십자참 …)이 기본 공격보다 나으면 먼저 쓴다
                if (!skillUsed && gm.BossGimmickSystem.PickSkill(e, out var skill, out var skillAt))
                {
                    skillUsed = fought = true;
                    gm.BossGimmickSystem.SkillUsed(e, skill);
                    yield return gm.AbilitySystem.Cast(skill, e, e.Team, skillAt);
                    continue;
                }

                // 근처에 유닛이 있으면 먼저 싸운다
                Unit adj = null, near = null;
                foreach (var u in gm.Units)
                {
                    if (u.Team == e.Team || u.Dead || u.IsBuilding || TacticsSystem.HiddenFromFoes(u)) continue;
                    int d = GameManager.RangeDist(e.Pos, u.Pos);
                    if (d <= smash.Range && (adj == null || u.Hp < adj.Hp)) adj = u;
                    if (d <= Database.BossEngageRange && (near == null || d < GameManager.RangeDist(e.Pos, near.Pos))) near = u;
                }
                if (adj != null)
                {
                    fought = true;
                    if (e.Ap < smash.ApCost) break;
                    AudioManager.Sfx(Sounds.OrcSmash, 0.8f);
                    yield return gm.AbilitySystem.Cast(smash, e, e.Team, adj.Pos, adj);
                    continue;
                }
                if (near != null && !stuck)   // 닿지 않는 유닛을 쫓느라 제자리를 맴돌지 않게
                {
                    var chase = EnemyPath(e, smash.Range);
                    if (chase.Count > 0)
                    {
                        e.Ap -= chase.Count;
                        yield return gm.MoveAlong(e, chase);
                        continue;
                    }
                }

                var path = ChargePath(e, smash.Range);
                if (path == null || path.Count == 0) break;
                var next = path[0];

                if (gm.Map.Get(next) == TileType.Wall)
                {
                    if (e.Ap < Database.WallBreakAp) break;
                    yield return BreakWallAction(e, next);
                    continue;
                }

                var blocker = gm.UnitAtLayer(next, false);
                if (blocker != null)
                {
                    if (blocker.Team == e.Team && !blocker.IsBuilding) { yield return SwapPast(e, blocker, next); continue; }
                    fought = true;
                    if (e.Ap < smash.ApCost) break;
                    AudioManager.Sfx(Sounds.OrcSmash, 0.8f);
                    yield return gm.AbilitySystem.Cast(smash, e, e.Team, next, blocker);
                    continue;
                }

                // 막힘 없는 바닥 구간을 AP만큼 이동
                var steps = new List<Vector2Int>();
                foreach (var t in path)
                {
                    if (steps.Count >= e.Ap || !gm.Map.IsGround(t) || gm.UnitAtLayer(t, false) != null) break;
                    steps.Add(t);
                }
                if (steps.Count == 0) break;
                e.Ap -= steps.Count;
                yield return gm.MoveAlong(e, steps);
            }

            if (e == null || e.Dead || gm.IsOver || gm.PortalUnit == null || gm.PortalUnit.Dead) yield break;
            int left = gm.Map.FloorDist(e.Pos, gm.PortalUnit.Pos);
            // 다가갔거나, 아래층으로 떨어지는 등 멀리 밀려났으면 거기서부터 다시 센다
            if (!known || left < prog.best || left > prog.best + ChargeResetDist) prog = (left, 0);
            else if (!fought) prog.stall++;
            chargeProgress[e.Uid] = prog;
        }

        /// <summary>돌진하는 적의 진척 (Uid별): 제단까지 가장 가까웠던 거리 · 그 뒤로 싸우지도 다가가지도 못한 턴 수.</summary>
        internal readonly Dictionary<int, (int best, int stall)> chargeProgress = new Dictionary<int, (int best, int stall)>();
        const int ChargeResetDist = 8;

        /// <summary>길을 막은 같은 편을 밀치고 자리를 바꾼다 (AP 1).</summary>
        internal IEnumerator SwapPast(Unit e, Unit ally, Vector2Int next)
        {
            var old = e.Pos;
            e.Ap--;
            yield return gm.MoveAlong(e, new List<Vector2Int> { next });   // 같은 편끼리는 한 칸에 겹쳐 지나갈 수 있다
            if (e == null || e.Dead || e.Pos != next || ally == null || ally.Dead || ally.Pos != next) yield break;
            var spot = GameManager.Manhattan(old, next) == 1 && gm.AbilitySystem.IsFreeTile(old, ally.Flying) ? old : gm.WorldSystem.FreeSpotNear(next, 4, ally.Flying);
            if (!spot.HasValue) yield break;
            Vector3 from = ally.transform.position, to = GameManager.GridToWorld(spot.Value);
            ally.Pos = spot.Value;
            if (gm.FogSystem.Seen(ally)) gm.AddPopup(ally, "밀쳐냄!", new Color(1f, 0.7f, 0.4f));
            for (float t = gm.FogSystem.Seen(ally) ? 0f : 1f; t < 1f; t += Time.deltaTime / 0.15f)
            {
                if (ally == null) yield break;
                ally.transform.position = Vector3.Lerp(from, to, t);
                yield return null;
            }
            ally.transform.position = to;
            gm.FogSystem.ApplyFogToUnits();
        }

        /// <summary>오래 막힌 돌진: 같은 층에서 제단에 더 가까운 빈 칸으로 뛰어넘는다.</summary>
        internal IEnumerator LeapForward(Unit e, int best)
        {
            if (gm.PortalUnit == null || gm.PortalUnit.Dead) yield break;
            Vector2Int? spot = null;
            int r = Database.ChargeLeapRange;
            for (int dx = -r; dx <= r; dx++)
            for (int dy = -r; dy <= r; dy++)
            {
                var q = e.Pos + new Vector2Int(dx, dy);
                if (gm.Map.FloorOf(q) != gm.Map.FloorOf(e.Pos) || !gm.AbilitySystem.IsFreeTile(q)) continue;
                int d = gm.Map.FloorDist(q, gm.PortalUnit.Pos);
                if (d < best) { best = d; spot = q; }
            }
            if (!spot.HasValue) yield break;
            gm.AddLog($"<color=#ff8a5a>{e.Def.Name}이(가) 막힌 길을 뛰어넘었습니다!</color>");
            yield return gm.MoveAlong(e, new List<Vector2Int> { spot.Value });
        }

        internal IEnumerator BreakWallAction(Unit e, Vector2Int wall)
        {
            e.Ap -= Database.WallBreakAp;
            e.FaceTowards(GameManager.GridToWorld(wall));
            float windup = e.PlayAction(AnimKind.Special);
            yield return new WaitForSeconds(windup);
            bool unseenWall = !gm.FogSystem.IsVisible(wall);
            gm.BoardBuilder.BreakWall(wall);
            if (unseenWall || !gm.FogSystem.Seen(e))
            {
                // 시야 밖: 부순 자리와 적의 실루엣만 보인다 (실루엣은 이동을 따라감)
                gm.InteractSystem.MarkBrokenWall(wall, e);
                gm.InteractSystem.MarkSilhouette(e);
            }
            gm.AddPopup(e, "벽 파괴!", new Color(1f, 0.6f, 0.3f));
            gm.AddLog($"{e.Def.Name}이(가) 벽을 부수었습니다!");
            yield return new WaitForSeconds(0.35f);
        }

        /// <summary>
        /// 보스/추적자의 돌진 경로 (다익스트라). 방을 따라 돌아가지 않고 제단을 향해 <b>일직선</b>으로 벽을 부수며 온다:
        /// 벽은 바닥과 거의 같은 비용이고, 시작점→제단 직선에서 벗어날수록 비용이 커진다.
        /// 바닥 없는 칸(낭떠러지)과 외곽 벽만 돌아간다. 목표는 제단에서 range 이내의 칸.
        /// </summary>
        internal List<Vector2Int> ChargePath(Unit e, int range)
        {
            var goal = gm.PortalUnit.Pos;
            // 다층: 본진 층이 아니면 먼저 아래로 가는 계단으로 (계단 위에 서 있으면 바로 내려감)
            var stair = gm.Map.StairToward(e.Pos, goal);
            if (stair.HasValue)
            {
                if (e.Pos == stair.Value && gm.Map.TryLink(e.Pos, out var below)) return new List<Vector2Int> { below };
                goal = stair.Value;
                range = 0;
            }
            Vector2 a0 = e.Pos, line = goal - e.Pos;
            float len = Mathf.Max(1f, line.magnitude);
            int Dev(Vector2Int p)
            {
                Vector2 d = (Vector2)p - a0;
                return Mathf.RoundToInt(Mathf.Abs(d.x * line.y - d.y * line.x) / len * 6f);
            }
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
                if (cur != e.Pos && GameManager.RangeDist(cur, goal) <= range) { found = cur; break; }

                foreach (var d in BoardBuilder.Dirs)
                {
                    var n = cur + d;
                    if (closed.Contains(n) || (n == goal && range > 0)) continue;
                    int cost;
                    if (gm.Map.IsBreakable(n)) cost = 13;
                    else if (gm.Map.IsGround(n))
                    {
                        var o = gm.UnitAtLayer(n, false);
                        cost = o == null ? 10 : o.Team != e.Team ? 40 : o.IsBuilding ? 300 : 20;   // 같은 편 유닛은 자리를 바꿔 지나가고, 둥지는 되도록 돌아간다
                        if (gm.Map.Gimmicks.TryGetValue(n, out var gk) && gk == GimmickType.TrapDoor) cost += 150;   // 함정문에 떨어져 제자리를 맴돌지 않게
                    }
                    else continue;   // 낭떠러지, 외곽 벽
                    cost += Dev(n);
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
