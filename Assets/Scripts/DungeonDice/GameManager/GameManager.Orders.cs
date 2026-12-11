using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 플레이어 명령 확장.
    /// - 그룹 선택: Shift+클릭 / 드래그로 여러 유닛을 골라 한 번에 굴리기·태세·이동·공격.
    ///   그룹 이동은 목적지에 가까운 유닛부터, 목적지가 차 있으면 목적지에 가장 가까운 빈 칸으로.
    /// - 예약 행동: 주사위를 굴리기 전에 이동/공격을 지정해 두면, 굴리지 않고 턴을 넘길 때 자동으로 굴려 실행한다.
    /// - 잠금: 풀어주기 전까지 매 턴 행동 완료 (잠글 때의 방어/휴식 태세 유지).
    /// - 함정 해제: 옆 칸 함정을 AP를 써서 해제 (성공 시 보상, 실패 시 큰 피해). 도적 계열이 잘하고 성직자/마법사가 못한다.
    /// - 원형 행동 메뉴(GameUI)가 쓰는 행동 목록.
    /// - 이동 경로 화살표 (바닥에 그리는 메시).
    /// </summary>
    public partial class GameManager
    {
        static readonly Color LockColor = new Color(0.75f, 0.8f, 0.95f);
        static readonly Color OrderMoveCol = new Color(0.78f, 0.55f, 1f, 0.85f);
        static readonly Color OrderAttackCol = new Color(1f, 0.35f, 0.3f, 0.85f);
        static readonly Color HoverPathCol = new Color(1f, 0.92f, 0.55f, 0.9f);
        static readonly Color PreviewOrderCol = new Color(0.78f, 0.55f, 1f, 0.55f);

        // ── 그룹 선택 ─────────────────────────────────────
        /// <summary>함께 선택된 유닛 (2명 이상일 때만 의미가 있다). Selected는 그중 대표.</summary>
        public readonly List<Unit> Group = new List<Unit>();
        public bool IsGrouped => Group.Count > 1;

        static bool ShiftHeld
        {
            get
            {
                var kb = UnityEngine.InputSystem.Keyboard.current;
                return kb != null && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed);
            }
        }

        /// <summary>Shift+클릭: 그룹에 넣거나 뺀다.</summary>
        public void ToggleGroup(Unit u)
        {
            if (u == null || !u.Controllable) return;
            if (Group.Count == 0 && Selected != null && Selected.Controllable && Selected != u) Group.Add(Selected);
            if (Group.Contains(u))
            {
                Group.Remove(u);
                if (Selected == u) Selected = Group.Count > 0 ? Group[0] : null;
            }
            else
            {
                Group.Add(u);
                Selected = u;
            }
            if (Group.Count == 1) { Selected = Group[0]; Group.Clear(); }
            ClearModes();
        }

        /// <summary>드래그 범위 선택 (화면 좌표).</summary>
        void BoxSelect(Rect screen)
        {
            var picked = new List<Unit>();
            foreach (var u in Units)
            {
                if (!u.Controllable || u.Dead) continue;
                var sp = Cam.WorldToScreenPoint(u.transform.position + Vector3.up * 0.5f);
                if (sp.z > 0 && screen.Contains(new Vector2(sp.x, sp.y))) picked.Add(u);
            }
            if (picked.Count == 0) return;
            if (ShiftHeld)
            {
                foreach (var u in picked) if (!Group.Contains(u)) { if (Group.Count == 0 && Selected != null && Selected.Controllable) Group.Add(Selected); Group.Add(u); }
                Selected = picked[0];
                ClearModes();
                return;
            }
            Group.Clear();
            if (picked.Count == 1) { Select(picked[0]); return; }
            Group.AddRange(picked);
            Selected = picked[0];
            ClearModes();
            AddLog($"그룹 선택: {picked.Count}명 (Space 굴리기 · 바닥 클릭 이동 · 적 클릭 공격 · G/V/B/X/L)");
        }

        List<Unit> CommandTargets()
        {
            if (IsGrouped) return new List<Unit>(Group);
            var l = new List<Unit>();
            if (Selected != null) l.Add(Selected);
            return l;
        }

        /// <summary>그룹 굴리기: 모두 한 번에 굴리고(카메라는 그대로), 예약이 있는 유닛은 차례로 실행.</summary>
        IEnumerator GroupRoll()
        {
            var list = Group.FindAll(g => g != null && !g.Dead && !g.Rolled && Orderable(g) && !g.SummonSick && !g.StunnedThisTurn);
            if (list.Count == 0) { AddLog("굴릴 수 있는 유닛이 없습니다."); yield break; }
            yield return RollDiceMany(list);
            foreach (var g in list)
            {
                if (g == null || g.Dead || IsOver || g.Order == null) continue;
                if (AttackOrderLost(g)) { AwaitNewCommand(g); continue; }   // 앞의 유닛이 대상을 쓰러뜨림: AP를 남기고 명령 대기
                AddLog($"<color=#c9a0ff>{g.Def.Name}: 예약한 행동 실행</color>");
                yield return ExecuteOrder(g);
            }
        }

        /// <summary>그룹 이동: 목적지에 가까운 유닛부터. 목적지에 이미 아군이 있으면 목적지에 가장 가까운 빈 칸으로.</summary>
        IEnumerator GroupMove(Vector2Int dest)
        {
            var members = Group.FindAll(g => g != null && !g.Dead && Orderable(g) && g.Rolled && !g.MoveSpent && g.Ap > 0 && g.Stance == Stance.None);
            members.Sort((a, b) => Map.FloorDist(a.Pos, dest).CompareTo(Map.FloorDist(b.Pos, dest)));
            int moved = 0;
            var taken = new HashSet<Vector2Int>();
            foreach (var g in members)
            {
                if (g == null || g.Dead || IsOver) continue;
                // 실제 길을 따라 AP만큼 (목적지가 멀어도 갈 수 있는 데까지). 목적지 주변의 서로 다른 칸으로
                var goal = NearestOpenTile(dest, g.Flying, taken) ?? dest;
                taken.Add(goal);
                var full = OrderPathTo(g, goal);
                if (full == null || full.Count == 0) continue;
                var before = g.Pos;
                CancelOrder(g, OrderKind.Move);
                yield return WalkPartOf(g, full);
                if (g.Pos != before) moved++;
            }
            if (moved == 0) AddLog("그룹 이동: 움직일 수 있는 유닛이 없습니다. (주사위를 굴렸는지, 이번 턴에 공격을 주고받았는지 확인)");
        }

        bool InAttackRange(Unit u, AbilityDef basic, Unit target) =>
            basic != null && target != null && !target.Dead && RangeDist(u.Pos, target.Pos) <= basic.Range &&
            RangeDist(u.Pos, target.Pos) >= basic.MinRange && (basic.Range < 2 || LineOfFire(u.Pos, target.Pos));

        // ── 원거리 유닛의 근접 ────────────────────────────
        /// <summary>자기 근접 공격 스킬 (사거리 1, 적 대상). 없으면 null.</summary>
        static AbilityDef OwnMelee(Unit u)
        {
            foreach (var id in u.Abilities)
            {
                var a = Database.Ability(id);
                if (a != null && a.Range == 1 && a.MinRange == 0 && a.Target == TargetKind.Enemy && a.Area == AreaKind.Single && a.MpCost == 0) return a;
            }
            return null;
        }

        /// <summary>기본 공격이 최소 사거리가 있는 원거리 공격이면, 바로 옆에서 대신 쓰는 근접 공격 (자기 것 또는 단검 찌르기).</summary>
        static AbilityDef MeleeFallback(Unit u, AbilityDef basic) =>
            basic != null && basic.MinRange > 0 ? OwnMelee(u) ?? Database.Ability("dagger") : null;

        /// <summary>지금 이 대상을 칠 수 있는 공격: 기본 공격, 너무 가까우면 근접 공격. 없으면 null.</summary>
        AbilityDef HitWith(Unit u, Unit target)
        {
            var basic = BasicOf(u);
            if (InAttackRange(u, basic, target)) return basic;
            var m = MeleeFallback(u, basic);
            return m != null && InAttackRange(u, m, target) ? m : null;
        }

        // ── 잠금 ──────────────────────────────────────────
        /// <summary>선택(그룹) 잠금 토글. 하나라도 안 잠겨 있으면 모두 잠그고, 모두 잠겨 있으면 푼다.</summary>
        public void ToggleLock()
        {
            if (!CanControl) return;
            var list = CommandTargets();
            bool anyUnlocked = false;
            foreach (var u in list) if (u != null && u.Controllable && !u.Locked) anyUnlocked = true;
            foreach (var u in list)
            {
                if (u == null || !u.Controllable || u.Dead) continue;
                if (anyUnlocked) LockUnit(u);
                else UnlockUnit(u);
            }
            ClearModes();
        }

        void LockUnit(Unit u)
        {
            if (u.Locked) return;
            if (u.Vigil) { u.Vigil = false; u.Order = null; }
            u.Locked = true;
            u.LockedStance = u.Stance;
            u.LockedFresh = !u.Rolled && !u.StunnedThisTurn;
            u.Rolled = true;
            u.Ap = 0;
            u.Order = null;
            AddPopup(u, "잠금", LockColor);
            AddLog($"{u.Def.Name}: 잠금 — 풀기 전까지 매 턴 행동 완료" + (u.Stance != Stance.None ? $" ({StanceName(u.Stance)} 유지)" : ""));
        }

        void UnlockUnit(Unit u)
        {
            if (!u.Locked) return;
            u.Locked = false;
            bool fresh = u.LockedFresh && Phase == GamePhase.Player;
            if (fresh) { u.Rolled = false; u.Ap = 0; }
            u.LockedFresh = false;
            AddPopup(u, "잠금 해제", LockColor);
            AddLog($"{u.Def.Name}: 잠금 해제" + (fresh ? "" : " (다음 턴부터 행동)"));
        }

        /// <summary>턴 시작: 잠긴 유닛은 행동 완료 + 잠글 때의 태세를 다시 건다.</summary>
        void ApplyLockedTurn(Unit u)
        {
            u.Rolled = true;
            u.Ap = 0;
            var s = u.LockedStance;
            if (s == Stance.None || (s == Stance.Ambush && !u.Def.CanAmbush)) return;
            u.Stance = s;
            u.StanceLocked = false;
            u.StanceThisTurn = StanceName(s);
        }

        // ── 예약 행동 ─────────────────────────────────────
        public void SetMoveOrder(Unit u, Vector2Int dest, bool quiet = false)
        {
            if (u == null || !u.Controllable || u.Locked || u.Dead) return;
            var path = OrderPathTo(u, dest);
            if (path == null) { if (!quiet) AddLog($"{u.Def.Name}: 그곳까지 가는 길이 없습니다."); return; }
            u.Order = new UnitOrder { Kind = OrderKind.Move, Dest = dest, Path = path, PathFrame = Time.frameCount };
            AudioManager.Sfx(Sounds.Click, 0.5f);
            if (!quiet) AddLog(u.Rolled && !u.SummonSick
                ? $"<color=#c9a0ff>이동 예약</color>: {u.Def.Name} ({path.Count}칸) — 행동 완료: 다음 턴을 끝낼 때 자동으로 굴려서 이동"
                : $"<color=#c9a0ff>이동 예약</color>: {u.Def.Name} ({path.Count}칸) — 주사위를 굴리지 않고 턴을 넘기면 자동으로 굴려서 이동");
        }

        public void SetAttackOrder(Unit u, Unit target, bool quiet = false)
        {
            if (u == null || !u.Controllable || u.Locked || u.Dead || target == null || target.Dead) return;
            u.Order = new UnitOrder { Kind = OrderKind.Attack, Target = target, Dest = target.Pos };
            RefreshOrderPath(u);
            AudioManager.Sfx(Sounds.Click, 0.5f);
            if (!quiet) AddLog(u.Rolled && !u.SummonSick
                ? $"<color=#ff9a8a>공격 예약</color>: {u.Def.Name} → {target.Def.Name} — 행동 완료: 다음 턴을 끝낼 때 자동으로 굴려서 공격"
                : $"<color=#ff9a8a>공격 예약</color>: {u.Def.Name} → {target.Def.Name} — 주사위를 굴리지 않고 턴을 넘기면 자동으로 굴려서 다가가 공격");
        }

        public void CancelOrder(Unit u, OrderKind kind = OrderKind.None)
        {
            if (u == null || u.Order == null) return;
            if (kind == OrderKind.None || u.Order.Kind == kind) u.Order = null;
        }

        /// <summary>선택(그룹)의 예약 취소.</summary>
        public void CancelSelectedOrders()
        {
            int n = 0;
            foreach (var u in CommandTargets()) if (u != null && u.Order != null) { u.Order = null; n++; }
            if (n > 0) { AddLog($"예약 취소 ({n}명)"); AudioManager.Sfx(Sounds.Click, 0.5f); }
        }

        /// <summary>예약 이동 경로 (맵 전체, 함정은 가능하면 피함). 길이 없으면 null.</summary>
        List<Vector2Int> OrderPathTo(Unit u, Vector2Int dest)
        {
            if (dest == u.Pos) return new List<Vector2Int>();
            // 1) 아군을 피해서 2) 함정 무시 3) 아군이 비켜 준다고 보고 (실제로 걸을 때 막혀 있으면 앞에서 멈춘다)
            for (int pass = 0; pass < 3; pass++)
            {
                var dist = new Dictionary<Vector2Int, int>();
                var par = new Dictionary<Vector2Int, Vector2Int>();
                ghostAllies = pass == 2;
                ComputeReach(u, 400, dist, par, pass == 0);
                ghostAllies = false;
                if (dist.ContainsKey(dest)) return BuildPath(dest, par, u.Pos);
            }
            return null;
        }

        /// <summary>대상을 공격할 수 있는 가장 가까운 칸까지의 경로 (맵 전체). 없으면 null.</summary>
        List<Vector2Int> PathIntoRange(Unit u, AbilityDef basic, Unit target, out bool already)
        {
            already = InAttackRange(u, basic, target);
            if (already) return new List<Vector2Int>();
            for (int pass = 0; pass < 3; pass++)
            {
                var dist = new Dictionary<Vector2Int, int>();
                var par = new Dictionary<Vector2Int, Vector2Int>();
                ghostAllies = pass == 2;
                ComputeReach(u, 400, dist, par, pass == 0);
                ghostAllies = false;
                Vector2Int best = u.Pos;
                int bestC = int.MaxValue;
                foreach (var kv in dist)
                {
                    if (kv.Key != u.Pos && UnitAtLayer(kv.Key, u.Flying) != null) continue;
                    if (RangeDist(kv.Key, target.Pos) > basic.Range || RangeDist(kv.Key, target.Pos) < basic.MinRange) continue;   // 원거리: 붙어 있으면 물러설 칸
                    if (basic.Range >= 2 && !LineOfFire(kv.Key, target.Pos)) continue;
                    if (kv.Value < bestC) { bestC = kv.Value; best = kv.Key; }
                }
                if (bestC != int.MaxValue) return BuildPath(best, par, u.Pos);
            }
            return null;
        }

        void RefreshOrderPath(Unit u)
        {
            var o = u.Order;
            if (o == null) return;
            o.PathFrame = Time.frameCount;
            if (o.Kind == OrderKind.Move) o.Path = OrderPathTo(u, o.Dest);
            else if (o.Target != null && !o.Target.Dead) o.Path = PathIntoRange(u, BasicOf(u), o.Target, out _);
            else o.Path = null;
        }

        /// <summary>
        /// 예약 공격의 대상이 (다른 유닛에게) 먼저 쓰러져 할 일이 없어진 유닛들.
        /// 턴 종료를 멈추고 이 유닛들의 새 명령을 기다린다 (행동 완료로 넘기지 않음).
        /// </summary>
        readonly List<Unit> ordersAwaitingInput = new List<Unit>();

        bool AttackOrderLost(Unit u) => u != null && u.Order != null && u.Order.Kind == OrderKind.Attack && (u.Order.Target == null || u.Order.Target.Dead);

        void AwaitNewCommand(Unit u)
        {
            u.Order = null;
            if (!ordersAwaitingInput.Contains(u)) ordersAwaitingInput.Add(u);
            AddPopup(u, "대상 사라짐", new Color(1f, 0.8f, 0.5f));
            AddLog($"<color=#ffcf8a>{u.Def.Name}: 예약한 공격 대상이 먼저 쓰러졌습니다 — 명령을 기다립니다.</color>");
        }

        /// <summary>턴 종료: 주사위를 굴리지 않은 채 예약이 있는 유닛을 자동으로 굴리고 실행.</summary>
        IEnumerator RunUnitOrders()
        {
            ordersAwaitingInput.Clear();
            var list = Units.FindAll(u => u.Controllable && u.Order != null && !u.Rolled && !u.Locked && !u.Vigil &&
                                          !u.StunnedThisTurn && u.Stance == Stance.None && !u.SummonSick);
            list.RemoveAll(u => { if (!AttackOrderLost(u)) return false; AwaitNewCommand(u); return true; });
            if (list.Count == 0) yield break;
            AddLog($"<color=#c9a0ff>예약 행동 자동 실행</color> ({list.Count}명) — 한 번에 굴림");
            yield return RollDiceMany(list);   // 주사위는 모두 한 번에
            foreach (var u in list)
            {
                if (u == null || u.Dead || IsOver || u.Order == null) continue;
                // 앞의 유닛이 대상을 먼저 쓰러뜨렸으면: 굴린 AP는 그대로 두고 명령을 기다린다
                if (AttackOrderLost(u)) { AwaitNewCommand(u); continue; }
                yield return ExecuteOrder(u);
                if (!u.Dead) u.Ap = 0;
                yield return new WaitForSeconds(0.12f);
            }
        }

        IEnumerator ExecuteOrder(Unit u)
        {
            var o = u.Order;
            if (o == null) yield break;
            if (o.Kind == OrderKind.Move)
            {
                var path = OrderPathTo(u, o.Dest);
                if (path == null) { u.Order = null; AddLog($"{u.Def.Name}: 길이 막혀 이동 예약이 취소되었습니다."); yield break; }
                yield return WalkPartOf(u, path);
                if (u.Dead) yield break;
                if (u.Pos == o.Dest) { u.Order = null; AddPopup(u, "도착", new Color(0.8f, 0.65f, 1f)); }
                else if (Manhattan(u.Pos, o.Dest) <= 1 && UnitAtLayer(o.Dest, u.Flying) != null) u.Order = null;   // 목적지가 막혀 있음: 바로 옆에서 멈춤
                yield break;
            }

            var basic = BasicOf(u);
            var tg = o.Target;
            if (basic == null || tg == null || tg.Dead) { if (basic != null) AwaitNewCommand(u); else u.Order = null; yield break; }
            if (!InAttackRange(u, basic, tg))
            {
                var path = PathIntoRange(u, basic, tg, out _);
                // 원거리 유닛이 붙어 있으면 물러선 뒤 쏠 AP가 남을 때만 물러선다 (아니면 제자리에서 단검 찌르기)
                if (path != null && path.Count > 0 && (HitWith(u, tg) == null || u.Ap - MoveApExtra(u) - path.Count >= ApCostOf(basic, u)))
                    yield return WalkPartOf(u, path);
            }
            int guard = 6;
            AbilityDef hit;   // 원거리 유닛이 물러서지 못하고 붙어 있으면 단검 찌르기
            while (guard-- > 0 && !u.Dead && !IsOver && tg != null && !tg.Dead && (hit = HitWith(u, tg)) != null && u.Ap >= ApCostOf(hit, u))
                yield return Cast(hit, u, Team.Player, tg.Pos, tg);
            if (tg == null || tg.Dead) u.Order = null;
        }

        /// <summary>경로를 AP만큼 따라 걷는다 (빈 칸에서 멈춤). 이동은 여러 번 가능 (공격을 주고받으면 MoveSpent).</summary>
        IEnumerator WalkPartOf(Unit u, List<Vector2Int> path)
        {
            if (u.MoveSpent || path.Count == 0) yield break;
            int extra = MoveApExtra(u);
            int k = Mathf.Min(u.Ap - extra, path.Count);
            // 지상 유닛은 다른 유닛을 넘어가지 못한다: 막힌 칸 앞에서 멈춤 (은신이면 아군 사이는 통과)
            for (int i = 0; i < k; i++)
            {
                var o = UnitAtLayer(path[i], u.Flying);
                if (o != null && o != u && !(CanSlipPast(u) && o.Team == u.Team && !o.IsBuilding)) { k = i; break; }
            }
            while (k > 0 && UnitAtLayer(path[k - 1], u.Flying) != null) k--;
            if (k <= 0) yield break;
            var steps = path.GetRange(0, k);
            u.Ap -= k + extra;
            u.MovedThisTurn += k;
            if (u.Controllable) DarkMoveCheck(u, steps[steps.Count - 1]);
            yield return MoveAlong(u, steps);
        }

        // ── 함정 해제 ─────────────────────────────────────
        public bool DisarmMode { get; private set; }

        public int DisarmChanceOf(Unit u) => u == null ? 0 : Mathf.Clamp(u.Def.DisarmChance + (u.IsPlayer ? RunConfig.Current.DisarmBonus : 0), 5, 95);

        /// <summary>유닛 옆(대각 포함)의 보이는 함정. 공중 유닛은 자기 칸 아래 함정도.</summary>
        public List<Vector2Int> DisarmableTraps(Unit u)
        {
            var list = new List<Vector2Int>();
            if (u == null) return list;
            foreach (var kv in Map.Traps)
            {
                int d = Chebyshev(kv.Key, u.Pos);
                if (d > 1 || (d == 0 && !u.Flying) || !IsVisible(kv.Key)) continue;
                list.Add(kv.Key);
            }
            return list;
        }

        public bool CanDisarm(Unit u, out string why)
        {
            why = null;
            if (!CanCommand(u)) { why = "명령할 수 없음"; return false; }
            if (!u.Rolled) { why = "먼저 주사위를 굴리세요"; return false; }
            if (!CanAct(u)) { why = $"{StanceName(u.Stance)} 중"; return false; }
            if (u.Ap < Database.DisarmAp) { why = $"AP {Database.DisarmAp} 필요"; return false; }
            if (DisarmableTraps(u).Count == 0) { why = "옆 칸에 함정이 없음"; return false; }
            return true;
        }

        /// <summary>[T] 함정 해제: 옆 함정이 하나면 바로, 여러 개면 고르는 모드.</summary>
        public void BeginDisarm()
        {
            var u = Selected;
            if (!CanDisarm(u, out var why)) { AddLog($"함정 해제 불가: {why}"); return; }
            var traps = DisarmableTraps(u);
            ClearModes();
            if (traps.Count == 1) { StartCoroutine(PlayerAction(DisarmTrap(u, traps[0]))); return; }
            DisarmMode = true;
            AddLog("해제할 함정을 클릭하세요.");
        }

        void TryDisarmAt(Vector2Int p)
        {
            var u = Selected;
            if (u == null || !DisarmableTraps(u).Contains(p)) { AddLog("옆 칸의 함정을 클릭하세요. (우클릭 취소)"); return; }
            DisarmMode = false;
            StartCoroutine(PlayerAction(DisarmTrap(u, p)));
        }

        IEnumerator DisarmTrap(Unit u, Vector2Int p)
        {
            DisarmMode = false;
            if (!Map.Traps.TryGetValue(p, out var trap)) yield break;
            u.Ap -= Database.DisarmAp;
            u.ActionsThisTurn.Add("함정 해제");
            CancelOrder(u);
            u.FaceTowards(GridToWorld(p));
            float w = u.PlayAction(AnimKind.Cast);
            yield return new WaitForSeconds(Mathf.Clamp(w, 0.15f, 0.5f));
            int chance = DisarmChanceOf(u);
            string name = trap == TrapType.Spike ? "가시 함정" : "독 함정";
            if (Random.Range(0, 100) < chance)
            {
                RemoveTrap(p);
                int gold = Random.Range(Database.DisarmGoldMin, Database.DisarmGoldMax + 1);
                Gold += gold;
                Art.Vfx("vfx_buff", GridToWorld(p) + Vector3.up * 0.2f, 0.3f, 1.5f, root);
                AudioManager.Sfx(Sounds.ChestOpen, 0.6f);
                AddPopup(u, $"해제 성공! +{gold} 골드", new Color(1f, 0.85f, 0.3f));
                AddLog($"<color=#9fe89f>{u.Def.Name}: {name} 해제 성공 ({chance}%)</color> +{gold} 골드");
                if (Random.value < Database.DisarmCardChance) GrantBonusCard("함정 부품");
                Achievements.AddDisarm();
            }
            else
            {
                AddPopup(u, "해제 실패!", new Color(1f, 0.45f, 0.35f));
                TriggerTrap(u, p, trap, 2);   // 큰 타격 (함정은 남는다)
            }
            yield return new WaitForSeconds(0.3f);
        }

        // ── 원형 행동 메뉴 ────────────────────────────────
        // 1단계: 굴림 · 전투 · 넘김 · 특수 · 잠금 · 경계 · 취소
        // 전투 → 공격 · 스킬 · 방어 · 휴식 · 매복 · (일반) · 뒤로
        // 특수 → 함정 해제 · 대화 · 뒤로
        public struct RadialAction
        {
            public string Id, Label, Key, Tip;
            public bool Enabled, Active;
            public Color Color;
        }

        static RadialAction RA(string id, string label, string key, string tip, bool enabled, bool active, Color c) =>
            new RadialAction { Id = id, Label = label, Key = key, Tip = tip, Enabled = enabled, Active = active, Color = c };

        /// <summary>지금 펼쳐진 원형 메뉴 단계: root / combat / special.</summary>
        public string RadialPage { get; private set; } = "root";
        Unit radialFor;
        bool radialSuppressed;

        /// <summary>소환 직후처럼, 유닛을 직접 클릭하기 전까지 원형 메뉴를 띄우지 않는다.</summary>
        void SuppressRadial() => radialSuppressed = true;

        static readonly Color ColRoll = new Color(0.25f, 0.45f, 0.85f);
        static readonly Color ColCombat = new Color(0.65f, 0.25f, 0.2f);
        static readonly Color ColSpecial = new Color(0.6f, 0.45f, 0.15f);
        static readonly Color ColLock = new Color(0.35f, 0.38f, 0.48f);
        static readonly Color ColCancel = new Color(0.5f, 0.25f, 0.45f);
        static readonly Color ColBack = new Color(0.3f, 0.3f, 0.34f);

        /// <summary>선택한 유닛 오른쪽에 반원으로 띄울 행동 목록 (현재 단계).</summary>
        public List<RadialAction> RadialActions()
        {
            var list = new List<RadialAction>();
            var u = Selected;
            if (u == null || u.Dead || !u.Controllable || !CanControl || DiceRolling || radialSuppressed) return list;
            if (radialFor != u) { radialFor = u; RadialPage = "root"; }
            bool group = IsGrouped;
            bool anyOrder = false;
            foreach (var t in CommandTargets()) if (t != null && t.Order != null) anyOrder = true;

            if (u.Vigil && !group)
            {
                list.Add(RA("vigil", "풀기", "K", "경계 해제" + (u.Order != null && u.Order.Target != null ? $"\n반격 목표: {u.Order.Target.Def.Name}" : ""), true, true, VigilColor * 0.6f));
                return list;
            }
            if (u.Locked && !group)
            {
                list.Add(RA("lock", "풀기", "L", "잠금 해제", true, true, LockColor * 0.6f));
                if (anyOrder) list.Add(RA("cancel", "취소", "⌫", "예약 취소", true, false, ColCancel));
                return list;
            }
            if (u.SummonSick && !group)
            {
                // 소환된 턴: 행동은 못 하지만 다음 턴을 위한 예약/잠금은 가능
                list.Add(RA("info", "대기", "", "소환된 턴에는 행동할 수 없습니다. 바닥/적을 클릭해 다음 턴 행동을 예약할 수 있습니다.", false, false, ColBack));
                list.Add(RA("lock", "잠금", "L", "잠금 — 풀기 전까지 매 턴 행동 완료", true, false, ColLock));
                if (anyOrder) list.Add(RA("cancel", "취소", "⌫", "예약 취소", true, false, ColCancel));
                return list;
            }

            var npc = !group ? AdjacentNpc(u) : null;
            bool trap = !group && (DisarmableTraps(u).Count > 0 || PushTargets(u).Count > 0);

            var abilities = u.Abilities;
            string[] keys = { "Q", "E", "F", "R" };
            bool CanUse(AbilityDef ab) => !group && u.Rolled && CanAct(u) && u.Ap >= ApCostOf(ab, u) && u.Mp >= ab.MpCost;
            if (RadialPage == "attack")
            {
                // 공격 ▶ : 일반 공격 / 기술을 이름과 함께 고른다
                for (int i = 0; i < abilities.Length && i < 4; i++)
                {
                    var ab = Database.Ability(abilities[i]);
                    string cost = ab.MpCost > 0 ? $"AP {ApCostOf(ab, u)} · MP {ab.MpCost}" : $"AP {ApCostOf(ab, u)}";
                    list.Add(RA("ab" + i, i == 0 ? "일반" : "기술", $"{keys[i]} {ab.Name}", $"{(i == 0 ? "일반 공격" : "기술")}: {ab.Name} ({cost}) — {ab.Desc}" + (!u.Rolled ? "\n먼저 주사위를 굴리세요" : ""),
                        CanUse(ab), SelectedAbility == i, i == 0 ? ColCombat : new Color(0.45f, 0.25f, 0.55f)));
                }
                list.Add(RA("backc", "뒤로", "", "전투 메뉴로", true, false, ColBack));
                return list;
            }
            if (RadialPage == "weapon" && !group && u.Def.CanSwitchWeapon)
            {
                // 무기 ▶ : 한 손 무기 / 양 손 무기
                CanSwitchWeapon(u, true, out var why1);
                CanSwitchWeapon(u, false, out var why2);
                list.Add(RA("w1", "한손", "한 손 무기", $"한 손 무기: {u.Def.OneHandName} — 기술 {AbilityNames(u.Def.OneHandSkills)}. 빈 손에 횃불 · 방패 등을 들 수 있음" + (u.OneHanded ? "" : why1 != null ? $"\n<color=#ff8a6a>불가: {why1}</color>" : ""),
                    u.OneHanded || why1 == null, u.OneHanded, new Color(0.4f, 0.45f, 0.6f)));
                list.Add(RA("w2", "양손", "양 손 무기", $"양 손 무기: {u.Def.TwoHandName} — 기술 {AbilityNames(u.Def.TwoHandSkills)}. 두 손을 다 써서 횃불 · 손 장비는 내려놓음" + (!u.OneHanded ? "" : why2 != null ? $"\n<color=#ff8a6a>불가: {why2}</color>" : ""),
                    !u.OneHanded || why2 == null, !u.OneHanded, new Color(0.55f, 0.35f, 0.3f)));
                list.Add(RA("backc", "뒤로", "", "전투 메뉴로", true, false, ColBack));
                return list;
            }
            if (RadialPage == "weapon") RadialPage = "combat";
            if (RadialPage == "combat")
            {
                bool anyUse = false;
                for (int i = 0; i < abilities.Length && i < 4; i++) anyUse |= CanUse(Database.Ability(abilities[i]));
                list.Add(RA("attack", "공격", "▶", "일반 공격 · 기술 고르기" + (!u.Rolled ? "\n먼저 주사위를 굴리세요" : ""),
                    anyUse || group, SelectedAbility >= 0, ColCombat));
                list.Add(RA("guard", "방어", "G", StanceTip(u, Stance.Guard, group),
                    u.Stance == Stance.Guard || CanSetStance(u, Stance.Guard, out _) || group, u.Stance == Stance.Guard, new Color(0.22f, 0.38f, 0.6f)));
                list.Add(RA("rest", "휴식", "V", StanceTip(u, Stance.Rest, group),
                    u.Stance == Stance.Rest || CanSetStance(u, Stance.Rest, out _) || group, u.Stance == Stance.Rest, new Color(0.22f, 0.5f, 0.32f)));
                if (!group && u.Def.CanSwitchWeapon)
                    list.Add(RA("weapon", "무기", "▶", $"무기 전환 — 한 손 무기 · 양 손 무기 (지금: {u.WeaponName})\n방어 · 휴식처럼 이번 턴에 공격했거나 공격받았으면 바꿀 수 없음",
                        true, false, new Color(0.45f, 0.42f, 0.5f)));
                if (u.Def.CanAmbush || (group && Group.Exists(g => g.Def.CanAmbush)))
                    list.Add(RA("ambush", "매복", "B", StanceTip(u, Stance.Ambush, group),
                    u.Stance == Stance.Ambush || CanSetStance(u, Stance.Ambush, out _) || group, u.Stance == Stance.Ambush, new Color(0.5f, 0.32f, 0.1f)));
                if (u.Stance != Stance.None && !group)
                    list.Add(RA("normal", "일반", "N", "일반 태세로 돌아가기", CanSetStance(u, Stance.None, out _), false, new Color(0.35f, 0.35f, 0.4f)));
                list.Add(RA("back", "뒤로", "", "처음으로", true, false, ColBack));
                return list;
            }
            // 특수 행동: 지금 할 수 있는 것만 보여 준다
            bool canDisarm = trap && DisarmableTraps(u).Count > 0 && CanDisarm(u, out _);
            bool canPush = !group && PushTargets(u).Count > 0 && CanPush(u, out _);
            bool canTalk = npc != null;
            bool onLink = !group && Map.TryLink(u.Pos, out _);
            bool canLink = onLink && CanUseLink(u, out _);
            bool nearVoid = !group && AdjacentVoid(u).HasValue;
            bool canJump = nearVoid && CanJumpDown(u, out _);
            bool ropeSpot = !group && RopeTarget(u, out _, out _).HasValue;
            bool canRope = ropeSpot && CanRope(u, out _);
            bool torchSpot = !group && TorchWallDir(u).HasValue;
            bool anySpecial = !group && (canDisarm || canPush || canTalk || onLink || nearVoid || ropeSpot || torchSpot);
            if (RadialPage == "special" && !anySpecial) RadialPage = "root";
            if (RadialPage == "special")
            {
                if (canDisarm)
                    list.Add(RA("disarm", "함정", "T", $"함정 해제 — AP {Database.DisarmAp}, 성공률 {DisarmChanceOf(u)}% (실패 시 피해 2배)", true, DisarmMode, new Color(0.6f, 0.45f, 0.15f)));
                if (canTalk)
                    list.Add(RA("talk", "대화", "", $"{npc.Def.Name}와(과) 대화", true, false, new Color(0.25f, 0.5f, 0.5f)));
                if (canPush)
                    list.Add(RA("push", "밀기", "P", $"상자 밀기 — AP {u.Def.PushCost}", true, PushMode, new Color(0.5f, 0.38f, 0.25f)));
                if (onLink)
                {
                    string ln = LinkActionName(u);
                    CanUseLink(u, out var lwhy);
                    string to = Map.TryLink(u.Pos, out var lt) ? (Map.FloorOf(lt) != Map.FloorOf(u.Pos) ? $" → {Map.FloorName(Map.FloorOf(lt))}" : " → 짝 문양") : "";
                    list.Add(RA("link", ln == "순간이동" ? "이동" : ln == "올라가기" ? "오름" : "내림", "", $"{ln}{to} — AP {Database.StairsAp} (이동 횟수와 별개)" + (canLink ? "" : $"\n{lwhy}"),
                        canLink, false, new Color(0.3f, 0.45f, 0.65f)));
                }
                if (nearVoid)
                {
                    CanJumpDown(u, out var jwhy);
                    list.Add(RA("jump", "낙하", "", $"뛰어내리기 — 뚫린 구멍으로 아래층({Map.FloorName(Map.FloorOf(u.Pos) - 1)})에 착지. AP {Database.StairsAp}, 떨어지는 층마다 최대 체력 {GenTuning.FallPctPerFloor}% 피해" + (canJump ? "" : $"\n{jwhy}"),
                        canJump, false, new Color(0.45f, 0.35f, 0.55f)));
                }
                if (ropeSpot)
                {
                    CanRope(u, out var rwhy);
                    list.Add(RA("rope", "밧줄", "", RopeDesc(u) + (canRope ? "" : $"\n{rwhy}"), canRope, false, new Color(0.5f, 0.42f, 0.28f)));
                }
                if (torchSpot)
                    list.Add(RA("torchwall", "횃불", "", "벽에 횃불 설치 — 들고 있는 횃불을 옆 벽에 건다 (그 자리에서 계속 주변을 밝힘)", CanControl, false, new Color(0.75f, 0.45f, 0.15f)));
                list.Add(RA("back", "뒤로", "", "처음으로", true, false, ColBack));
                return list;
            }

            // root
            if (!u.Rolled || group)
                list.Add(RA("roll", "굴림", "Space", group ? "그룹 주사위 굴리기" : u.Order != null ? "주사위 굴리기 — 굴리면 예약한 행동을 바로 실행" : "주사위 굴리기",
                    CanCommand(u) && (!u.Rolled || group) && !u.StunnedThisTurn, false, ColRoll));
            list.Add(RA("combat", "전투", "▶", "공격 · 스킬 · 방어 · 휴식 · 매복", true, false, ColCombat));
            bool canSkip = !u.StunnedThisTurn && u.Stance == Stance.None && (!u.Rolled || u.Ap > 0);
            list.Add(RA("skip", "넘김", "X", "행동 넘기기 — 남은 AP를 버림", canSkip || group, false, new Color(0.45f, 0.35f, 0.22f)));
            if (anySpecial)
            {
                var names = new List<string>();
                if (canDisarm) names.Add("함정 해제");
                if (canTalk) names.Add("대화");
                if (canPush) names.Add("상자 밀기");
                if (onLink) names.Add(LinkActionName(u));
                if (nearVoid) names.Add("뛰어내리기");
                if (ropeSpot) names.Add("밧줄");
                if (torchSpot) names.Add("횃불 설치");
                list.Add(RA("special", "특수", "▶", string.Join(" · ", names), true, false, ColSpecial));
            }
            list.Add(RA("lock", "잠금", "L", "잠금 — 풀기 전까지 매 턴 행동 완료 (지금 태세 유지)", true, false, ColLock));
            list.Add(RA("vigil", "경계", "K", "경계 — 풀기 전까지 매 턴 대기. 공격받으면 그 적을 노려 다음 내 턴 시작에 자동 반격\n(사거리 밖이면 다가가고, 사이에 다른 적이 있으면 앞의 적을 공격)", true, false, VigilColor * 0.55f));
            if (anyOrder) list.Add(RA("cancel", "취소", "⌫", "예약 취소", true, false, ColCancel));
            return list;
        }

        /// <summary>태세 버튼 설명: 지금 못 하면 그 이유까지.</summary>
        string StanceTip(Unit u, Stance s, bool group)
        {
            string tip = $"{StanceName(s)} — {StanceDesc(u.Def, s)}";
            if (!group && u.Stance != s && !CanSetStance(u, s, out var why)) tip += $"\n<color=#ff8a6a>{StanceName(s)} 불가: {why}</color>";
            return tip;
        }

        static string AbilityNames(string[] ids) => ids == null ? "-" : string.Join(" · ", System.Array.ConvertAll(ids, id => Database.Ability(id)?.Name ?? id));

        static string Short(string s) => s.Length <= 3 ? s : s.Substring(0, 2);

        public void DoRadial(string id)
        {
            if (!CanControl) return;
            switch (id)
            {
                case "combat": RadialPage = "combat"; AudioManager.Sfx(Sounds.Click, 0.4f); return;
                case "attack": RadialPage = "attack"; AudioManager.Sfx(Sounds.Click, 0.4f); return;
                case "backc": RadialPage = "combat"; AudioManager.Sfx(Sounds.Click, 0.4f); return;
                case "weapon": RadialPage = "weapon"; AudioManager.Sfx(Sounds.Click, 0.4f); return;
                case "w1": if (Selected != null && !Selected.OneHanded) SwitchWeapon(true); return;
                case "w2": if (Selected != null && Selected.OneHanded) SwitchWeapon(false); return;
                case "special": RadialPage = "special"; AudioManager.Sfx(Sounds.Click, 0.4f); return;
                case "rope": RopeSelected(); return;
                case "torchwall": if (Selected != null) PlaceWallTorch(Selected); return;
                case "back": RadialPage = "root"; AudioManager.Sfx(Sounds.Click, 0.4f); return;
                case "roll": RollSelected(); break;
                case "ab0": SelectAbility(0); break;
                case "ab1": SelectAbility(1); break;
                case "ab2": SelectAbility(2); break;
                case "ab3": SelectAbility(3); break;
                case "push": BeginPush(); break;
                case "guard": Defend(); break;
                case "rest": Rest(); break;
                case "ambush": Ambush(); break;
                case "normal": NormalStance(); break;
                case "skip": SkipSelected(); break;
                case "lock": ToggleLock(); break;
                case "vigil": ToggleVigil(); break;
                case "disarm": BeginDisarm(); break;
                case "link": UseLinkSelected(); break;
                case "jump": JumpDownSelected(); break;
                case "cancel": CancelSelectedOrders(); break;
                case "talk":
                {
                    var npc = Selected != null ? AdjacentNpc(Selected) : null;
                    if (npc != null) TryTalk(npc);
                    break;
                }
            }
        }

        /// <summary>주사위를 굴린 직후: 예약된 행동이 있으면 바로 실행 (이동은 AP만큼만 목적지 쪽으로).</summary>
        IEnumerator RollAndRunOrder(Unit u)
        {
            yield return RollDice(u);
            if (u == null || u.Dead || IsOver || u.Order == null) yield break;
            if (AttackOrderLost(u)) { AwaitNewCommand(u); ordersAwaitingInput.Clear(); yield break; }
            AddLog($"<color=#c9a0ff>{u.Def.Name}: 예약한 행동 실행</color>");
            yield return ExecuteOrder(u);
        }

        // ── 이동 경로 화살표 ──────────────────────────────
        Mesh arrowMesh;
        readonly List<Vector3> arVerts = new List<Vector3>();
        readonly List<Color> arCols = new List<Color>();
        readonly List<int> arTris = new List<int>();
        readonly List<GameObject> groupRings = new List<GameObject>();
        Vector2Int previewOrderTile = new Vector2Int(-99, -99);
        List<Vector2Int> previewOrderPath;

        void EnsureArrowMesh()
        {
            if (arrowMesh != null) return;
            arrowMesh = new Mesh { name = "PathArrows" };
            arrowMesh.MarkDynamic();
            var mat = Gfx.TransparentMat(Color.white);
            mat.renderQueue = 3002;
            MakeMeshObject("PathArrows", arrowMesh, mat);
        }

        /// <summary>바닥에 화살표 하나 (칸 좌표 경로). from 칸에서 시작해 path를 따라 마지막 칸을 가리킨다.</summary>
        void AddArrow(Vector2Int from, List<Vector2Int> path, Color c, float width = 0.16f)
        {
            if (path == null || path.Count == 0) return;
            var pts = new List<Vector3>(path.Count + 1) { CellCenter(from) };
            var prev = from;
            foreach (var p in path)
            {
                // 계단/순간이동 문양을 건너는 곳에서 화살표를 끊는다 (층 사이로 긴 줄이 그어지지 않게)
                if (Manhattan(prev, p) != 1)
                {
                    AddArrowWorld(pts, c, width);
                    pts = new List<Vector3> { CellCenter(p) };
                }
                else pts.Add(CellCenter(p));
                prev = p;
            }
            AddArrowWorld(pts, c, width);
        }

        static readonly Color NoPathCol = new Color(1f, 0.3f, 0.25f, 0.85f);

        /// <summary>칸 위에 X 표시 (갈 수 없음).</summary>
        void AddCross(Vector2Int p, Color c)
        {
            var m = CellCenter(p);
            float y = FloorY + OverlayLift + 0.014f, r = 0.3f, w = 0.06f;
            foreach (var d in new[] { new Vector3(1f, 0f, 1f).normalized, new Vector3(1f, 0f, -1f).normalized })
            {
                var n = new Vector3(-d.z, 0f, d.x) * w;
                ArQuad(m - d * r - n, m - d * r + n, m + d * r + n, m + d * r - n, c, y);
            }
        }

        void AddArrowWorld(List<Vector3> pts, Color c, float width)
        {
            if (pts.Count < 2) return;
            float y = FloorY + OverlayLift + 0.012f;
            for (int i = 0; i < pts.Count - 1; i++)
            {
                var a = pts[i];
                var b = pts[i + 1];
                var d = b - a;
                d.y = 0;
                float len = d.magnitude;
                if (len < 0.001f) continue;
                d /= len;
                bool first = i == 0, last = i == pts.Count - 2;
                var s = first ? a + d * 0.22f : a - d * (width * 0.5f);
                var e = last ? b - d * 0.3f : b;
                var n = new Vector3(-d.z, 0f, d.x) * (width * 0.5f);
                ArQuad(s - n, s + n, e + n, e - n, c, y);
                if (last)
                {
                    var hn = new Vector3(-d.z, 0f, d.x) * (width * 1.5f);
                    ArTri(e - hn, e + hn, b - d * 0.02f, c, y);
                }
            }
        }

        void ArQuad(Vector3 a, Vector3 b, Vector3 c2, Vector3 d, Color c, float y)
        {
            int i = arVerts.Count;
            a.y = b.y = c2.y = d.y = y;
            arVerts.Add(a); arVerts.Add(b); arVerts.Add(c2); arVerts.Add(d);
            for (int k = 0; k < 4; k++) arCols.Add(c);
            arTris.Add(i); arTris.Add(i + 1); arTris.Add(i + 2);
            arTris.Add(i); arTris.Add(i + 2); arTris.Add(i + 3);
        }

        void ArTri(Vector3 a, Vector3 b, Vector3 c2, Color c, float y)
        {
            int i = arVerts.Count;
            a.y = b.y = c2.y = y;
            arVerts.Add(a); arVerts.Add(b); arVerts.Add(c2);
            for (int k = 0; k < 3; k++) arCols.Add(c);
            arTris.Add(i); arTris.Add(i + 1); arTris.Add(i + 2);
        }

        /// <summary>매 프레임: 마우스 아래 이동 경로, 예약된 이동/공격, 예약 미리보기 화살표.</summary>
        void UpdateArrows(bool showMove)
        {
            EnsureArrowMesh();
            arVerts.Clear(); arCols.Clear(); arTris.Clear();
            var sel = Selected;

            if (CanControl)
            {
                // 예약된 행동
                foreach (var u in Units)
                {
                    if (!u.Controllable || u.Order == null || u.Dead) continue;
                    var o = u.Order;
                    if (o.Kind == OrderKind.Attack && (o.Target == null || o.Target.Dead)) continue;
                    if (Time.frameCount - o.PathFrame > 20) RefreshOrderPath(u);
                    if (o.Kind == OrderKind.Move) AddArrow(u.Pos, o.Path, OrderMoveCol);
                    else
                    {
                        var start = u.Pos;
                        if (o.Path != null && o.Path.Count > 0) { AddArrow(u.Pos, o.Path, OrderMoveCol * 0.85f); start = o.Path[o.Path.Count - 1]; }
                        AddArrowWorld(new List<Vector3> { CellCenter(start), CellCenter(o.Target.Pos) }, OrderAttackCol, 0.2f);
                    }
                }

                // 마우스 아래: 이동 경로 / 공격 / 예약 미리보기
                if (hoverTile.HasValue && sel != null && sel.Controllable && !sel.Locked && SelectedCard < 0 && SelectedAbility < 0 && !DisarmMode)
                {
                    var hp = hoverTile.Value;
                    var hu = HoveredUnitOrAt(hp);
                    if (showMove && hoverUnit == null && reachDist.ContainsKey(hp))
                        AddArrow(sel.Pos, BuildPath(hp, reachParent, sel.Pos), HoverPathCol, 0.18f);
                    else if (hu != null && Hostile(hu.Team, Team.Player) && Seen(hu) && sel.Rolled && HitWith(sel, hu) != null)
                        AddArrowWorld(new List<Vector3> { CellCenter(sel.Pos), CellCenter(hu.Pos) }, OrderAttackCol, 0.2f);
                    else if ((!sel.Rolled || sel.SummonSick) && !IsGrouped && hu == null && hp != sel.Pos && (Map.IsPassable(hp, sel.Flying) || !IsExplored(hp)))
                    {
                        if (hp != previewOrderTile) { previewOrderTile = hp; previewOrderPath = OrderPathTo(sel, hp); }
                        if (previewOrderPath != null) AddArrow(sel.Pos, previewOrderPath, PreviewOrderCol);
                        else AddCross(hp, NoPathCol);   // 아는 길로는 갈 수 없음
                    }
                }
            }

            arrowMesh.Clear();
            arrowMesh.SetVertices(arVerts);
            arrowMesh.SetColors(arCols);
            arrowMesh.SetTriangles(arTris, 0);
            arrowMesh.RecalculateBounds();
        }

        /// <summary>그룹으로 선택된 유닛들의 발밑 고리.</summary>
        void UpdateGroupRings()
        {
            int n = IsGrouped ? Group.Count : 0;
            while (groupRings.Count < n)
            {
                var r = Gfx.Prim(PrimitiveType.Cylinder, root, Vector3.zero, new Vector3(0.9f, 0.005f, 0.9f),
                    new Color(0.5f, 0.85f, 1f), false, 1.5f, "GroupRing");
                r.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                groupRings.Add(r);
            }
            for (int i = 0; i < groupRings.Count; i++)
            {
                var r = groupRings[i];
                if (r == null) continue;
                bool on = i < n && Group[i] != null && !Group[i].Dead && Group[i] != Selected;
                r.SetActive(on);
                if (on) r.transform.position = Group[i].transform.position + Vector3.up * 0.003f;
            }
        }
    }
}
