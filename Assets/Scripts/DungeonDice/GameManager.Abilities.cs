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
                if (hid != null && hid.IsPlayer && IsAmbushing(hid)) return false;
            }
            if (team == Team.Player && ab.Target == TargetKind.Enemy && PickAt(t, u => u.Team != team && Seen(u)) == null)
                return false;   // 보이지 않는(매복한) 적은 노릴 수 없다

            if (caster != null)
            {
                if (ab.Target == TargetKind.Self) return t == caster.Pos;
                if (Manhattan(caster.Pos, t) > ab.Range) return false;
            }
            else if (ab.Target == TargetKind.EmptyTile && !NearAlly(t, team))
                return false;

            switch (ab.Target)
            {
                case TargetKind.Enemy: return PickAt(t, u => u.Team != team) != null;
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
                    if (ab.Target == TargetKind.Enemy) one = PickAt(target, u => u.Team != team);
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
                    foreach (var u in Units) if (u.Team != team) tiles.Add(u.Pos);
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
                case Affects.Enemies: return u.Team != team;
                case Affects.Allies: return u.Team == team;
                case Affects.Self: return u == caster;
                default: return true;
            }
        }

        /// <summary>스킬이 피해를 주는지 (미리보기 색상용).</summary>
        public static bool IsHarmful(AbilityDef ab)
        {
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
            if (caster != null)
            {
                caster.Ap -= ab.ApCost;
                caster.Mp = Mathf.Max(0, caster.Mp - ab.MpCost);
                caster.ActionsThisTurn.Add(ab.Name);
                caster.AttackedThisTurn = true;
                if (target != caster.Pos) caster.FaceTowards(GridToWorld(target));
                float windup = caster.IsBuilding ? 0.1f : caster.PlayAction(ab.Anim);
                yield return new WaitForSeconds(windup);
            }
            else yield return new WaitForSeconds(0.1f);

            Vector3 targetWorld = GridToWorld(target) + Vector3.up * 0.6f;
            if (ab.Projectile && caster != null && target != caster.Pos)
                yield return Projectile(caster, targetWorld, ab);

            var tiles = AreaTiles(ab, caster, team, target);
            PlayImpact(ab, caster, target, tiles);
            var victims = TargetsOf(ab, team, target, tiles, focus);

            foreach (var e in ab.Effects)
            {
                if (e.Kind == EffectKind.Summon)
                {
                    DoSummon(e, team, target);
                    continue;
                }
                if (e.Affects == Affects.Self)
                {
                    if (caster != null && !caster.Dead) ApplyEffect(e, caster, caster, team);
                    continue;
                }
                foreach (var u in victims)
                {
                    if (u == null || u.Dead || !Affected(e, u, caster, team)) continue;
                    ApplyEffect(e, u, caster, team);
                }
            }
            lastAttacker = null;   // 함정/도트 피해가 이전 공격자로 반격하지 않도록
            yield return new WaitForSeconds(0.35f);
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

        void ApplyEffect(EffectDef e, Unit u, Unit caster, Team team)
        {
            if (e.Kind != EffectKind.Damage) StatChanged(u);   // 버프/디버프/회복도 능력치 변화
            string src = caster != null ? caster.Def.Name : "스킬";
            switch (e.Kind)
            {
                case EffectKind.Damage:
                {
                    int dmg = e.Amount + (e.AddAtk ? EffectiveAtk(caster) : 0);
                    if (dmg > 0) DealDamage(u, dmg, src, caster != null ? caster.transform.position : (Vector3?)null);
                    break;
                }
                case EffectKind.Heal:
                    HealUnit(u, e.Amount);
                    break;
                case EffectKind.Dot:
                    if (u.IsBuilding) break;
                    u.Statuses.Add(new Status { Kind = StatusKind.Dot, Amount = e.Amount, Turns = e.Duration, Label = e.Label });
                    AddPopup(u, $"{e.Label}!", new Color(0.6f, 1f, 0.3f));
                    break;
                case EffectKind.Stun:
                    if (u.IsBuilding || u.Dead) break;
                    u.Statuses.RemoveAll(s => s.Kind == StatusKind.Stun);
                    u.Statuses.Add(new Status { Kind = StatusKind.Stun, Turns = e.Duration });
                    AddPopup(u, "기절!", new Color(0.6f, 0.75f, 1f));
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
                case EffectKind.Regen:
                    u.Statuses.Add(new Status { Kind = StatusKind.Regen, Amount = e.Amount, Turns = e.Duration, Label = "재생" });
                    AddPopup(u, "재생", HealColor);
                    break;
                case EffectKind.Knockback:
                    if (caster != null && !u.Dead) Knockback(u, caster.Pos, e.Amount);
                    break;
            }
        }

        /// <summary>피해. from = 공격이 날아온 위치 (피 튀는 방향), fx = 피/파편 연출 여부 (도트 피해는 false).</summary>
        public void DealDamage(Unit t, int dmg, string source, Vector3? from = null, bool fx = true)
        {
            if (t == null || t.Dead || dmg <= 0) return;
            if (t == Boss) WakeBoss("공격을 받은 오크 족장이 분노했습니다");
            bool guarded = t.Stance == Stance.Guard;
            if (guarded && t.Def.GuardReduce > 0)   // 방어 태세: 유닛별 감소율 (최소 1)
                dmg = Mathf.Max(1, dmg - Mathf.RoundToInt(dmg * t.Def.GuardReduce / 100f));
            if (IsAmbushing(t)) { t.Stance = Stance.None; ApplyFogToUnits(); }   // 맞으면 매복이 풀림
            StatChanged(t);
            int absorbed = Mathf.Min(t.Shield, dmg);
            t.Shield -= absorbed;
            dmg -= absorbed;
            t.Hp -= dmg;
            t.Flash(new Color(1f, 0.3f, 0.25f));
            var hitFrom = from ?? (t.transform.position + Cam.transform.forward * -1f);
            if (!t.IsBuilding) t.PlayHit(hitFrom);
            if (fx) HitFx(t, hitFrom, dmg);
            AddPopup(t, (absorbed > 0 ? $"-{dmg} (막음 {absorbed})" : $"-{dmg}") + (guarded ? " 방어" : ""), DamageColor);
            AddLog($"{source} → {t.Def.Name} {dmg} 피해" + (absorbed > 0 ? $" (보호막 {absorbed})" : ""));
            if (t.Team == Team.Enemy) t.Aggro = true;
            if (t.Hp <= 0) { Kill(t); return; }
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
            if (u.Def.Boss) { AddPopup(u, "버팀!", new Color(0.85f, 0.85f, 0.85f)); return; }
            if (u.Stance == Stance.Guard) { AddPopup(u, "버팀! (방어)", new Color(0.6f, 0.8f, 1f)); return; }
            StatChanged(u);
            var dir = DominantDir(from, u.Pos);
            for (int i = 0; i < tiles; i++)
            {
                var dest = u.Pos + dir;
                bool pit = Map.Get(dest) == TileType.Pit;
                if (!Map.IsWalkable(dest) || UnitAtLayer(dest, u.Flying) != null)
                {
                    DealDamage(u, 1, "충돌");
                    return;
                }
                u.Pos = dest;
                StartCoroutine(SlideTo(u, GridToWorld(dest)));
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

        IEnumerator Projectile(Unit caster, Vector3 to, AbilityDef ab)
        {
            Vector3 from = caster.transform.position + Vector3.up * (caster.VisualHeight * 0.65f);
            GameObject p = !string.IsNullOrEmpty(ab.ProjectileVfx) ? Art.Vfx(ab.ProjectileVfx, from, 0.3f, 0f, root) : null;
            bool shaft = p == null;
            if (shaft)
            {
                // 화살/마력탄: 진행 방향으로 늘린 가는 막대 (구체 대신)
                p = Gfx.PrimShared(PrimitiveType.Cube, root, Gfx.SharedMat(ab.ProjectileColor, 2.5f), "Projectile");
                p.transform.localScale = new Vector3(0.045f, 0.045f, 0.42f);
                p.transform.position = from;
            }

            float dist = Vector3.Distance(from, to);
            float dur = Mathf.Max(0.15f, dist / 11f);
            float arc = Mathf.Min(0.8f, dist * 0.12f);
            for (float x = 0; x < 1f;)
            {
                x = Mathf.Min(1f, x + Time.deltaTime / dur);
                if (p == null) yield break;
                var np = Vector3.Lerp(from, to, x) + Vector3.up * (Mathf.Sin(x * Mathf.PI) * arc);
                if (shaft && (np - p.transform.position).sqrMagnitude > 0.000001f)
                    p.transform.rotation = Quaternion.LookRotation(np - p.transform.position);
                p.transform.position = np;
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
