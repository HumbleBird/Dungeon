using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 유닛 행동 넘기기, 태세(방어/휴식/매복), 턴 종료 확인, 행동 요약, 카드 예약, 처치 보상.
    /// </summary>
    public partial class GameManager
    {
        // ── 행동 넘기기 / 태세 ─────────────────────────────
        bool CanCommand(Unit u) => CanControl && Orderable(u);

        /// <summary>명령할 수 있는 유닛인가 (조작 가능 여부 제외). PlayerAction 코루틴 안에서는 Busy라 CanCommand가 항상 거짓이므로 이것을 쓴다.</summary>
        static bool Orderable(Unit u) => u != null && !u.Dead && u.Controllable && !u.StunnedThisTurn && !u.Locked;

        /// <summary>남은 AP를 모두 버리고 이 유닛의 행동을 끝낸다. (주사위를 안 굴렸어도 가능). 그룹 선택이면 모두.</summary>
        public void SkipSelected()
        {
            if (Group.Count > 1)
            {
                foreach (var g in Group.ToArray()) SkipUnit(g, false);
                SelectNextIdle(null);
                return;
            }
            SkipUnit(Selected, true);
        }

        void SkipUnit(Unit u, bool selectNext)
        {
            if (!CanCommand(u)) return;
            if (u.Rolled && u.Ap <= 0) { AddLog($"{u.Def.Name}은(는) 이미 행동을 마쳤습니다."); return; }
            if (!CanAct(u)) { AddLog($"{u.Def.Name}은(는) {StanceName(u.Stance)} 중입니다."); return; }
            ClearModes();
            u.Rolled = true;
            u.Ap = 0;
            AddPopup(u, "대기", new Color(0.75f, 0.75f, 0.75f));
            AddLog($"{u.Def.Name}: 행동 종료 — {u.TurnSummary()}");
            if (selectNext) SelectNextIdle(u);
        }

        // ── 태세 ──────────────────────────────────────────
        // 일반/방어/휴식/매복은 자기 턴에 언제든 바꿀 수 있다. (AP는 그대로 보존 → 일반으로 돌아오면 다시 행동 가능)
        // 단, 태세 중 피격/버프/회복 등 능력치 변화가 생기면 "고정"되어 그 턴에는 바꿀 수 없다.
        // 태세는 다음 자기 턴 시작 때 풀린다. 휴식 회복은 상대 턴까지 다 지난 뒤, 다음 자기 턴이 시작될 때 들어온다.

        public static string StanceName(Stance s) => s switch
        {
            Stance.Guard => "방어", Stance.Rest => "휴식", Stance.Ambush => "매복", _ => "일반"
        };

        public static string StanceDesc(UnitDef d, Stance s) => s switch
        {
            Stance.Guard => d.GuardCounter > 0 ? $"받는 피해 -{d.GuardReduce}%, 근접 반격 {d.GuardCounter}, 밀쳐내기 무시" : $"받는 피해 -{d.GuardReduce}%, 밀쳐내기 무시",
            Stance.Rest => $"다음 내 턴 시작에 체력 +{d.RestHp}" + (d.MaxMp > 0 && d.RestMp > 0 ? $", MP +{d.RestMp}" : "") + " (공격하지 않은 턴에만, 이동 후 가능)",
            Stance.Ambush => d.CanAmbush ? $"적이 사거리에 들어오면 기습 (피해 +{d.AmbushDmg}). 적이 노리지 않음" : "매복 불가",
            _ => "이동/공격 가능"
        };

        public bool CanSetStance(Unit u, Stance s, out string why)
        {
            why = null;
            if (u != null && u.Locked) { why = "잠긴 유닛 (먼저 잠금 해제)"; return false; }
            if (u != null && u.SummonSick) { why = "소환된 턴에는 행동할 수 없음"; return false; }
            if (!CanCommand(u)) { why = "지금은 명령할 수 없음"; return false; }
            if (u.Stance == s) { why = "이미 그 태세"; return false; }
            if (u.StanceLocked && u.Stance != Stance.None) { why = "태세 중 능력치가 바뀌어 이번 턴엔 바꿀 수 없음"; return false; }
            if (s == Stance.Ambush && !u.Def.CanAmbush) { why = $"{u.Def.Name}은(는) 매복할 수 없음"; return false; }
            // 이동한 뒤에도 방어/휴식/매복 가능. 공격·스킬 등 다른 행동을 했으면 불가
            if ((s == Stance.Rest || s == Stance.Guard) && (u.AttackedThisTurn || HasNonMoveAction(u)))
            { why = "이번 턴에 이미 공격/스킬 등 행동을 함 (이동만 했으면 가능)"; return false; }
            if (s == Stance.Ambush && SpottedByEnemy(u, out var spotter))
            { why = $"적의 시야 안에 있음 ({spotter.Def.Name}) — 들킨 상태로는 매복할 수 없음"; return false; }
            if ((s == Stance.Rest || s == Stance.Guard) && u.ChangedThisTurn)
            { why = "이번 턴에 능력치가 바뀜 (피격/버프/회복 등)"; return false; }
            return true;
        }

        /// <summary>무기 전환 (한 손 ↔ 두 손). 방어 · 휴식처럼 이번 턴에 공격했거나 공격받았으면 불가. AP는 들지 않는다.</summary>
        public bool CanSwitchWeapon(Unit u, bool oneHand, out string why)
        {
            why = null;
            if (u == null || !u.Def.CanSwitchWeapon) { why = "무기를 바꿀 수 없는 유닛"; return false; }
            if (u.Locked) { why = "잠긴 유닛 (먼저 잠금 해제)"; return false; }
            if (u.SummonSick) { why = "소환된 턴에는 행동할 수 없음"; return false; }
            if (!CanCommand(u)) { why = "지금은 명령할 수 없음"; return false; }
            if (u.OneHanded == oneHand) { why = "이미 그 무기"; return false; }
            if (u.Stance != Stance.None) { why = "태세 중 (일반 태세로 돌아간 뒤)"; return false; }
            if (u.AttackedThisTurn || HasNonMoveAction(u)) { why = "이번 턴에 이미 공격/스킬 등 행동을 함 (이동만 했으면 가능)"; return false; }
            if (u.ChangedThisTurn) { why = "이번 턴에 공격받았거나 능력치가 바뀜"; return false; }
            return true;
        }

        public void SwitchWeapon(bool oneHand)
        {
            var u = Selected;
            if (!CanSwitchWeapon(u, oneHand, out var why)) { if (u != null) AddLog($"무기 전환 불가: {why}"); return; }
            u.UsingAlt = !u.UsingAlt;
            // 손이 줄면(두 손 무기 · 한 손 무기로 바꿈) 넘치는 장비(횃불 · 방패 …)는 아이템 카드로
            var back = new List<string>();
            if (u.FreeHands < 2 && u.Hand2 != null) { back.Add(u.Hand2); u.Hand2 = null; }
            if (u.FreeHands < 1 && u.Hand1 != null) { back.Add(u.Hand1); u.Hand1 = null; }
            if (u.FreeHands == 1 && ItemDb.Get(u.Hand1)?.Kind == ItemKind.TwoHand) { back.Add(u.Hand1); u.Hand1 = null; }
            foreach (var b in back) { var bd = ItemDb.Get(b); if (bd != null) ItemHand.Add(bd); }
            if (back.Count > 0) AddLog($"{u.Def.Name}: 손이 모자라 {string.Join(", ", back.ConvertAll(b => ItemDb.Get(b)?.Name))}을(를) 내려놓음 → 아이템 카드");
            u.LastAbility = -1;
            SelectedAbility = -1;
            u.ApplyWeaponVisual();
            SyncHeldTorch(u);
            string w = u.WeaponName;
            AddPopup(u, $"무기 전환: {w}", new Color(0.85f, 0.85f, 0.95f));
            AddLog($"{u.Def.Name}: {w}(으)로 무기 전환");
            AudioManager.Sfx(Sounds.Click, 0.7f);
            RadialPage = "combat";
        }

        /// <summary>선택 유닛의 태세 변경. 같은 태세를 다시 누르면 일반으로 돌아간다.</summary>
        public void SetStance(Stance s)
        {
            if (Group.Count > 1)
            {
                // 그룹: 각자 가능한 경우에만 같은 태세로
                foreach (var g in Group.ToArray())
                    if (g.Stance != s && CanSetStance(g, s, out _)) { ApplyStance(g, s); }
                AddLog($"그룹 {Group.Count}명: {StanceName(s)}");
                ClearModes();
                return;
            }
            var u = Selected;
            if (u == null || !u.Controllable) return;
            if (u.Stance == s && s != Stance.None) s = Stance.None;
            if (!CanSetStance(u, s, out var why)) { AddLog($"{StanceName(s)} 불가: {why}"); return; }
            ClearModes();
            ApplyStance(u, s);
            AddLog(s == Stance.None ? $"{u.Def.Name}: 일반 상태 (남은 AP {u.Ap})" : $"{u.Def.Name}: {StanceName(s)} — {StanceDesc(u.Def, s)}");
        }

        public void Defend() => SetStance(Stance.Guard);
        public void Rest() => SetStance(Stance.Rest);
        public void Ambush() => SetStance(Stance.Ambush);
        public void NormalStance() => SetStance(Stance.None);

        void ApplyStance(Unit u, Stance s)
        {
            u.Stance = s;
            u.StanceLocked = false;
            u.StanceThisTurn = s == Stance.None ? null : StanceName(s);
            var col = s switch
            {
                Stance.Guard => new Color(0.6f, 0.8f, 1f),
                Stance.Rest => new Color(0.6f, 1f, 0.7f),
                Stance.Ambush => new Color(0.75f, 0.75f, 0.75f),
                _ => Color.white
            };
            if (s == Stance.Guard) u.Flash(new Color(0.5f, 0.75f, 1f));
            if (Seen(u)) AddPopup(u, StanceName(s), col);
            ApplyFogToUnits();   // 적 매복은 보이지 않게
        }

        /// <summary>태세 중 능력치가 바뀌면 태세 고정.</summary>
        void StatChanged(Unit u)
        {
            MarkActed(u);   // 방어/휴식 조건: 이번 턴 능력치 변화
            if (u == null || u.Stance == Stance.None || u.StanceLocked) return;
            u.StanceLocked = true;
            if (u.IsPlayer && Phase == GamePhase.Player) AddPopup(u, "태세 고정", new Color(0.7f, 0.7f, 0.7f));
        }

        /// <summary>자기 턴 시작: 태세 해제.</summary>
        void ClearStances(Team side)
        {
            foreach (var u in Units)
                if (u.Team == side) { u.Stance = Stance.None; u.StanceLocked = false; }
            ApplyFogToUnits();
        }

        /// <summary>다음 자기 턴 시작 (태세가 풀리기 직전): 휴식 중이던 유닛 회복.</summary>
        void ResolveRest(Team side)
        {
            foreach (var u in Units.ToArray())
            {
                if (u.Team != side || u.Dead || u.Stance != Stance.Rest) continue;
                if (u.Def.RestHp > 0) HealUnit(u, u.Def.RestHp);
                if (u.MaxMp > 0 && u.Def.RestMp > 0 && u.Mp < u.MaxMp)
                {
                    int before = u.Mp;
                    u.Mp = Mathf.Min(u.MaxMp, u.Mp + u.Def.RestMp);
                    if (Seen(u)) AddPopup(u, $"MP +{u.Mp - before}", new Color(0.45f, 0.65f, 1f));
                }
                if (Seen(u)) Art.Vfx("vfx_heal", u.transform.position + Vector3.up * 0.2f, 0.3f, 1.5f, root);
            }
        }

        public bool CanAct(Unit u) => u != null && u.Stance == Stance.None;

        /// <summary>이동(걷기 · 계단 · 순간이동)을 뺀 행동을 이번 턴에 했는가.</summary>
        static bool HasNonMoveAction(Unit u)
        {
            foreach (var a in u.ActionsThisTurn)
                if (a != "올라가기" && a != "내려가기" && a != "순간이동") return true;
            return false;
        }

        /// <summary>이 유닛이 적(상대 팀)의 시야 안에 있는가: 시야 거리 안 + 시선이 트여 있음. 매복 조건.</summary>
        public bool SpottedByEnemy(Unit u, out Unit by)
        {
            by = null;
            if (u == null) return false;
            int best = int.MaxValue;
            foreach (var e in Units)
            {
                if (e.Dead || e.IsBuilding || e.Def.IsObstacle || e.IsNpc || !Hostile(e.Team, u.Team)) continue;
                if (e.Def.Boss && BossState == BossPhase.Dormant) continue;   // 잠든 보스는 보지 못함
                int d = Manhattan(e.Pos, u.Pos);
                if (d > SightOf(e) || d >= best || !LineOfSight(e.Pos, u.Pos)) continue;
                if (d > 1 && BehindOf(e, u)) continue;   // 등 뒤는 못 본다 (바로 옆은 기척으로 알아챔)
                best = d; by = e;
            }
            return by != null;
        }

        /// <summary>target이 viewer의 등 뒤(바라보는 방향에서 110° 넘게 벗어남)에 있는가.</summary>
        static bool BehindOf(Unit viewer, Unit target)
        {
            if (viewer.Visual == null) return false;
            var f = viewer.Visual.forward; f.y = 0f;
            var to = target.transform.position - viewer.transform.position; to.y = 0f;
            if (f.sqrMagnitude < 1e-4f || to.sqrMagnitude < 1e-4f) return false;
            return Vector3.Dot(f.normalized, to.normalized) < -0.34f;
        }

        void SelectNextIdle(Unit from)
        {
            var next = FirstPlayerUnit(x => x != from && (!x.Rolled || x.Ap > 0) && !x.StunnedThisTurn && x.Stance == Stance.None && x.Order == null);
            if (next != null) Select(next);
        }

        static bool IsAmbushing(Unit u) => u != null && u.Stance == Stance.Ambush;

        /// <summary>유닛이 한 칸 움직일 때마다: 상대편 매복 유닛이 사거리 안이면 기습한다 (AP 소모 없음, 매복은 풀림).</summary>
        /// <summary>지금 실행 중인 공격이 매복 기습인가 (기절 확률 · 상태 이상 지속 가산).</summary>
        bool ambushStrike;

        IEnumerator CheckAmbush(Unit mover)
        {
            foreach (var a in Units.ToArray())
            {
                if (mover.Dead || IsOver) yield break;
                if (a.Dead || !Hostile(a.Team, mover.Team) || !IsAmbushing(a) || mover.IsBuilding) continue;
                var basic = BasicOf(a);
                if (basic != null && RangeDist(a.Pos, mover.Pos) < basic.MinRange) basic = MeleeFallback(a, basic);   // 원거리 매복: 바로 옆이면 단검
                if (basic == null || Manhattan(a.Pos, mover.Pos) > basic.Range) continue;
                a.Stance = Stance.None;
                a.StanceLocked = false;
                ApplyFogToUnits();
                if (a.Team == Team.Enemy) LookAtTile(a.Pos);
                AddPopup(a, "기습!", new Color(1f, 0.85f, 0.3f));
                AddLog(a.IsPlayer ? $"{a.Def.Name}의 매복 기습!" : $"<color=#ff8a5a>매복해 있던 {a.Def.Name}의 기습!</color>");
                AudioManager.Sfx(Sounds.Curse, 0.6f);
                var bonus = new Status { Kind = StatusKind.AtkBuff, Amount = a.Def.AmbushDmg, Turns = 1, Label = "기습" };
                a.Statuses.Add(bonus);
                a.Ap += ApCostOf(basic, a);   // 기습은 AP를 쓰지 않음
                ambushStrike = true;          // 기습: 기절 확률 · 상태 이상 지속 가산
                try { yield return Cast(basic, a, a.Team, mover.Pos, mover); }
                finally { ambushStrike = false; }
                a.Statuses.Remove(bonus);
            }
        }

        // ── 적 태세 AI ────────────────────────────────────
        /// <summary>
        /// 행동 전: 적이 플레이어보다 먼저 상대를 발견했다면(플레이어는 이 적을 못 보는데, 적 시야 안에 아군이 있음)
        /// 지금 당장 칠 수 없을 때 매복해서 다가오기를 기다린다.
        /// </summary>
        bool EnemyTryAmbush(Unit e)
        {
            if (!e.Def.CanAmbush || e.Def.Boss || IsVisible(e.Pos)) return false;
            var basic = BasicOf(e);
            if (basic == null) return false;
            int sight = SightOf(e);
            Unit spotted = null;
            int best = int.MaxValue;
            foreach (var u in Units)
            {
                if (!Hostile(u.Team, e.Team) || u.Dead || u.IsBuilding) continue;
                int d = Manhattan(e.Pos, u.Pos);
                if (d > sight || !LineOfSight(e.Pos, u.Pos)) continue;
                if (d < best) { best = d; spotted = u; }
            }
            if (spotted == null) return false;
            // 이미 칠 수 있거나 확실히 닿는 거리면 매복보다 공격이 낫다
            int sureAp = e.Def.DiceCount;   // 최소 눈
            if (best <= basic.Range + Mathf.Max(0, sureAp - basic.ApCost)) return false;
            e.Aggro = true;
            ApplyStance(e, Stance.Ambush);
            return true;
        }

        /// <summary>
        /// 행동 후: 위협받는 위치면 방어, 안전하고 다쳤거나 MP가 모자라면 휴식.
        /// 위협 = 다음 턴 상대가 닿을 만한 거리(5칸) 안의 상대 유닛 수.
        /// </summary>
        void EnemyPostStance(Unit e)
        {
            if (e.Dead || e.Def.Boss || e.Stance != Stance.None) return;
            int threat = 0;
            foreach (var u in Units)
                if (Hostile(u.Team, e.Team) && !u.Dead && !u.IsBuilding && !HiddenFromFoes(u) && Manhattan(e.Pos, u.Pos) <= 5) threat++;
            float hpf = e.Hp / (float)Mathf.Max(1, e.MaxHp);

            if (threat > 0)
            {
                // 방어 가치: 감소율 × 예상 피격 + 반격 + 체력이 낮을수록 가중
                float value = e.Def.GuardReduce / 100f * threat * 2f + e.Def.GuardCounter * threat + (1f - hpf) * 2f;
                if (value >= 1f) ApplyStance(e, Stance.Guard);
                return;
            }
            bool needHp = e.Hp < e.MaxHp && e.Def.RestHp > 0;
            bool needMp = e.MaxMp > 0 && e.Mp < e.MaxMp && e.Def.RestMp > 0;
            if (!e.AttackedThisTurn && (needHp || needMp)) { ApplyStance(e, Stance.Rest); return; }
            // 할 일이 없으면 다시 숨어서 기다린다
            if (e.Def.CanAmbush && !IsVisible(e.Pos) && e.Aggro) ApplyStance(e, Stance.Ambush);
        }

        // ── 턴 종료 확인 ──────────────────────────────────
        /// <summary>설정: 턴 종료 확인 창에 "행동했지만 AP가 남은" 유닛도 띄울지. (한 번도 행동하지 않은 유닛은 항상 띄움)</summary>
        public static bool ConfirmLeftoverAp = true;

        /// <summary>이번 턴에 무엇이든 했는가 (이동 · 공격/스킬 · 계단 등 · 태세).</summary>
        public static bool ActedThisTurn(Unit u) =>
            u.MovedThisTurn > 0 || u.AttackedThisTurn || u.ActionsThisTurn.Count > 0 || u.Stance != Stance.None;

        /// <summary>
        /// 턴 종료 전에 확인할 아군 유닛: 한 번도 행동하지 않은 유닛 (잠금 · 경계 · 예약 · 기절 · 소환된 턴 제외)
        /// + 설정이 켜져 있으면 행동했지만 AP가 남은 유닛.
        /// </summary>
        public List<Unit> IdleUnits()
        {
            var list = new List<Unit>();
            foreach (var u in Units)
            {
                if (!u.Controllable || u.Dead || u.Locked || u.Vigil || u.Order != null || u.StunnedThisTurn || u.SummonSick || u.Stance != Stance.None) continue;
                bool acted = ActedThisTurn(u);
                if (!acted && (!u.Rolled || u.Ap > 0)) list.Add(u);                       // 한 번도 행동 안 함
                else if (acted && ConfirmLeftoverAp && u.Rolled && u.Ap > 0) list.Add(u);  // 행동했지만 AP 남음
            }
            // 한 번도 행동하지 않은 유닛을 먼저
            list.Sort((a, b) => ActedThisTurn(a).CompareTo(ActedThisTurn(b)));
            return list;
        }

        public bool EndTurnConfirmOpen { get; private set; }

        /// <summary>턴 종료 요청. AP가 남은 유닛이 있으면 먼저 확인 창을 띄운다.</summary>
        public void RequestEndTurn()
        {
            if (!CanControl) return;
            if (EndTurnConfirmOpen) { ConfirmEndTurn(); return; }
            if (IdleUnits().Count > 0) { EndTurnConfirmOpen = true; return; }
            EndTurn();
        }

        public void ConfirmEndTurn()
        {
            EndTurnConfirmOpen = false;
            EndTurn();
        }

        public void CancelEndTurn() => EndTurnConfirmOpen = false;

        /// <summary>확인 창에서 유닛을 눌렀을 때: 그 유닛을 선택하고 카메라를 옮긴다.</summary>
        public void FocusUnit(Unit u)
        {
            EndTurnConfirmOpen = false;
            if (u == null || u.Dead) return;
            Select(u);
            LookAtTile(u.Pos);
        }

        void LogTurnSummary()
        {
            var parts = new List<string>();
            foreach (var u in Units)
                if (u.IsPlayer && !u.IsBuilding && !u.Dead) parts.Add($"{u.Def.Name}: {u.TurnSummary()}");
            if (parts.Count > 0) AddLog("<color=#aaaaaa>턴 요약 — " + string.Join(" / ", parts) + "</color>");
        }

        // ── 카드 예약 ─────────────────────────────────────
        public class Reservation
        {
            public int Index;            // 손패 위치 (카드가 빠지면 갱신됨)
            public Vector2Int Target;
            public CardDef Card;
        }

        public readonly List<Reservation> Reservations = new List<Reservation>();

        public Reservation ReservationAt(int handIndex)
        {
            foreach (var r in Reservations) if (r.Index == handIndex) return r;
            return null;
        }

        void Reserve(int index, Vector2Int target)
        {
            var c = Hand[index];
            Reservations.RemoveAll(r => r.Index == index);
            Reservations.Add(new Reservation { Index = index, Target = target, Card = c });
            SelectedCard = -1;
            AudioManager.Sfx(Sounds.Click, 0.6f);
            AddLog($"<color=#c9a0ff>예약</color>: {c.Name} → 다음 턴 시작 시 자동 사용 (카드를 다시 누르면 취소)");
        }

        void CancelReservation(int index)
        {
            var r = ReservationAt(index);
            if (r == null) return;
            Reservations.Remove(r);
            AddLog($"예약 취소: {r.Card.Name}");
        }

        /// <summary>손패에서 index 카드가 빠졌을 때 예약 위치를 맞춘다.</summary>
        void OnHandRemoved(int index, bool log)
        {
            for (int i = Reservations.Count - 1; i >= 0; i--)
            {
                var r = Reservations[i];
                if (r.Index == index)
                {
                    Reservations.RemoveAt(i);
                    if (log) AddLog($"예약된 카드 {r.Card.Name}이(가) 사라져 예약이 취소되었습니다.");
                }
                else if (r.Index > index) r.Index--;
            }
        }

        /// <summary>턴 시작: 예약 순서대로 카드를 쓴다. 골드가 모자라면 예약 유지, 대상이 무효면 취소.</summary>
        IEnumerator RunReservations()
        {
            foreach (var r in Reservations.ToArray())
            {
                if (IsOver) yield break;
                if (!Reservations.Contains(r)) continue;
                if (r.Index < 0 || r.Index >= Hand.Count || Hand[r.Index] != r.Card) { Reservations.Remove(r); continue; }
                var c = r.Card;
                if (Gold < c.Cost) { AddLog($"예약 대기: {c.Name} (골드 {c.Cost} 필요, 보유 {Gold})"); continue; }
                if (!CardTargetValid(c, r.Target))
                {
                    Reservations.Remove(r);
                    AddLog($"예약 취소: {c.Name} — 대상 칸을 더 이상 쓸 수 없습니다.");
                    continue;
                }
                Reservations.Remove(r);
                AddLog($"<color=#c9a0ff>예약 실행</color>: {c.Name}");
                if (c.Type == CardType.Skill)
                {
                    var ab = Database.Ability(c.Ref);
                    PayCard(r.Index);
                    yield return Cast(ab, null, Team.Player, r.Target);
                }
                else
                {
                    TryPlayCard(r.Index, r.Target, false);
                    yield return new WaitForSeconds(0.35f);
                }
            }
        }

        bool CardTargetValid(CardDef c, Vector2Int p)
        {
            switch (c.Type)
            {
                case CardType.Unit: return IsSummonTile(p, CardFlying(c));
                case CardType.Building: return IsBuildTile(p, Database.Unit(c.Ref));
                default:
                {
                    var ab = Database.Ability(c.Ref);
                    return ab.Target == TargetKind.None || IsValidTarget(ab, null, Team.Player, p);
                }
            }
        }

        // ── 처치 보상 (RewardTable) ───────────────────────
        Unit lastAttacker;

        void GiveKillReward(Unit dead)
        {
            GainKillRes(dead);
            GainGems(dead, KillGems(dead));
            if (dead.Grade > 0) { Gold += dead.Grade; AddPopup(dead, $"+{dead.Grade} 골드 ({Grades.Name(dead.Grade)})", Grades.Color(dead.Grade)); }
            var e = RewardTable.Current.For(dead.Def.Id);
            if (e == null) return;
            var killer = lastAttacker != null && !lastAttacker.Dead && lastAttacker.IsPlayer ? lastAttacker : null;

            int gold = Random.Range(Mathf.Min(e.goldMin, e.goldMax), Mathf.Max(e.goldMin, e.goldMax) + 1);
            // 몬스터는 최소 골드를 보장하고, 본진에서 먼 곳의 몬스터일수록(둥지 새끼 포함) 더 준다
            // (강해지는 비율보다는 덜: 체력 +100%일 때 골드 +50%)
            gold = Mathf.RoundToInt(Mathf.Max(gold, Database.KillGoldMin) * (1f + TierAt(dead) * Database.DistRewardScale)) + dead.Def.BountyGold;
            if (gold > 0)
            {
                Gold += gold;
                AddPopup(dead, $"+{gold} 골드", new Color(1f, 0.85f, 0.3f));
            }

            if (Random.value < e.cardChance)
                for (int i = 0; i < Mathf.Max(1, e.cardCount); i++)
                {
                    CardDef card = null;
                    if (e.cards != null && e.cards.Count > 0)
                        Database.Cards.TryGetValue(e.cards[Random.Range(0, e.cards.Count)], out card);
                    if (e.ignoreCardLimit)
                    {
                        if (card != null && UniqueBlocked(card)) card = null;
                        if (card == null && TryItemInstead("처치 보상")) continue;
                        card = card == null ? RandomCard() : WithGrade(card);
                        AddToHand(card);
                        AddLog($"처치 보상 카드: {card.Name}");
                    }
                    else if (!GrantBonusCard("처치 보상", card)) break;
                }

            if (killer != null && e.mpToKiller > 0 && killer.MaxMp > 0)
            {
                int before = killer.Mp;
                killer.Mp = Mathf.Min(killer.MaxMp, killer.Mp + e.mpToKiller);
                if (killer.Mp > before) AddPopup(killer, $"MP +{killer.Mp - before}", new Color(0.45f, 0.65f, 1f));
            }

            if (e.chestChance > 0f && Random.value < e.chestChance)
            {
                var p = dead.Pos;
                if (Map.IsGround(p) && !Map.Items.ContainsKey(p) && !Map.Traps.ContainsKey(p) && p != Map.Treasure && cells[p.x, p.y] != null)
                {
                    Map.Items[p] = ItemType.Chest;
                    BuildItem(p, ItemType.Chest);
                    minimapDirty = true;
                    AddLog($"{dead.Def.Name}이(가) 보물 상자를 떨어뜨렸습니다!");
                }
            }
        }

        // ── MP ────────────────────────────────────────────
        void RegenMp(Team side)
        {
            foreach (var u in Units)
                if (u.Team == side && u.MaxMp > 0 && !u.Dead) u.Mp = Mathf.Min(u.MaxMp, u.Mp + Database.MpRegen + SynergyOf(u).MpRegen + (side == Team.Player ? RunConfig.Current.MpRegenBonus : 0));
        }
    }
}
