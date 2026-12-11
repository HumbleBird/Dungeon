using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 스킬 시스템. 유닛의 일반/특수 공격, 적의 스킬, 스킬 카드, 건물 자동 행동이 모두 Cast()를 거친다.
    /// caster가 null이면 카드 시전 (사거리 제한 없음, 공격력 보정 없음).
    /// </summary>
    public partial class GameManager
    {
        static readonly Color DamageColor = new Color(1f, 0.35f, 0.3f);
        static readonly Color HealColor = new Color(0.45f, 1f, 0.5f);
        static readonly Color BuffColor = new Color(1f, 0.85f, 0.4f);
        static readonly Color CritColor = new Color(1f, 0.85f, 0.2f);

        // ── 대상 / 범위 ───────────────────────────────────
        public bool IsValidTarget(AbilityDef ab, Unit caster, Team team, Vector2Int t)
        {
            if (ab == null) return false;
            if (ab.Target == TargetKind.None) return true;
            if (!Map.InBounds(t) || !Map.IsWalkable(t)) return false;
            if (team == Team.Player && !IsVisible(t)) return false;   // 플레이어는 시야 안만 노릴 수 있다
            if (team == Team.Enemy && ab.Target != TargetKind.Self && ab.Target != TargetKind.EmptyTile && ab.Area == AreaKind.Single)
            {
                // 매복 중인 유닛은 적이 직접 노리지 않는다
                var hid = UnitAt(t);
                if (hid != null && hid.IsPlayer && (IsAmbushing(hid) || (hid.Stealthed && (caster == null || RangeDist(caster.Pos, t) > 1)))) return false;
            }
            if (team == Team.Player && ab.Target == TargetKind.Enemy && PickAt(t, u => u.Team != team && Seen(u)) == null &&
                PickAt(t, u => u.Team == team && u != caster && !u.Def.IsPortal) == null)
                return false;   // 보이지 않는(매복한) 적은 노릴 수 없다 (아군은 직접 지정해서 공격 가능)

            if (caster != null)
            {
                if (ab.Target == TargetKind.Self) return t == caster.Pos;
                if (RangeDist(caster.Pos, t) > ab.Range) return false;
                if (ab.MinRange > 0 && t != caster.Pos && RangeDist(caster.Pos, t) < ab.MinRange) return false;   // 사격은 바로 옆에선 못 쏜다
                // 원거리(사거리 2+)는 벽과 높은 방해물에 막힌다. 낮은 방해물(상자 등)은 넘어서 쏠 수 있다
                if (ab.Range >= 2 && t != caster.Pos && !LineOfFire(caster.Pos, t)) return false;
            }
            else if (ab.Target == TargetKind.EmptyTile && !NearAlly(t, team))
                return false;

            switch (ab.Target)
            {
                case TargetKind.Enemy:
                    if (team == Team.Player && PickAt(t, u => u.Team != team && !IsFriendlyNpc(u)) == null &&
                        PickAt(t, u => u.Team == team && u != caster && !u.Def.IsPortal) == null) return false;   // 우호 NPC는 공격 대상이 아님
                    return PickAt(t, u => u.Team != team) != null ||
                           (team == Team.Player && PickAt(t, u => u.Team == team && u != caster && !u.Def.IsPortal) != null);   // 플레이어는 아군도 공격 가능
                case TargetKind.Ally: return PickAt(t, u => u.Team == team) != null;
                case TargetKind.AllyUnit: return PickAt(t, u => u.Team == team && !u.IsBuilding) != null;
                case TargetKind.EmptyTile: return IsFreeTile(t);
                case TargetKind.Tile: return true;
                default: return false;
            }
        }

        public List<Vector2Int> ValidTargets(AbilityDef ab, Unit caster, Team team)
        {
            var list = new List<Vector2Int>();
            if (ab == null || ab.IsInstant) return list;
            if (caster != null)
            {
                // 사거리 안의 칸만 검사
                for (int dx = -ab.Range; dx <= ab.Range; dx++)
                for (int dy = -ab.Range; dy <= ab.Range; dy++)
                {
                    var p = caster.Pos + new Vector2Int(dx, dy);
                    if (IsValidTarget(ab, caster, team, p)) list.Add(p);
                }
            }
            else
            {
                // 카드: 지금 보이는 칸만 대상이 될 수 있다
                foreach (var p in visibleTiles) if (IsValidTarget(ab, caster, team, p)) list.Add(p);
            }
            return list;
        }

        /// <summary>
        /// 유닛을 새로 놓을 수 있는 칸. 지상: 바닥이고 지상 유닛/보물/상자/함정이 없음. 공중: 벽이 아니고 공중 유닛이 없음.
        /// </summary>
        public bool IsFreeTile(Vector2Int p, bool flying = false)
        {
            if (flying) return Map.IsWalkable(p) && UnitAtLayer(p, true) == null;
            return Map.IsGround(p) && UnitAtLayer(p, false) == null && !(p == Map.Treasure && !TreasureTaken) &&
                   !Map.Items.ContainsKey(p) && !Map.Traps.ContainsKey(p);
        }

        /// <summary>
        /// 스킬이 영향을 줄 수 있는 유닛 목록. 단일 대상 스킬은 한 칸에 지상/공중 유닛이 겹쳐 있어도 한 명만 맞는다
        /// (focus가 있으면 그 유닛, 없으면 조건에 맞는 체력 낮은 유닛).
        /// </summary>
        List<Unit> TargetsOf(AbilityDef ab, Team team, Vector2Int target, List<Vector2Int> tiles, Unit focus)
        {
            if (ab.Area == AreaKind.Single &&
                (ab.Target == TargetKind.Enemy || ab.Target == TargetKind.Ally || ab.Target == TargetKind.AllyUnit))
            {
                Unit one = focus != null && !focus.Dead && focus.Pos == target ? focus : null;
                if (one == null)
                {
                    // 적을 먼저 노리고, 없으면 방해물/망가진 건물
                    if (ab.Target == TargetKind.Enemy) one = PickAt(target, u => Hostile(u.Team, team)) ?? PickAt(target, u => u.Team != team)
                                                             ?? PickAt(target, u => u.Team == team && !u.Def.IsPortal);
                    else if (ab.Target == TargetKind.Ally) one = PickAt(target, u => u.Team == team);
                    else one = PickAt(target, u => u.Team == team && !u.IsBuilding);
                }
                return one != null ? new List<Unit> { one } : new List<Unit>();
            }
            var list = new List<Unit>();
            foreach (var t in tiles) list.AddRange(UnitsAt(t));
            return list;
        }

        bool NearAlly(Vector2Int p, Team team)
        {
            if (team == Team.Player && Map.Get(p) == TileType.Spawn) return true;
            foreach (var u in Units) if (u.Team == team && Chebyshev(u.Pos, p) <= 1) return true;
            return false;
        }

        public List<Vector2Int> AreaTiles(AbilityDef ab, Unit caster, Team team, Vector2Int target)
        {
            var tiles = new List<Vector2Int>();
            int n = Mathf.Max(0, ab.AreaSize);
            switch (ab.Area)
            {
                case AreaKind.Single:
                    tiles.Add(target);
                    break;
                case AreaKind.Diamond:
                    for (int dx = -n; dx <= n; dx++)
                    for (int dy = -n; dy <= n; dy++)
                        if (Mathf.Abs(dx) + Mathf.Abs(dy) <= n) tiles.Add(target + new Vector2Int(dx, dy));
                    break;
                case AreaKind.Square:
                    for (int dx = -n; dx <= n; dx++)
                    for (int dy = -n; dy <= n; dy++)
                        tiles.Add(target + new Vector2Int(dx, dy));
                    break;
                case AreaKind.Sides:
                {
                    var dir = DominantDir(caster != null ? caster.Pos : target + Vector2Int.up, target);
                    var perp = new Vector2Int(-dir.y, dir.x);
                    tiles.Add(target);
                    for (int i = 1; i <= n; i++) { tiles.Add(target + perp * i); tiles.Add(target - perp * i); }
                    break;
                }
                case AreaKind.Pierce:
                {
                    var dir = DominantDir(caster != null ? caster.Pos : target + Vector2Int.up, target);
                    for (int i = 0; i <= n; i++) tiles.Add(target + dir * i);
                    break;
                }
                case AreaKind.AroundSelf:
                {
                    var c = caster != null ? caster.Pos : target;
                    for (int dx = -n; dx <= n; dx++)
                    for (int dy = -n; dy <= n; dy++)
                        tiles.Add(c + new Vector2Int(dx, dy));
                    break;
                }
                case AreaKind.AllAllies:
                    foreach (var u in Units) if (u.Team == team) tiles.Add(u.Pos);
                    break;
                case AreaKind.AllEnemies:
                    foreach (var u in Units) if (Hostile(u.Team, team)) tiles.Add(u.Pos);
                    break;
            }
            tiles.RemoveAll(t => !Map.IsWalkable(t));
            return tiles;
        }

        static Vector2Int DominantDir(Vector2Int from, Vector2Int to)
        {
            var d = to - from;
            if (d == Vector2Int.zero) return Vector2Int.right;
            return Mathf.Abs(d.x) >= Mathf.Abs(d.y) ? new Vector2Int((int)Mathf.Sign(d.x), 0) : new Vector2Int(0, (int)Mathf.Sign(d.y));
        }

        static bool Affected(EffectDef e, Unit u, Unit caster, Team team)
        {
            switch (e.Affects)
            {
                case Affects.Enemies: return u.Team != team && !(team == Team.Player && IsFriendlyNpc(u));   // 아군의 범위 공격은 우호 NPC를 피한다
                case Affects.Allies: return u.Team == team;
                case Affects.Self: return u == caster;
                default: return true;
            }
        }

        static bool IsHarmfulEffect(EffectDef e) =>
            e.Kind == EffectKind.Damage || e.Kind == EffectKind.Dot || e.Kind == EffectKind.Stun || e.Kind == EffectKind.Knockback || e.Kind == EffectKind.Pull;

        /// <summary>
        /// 원거리 공격 사선: 벽과 높은 방해물(임시 벽 등)이 가로막는다. 낮은 방해물/망가진 건물/유닛은 넘어서 쏜다.
        /// </summary>
        public bool LineOfFire(Vector2Int a, Vector2Int b)
        {
            if (!LineOfSight(a, b)) return false;
            int n = Mathf.Max(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y));
            for (int i = 1; i < n; i++)
            {
                float k = (float)i / n;
                var p = new Vector2Int(Mathf.RoundToInt(Mathf.Lerp(a.x, b.x, k)), Mathf.RoundToInt(Mathf.Lerp(a.y, b.y, k)));
                foreach (var u in Units)
                    if (u.Pos == p && !u.Dead && u.Def.IsObstacle && !u.Def.LowObstacle && !u.Broken) return false;
            }
            return true;
        }

        /// <summary>
        /// 아군 오사: 플레이어의 범위 공격(유닛 스킬/스킬 카드)은 범위 안의 아군도 맞는다.
        /// 단, 회복/버프가 섞인 스킬(신성 폭발 등)은 아군을 치지 않고, 본진 제단과 시전자 자신은 맞지 않는다.
        /// </summary>
        public static bool FriendlyFire(AbilityDef ab, Team team)
        {
            // 공격은 팀 구분 없이 범위/대상 안의 모두에게 (적의 범위 공격도 적끼리 맞음). 회복·버프는 아군에게만
            if (ab == null) return false;
            if (ab.Area == AreaKind.AllEnemies || ab.Area == AreaKind.AllAllies) return false;
            bool harm = false;
            foreach (var e in ab.Effects)
            {
                if (e.Affects == Affects.Allies) return false;
                if (IsHarmfulEffect(e)) harm = true;
            }
            return harm;
        }

        static bool HitsByFriendlyFire(EffectDef e, Unit u, Unit caster, Team team, bool ff) =>
            ff && u.Team == team && u != caster && !u.Def.IsPortal && e.Affects == Affects.Enemies && IsHarmfulEffect(e);

        /// <summary>스킬이 피해를 주는지 (미리보기 색상용).</summary>
        /// <summary>대화할 수 있는 우호 NPC (상인/의뢰인/검객/순례자/비석/암흑 상인). 방해물·도적은 아님.</summary>
        public static bool IsFriendlyNpc(Unit u) => u != null && u.IsNpc && u.IsNeutral && !u.IsObstacle;

        public static bool IsHarmful(AbilityDef ab)
        {
            if (ab == null) return false;
            foreach (var e in ab.Effects)
                if (e.Kind == EffectKind.Damage || e.Kind == EffectKind.Dot || e.Kind == EffectKind.Stun) return true;
            return false;
        }

        // ── 시전 ──────────────────────────────────────────
        public IEnumerator Cast(AbilityDef ab, Unit caster, Team team, Vector2Int target, Unit focus = null)
        {
            string who = caster != null ? caster.Def.Name : "스킬 카드";
            AddLog($"{who}: {ab.Name}");

            lastAttacker = caster;
            // 스킬 카드는 낮/밤에 따라 효과가 강해지거나 약해진다
            castTimeMult = caster == null ? CardTimeMult(ab.Id) : 1f;
            if (!Mathf.Approximately(castTimeMult, 1f))
                AddLog(castTimeMult > 1f ? $"<color=#9fe89f>{(IsNight ? "밤" : "낮")}의 힘: {ab.Name} 효과 +{Mathf.RoundToInt((castTimeMult - 1f) * 100)}%</color>"
                                         : $"<color=#ff9a7a>{(IsNight ? "밤" : "낮")}이라 {ab.Name} 효과 -{Mathf.RoundToInt((1f - castTimeMult) * 100)}%</color>");
            if (caster != null)
            {
                caster.Ap -= ApCostOf(ab, caster);
                caster.Mp = Mathf.Max(0, caster.Mp - ab.MpCost);
                caster.ActionsThisTurn.Add(ab.Name);
                RememberAttack(caster, ab);
                if (caster.Stealthed && (IsHarmful(ab) || HasPull(ab))) BreakStealth(caster, "공격");
                caster.AttackedThisTurn = true;
                if (caster.Controllable && (IsHarmful(ab) || HasPull(ab))) caster.MoveSpent = true;   // 공격하면 이번 턴엔 더 못 움직임
                if (target != caster.Pos) caster.FaceTowards(GridToWorld(target));
                float windup = caster.IsBuilding ? 0.1f : caster.PlayAction(ab.Anim, ab.Id);
                yield return new WaitForSeconds(windup);
            }
            else yield return new WaitForSeconds(0.1f);

            Vector3 targetWorld = GridToWorld(target) + Vector3.up * 0.6f;
            if (ab.Projectile && caster != null && target != caster.Pos)
                yield return Projectile(caster, targetWorld, ab);

            var tiles = AreaTiles(ab, caster, team, target);
            if (ab.CastVfx != null && caster != null && tiles.Count > 0)
            {
                // 화염 방사처럼 시전자 앞에서 범위 끝 쪽으로 뿜는다
                var from = caster.transform.position + Vector3.up * 0.55f;
                var dir = GridToWorld(tiles[tiles.Count - 1]) + Vector3.up * 0.45f - from;
                Art.VfxDir(ab.CastVfx, from + dir.normalized * 0.25f, dir, ab.CastVfxScale, 1.4f, root);
                yield return new WaitForSeconds(0.3f);
            }
            PlayImpact(ab, caster, target, tiles);
            var victims = TargetsOf(ab, team, target, tiles, focus);

            // 명중/치명타 판정: 해로운 효과를 받는 대상마다 한 번씩 (카드는 항상 명중)
            var rolls = new Dictionary<Unit, HitRoll>();
            bool harmful = IsHarmful(ab) || HasPull(ab), dealsDamage = false, anyCrit = false;
            bool ff = FriendlyFire(ab, team);
            foreach (var e in ab.Effects) if (e.Kind == EffectKind.Damage) dealsDamage = true;
            if (harmful)
                foreach (var u in victims)
                {
                    if (u == null || u.Dead || u == caster) continue;
                    if (u.Team == team && !(ff && !u.Def.IsPortal)) continue;
                    var r = RollHit(caster, u);
                    rolls[u] = r;
                    if (!r.Hit) ShowMiss(u, caster);
                    anyCrit |= r.Crit;
                }
            if (anyCrit && caster != null) caster.PlayCritLunge();

            foreach (var e in ab.Effects)
            {
                if (e.Kind == EffectKind.Summon)
                {
                    DoSummon(e, team, target);
                    continue;
                }
                if (e.Kind == EffectKind.PlaceTrap)
                {
                    PlacePlayerTrap(target, caster);
                    continue;
                }
                if (e.Affects == Affects.Self)
                {
                    if (caster != null && !caster.Dead) ApplyEffect(e, caster, caster, team);
                    continue;
                }
                foreach (var u in victims)
                {
                    if (u == null || u.Dead) continue;
                    bool friendly = HitsByFriendlyFire(e, u, caster, team, ff);
                    if (!friendly && !Affected(e, u, caster, team)) continue;
                    if (friendly && rolls.ContainsKey(u) && rolls[u].Hit && e == FirstHarmful(ab))
                        AddPopup(u, "아군 피해!", new Color(1f, 0.55f, 0.35f));
                    rolls.TryGetValue(u, out var roll);
                    if (rolls.ContainsKey(u) && !roll.Hit && IsHarmfulEffect(e)) continue;   // 빗나감
                    ApplyEffect(e, u, caster, team, roll.Crit);
                }
            }

            // 공격의 기절 확률 (맞힌 대상에게만)
            int stunOnHit = dealsDamage ? StunChance(caster) : 0;
            if (dealsDamage && ambushStrike) stunOnHit = Mathf.Min(100, stunOnHit + Database.AmbushStunBonus);   // 기습: 기절이 더 잘 걸림
            if (stunOnHit > 0)
                foreach (var kv in rolls)
                    if (kv.Value.Hit && kv.Key != null && !kv.Key.Dead && !kv.Key.IsBuilding && Random.Range(0, 100) < stunOnHit)
                        TryStun(kv.Key, Database.StunOnHitTurns, "강타!");
            // 행군 중인 웨이브가 공격받으면 무리가 흩어져 싸운다
            if (harmful)
                foreach (var u in victims)
                    if (u != null && u.WaveId > 0 && u.Team != team) EngageWave(u.WaveId, u);
            if (harmful && caster != null && caster.WaveId > 0) EngageWave(caster.WaveId, caster);
            if (harmful && victims.Count > 0) { var v0 = victims.Find(v => v != null && v.IsPlayer); if (v0 != null) NoteBattleAt(v0.Pos); }
            // 다층: 큰 범위 스킬은 위아래 층 같은 자리에도 절반 피해
            if (harmful) VerticalSplash(ab, caster, team, tiles);
            lastAttacker = null;   // 함정/도트 피해가 이전 공격자로 반격하지 않도록
            yield return new WaitForSeconds(0.35f);
        }

        static bool HasPull(AbilityDef ab)
        {
            foreach (var e in ab.Effects) if (e.Kind == EffectKind.Pull) return true;
            return false;
        }

        static EffectDef FirstHarmful(AbilityDef ab)
        {
            foreach (var e in ab.Effects) if (IsHarmfulEffect(e)) return e;
            return null;
        }

        void PlayImpact(AbilityDef ab, Unit caster, Vector2Int target, List<Vector2Int> tiles)
        {
            if (string.IsNullOrEmpty(ab.ImpactVfx)) return;
            if (ab.Area == AreaKind.AllAllies || ab.Area == AreaKind.AllEnemies)
            {
                foreach (var t in tiles) Art.Vfx(ab.ImpactVfx, GridToWorld(t) + Vector3.up * 0.3f, 0.35f * ab.ImpactScale, 2f, root);
                return;
            }
            var center = ab.Area == AreaKind.AroundSelf && caster != null ? caster.Pos : target;
            float scale = ab.ImpactScale * (ab.Area == AreaKind.Single ? 0.45f : 0.45f + 0.35f * ab.AreaSize);
            if (Art.Vfx(ab.ImpactVfx, GridToWorld(center) + Vector3.up * 0.4f, scale, 2.5f, root) == null)
            {
                // 이펙트 에셋이 없을 때 대체: 빛나는 구
                var harmful = IsHarmful(ab);
                StartCoroutine(Burst(GridToWorld(center) + Vector3.up * 0.5f, harmful ? new Color(1f, 0.5f, 0.2f) : HealColor,
                    ab.Area == AreaKind.Single ? 0.6f : 1.2f + ab.AreaSize));
            }
        }

        IEnumerator Burst(Vector3 pos, Color c, float size)
        {
            var go = Gfx.Prim(PrimitiveType.Sphere, root, pos, Vector3.one * 0.1f, c, false, 3f, "Burst");
            for (float t = 0; t < 1f;)
            {
                t = Mathf.Min(1f, t + Time.deltaTime / 0.3f);
                go.transform.localScale = Vector3.one * Mathf.Lerp(0.1f, size, t);
                yield return null;
            }
            Destroy(go);
        }

        bool inCounter;

        float castTimeMult = 1f;

        void ApplyEffect(EffectDef e, Unit u, Unit caster, Team team, bool crit = false)
        {
            if (caster == null && !Mathf.Approximately(castTimeMult, 1f) && e.Amount > 0 &&
                (e.Kind == EffectKind.Damage || e.Kind == EffectKind.Heal || e.Kind == EffectKind.Dot || e.Kind == EffectKind.Regen))
            {
                e = e.Clone();
                e.Amount = Mathf.Max(1, Mathf.RoundToInt(e.Amount * castTimeMult));
            }
            if (e.Kind != EffectKind.Damage) StatChanged(u);   // 버프/디버프/회복도 능력치 변화
            string src = caster != null ? caster.Def.Name : "스킬";
            switch (e.Kind)
            {
                case EffectKind.Damage:
                {
                    int dmg = e.Amount + (e.AddAtk ? EffectiveAtk(caster) : 0);
                    if (crit && caster != null) dmg = Mathf.Max(dmg + 1, Mathf.RoundToInt(dmg * caster.Def.CritDamage / 100f));
                    dmg = ApplyDefense(u, dmg);   // 방어력 (최소 1)
                    dmg = GangUpDamage(u, caster, dmg);   // 포위 한계: 이번 턴 5번째 이후 공격자는 피해 감소
                    if (dmg > 0) DealDamage(u, dmg, src, caster != null ? caster.transform.position : (Vector3?)null, true, crit);
                    break;
                }
                case EffectKind.Heal:
                    HealUnit(u, e.Amount);
                    break;
                case EffectKind.Dot:
                    if (u.IsBuilding) break;
                    u.Statuses.Add(new Status { Kind = StatusKind.Dot, Amount = e.Amount, Turns = e.Duration + (ambushStrike ? Database.AmbushDebuffTurns : 0), Label = e.Label });
                    AddPopup(u, $"{e.Label}!", new Color(0.6f, 1f, 0.3f));
                    break;
                case EffectKind.Stun:
                    TryStun(u, e.Duration + (ambushStrike ? Database.AmbushDebuffTurns : 0));
                    break;
                case EffectKind.AtkBuff:
                    if (u.IsBuilding) break;
                    u.Statuses.Add(new Status { Kind = StatusKind.AtkBuff, Amount = e.Amount, Turns = e.Duration });
                    AddPopup(u, $"공격 +{e.Amount}", BuffColor);
                    break;
                case EffectKind.Shield:
                    u.Shield += e.Amount;
                    AddPopup(u, $"보호막 +{e.Amount}", new Color(0.6f, 0.85f, 1f));
                    break;
                case EffectKind.GainAp:
                    if (u.IsBuilding) break;
                    if (u.Rolled) u.Ap += e.Amount;
                    else u.BonusAp += e.Amount;
                    AddPopup(u, $"AP +{e.Amount}", BuffColor);
                    break;
                case EffectKind.Gems:
                    GainGems(u, e.Amount, "다운잼 주머니");
                    if (u.Hunger > 0 || u.Starve > 0)
                    {
                        u.Hunger = 0;
                        if (u.Starve > 0) { u.Starve--; u.StarveRecover = 0; }
                        AddPopup(u, u.Starve > 0 ? $"굶주림 -1 ({u.Starve})" : "배고픔 해소", GemColor);
                        if (u.Hp > u.MaxHp) u.Hp = u.MaxHp;
                    }
                    break;
                case EffectKind.Stealth:
                    if (u.IsBuilding) break;
                    u.Statuses.RemoveAll(s => s.Kind == StatusKind.Stealth);
                    u.Statuses.Add(new Status { Kind = StatusKind.Stealth, Turns = e.Duration, Label = "은신" });
                    AddPopup(u, "은신", new Color(0.7f, 0.6f, 1f));
                    ApplyFogToUnits();
                    break;
                case EffectKind.Regen:
                    u.Statuses.Add(new Status { Kind = StatusKind.Regen, Amount = e.Amount, Turns = e.Duration, Label = "재생" });
                    AddPopup(u, "재생", HealColor);
                    break;
                case EffectKind.Cleanse:
                {
                    int n = u.Statuses.RemoveAll(s => s.Kind == StatusKind.Dot || s.Kind == StatusKind.Stun || (s.Kind == StatusKind.AtkBuff && s.Amount < 0));
                    if (u.StunnedThisTurn)
                    {
                        // 턴 시작에 기절해 굴리지 못한 유닛: 기절 전 상태(굴리기 전)로 되돌린다.
                        // 턴 중에 기절한 유닛(이미 행동 완료 등)은 StunnedThisTurn이 아니므로 상태 그대로.
                        u.StunnedThisTurn = false;
                        n++;
                        if (u.Team == Team.Player && Phase == GamePhase.Player)
                        {
                            u.Rolled = u.Def.IsWagon;
                            u.Ap = 0;
                            if (u.Locked) ApplyLockedTurn(u);
                            else if (u.Vigil) u.Rolled = true;
                        }
                    }
                    AddPopup(u, n > 0 ? "정화!" : "정화 (해제할 상태 없음)", new Color(0.9f, 0.95f, 1f));
                    break;
                }
                case EffectKind.Knockback:
                    if (caster != null && !u.Dead) Knockback(u, caster.Pos, e.Amount);
                    break;
                case EffectKind.Pull:
                    if (caster != null && !u.Dead) Pull(u, caster, e.Amount);
                    break;
            }
        }

        /// <summary>피해. from = 공격이 날아온 위치 (피 튀는 방향), fx = 피/파편 연출 여부 (도트 피해는 false).</summary>
        public void DealDamage(Unit t, int dmg, string source, Vector3? from = null, bool fx = true, bool crit = false)
        {
            if (t == null || t.Dead || dmg <= 0) return;
            if (DevInvincible && t.IsPlayer) { AddPopup(t, "무적", new Color(0.7f, 1f, 0.7f)); return; }   // 개발자: 아군 무적
            if (t == Boss && GenTuning.BossWakeHit) WakeBoss($"공격을 받은 {BossName}이(가) 분노했습니다");
            // 대치 판정: 플레이어와 적 사이에 피해가 오가면 교전으로 친다
            var src0 = lastAttacker;
            if ((t.Team == Team.Enemy && (src0 == null || src0.IsPlayer)) || (t.IsPlayer && src0 != null && src0.Team == Team.Enemy))
                lastEngageTurn = Turn;
            bool guarded = t.Stance == Stance.Guard;
            if (guarded && t.Def.GuardReduce > 0)   // 방어 태세: 유닛별 감소율 (최소 1)
                dmg = Mathf.Max(1, dmg - Mathf.RoundToInt(dmg * t.Def.GuardReduce / 100f));
            if (IsAmbushing(t)) { t.Stance = Stance.None; ApplyFogToUnits(); }   // 맞으면 매복이 풀림
            if (t.Stealthed) BreakStealth(t, "피격");
            StatChanged(t);
            int absorbed = Mathf.Min(t.Shield, dmg);
            t.Shield -= absorbed;
            dmg -= absorbed;
            t.Hp -= dmg;
            t.Flash(crit ? new Color(1f, 0.95f, 0.6f) : new Color(1f, 0.3f, 0.25f));
            var hitFrom = from ?? (t.transform.position + Cam.transform.forward * -1f);
            if (!t.IsBuilding) t.PlayHit(hitFrom, crit);
            if (fx) HitFx(t, hitFrom, dmg, crit);
            string text = (absorbed > 0 ? $"-{dmg} (막음 {absorbed})" : $"-{dmg}") + (guarded ? " 방어" : "");
            AddPopup(t, crit ? $"치명타! {text}" : text, crit ? CritColor : DamageColor, crit);
            AddLog($"{source} → {t.Def.Name} {dmg} 피해" + (crit ? " <color=#ffd34d>(치명타)</color>" : "") + (absorbed > 0 ? $" (보호막 {absorbed})" : ""));
            if (crit && !t.Hidden) AudioManager.Sfx(Sounds.CritHit, 0.85f);
            if (t.Team == Team.Enemy) t.Aggro = true;
            if (t.Def.Fleer && !t.Spooked && (src0 == null || src0.IsPlayer)) t.Spooked = true;   // 황금 고블린: 아군에게 맞으면 도망치기 시작
            if (fx) FeelHit(t, dmg, crit, t.Hp <= 0);
            if (crit && t.Team == Team.Enemy) Achievements.AddCrit();
            // 도적: 맞히면 골드를 빼앗는다
            if (src0 != null && src0.Def.StealGold > 0 && t.IsPlayer && !t.IsBuilding && dmg > 0 && Gold > 0)
            {
                int stolen = Mathf.Min(Gold, src0.Def.StealGold);
                Gold -= stolen;
                AddPopup(src0, $"-{stolen} 골드 강탈!", new Color(1f, 0.75f, 0.2f));
                AddLog($"<color=#ffb040>{src0.Def.Name}이(가) 골드 {stolen}을(를) 빼앗았습니다!</color>");
            }
            if (t.Hp <= 0) { Kill(t); return; }
            // 공격을 받음 (도트·함정은 lastAttacker가 없음): 내 턴이면 더 이동할 수 없고, 반격 대기 중이면 공격자를 노린다
            if (src0 != null && src0.Team != t.Team && t.Controllable)
            {
                if (Phase == GamePhase.Player) t.MoveSpent = true;
                OnVigilHit(t, src0);
            }
            // 방어 반격: 인접한 공격자에게
            var atk = lastAttacker;
            if (guarded && t.Def.GuardCounter > 0 && !inCounter && atk != null && !atk.Dead && atk != t && atk.Team != t.Team && Manhattan(atk.Pos, t.Pos) <= 1)
            {
                inCounter = true;
                AddPopup(t, "반격!", new Color(0.6f, 0.8f, 1f));
                DealDamage(atk, t.Def.GuardCounter, $"{t.Def.Name} 반격", t.transform.position);
                inCounter = false;
            }
        }

        void HealUnit(Unit u, int amount)
        {
            int healed = Mathf.Min(amount, u.MaxHp - u.Hp);
            if (healed <= 0) return;
            StatChanged(u);
            u.Hp += healed;
            u.Flash(new Color(0.5f, 1f, 0.6f));
            AddPopup(u, $"+{healed}", HealColor);
        }

        void Knockback(Unit u, Vector2Int from, int tiles)
        {
            if (u.IsBuilding) return;
            if (u.Def.Boss || u.Def.Unstoppable) { AddPopup(u, "버팀!", new Color(0.85f, 0.85f, 0.85f)); return; }
            if (u.Stance == Stance.Guard) { AddPopup(u, "버팀! (방어)", new Color(0.6f, 0.8f, 1f)); return; }
            StatChanged(u);
            var dir = DominantDir(from, u.Pos);
            if (u.IsPlayer) synDirty = true;
            for (int i = 0; i < tiles; i++)
            {
                var dest = u.Pos + dir;
                bool pit = Map.Get(dest) == TileType.Pit;
                var hitUnit = UnitAtLayer(dest, u.Flying);
                if (!Map.IsWalkable(dest) || hitUnit != null)
                {
                    DealDamage(u, 1, "충돌");
                    if (hitUnit != null && hitUnit.IsObstacle) DealDamage(hitUnit, 1, "충돌");   // 방해물에 부딪히면 방해물도 부서짐
                    return;
                }
                u.Pos = dest;
                StartCoroutine(SlideTo(u, GridToWorld(dest)));
                if (pit && !u.Flying && TryVoidFall(u)) return;   // 뚫린 층: 아래층으로 떨어짐
                if (pit && !u.Flying)
                {
                    // 바닥 없는 칸으로 밀려나면 추락
                    AddPopup(u, "추락!", new Color(0.8f, 0.8f, 0.8f));
                    AddLog($"{u.Def.Name}이(가) 낭떠러지로 떨어졌습니다!");
                    u.Hp = 0;
                    Kill(u);
                    return;
                }
                if (!u.Flying && Map.Traps.TryGetValue(dest, out var trap))
                {
                    TriggerTrap(u, dest, trap);
                    if (u.Dead) return;
                }
            }
        }

        /// <summary>
        /// 끌어당기기: 대상을 시전자 쪽으로 tiles칸 당긴다. 시전자 바로 앞이나 막힌 칸에서 멈춘다 (충돌 피해 없음).
        /// 낭떠러지 위로 끌려간 지상 유닛은 추락, 함정 위를 지나면 발동.
        /// </summary>
        void Pull(Unit u, Unit caster, int tiles)
        {
            if (u.IsBuilding) return;
            if (u.Def.Boss || u.Def.Unstoppable) { AddPopup(u, "버팀!", new Color(0.85f, 0.85f, 0.85f)); return; }
            if (u.Stance == Stance.Guard) { AddPopup(u, "버팀! (방어)", new Color(0.6f, 0.8f, 1f)); return; }
            if (u.Def.Heavy) { AddPopup(u, "너무 무거움!", new Color(0.85f, 0.85f, 0.85f)); return; }
            // 저항: 튼튼할수록 잘 버틴다 (체력 5 → 30%, 10 → 40%, 최대 60%)
            if (Random.Range(0, 100) < Mathf.Min(60, 20 + u.Def.MaxHp * 2))
            {
                AddPopup(u, "저항!", new Color(0.85f, 0.85f, 0.85f));
                AddLog($"{u.Def.Name}이(가) 버텨 끌려가지 않았습니다");
                return;
            }
            StatChanged(u);
            var dir = DominantDir(u.Pos, caster.Pos);
            bool moved = false;
            for (int i = 0; i < tiles; i++)
            {
                var dest = u.Pos + dir;
                if (dest == caster.Pos || Manhattan(dest, caster.Pos) == 0) break;
                if (!Map.IsWalkable(dest) || UnitAtLayer(dest, u.Flying) != null) break;
                u.Pos = dest;
                moved = true;
                StartCoroutine(SlideTo(u, GridToWorld(dest)));
                if (Map.Get(dest) == TileType.Pit && !u.Flying && TryVoidFall(u)) return;
                if (Map.Get(dest) == TileType.Pit && !u.Flying)
                {
                    AddPopup(u, "추락!", new Color(0.8f, 0.8f, 0.8f));
                    AddLog($"{u.Def.Name}이(가) 끌려가다 낭떠러지로 떨어졌습니다!");
                    u.Hp = 0;
                    Kill(u);
                    return;
                }
                if (!u.Flying && Map.Traps.TryGetValue(dest, out var trap))
                {
                    TriggerTrap(u, dest, trap);
                    if (u.Dead) return;
                }
            }
            if (moved)
            {
                AddPopup(u, "끌려감!", new Color(0.8f, 0.8f, 0.9f));
                if (u.IsPlayer) synDirty = true;
                if (u.IsPlayer) UpdateFog();
            }
        }

        IEnumerator SlideTo(Unit u, Vector3 to)
        {
            Vector3 from = u.transform.position;
            for (float t = 0; t < 1f;)
            {
                t = Mathf.Min(1f, t + Time.deltaTime / 0.15f);
                if (u == null) yield break;
                u.transform.position = Vector3.Lerp(from, to, t);
                yield return null;
            }
        }

        void DoSummon(EffectDef e, Team team, Vector2Int target)
        {
            var def = Database.Unit(e.SummonId);
            if (def == null) return;
            var spots = new List<Vector2Int>();
            if (IsFreeTile(target, def.Flying)) spots.Add(target);
            foreach (var d in Dirs) if (IsFreeTile(target + d, def.Flying)) spots.Add(target + d);

            for (int i = 0; i < e.Count && i < spots.Count; i++)
            {
                var s = SpawnUnit(def, team, spots[i]);
                s.Aggro = true;
                s.Rolled = true;   // 소환된 유닛은 다음 턴부터 행동
                if (team == Team.Player) s.SummonSick = true;
                AddPopup(s, "소환!", new Color(0.7f, 0.6f, 1f));
                AddLog($"{def.Name} 소환");
                StartCoroutine(PopIn(s));
            }
        }

        IEnumerator PopIn(Unit u)
        {
            for (float x = 0; x < 1f;)
            {
                x = Mathf.Min(1f, x + Time.deltaTime / 0.3f);
                if (u == null) yield break;
                float s = x < 0.7f ? x / 0.7f * 1.12f : Mathf.Lerp(1.12f, 1f, (x - 0.7f) / 0.3f);
                u.transform.localScale = Vector3.one * Mathf.Max(0.01f, s);
                yield return null;
            }
        }

        /// <summary>발사체 굵기 보정: 360px 기준으로 맞춘 굵기를 현재 픽셀 단계에 맞춰 키우거나 줄인다 (항상 1~2픽셀 이상 보이게).</summary>
        static float ProjectilePixelK => 360f / Mathf.Max(120, PixelResolution);

        IEnumerator Projectile(Unit caster, Vector3 to, AbilityDef ab)
        {
            Vector3 from = caster.transform.position + Vector3.up * (caster.VisualHeight * 0.65f);
            GameObject p = null;
            bool shaft = false;
            // 화살 모델 (화살 색 발사체는 모델이 없어도 m_arrow를 시도)
            string model = ab.ProjectileModel ?? (string.IsNullOrEmpty(ab.ProjectileVfx) && ab.ProjectileColor == Database.ArrowColor ? "m_arrow" : null);
            if (model != null)
            {
                p = Art.SpawnPointing(model, root, 0.6f);
                if (p != null)
                {
                    p.transform.position = from;
                    shaft = true;
                    // 실제 화살 굵기는 픽셀화 화면에서 사라지므로 단면을 두껍게 + 뒤에 짧은 빛 꼬리
                    p.transform.localScale = new Vector3(2.6f * ProjectilePixelK, 2.6f * ProjectilePixelK, 0.6f);   // 길이 절반 (꼬리도 함께 절반)
                    var trail = Gfx.PrimShared(PrimitiveType.Cube, p.transform, Gfx.SharedMat(new Color(1f, 0.92f, 0.7f), 2f), "ArrowTrail");
                    trail.transform.localPosition = new Vector3(0f, 0f, -0.45f);
                    trail.transform.localRotation = Quaternion.identity;
                    trail.transform.localScale = new Vector3(0.012f * ProjectilePixelK, 0.012f * ProjectilePixelK, 0.4f);
                }
            }
            if (p == null && !string.IsNullOrEmpty(ab.ProjectileVfx)) p = Art.Vfx(ab.ProjectileVfx, from, 0.3f, 0f, root);
            if (p == null)
            {
                shaft = true;
                // 화살/마력탄: 진행 방향으로 늘린 가는 막대 (구체 대신)
                p = Gfx.PrimShared(PrimitiveType.Cube, root, Gfx.SharedMat(ab.ProjectileColor, 2.5f), "Projectile");
                p.transform.localScale = new Vector3(0.045f * ProjectilePixelK, 0.045f * ProjectilePixelK, 0.21f);
                p.transform.position = from;
            }

            float dist = Vector3.Distance(from, to);
            // 8fps 스톱 모션 (유닛 애니메이션과 같은 느낌): 위치는 1/8초마다 한 번씩만 바뀐다. 최소 3프레임
            float step = 1f / ModelAnimator.Fps;
            int frames = Mathf.Max(3, Mathf.CeilToInt(Mathf.Max(0.15f, dist / 11f) / step));
            float dur = frames * step;
            float arc = Mathf.Min(0.8f, dist * 0.12f);
            Vector3 Arc(float x) => Vector3.Lerp(from, to, x) + Vector3.up * (Mathf.Sin(x * Mathf.PI) * arc);
            if (shaft) p.transform.rotation = Quaternion.LookRotation(Arc(0.05f) - from);
            int shown = -1;
            for (float t = 0; t < dur;)
            {
                t += Time.deltaTime;
                if (p == null) yield break;
                int f = Mathf.Min(frames, Mathf.FloorToInt(t / step) + 1);
                if (f != shown)
                {
                    shown = f;
                    float x = f / (float)frames;
                    var np = Arc(x);
                    // 방향: 이 프레임에서 다음으로 가는 접선
                    var ahead = Arc(Mathf.Min(1f, x + 0.02f)) - np;
                    if (ahead.sqrMagnitude < 0.000001f) ahead = np - Arc(Mathf.Max(0f, x - 0.02f));
                    if (shaft && ahead.sqrMagnitude > 0.000001f) p.transform.rotation = Quaternion.LookRotation(ahead);
                    p.transform.position = np;
                }
                yield return null;
            }
            if (p != null) Destroy(p);
        }

        // ── 상태이상 ──────────────────────────────────────
        /// <summary>해당 진영 턴 시작: 도트/재생 적용, 기절 판정, 지속 시간 감소.</summary>
        IEnumerator TickStatuses(Team side)
        {
            bool any = false;
            foreach (var u in Units.FindAll(x => x.Team == side))
            {
                if (u.Dead) continue;
                u.StunnedThisTurn = u.HasStatus(StatusKind.Stun);
                foreach (var s in u.Statuses.ToArray())
                {
                    if (u.Dead) break;
                    if (s.Kind == StatusKind.Dot) { DealDamage(u, s.Amount, s.Label, null, false); any = true; }
                    else if (s.Kind == StatusKind.Regen) { HealUnit(u, s.Amount); any = true; }
                }
                if (u.Dead) continue;
                foreach (var s in u.Statuses) s.Turns--;
                foreach (var s in u.Statuses)
                    if (s.Kind == StatusKind.Trial && s.Turns <= 0) { GrantTrialReward(u, s); any = true; }
                u.Statuses.RemoveAll(s => s.Turns <= 0);
            }
            if (any) yield return new WaitForSeconds(0.5f);
        }
    }
}
