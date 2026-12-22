using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 보스 기믹.
    /// 오크 족장: 한 턴 예고(붉은 칸) 후 일직선 돌진 — 유닛을 들이받으면 큰 피해, 벽 · 기둥에 박으면 스스로 2턴 기절.
    ///            붙어 있으면 전방 광역 강타 (피해 + 1턴 기절, 재사용 3턴).
    /// 보스 슬라임: 깨어나면 보스방 바닥 대부분이 독 웅덩이 (3턴마다 다시 퍼짐, 지나간 자리에도 남음). 적의 턴이 올 때 그 위에 선 아군은 독.
    ///            붙어 있는 아군 하나를 5턴 동안 삼킨다 (행동 불가 · 매 턴 피해). 시간이 지나거나 슬라임이 죽으면 뱉어낸다.
    /// 독거미 여왕: 깨어나면 보스방에 거미줄을 친다 (4턴마다 다시). 적의 턴이 올 때 거미줄 위에 선 아군은 1턴 묶이고 거미줄이 사라진다.
    /// 도살 거인: 적의 턴이 올 때 보스 주변 1칸의 아군은 역병(독 1, 2턴). 체력이 절반 아래면 2칸으로 넓어진다.
    ///            3칸 안의 아군 자리(3×3)를 예고한 뒤 다음 턴에 크게 내려찍는다. 체력이 60% 아래면 붙어 있는 좀비를 먹고 회복한다.
    /// 해골 지네: 6칸 안의 아군 자리(3×3)를 예고하고 다음 턴에 땅속에서 솟구친다. 붙어 있으면 몸을 말 준비(주변 8칸 예고) 후 다음 턴에 조인다 (피해 + 기절).
    ///            체력이 66% · 33% 아래로 떨어질 때마다 뼈마디를 떼어 해골 병사 하나와 보호막을 얻는다. (예고는 저장된다)
    /// 전용 기술(기술 목록의 2번째부터)은 EnemyAI.ChargeAct가 PickSkill로 골라 턴당 한 번 쓴다.
    /// shortcut: 예고한 돌진 · 내려찍기 · 독 웅덩이 배치는 저장되지 않음 (불러오면 다시 시작), 필요하면 RunSave에 추가.
    /// </summary>
    public class BossGimmickSystem
    {
        readonly GameManager gm;
        public BossGimmickSystem(GameManager gm) { this.gm = gm; }

        const string SwallowLabel = "삼켜짐", PoolLabel = "독 웅덩이";
        const int ChargeLen = 7, ChargeCooldown = 4, SlamCooldown = 3, PoolRerollTurns = 3, SwallowTurns = 5, SwallowCooldown = 7;
        const float PoolShare = 0.7f;

        Vector2Int? chargeDir;
        int chargeCd = 1, slamCd, poolAge, swallowCd = 2;
        readonly List<GameObject> chargeMarks = new List<GameObject>();
        readonly Dictionary<Vector2Int, GameObject> pools = new Dictionary<Vector2Int, GameObject>();
        Unit swallowed, swallower;
        const int WebRerollTurns = 4; const float WebShare = 0.3f;
        int webAge;
        readonly Dictionary<Vector2Int, GameObject> webs = new Dictionary<Vector2Int, GameObject>();

        public bool IsPool(Vector2Int p) => pools.ContainsKey(p);
        public static bool IsSwallowed(Unit u) => u != null && u.Statuses.Exists(s => s.Label == SwallowLabel);

        /// <summary>새 판 · 불러오기: 이전 판의 예고 · 웅덩이 · 거미줄 · 삼킨 유닛 · 재사용 대기를 모두 버린다.</summary>
        internal void ResetState()
        {
            ClearMarks(); ClearPools(); ClearWebs(); ClearChop(); ClearCenti();
            chargeDir = null; centi = new CentipedeSave();
            chopCd = 1; devourCd = 0; plagueWide = false;
            chargeCd = 1; slamCd = 0; swallowCd = 2;
            poolAge = webAge = 0;
            swallowed = swallower = null;
            skillReady.Clear();
        }

        /// <summary>불러온 뒤: 삼켜진 유닛을 보스 슬라임과 다시 잇는다 (이어 주지 않으면 풀려나도 숨은 채로 남는다).</summary>
        internal void RestoreSwallowed()
        {
            var prey = gm.Units.Find(u => !u.Dead && IsSwallowed(u));
            if (prey == null) return;
            swallowed = prey;
            swallower = gm.Units.Find(u => !u.Dead && u.Def.Id == "boss_slime");
            swallowCd = SwallowCooldown;
            CheckRelease();   // 슬라임이 없으면 바로 풀어 준다
        }

        // ── 보스 전용 기술 ────────────────────────────────
        const int SkillCooldown = 2, SummonCooldown = 4, MaxBossMinions = 4, MinionRange = 10;
        const float SummonScore = 5f, FriendlyHitCost = 2f;
        readonly Dictionary<string, int> skillReady = new Dictionary<string, int>();   // "유닛:기술" → 다시 쓸 수 있는 턴
        static string SkillKey(Unit e, AbilityDef ab) => e.Uid + ":" + ab.Id;

        /// <summary>
        /// 지금 쓸 전용 기술과 대상을 고른다. 기본 공격보다 나을 때만 고르고, 없으면 false.
        /// 점수는 일반 적과 같은 EnemyAI.Score를 쓴다 (소환과 같은 편 피해만 따로 계산).
        /// </summary>
        internal bool PickSkill(Unit e, out AbilityDef skill, out Vector2Int target)
        {
            skill = null; target = default;
            var ids = e.Abilities;
            float best = BestScore(e, Database.Ability(ids[0]), out _);
            for (int i = 1; i < ids.Length; i++)
            {
                var ab = Database.Ability(ids[i]);
                if (ab == null || e.Mp < ab.MpCost || e.Ap < gm.CombatSystem.ApCostOf(ab, e)) continue;
                if (skillReady.TryGetValue(SkillKey(e, ab), out int ready) && gm.Turn < ready) continue;
                float s = BestScore(e, ab, out var t);
                if (s <= best + 0.01f) continue;
                best = s; skill = ab; target = t;
            }
            return skill != null;
        }

        internal void SkillUsed(Unit e, AbilityDef ab) => skillReady[SkillKey(e, ab)] = gm.Turn + (SummonOf(ab) != null ? SummonCooldown : SkillCooldown);

        static EffectDef SummonOf(AbilityDef ab) => System.Array.Find(ab.Effects, x => x.Kind == EffectKind.Summon);

        /// <summary>쓸 수 있는 대상 중 가장 높은 점수 (없거나 AP가 모자라면 0).</summary>
        float BestScore(Unit e, AbilityDef ab, out Vector2Int target)
        {
            target = default;
            float best = 0f;
            if (ab == null || e.Ap < gm.CombatSystem.ApCostOf(ab, e)) return 0f;
            var summon = SummonOf(ab);
            if (summon != null && !NeedsMinions(e, summon.SummonId)) return 0f;
            foreach (var t in gm.EnemyAI.CandidateTargets(ab, e))
            {
                if (!gm.AbilitySystem.IsValidTarget(ab, e, e.Team, t)) continue;
                float s = summon != null ? SummonScore : AttackScore(ab, e, t);
                if (s > best) { best = s; target = t; }
            }
            return best;
        }

        /// <summary>곁의 부하가 적을 때만 소환한다 (맵 전체의 적 수와는 상관없음: 큰 맵에서도 소환하도록).</summary>
        bool NeedsMinions(Unit e, string id)
        {
            if (gm.NearestHostileDistance(e) > 7) return false;
            int n = 0;
            foreach (var u in gm.Units)
                if (!u.Dead && u.Team == e.Team && u.Def.Id == id && GameManager.Chebyshev(u.Pos, e.Pos) <= MinionRange && gm.Map.FloorOf(u.Pos) == gm.Map.FloorOf(e.Pos)) n++;
            return n < MaxBossMinions;
        }

        /// <summary>눈에 보이는 상대 유닛이 맞을 때만 점수가 있다. 같은 편이 함께 맞으면 깎는다.</summary>
        float AttackScore(AbilityDef ab, Unit e, Vector2Int t)
        {
            var victims = gm.AbilitySystem.TargetsOf(ab, e.Team, t, gm.AbilitySystem.AreaTiles(ab, e, e.Team, t), null);
            bool ff = AbilitySystem.FriendlyFire(ab, e.Team), sees = false;
            int friends = 0;
            foreach (var u in victims)
            {
                if (u == null || u.Dead || u == e) continue;
                if (u.Team == e.Team) { if (ff) friends++; }
                else if (!u.IsBuilding && !u.IsNeutral && !TacticsSystem.HiddenFromFoes(u)) sees = true;
            }
            return sees ? gm.EnemyAI.Score(ab, e, t) - friends * FriendlyHitCost : 0f;
        }

        // ── 보스 턴 ───────────────────────────────────────
        /// <summary>보스의 행동 앞부분. AP를 다 쓰면 이번 턴 끝.</summary>
        internal IEnumerator Act(Unit e)
        {
            if (e.Def.Id == "orc") yield return OrcAct(e);
            else if (e.Def.Id == "boss_centipede") yield return CentipedeAct(e);
            else if (e.Def.Id == "boss_spider") yield return SpiderAct(e);
            else if (e.Def.Id == "boss_slime") yield return SlimeAct(e);
            else if (e.Def.Id == "boss_zombie") yield return ButcherAct(e);
        }

        /// <summary>적의 턴 시작 (보스들이 움직이기 전): 독 웅덩이 피해 · 삼킨 유닛 정리.</summary>
        internal void OnEnemyTurnStart()
        {
            CheckRelease();
            PlagueAura();
            WebCatch();
            EscapeDrain();
            if (pools.Count == 0) return;
            foreach (var u in gm.Units)
            {
                if (!u.IsPlayer || u.Dead || u.IsBuilding || IsSwallowed(u) || !pools.ContainsKey(u.Pos)) continue;
                u.Statuses.RemoveAll(s => s.Label == PoolLabel);
                u.Statuses.Add(new Status { Kind = StatusKind.Dot, Amount = 2, Turns = 2, Label = PoolLabel });
                gm.AddPopup(u, "독 웅덩이!", new Color(0.6f, 1f, 0.3f));
                gm.AddLog($"{u.Def.Name}: 독 웅덩이 위에 서 있어 중독 (턴당 2, 2턴)");
            }
        }

        /// <summary>보스 · 삼킨 슬라임이 죽었을 때.</summary>
        internal void OnUnitKilled(Unit u)
        {
            if (u == swallower) Release("슬라임이 쓰러져");
            if (u.Def.Id == "boss_slime") ClearPools();
            if (u.Def.Id == "orc") { ClearMarks(); chargeDir = null; }
            if (u.Def.Id == "boss_centipede") ClearCenti();
            if (u.Def.Id == "boss_spider") ClearWebs();
            if (u.Def.Id == "boss_zombie") ClearChop();
        }

        // ── 오크 족장 ─────────────────────────────────────
        IEnumerator OrcAct(Unit e)
        {
            if (chargeCd > 0) chargeCd--;
            if (slamCd > 0) slamCd--;

            if (chargeDir.HasValue) { yield return DoCharge(e); e.Ap = 0; yield break; }

            // 붙어 있으면 전방 광역 강타
            var adj = NearestFoe(e, 1);
            if (adj != null && slamCd == 0 && e.Ap >= 2)
            {
                yield return FrontSlam(e, Dir(e.Pos, adj.Pos));
                slamCd = SlamCooldown;
                e.Ap -= 2;
                yield break;
            }

            // 일직선(가로 · 세로 · 대각선) 2~6칸에 유닛이 보이면 돌진 예고
            if (chargeCd > 0) yield break;
            foreach (var u in gm.Units)
            {
                if (u.Team == e.Team || u.Dead || u.IsBuilding || !u.IsPlayer || TacticsSystem.HiddenFromFoes(u)) continue;
                var d = u.Pos - e.Pos;
                int n = GameManager.Chebyshev(u.Pos, e.Pos);
                if (n < 2 || n > ChargeLen - 1 || !(d.x == 0 || d.y == 0 || Mathf.Abs(d.x) == Mathf.Abs(d.y))) continue;
                var dir = Dir(e.Pos, u.Pos);
                bool clear = true;
                for (int i = 1; i < n; i++) { var p = e.Pos + dir * i; if (!gm.Map.IsGround(p)) { clear = false; break; } }
                if (!clear) continue;
                chargeDir = dir;
                chargeCd = ChargeCooldown;
                MarkCharge(e, dir);
                e.FaceTowards(GameManager.GridToWorld(u.Pos));
                e.PlayAction(AnimKind.Special);
                gm.AddPopup(e, "돌진 준비!", new Color(1f, 0.35f, 0.25f), true);
                gm.AddLog($"<color=#ff8a6a>{e.Def.Name}이(가) 돌진을 준비합니다! 붉은 칸에서 비키세요 — 벽이나 기둥에 박으면 기절합니다.</color>");
                yield return new WaitForSeconds(0.5f);
                e.Ap = 0;
                yield break;
            }
        }

        IEnumerator DoCharge(Unit e)
        {
            var dir = chargeDir.Value;
            chargeDir = null;
            ClearMarks();
            gm.AddPopup(e, "돌진!", new Color(1f, 0.35f, 0.25f), true);
            var path = new List<Vector2Int>();
            Unit hit = null;
            bool crash = false;
            var p = e.Pos;
            for (int i = 0; i < ChargeLen; i++)
            {
                var q = p + dir;
                if (!gm.Map.InBounds(q) || gm.Map.Get(q) == TileType.Wall) { crash = true; break; }
                var b = gm.UnitAtLayer(q, false);
                if (b != null)
                {
                    if (b.Team != e.Team && !b.IsBuilding) hit = b;
                    else crash = b.IsBuilding || b.Def.IsObstacle;   // 기둥 · 건물 · 방해물
                    break;
                }
                if (!gm.Map.IsGround(q)) break;   // 구멍 · 장식 앞에서 멈춤
                path.Add(q);
                p = q;
            }
            if (path.Count > 0) yield return gm.MoveAlong(e, path);
            if (e.Dead) yield break;
            AudioManager.Sfx(Sounds.OrcSmash, 0.9f);
            gm.FeelSystem.FeelBreak();
            if (hit != null)
            {
                int dmg = gm.EffectiveAtk(e) * 2;
                e.FaceTowards(hit.transform.position);
                e.PlayAction(AnimKind.Attack);
                gm.AbilitySystem.DealDamage(hit, dmg, "돌진", e.transform.position);
                if (!hit.Dead) gm.CombatSystem.TryStun(hit, 1, "돌진");
                gm.AddLog($"<color=#ff8a6a>{e.Def.Name}의 돌진이 {hit.Def.Name}을(를) 들이받았습니다! ({dmg})</color>");
            }
            else if (crash)
            {
                e.Statuses.RemoveAll(s => s.Kind == StatusKind.Stun);
                e.Statuses.Add(new Status { Kind = StatusKind.Stun, Turns = 2 });   // 보스 기절 저항 무시
                e.PlayStunned();
                gm.AddPopup(e, "쾅! 기절!", new Color(0.6f, 0.75f, 1f), true);
                gm.AddLog($"<color=#9fe09a>{e.Def.Name}이(가) 벽에 박아 기절했습니다! (2턴) — 지금 공격하세요!</color>");
            }
            yield return new WaitForSeconds(0.4f);
        }

        IEnumerator FrontSlam(Unit e, Vector2Int dir)
        {
            var side = new Vector2Int(-dir.y, dir.x);
            var tiles = new List<Vector2Int> { e.Pos + dir, e.Pos + dir + side, e.Pos + dir - side, e.Pos + dir * 2 };
            if (dir.x != 0 && dir.y != 0) tiles = new List<Vector2Int> { e.Pos + dir, e.Pos + new Vector2Int(dir.x, 0), e.Pos + new Vector2Int(0, dir.y), e.Pos + dir * 2 };
            e.FaceTowards(GameManager.GridToWorld(e.Pos + dir));
            float windup = e.PlayAction(AnimKind.Special);
            yield return new WaitForSeconds(windup);
            AudioManager.Sfx(Sounds.OrcSmash, 1f);
            gm.FeelSystem.FeelBreak();
            gm.AddPopup(e, "대지 강타!", new Color(1f, 0.6f, 0.3f), true);
            int atk = gm.EffectiveAtk(e);
            foreach (var t in tiles)
            {
                Art.Vfx("vfx_hit", GameManager.GridToWorld(t), 0.3f, 1.2f, gm.root);
                var u = gm.UnitAtLayer(t, false);
                if (u == null || u.Team == e.Team || u.Dead) continue;
                gm.AbilitySystem.DealDamage(u, atk, "대지 강타", e.transform.position);
                if (!u.Dead) gm.CombatSystem.TryStun(u, 1, "대지 강타");
            }
            gm.AddLog($"{e.Def.Name}: 대지 강타 — 앞쪽 4칸 피해 {atk} + 기절");
            yield return new WaitForSeconds(0.3f);
        }

        void MarkCharge(Unit e, Vector2Int dir)
        {
            ClearMarks();
            var p = e.Pos;
            for (int i = 0; i < ChargeLen; i++)
            {
                p += dir;
                if (!gm.Map.InBounds(p) || gm.Map.Get(p) == TileType.Wall) break;
                chargeMarks.Add(Tile(p, new Color(1f, 0.2f, 0.15f), "ChargeMark"));
                if (!gm.Map.IsGround(p)) break;
            }
        }

        void ClearMarks() { foreach (var m in chargeMarks) if (m != null) Object.Destroy(m); chargeMarks.Clear(); }

        // ── 해골 지네 ─────────────────────────────────────
        CentipedeSave centi = new CentipedeSave();
        readonly List<GameObject> centiMarks = new List<GameObject>();

        internal CentipedeSave CaptureCentipede() => centi;
        internal void RestoreCentipede(CentipedeSave s)
        {
            ClearCenti();
            centi = s ?? new CentipedeSave();
            centi.tiles ??= new List<Vector2Int>();
            foreach (var p in centi.tiles) centiMarks.Add(Tile(p, new Color(1f, 0.2f, 0.15f), "CentipedeMark"));
        }

        void ClearCenti() { foreach (var m in centiMarks) if (m != null) Object.Destroy(m); centiMarks.Clear(); centi.tiles.Clear(); }

        IEnumerator CentipedeAct(Unit e)
        {
            if (centi.burrowCd > 0) centi.burrowCd--;
            if (centi.coilCd > 0) centi.coilCd--;
            if (centi.tiles.Count > 0) { yield return centi.coil ? DoCoil(e) : DoBurst(e); e.Ap = 0; yield break; }

            // 다치면 뼈마디를 떼어 낸다: 해골 병사 하나 + 보호막 (판마다 두 번)
            if (centi.shed < 2 && e.Hp < e.MaxHp * (centi.shed == 0 ? ContentTuning.ShedAt1 : ContentTuning.ShedAt2))
            {
                centi.shed++;
                var spot = gm.WorldSystem.FreeSpotNear(e.Pos, 2, false);
                if (spot.HasValue)
                {
                    var s = gm.SpawnUnit(Database.Unit("skeleton"), Team.Enemy, spot.Value);
                    s.Aggro = true;
                    Art.Vfx("vfx_dust", s.transform.position, 0.45f, 2f, gm.root);
                }
                e.Shield += ContentTuning.ShedShield;
                gm.AddPopup(e, "뼈마디 분리!", new Color(0.95f, 0.9f, 0.75f), true);
                gm.AddLog($"<color=#ff8a6a>{e.Def.Name}이(가) 뼈마디를 떼어 냈습니다! 해골 병사가 일어나고 보호막 {ContentTuning.ShedShield}을(를) 얻습니다.</color>");
                yield return new WaitForSeconds(0.4f);
            }

            bool Near(Unit u) => u.IsPlayer && !u.Flying && gm.Map.FloorOf(u.Pos) == gm.Map.FloorOf(e.Pos);
            if (centi.coilCd == 0 && NearestFoe(e, 1, Near) != null)
            {
                yield return Telegraph(e, e.Pos, true, "몸 말기!", $"<color=#ff8a6a>{e.Def.Name}이(가) 몸을 둥글게 맙니다! 다음 턴에 붙어 있는 칸을 모두 조입니다 — 한 칸 물러나세요.</color>");
                centi.coilCd = ContentTuning.CoilCooldown;
                yield break;
            }
            var prey = centi.burrowCd == 0 ? NearestFoe(e, ContentTuning.BurrowRange, u => Near(u) && GameManager.Chebyshev(u.Pos, e.Pos) >= 2) : null;
            if (prey == null) yield break;
            yield return Telegraph(e, prey.Pos, false, "땅파기!", $"<color=#ff8a6a>{e.Def.Name}이(가) 땅을 파고듭니다! 다음 턴에 붉은 칸에서 솟구칩니다 — 비키세요.</color>");
            centi.burrowCd = ContentTuning.BurrowCooldown;
        }

        /// <summary>3×3을 붉게 표시하고 이번 턴을 마친다. 예고 중에도 보스는 제자리에 보이고 맞는다.</summary>
        IEnumerator Telegraph(Unit e, Vector2Int at, bool coil, string popup, string log)
        {
            ClearCenti();
            centi.coil = coil;
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                {
                    var p = at + new Vector2Int(x, y);
                    if (p == e.Pos || !gm.Map.IsGround(p) || gm.Map.FloorOf(p) != gm.Map.FloorOf(e.Pos)) continue;
                    centi.tiles.Add(p);
                    centiMarks.Add(Tile(p, new Color(1f, 0.2f, 0.15f), "CentipedeMark"));
                }
            if (at != e.Pos) e.FaceTowards(GameManager.GridToWorld(at));
            e.PlayAction(AnimKind.Special);
            Art.Vfx("vfx_dust", e.transform.position, 0.6f, 2f, gm.root);
            gm.AddPopup(e, popup, new Color(1f, 0.35f, 0.25f), true);
            gm.AddLog(log);
            yield return new WaitForSeconds(0.5f);
            e.Ap = 0;
        }

        IEnumerator DoCoil(Unit e)
        {
            var tiles = new List<Vector2Int>(centi.tiles);
            ClearCenti();
            yield return new WaitForSeconds(e.PlayAction(AnimKind.Special));
            int dmg = gm.EffectiveAtk(e);
            bool any = Strike(e, tiles, dmg, "조이기", true);
            gm.AddPopup(e, "조이기!", new Color(1f, 0.35f, 0.25f), true);
            gm.AddLog(any ? $"<color=#ff8a6a>{e.Def.Name}: 조이기 — 붙어 있던 유닛에 피해 {dmg} + 기절</color>" : $"<color=#9fe09a>{e.Def.Name}이(가) 허공을 조였습니다. 이번 턴은 더 움직이지 못합니다.</color>");
            yield return new WaitForSeconds(0.4f);
        }

        IEnumerator DoBurst(Unit e)
        {
            var tiles = new List<Vector2Int>(centi.tiles);
            ClearCenti();
            var center = tiles[tiles.Count / 2];
            Art.Vfx("vfx_dust", e.transform.position, 0.8f, 2f, gm.root);
            yield return new WaitForSeconds(0.2f);
            int dmg = Mathf.RoundToInt(gm.EffectiveAtk(e) * ContentTuning.BurrowMult);
            bool any = Strike(e, tiles, dmg, "솟구치기", false);
            if (gm.IsOver || e.Dead) yield break;
            // 솟을 자리: 붉은 칸 가운데 비어 있고 계단이 아닌 곳. 모두 막혔으면 제자리에서 고개만 내민다
            tiles.Sort((a, b) => GameManager.Manhattan(a, center).CompareTo(GameManager.Manhattan(b, center)));
            int i = tiles.FindIndex(p => gm.AbilitySystem.IsFreeTile(p) && !gm.Map.Links.ContainsKey(p) && gm.Map.Get(p) != TileType.Spawn);
            if (i >= 0)
            {
                e.Pos = tiles[i];
                e.transform.position = GameManager.GridToWorld(tiles[i]);
                gm.FogSystem.ApplyFogToUnits();
                Art.Vfx("vfx_dust", e.transform.position, 0.9f, 2f, gm.root);
            }
            e.PlayAction(AnimKind.Special);
            gm.AddPopup(e, "솟구치기!", new Color(1f, 0.35f, 0.25f), true);
            gm.AddLog(any ? $"<color=#ff8a6a>{e.Def.Name}: 솟구치기 — 붉은 칸에 피해 {dmg}</color>" : $"<color=#9fe09a>{e.Def.Name}이(가) 빈 땅에서 솟구쳤습니다. 이번 턴은 더 움직이지 못합니다.</color>");
            yield return new WaitForSeconds(0.4f);
        }

        /// <summary>표시된 칸의 아군을 때린다 (건물 · 삼켜진 유닛 제외). 하나라도 맞았으면 true.</summary>
        bool Strike(Unit e, List<Vector2Int> tiles, int dmg, string name, bool stun)
        {
            AudioManager.Sfx(Sounds.OrcSmash, 1f);
            gm.FeelSystem.FeelBreak();
            bool any = false;
            foreach (var t in tiles)
            {
                Art.Vfx("vfx_hit", GameManager.GridToWorld(t), 0.3f, 1.2f, gm.root);
                var u = gm.UnitAtLayer(t, false);
                if (u == null || u.Dead || !u.IsPlayer || u.IsBuilding || IsSwallowed(u)) continue;
                any = true;
                gm.AbilitySystem.DealDamage(u, dmg, name, e.transform.position);
                if (stun && !u.Dead) gm.CombatSystem.TryStun(u, ContentTuning.CoilStun, name);
            }
            return any;
        }

        // ── 독거미 여왕 ───────────────────────────────────
        IEnumerator SpiderAct(Unit e)
        {
            if (webs.Count == 0 || ++webAge >= WebRerollTurns)
            {
                ClearWebs(); webAge = 0;
                var room = gm.Map.BossRoom;
                for (int x = room.xMin; x < room.xMax; x++)
                    for (int y = room.yMin; y < room.yMax; y++)
                    {
                        var p = new Vector2Int(x, y);
                        if (gm.Map.IsGround(p) && gm.Map.Get(p) != TileType.Spawn && !gm.Map.Links.ContainsKey(p) && Random.value < WebShare)
                            webs[p] = Tile(p, new Color(0.92f, 0.92f, 0.95f), "SpiderWeb");
                    }
                gm.AddPopup(e, "거미줄!", new Color(0.9f, 0.9f, 1f), true);
                gm.AddLog("<color=#dcdcf0>보스방에 거미줄이 쳐졌습니다! 적의 턴이 올 때 흰 칸 위에 서 있으면 1턴 묶입니다.</color>");
                yield return new WaitForSeconds(0.4f);
            }
        }

        void WebCatch()
        {
            if (webs.Count == 0) return;
            foreach (var u in gm.Units)
            {
                if (!u.IsPlayer || u.Dead || u.IsBuilding || IsSwallowed(u) || !webs.TryGetValue(u.Pos, out var w)) continue;
                if (w != null) Object.Destroy(w);
                webs.Remove(u.Pos);
                gm.CombatSystem.TryStun(u, 1, "거미줄");
                gm.AddLog($"{u.Def.Name}: 거미줄에 걸려 1턴 묶임");
            }
        }

        void ClearWebs() { foreach (var g in webs.Values) if (g != null) Object.Destroy(g); webs.Clear(); }

        // ── 도살 거인 ─────────────────────────────────────
        const int ChopCooldown = 4, ChopRange = 3, DevourCooldown = 4, DevourHeal = 6;
        const float DevourBelow = 0.6f, PlagueWideBelow = 0.5f;
        int chopCd = 1, devourCd;
        bool plagueWide;
        readonly List<Vector2Int> chopTiles = new List<Vector2Int>();
        readonly List<GameObject> chopMarks = new List<GameObject>();

        IEnumerator ButcherAct(Unit e)
        {
            if (chopCd > 0) chopCd--;
            if (devourCd > 0) devourCd--;

            if (chopTiles.Count > 0) { yield return DoChop(e); e.Ap = 0; yield break; }

            // 다쳤으면 붙어 있는 좀비를 먹고 회복 (좀비를 먼저 처치하면 막을 수 있다)
            if (devourCd == 0 && e.Ap >= 2 && e.Hp < e.MaxHp * DevourBelow)
            {
                var meal = gm.Units.Find(u => u.Def.Id == "zombie" && u.Team == e.Team && !u.Dead && u.QuestId == null && u.WaveId == 0 && u.HuntTarget == null
                                              && GameManager.Chebyshev(u.Pos, e.Pos) <= 1 && gm.Map.FloorOf(u.Pos) == gm.Map.FloorOf(e.Pos));
                if (meal != null) { yield return Devour(e, meal); e.Ap -= 2; devourCd = DevourCooldown; }
            }

            // 가까운 아군 자리에 크게 내려찍기 예고: 다음 턴까지 붉은 칸에서 나오면 피할 수 있다
            var prey = chopCd == 0 ? NearestFoe(e, ChopRange, u => u.IsPlayer && !u.Flying && gm.Map.FloorOf(u.Pos) == gm.Map.FloorOf(e.Pos)) : null;
            if (prey == null) yield break;
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                {
                    var p = prey.Pos + new Vector2Int(x, y);
                    if (p == e.Pos || !gm.Map.IsGround(p) || gm.Map.FloorOf(p) != gm.Map.FloorOf(e.Pos)) continue;
                    chopTiles.Add(p);
                    chopMarks.Add(Tile(p, new Color(1f, 0.2f, 0.15f), "ChopMark"));
                }
            chopCd = ChopCooldown;
            e.FaceTowards(prey.transform.position);
            e.PlayAction(AnimKind.Special);
            gm.AddPopup(e, "대도살 준비!", new Color(1f, 0.35f, 0.25f), true);
            gm.AddLog($"<color=#ff8a6a>{e.Def.Name}이(가) 식칼을 높이 치켜듭니다! 다음 턴에 붉은 칸을 내려찍습니다.</color>");
            yield return new WaitForSeconds(0.5f);
            e.Ap = 0;
        }

        IEnumerator DoChop(Unit e)
        {
            var tiles = new List<Vector2Int>(chopTiles);
            ClearChop();
            e.FaceTowards(GameManager.GridToWorld(tiles[tiles.Count / 2]));
            yield return new WaitForSeconds(e.PlayAction(AnimKind.Special));
            AudioManager.Sfx(Sounds.OrcSmash, 1f);
            gm.FeelSystem.FeelBreak();
            gm.AddPopup(e, "대도살!", new Color(1f, 0.35f, 0.25f), true);
            int dmg = gm.EffectiveAtk(e) * 2;
            bool any = false;
            foreach (var t in tiles)
            {
                Art.Vfx("vfx_hit", GameManager.GridToWorld(t), 0.3f, 1.2f, gm.root);
                var u = gm.UnitAtLayer(t, false);
                if (u == null || u.Dead || !u.IsPlayer || u.IsBuilding || IsSwallowed(u)) continue;
                any = true;
                gm.AbilitySystem.DealDamage(u, dmg, "대도살", e.transform.position);
            }
            if (any) gm.AddLog($"<color=#ff8a6a>{e.Def.Name}: 대도살 — 붉은 칸에 피해 {dmg}</color>");
            else gm.AddLog($"<color=#9fe09a>{e.Def.Name}의 식칼이 빈 바닥을 찍었습니다. 이번 턴은 더 움직이지 못합니다.</color>");
            yield return new WaitForSeconds(0.4f);
        }

        IEnumerator Devour(Unit e, Unit meal)
        {
            e.FaceTowards(meal.transform.position);
            yield return new WaitForSeconds(e.PlayAction(AnimKind.Attack));
            Art.Vfx("vfx_poison_small", meal.transform.position, 0.4f, 2f, gm.root);
            // Kill을 거치지 않는다: 보스가 먹은 좀비로 보상 · 경험치 · 처치 수가 오르지 않게
            gm.WorldSystem.RemoveQuietly(meal);
            gm.AbilitySystem.HealUnit(e, DevourHeal);
            gm.AddPopup(e, "시체 포식!", new Color(0.6f, 0.8f, 0.3f), true);
            gm.AddLog($"<color=#ff8a6a>{e.Def.Name}이(가) 좀비를 먹어 치우고 체력을 회복했습니다! 곁의 좀비를 먼저 처치하면 막을 수 있습니다.</color>");
            yield return new WaitForSeconds(0.3f);
        }

        void ClearChop() { foreach (var m in chopMarks) if (m != null) Object.Destroy(m); chopMarks.Clear(); chopTiles.Clear(); }

        const int EscapeDrainDmg = 3, EscapeDrainRange = 2;

        /// <summary>탈출구 근처에서 버티면 턴마다 큰 피해 (들어가면 바로 탈출, 곁에서 눈치만 보는 건 대가가 크다).</summary>
        void EscapeDrain()
        {
            var e = gm.Map.Escape;
            if (e.x < 0 || gm.IsOver) return;
            foreach (var u in gm.Units.ToArray())
            {
                if (!u.IsPlayer || u.Dead || u.IsBuilding || u.Pos == e || GameManager.Chebyshev(u.Pos, e) > EscapeDrainRange || gm.Map.FloorOf(u.Pos) != gm.Map.FloorOf(e)) continue;
                gm.AddLog($"<color=#8fc8ff>{u.Def.Name}: 탈출구 곁에서 버티는 중 — 마력에 {EscapeDrainDmg} 피해</color>");
                gm.AbilitySystem.DealDamage(u, EscapeDrainDmg, "탈출구", GameManager.GridToWorld(u.Pos));
            }
        }

        void PlagueAura()
        {
            foreach (var b in gm.Units)
            {
                if (b.Def.Id != "boss_zombie" || b.Dead || !b.Aggro) continue;
                int range = b.Hp < b.MaxHp * PlagueWideBelow ? 2 : 1;
                if (range > 1 && !plagueWide)
                {
                    plagueWide = true;
                    gm.AddPopup(b, "역병이 짙어진다!", new Color(0.6f, 0.8f, 0.3f), true);
                    gm.AddLog($"<color=#ff8a6a>{b.Def.Name}의 역병이 주변 2칸까지 번집니다!</color>");
                }
                foreach (var u in gm.Units)
                {
                    if (!u.IsPlayer || u.Dead || u.IsBuilding || IsSwallowed(u) || GameManager.Chebyshev(u.Pos, b.Pos) > range) continue;
                    u.Statuses.RemoveAll(s => s.Label == "역병");
                    u.Statuses.Add(new Status { Kind = StatusKind.Dot, Amount = 1, Turns = 2, Label = "역병" });
                    gm.AddPopup(u, "역병!", new Color(0.6f, 0.8f, 0.3f));
                    gm.AddLog($"{u.Def.Name}: {b.Def.Name} 곁에서 역병에 걸림 (턴당 1, 2턴)");
                }
            }
        }

        // ── 보스 슬라임 ───────────────────────────────────
        IEnumerator SlimeAct(Unit e)
        {
            if (swallowCd > 0) swallowCd--;
            if (pools.Count == 0 || ++poolAge >= PoolRerollTurns) { RerollPools(e); yield return new WaitForSeconds(0.4f); }
            AddPool(e.Pos);   // 지나간 자리

            if (swallowed == null && swallowCd == 0 && e.Ap >= 2)
            {
                var prey = NearestFoe(e, 1, u => !u.Def.IsWagon && !u.Def.IsObstacle);
                if (prey != null)
                {
                    e.FaceTowards(prey.transform.position);
                    float windup = e.PlayAction(AnimKind.Special);
                    yield return new WaitForSeconds(windup);
                    swallowed = prey; swallower = e;
                    prey.Statuses.RemoveAll(s => s.Kind == StatusKind.Stun);
                    prey.Statuses.Add(new Status { Kind = StatusKind.Stun, Turns = SwallowTurns, Label = SwallowLabel });
                    prey.Statuses.Add(new Status { Kind = StatusKind.Dot, Amount = 1, Turns = SwallowTurns, Label = "소화" });
                    prey.SetHidden(true);
                    Art.Vfx("vfx_poison_small", prey.transform.position, 0.4f, 2f, gm.root);
                    gm.AddPopup(e, "꿀꺽!", new Color(0.6f, 1f, 0.3f), true);
                    gm.AddLog($"<color=#ff8a6a>{e.Def.Name}이(가) {prey.Def.Name}을(를) 삼켰습니다! {SwallowTurns}턴 뒤에 뱉어내거나, 슬라임을 쓰러뜨리면 풀려납니다.</color>");
                    swallowCd = SwallowCooldown;
                    e.Ap -= 2;
                }
            }
        }

        void RerollPools(Unit e)
        {
            ClearPools();
            poolAge = 0;
            var room = gm.Map.BossRoom;
            for (int x = room.xMin; x < room.xMax; x++)
                for (int y = room.yMin; y < room.yMax; y++)
                {
                    var p = new Vector2Int(x, y);
                    if (gm.Map.IsGround(p) && gm.Map.Get(p) != TileType.Spawn && !gm.Map.Links.ContainsKey(p) && Random.value < PoolShare) AddPool(p);
                }
            gm.AddPopup(e, "독이 퍼진다!", new Color(0.6f, 1f, 0.3f), true);
            gm.AddLog("<color=#b8ff7a>보스방 바닥에 독이 퍼졌습니다! 적의 턴이 올 때 초록 웅덩이 위에 서 있으면 중독됩니다.</color>");
        }

        void AddPool(Vector2Int p)
        {
            if (pools.ContainsKey(p) || !gm.Map.InBounds(p)) return;
            pools[p] = Tile(p, new Color(0.3f, 0.9f, 0.2f), "PoisonPool");
        }

        void ClearPools() { foreach (var g in pools.Values) if (g != null) Object.Destroy(g); pools.Clear(); }

        internal void CheckRelease()
        {
            if (swallowed == null) return;
            if (swallowed.Dead) { swallowed = swallower = null; return; }
            if (!IsSwallowed(swallowed) || swallower == null || swallower.Dead) Release("시간이 지나");
        }

        void Release(string why)
        {
            var u = swallowed;
            swallowed = null;
            var from = swallower;
            swallower = null;
            if (u == null || u.Dead) return;
            u.Statuses.RemoveAll(s => s.Label == SwallowLabel || s.Label == "소화");
            var spot = gm.WorldSystem.FreeSpotNear(from != null ? from.Pos : u.Pos, 3, false);
            if (spot.HasValue) { u.Pos = spot.Value; u.transform.position = GameManager.GridToWorld(spot.Value); }
            u.SetHidden(false);
            gm.AddPopup(u, "탈출!", new Color(0.8f, 1f, 0.6f), true);
            gm.AddLog($"{u.Def.Name}이(가) {why} 슬라임에게서 풀려났습니다.");
            gm.FogSystem.ApplyFogToUnits();
        }

        // ── 공용 ──────────────────────────────────────────
        GameObject Tile(Vector2Int p, Color c, string name)
        {
            var q = Gfx.Prim(PrimitiveType.Quad, gm.root, GameManager.GridToWorld(p) + Vector3.up * 0.03f, new Vector3(0.9f, 0.9f, 1f), c, false, 0.9f, name);
            q.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            return q;
        }

        Unit NearestFoe(Unit e, int range, System.Predicate<Unit> ok = null)
        {
            Unit best = null;
            foreach (var u in gm.Units)
            {
                if (u.Team == e.Team || u.Dead || u.IsBuilding || u.IsNeutral || TacticsSystem.HiddenFromFoes(u) || IsSwallowed(u)) continue;
                if (ok != null && !ok(u)) continue;
                int d = GameManager.Chebyshev(e.Pos, u.Pos);
                if (d <= range && (best == null || u.Hp < best.Hp)) best = u;
            }
            return best;
        }

        static Vector2Int Dir(Vector2Int from, Vector2Int to) => new Vector2Int(System.Math.Sign(to.x - from.x), System.Math.Sign(to.y - from.y));
    }
}
