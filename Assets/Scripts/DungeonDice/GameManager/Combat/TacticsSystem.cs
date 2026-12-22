using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DungeonDice
{
    /// <summary>
    /// 전술 보조 시스템:
    /// - 3D 주사위 무대(DiceTray) 준비
    /// - 다운잼 유지비 / 굶주림 (매 턴 시작, 자동 지급 설정)
    /// - 은신 (적에게 안 보임, 스킬/이동 AP +1, 공격하거나 맞으면 풀림) / 지상 유닛 통과 규칙
    /// - 아웃라인 (마우스 호버 흰색, 등급 색, 여러 유닛 선택 + 함정 호버: 해제율 최고 노랑 / 나머지 빨강)
    /// - 배속 / 자동 턴 넘기기 (F2 / F3)
    /// - 몬스터 구성 (일반 · 등급 · 룸 보스 · 에어리어 보스 · 황금 고블린)
    /// - 방어력
    /// </summary>
    public class TacticsSystem
    {
        readonly GameManager gm;
        public TacticsSystem(GameManager gm) { this.gm = gm; }

        internal DiceTray diceTray;
        public DiceTray Dice3D => diceTray;

        internal void SetupDiceTray()
        {
            if (diceTray != null) return;
            diceTray = gm.gameObject.AddComponent<DiceTray>();
            if (gm.Cam != null) gm.Cam.cullingMask &= ~(1 << DiceTray.Layer);
        }

        // ── 다운잼 ────────────────────────────────────────
        /// <summary>다운잼 유지비 시스템은 어려움 난이도에서만 켜진다.</summary>
        public bool GemsOn => RunConfig.Current.Hard;
        public int Gems;
        public int GemsGainedThisTurn { get; internal set; }
        public bool UpkeepOpen;

        /// <summary>유지비 (다운잼/턴). 성능이 좋은(비싼) 유닛일수록, 등급이 높을수록 많이 먹는다.</summary>
        public int UpkeepOf(Unit u)
        {
            if (!GemsOn || u == null || u.Dead || !u.IsPlayer || u.Broken || u.Def.IsPortal || u.Def.IsWagon || u.IsObstacle) return 0;
            int baseCost = Mathf.Max(0, u.Def.Upkeep);
            if (u.IsBuilding) return baseCost;
            return baseCost + Grades.UpkeepAdd[Mathf.Clamp(u.Grade, 0, Grades.Count - 1)];
        }

        public int TotalUpkeep
        {
            get
            {
                int t = 0;
                foreach (var u in gm.Units) if (u.AutoFeed) t += UpkeepOf(u);
                return t;
            }
        }

        public void GainGems(Unit at, int n, string why = null)
        {
            if (n <= 0 || !GemsOn) return;
            Gems += n;
            GemsGainedThisTurn += n;
            if (at != null) gm.AddPopup(at, $"+{n} 다운잼", GemColor);
            if (why != null) gm.AddLog($"<color=#c58cff>다운잼 +{n}</color> ({why})");
        }

        public static readonly Color GemColor = new Color(0.78f, 0.55f, 1f);

        /// <summary>처치 보상 다운잼: 몬스터 처치가 가장 큰 공급원.</summary>
        internal int KillGems(Unit dead)
        {
            if (dead.Team != Team.Enemy || dead.Def.NoReward) return 0;
            if (dead.Def.GemDrop > 0) return dead.Def.GemDrop + dead.Grade;
            if (dead.Def.IsSpawner) return 4;
            if (dead.Def.Boss) return 10;
            if (dead.IsBuilding) return 0;
            return 2 + dead.Grade + (dead.WaveId != 0 ? 0 : 0);
        }

        /// <summary>턴 시작: 유지비 지급. 자동 지급이 꺼졌거나 다운잼이 모자라면 굶는다.</summary>
        internal IEnumerator ProcessUpkeep()
        {
            GemsGainedThisTurn = 0;
            if (!GemsOn) yield break;
            // 본진의 다운잼 샘: 매 턴 조금씩 (초반을 버틸 수 있게)
            if (gm.PortalUnit != null && !gm.PortalUnit.Dead) { Gems += Database.GemIncome; GemsGainedThisTurn += Database.GemIncome; }
            var list = gm.Units.FindAll(u => !u.Dead && UpkeepOf(u) > 0);
            if (list.Count == 0) yield break;
            // 먼저 받기(우선) → 비싼 유닛 순
            list.Sort((a, b) =>
            {
                int c = b.FeedFirst.CompareTo(a.FeedFirst);
                return c != 0 ? c : UpkeepOf(b).CompareTo(UpkeepOf(a));
            });
            int paid = 0, starving = 0, hungry = 0;
            var died = new List<Unit>();
            foreach (var u in list)
            {
                int cost = UpkeepOf(u);
                if (u.AutoFeed && Gems >= cost)
                {
                    Gems -= cost;
                    paid += cost;
                    u.Hunger = 0;
                    if (u.Starve > 0)
                    {
                        u.StarveRecover++;
                        if (u.StarveRecover >= Database.StarveRecoverTurns)
                        {
                            u.StarveRecover = 0;
                            u.Starve--;
                            gm.AddPopup(u, u.Starve == 0 ? "굶주림 회복!" : $"굶주림 -1 ({u.Starve})", GemColor);
                        }
                        else gm.AddPopup(u, $"회복 중 {u.StarveRecover}/{Database.StarveRecoverTurns}", new Color(0.7f, 0.6f, 0.9f));
                    }
                    continue;
                }
                // 배고픔: StarveGrace턴까지는 버틴다 (능력치 그대로)
                u.StarveRecover = 0;
                u.Hunger++;
                if (u.Hunger <= Database.StarveGrace)
                {
                    hungry++;
                    gm.AddPopup(u, $"배고픔 {u.Hunger}/{Database.StarveGrace}", new Color(0.8f, 0.65f, 1f));
                    continue;
                }
                // 굶주림
                u.Starve++;
                starving++;
                if (u.Hp > u.MaxHp) u.Hp = u.MaxHp;
                if (u.Starve >= Database.StarveMax) { died.Add(u); continue; }
                gm.AddPopup(u, $"굶주림 {u.Starve} (-{u.Starve * 10}%)", new Color(0.75f, 0.45f, 1f));
                if (u.Starve >= Database.StarveMax - 3)
                    gm.AddLog($"<color=#ff7a9a>{u.Def.Name}: 다운잼을 {Database.StarveMax - u.Starve}턴 더 못 먹으면 소멸합니다!</color>");
            }
            gm.AddLog($"<color=#c58cff>다운잼 샘 +{Database.GemIncome} · 유지비 -{paid}</color> (남은 {Gems})");
            if (hungry > 0) gm.AddLog($"<color=#c58cff>다운잼을 받지 못한 유닛 {hungry} — 배고픔 ({Database.StarveGrace}턴이 지나면 굶주려 약해집니다)</color>");
            if (starving > 0) gm.AddLog($"<color=#c58cff>다운잼을 받지 못한 유닛 {starving} — 능력치가 10%씩 떨어집니다 (U: 유지비 설정)</color>");
            foreach (var u in died)
            {
                if (u == null || u.Dead) continue;
                gm.AddLog($"<color=#ff6a8a>{u.Def.Name}이(가) 다운잼을 오래 받지 못해 소멸했습니다.</color>");
                gm.AddPopup(u, "소멸", new Color(0.8f, 0.4f, 1f), true);
                Art.Vfx("vfx_curse", u.transform.position, 0.5f, 1.5f, gm.root);
                gm.Kill(u);
                if (gm.IsOver) yield break;
            }
            if (starving > 0 || died.Count > 0) yield return new WaitForSeconds(0.35f);
        }

        public void ToggleAutoFeed(Unit u)
        {
            if (u == null || !u.IsPlayer) return;
            u.AutoFeed = !u.AutoFeed;
            AudioManager.Sfx(Sounds.Click, 0.5f);
            gm.AddLog(u.AutoFeed ? $"{u.Def.Name}: 다운잼 자동 지급 켬" : $"<color=#c58cff>{u.Def.Name}: 다운잼 자동 지급 끔 — 매 턴 굶습니다</color>");
        }

        public void ToggleFeedFirst(Unit u)
        {
            if (u == null || !u.IsPlayer) return;
            u.FeedFirst = !u.FeedFirst;
            AudioManager.Sfx(Sounds.Click, 0.5f);
        }

        /// <summary>바로 먹이기: 굶주린 유닛에게 지금 다운잼을 준다 (회복 진행 +1).</summary>
        public void FeedNow(Unit u)
        {
            int cost = Mathf.Max(1, UpkeepOf(u));
            if (u == null || (u.Starve <= 0 && u.Hunger <= 0) || Gems < cost) return;
            Gems -= cost;
            u.Hunger = 0;
            if (u.Starve <= 0) { gm.AddPopup(u, "배고픔 해소", GemColor); AudioManager.Sfx(Sounds.Click, 0.6f); return; }
            u.StarveRecover++;
            if (u.StarveRecover >= Database.StarveRecoverTurns) { u.StarveRecover = 0; u.Starve--; }
            gm.AddPopup(u, "다운잼 섭취", GemColor);
            AudioManager.Sfx(Sounds.Click, 0.6f);
        }

        // ── 다운잼 결정 (채취) ───────────────────────────
        internal void PlaceGemVeins()
        {
            if (!GemsOn) return;
            int n = Database.GemVeins(gm.Map.Width * gm.Map.Height);
            for (int i = 0; i < n; i++)
            {
                // 처음 셋은 본진 근처 (초반 버티기)
                var p = gm.RunEventSystem.RandomRoomTile(i < 3 ? 0.03f : 0.15f, i < 3 ? 0.3f : 0.95f);
                if (!p.HasValue) break;
                gm.Map.Items[p.Value] = ItemType.Gem;
                gm.BoardBuilder.BuildItem(p.Value, ItemType.Gem);
            }
            // 다운잼 조각 무더기: 방 여기저기에 3~6칸씩 흩어져 있다 (밟으면 +1)
            int piles = Database.GemPiles(gm.Map.Width * gm.Map.Height);
            for (int i = 0; i < piles; i++)
            {
                var c = gm.RunEventSystem.RandomRoomTile(i == 0 ? 0.05f : 0.1f, i == 0 ? 0.35f : 0.95f);
                if (!c.HasValue) break;
                int size = Random.Range(3, 7);
                var cand = new List<Vector2Int>();
                for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                {
                    var q = c.Value + new Vector2Int(dx, dy);
                    if (gm.Map.Get(q) == TileType.Floor && !gm.Map.Items.ContainsKey(q) && !gm.Map.Traps.ContainsKey(q) && gm.UnitAt(q) == null && gm.Map.RoomAt(q) >= 0) cand.Add(q);
                }
                cand.Sort((a, b) => GameManager.Manhattan(a, c.Value).CompareTo(GameManager.Manhattan(b, c.Value)) * 2 + Random.Range(-1, 2));
                for (int k = 0; k < cand.Count && k < size; k++)
                {
                    gm.Map.Items[cand[k]] = ItemType.GemShard;
                    gm.BoardBuilder.BuildItem(cand[k], ItemType.GemShard);
                }
            }
        }

        // ── 은신 ──────────────────────────────────────────
        /// <summary>적에게서 숨은 상태 (매복 또는 은신): 적이 노리거나 쫓지 않는다.</summary>
        internal static bool HiddenFromFoes(Unit u) => u != null && (u.Stance == Stance.Ambush || u.Stealthed || BossGimmickSystem.IsSwallowed(u));

        /// <summary>다른 지상 유닛 사이를 빠져나갈 수 있는가 (은신 중).</summary>
        internal static bool CanSlipPast(Unit u) => u != null && u.Stealthed;

        /// <summary>은신 중 이동 추가 AP.</summary>
        public int MoveApExtra(Unit u) => u != null && u.Stealthed ? 1 : 0;

        internal void BreakStealth(Unit u, string why)
        {
            if (u == null || !u.Stealthed) return;
            u.Statuses.RemoveAll(s => s.Kind == StatusKind.Stealth);
            gm.AddPopup(u, "은신 해제", new Color(0.75f, 0.7f, 1f));
            if (why != null && gm.FogSystem.Seen(u)) gm.AddLog($"{u.Def.Name}: 은신이 풀렸습니다 ({why})");
            gm.FogSystem.ApplyFogToUnits();
        }

        // ── 아웃라인 ──────────────────────────────────────
        internal static readonly Color DisarmBest = new Color(1f, 0.9f, 0.2f);
        internal static readonly Color DisarmWorse = new Color(1f, 0.25f, 0.2f);
        internal readonly Dictionary<Unit, Color> disarmOutline = new Dictionary<Unit, Color>();
        public IReadOnlyDictionary<Unit, Color> DisarmCompare => disarmOutline;

        internal void UpdateOutlines()
        {
            if (gm.Cam != null) Shader.SetGlobalFloat("_DDOutlinePixel", 2f * gm.Cam.orthographicSize / Mathf.Max(60, BoardBuilder.PixelResolution));

            // 여러 유닛을 선택한 채 함정에 마우스: 해제율이 가장 높은 유닛 노랑, 나머지 빨강
            disarmOutline.Clear();
            if (gm.OrderSystem.IsGrouped && gm.InputController.hoverTile.HasValue && gm.Map.Traps.ContainsKey(gm.InputController.hoverTile.Value) && gm.FogSystem.IsExplored(gm.InputController.hoverTile.Value) && !gm.InteractSystem.IsPlayerTrap(gm.InputController.hoverTile.Value))
            {
                int best = -1;
                foreach (var g in gm.OrderSystem.Group) if (g != null && !g.Dead && g.Controllable) best = Mathf.Max(best, gm.OrderSystem.DisarmChanceOf(g));
                foreach (var g in gm.OrderSystem.Group)
                    if (g != null && !g.Dead && g.Controllable) disarmOutline[g] = gm.OrderSystem.DisarmChanceOf(g) >= best ? DisarmBest : DisarmWorse;
            }

            Unit hovered = null;
            if (gm.InputController.hoverTile.HasValue && !gm.ui.IsPointerOverUI()) hovered = gm.InputController.HoveredUnitOrAt(gm.InputController.hoverTile.Value);
            foreach (var u in gm.Units)
            {
                if (u == null || u.Dead) continue;
                Color? c = null;
                if (disarmOutline.TryGetValue(u, out var dc)) c = dc;
                else if (u == hovered && !u.Hidden) c = Color.white;   // 등급은 테두리 대신 이름 옆 글씨로 표시
                u.SetOutline(c);
            }
        }

        // ── 배속 / 자동 턴 넘기기 ─────────────────────────
        internal static readonly float[] Speeds = { 1f, 2f, 3f };
        public int SpeedIndex { get; internal set; }
        public float SpeedMult => Speeds[Mathf.Clamp(SpeedIndex, 0, Speeds.Length - 1)];
        public bool AutoPass { get; internal set; }
        internal float autoPassReadyAt = -1f;

        public void CycleSpeed()
        {
            SpeedIndex = (SpeedIndex + 1) % Speeds.Length;
            AudioManager.Sfx(Sounds.Click, 0.5f);
            gm.AddLog($"배속 x{SpeedMult:0}");
        }

        public void ToggleAutoPass()
        {
            AutoPass = !AutoPass;
            autoPassReadyAt = -1f;
            AudioManager.Sfx(Sounds.Click, 0.5f);
            gm.AddLog(AutoPass ? "<color=#9fe0ff>자동 턴 넘기기 켬</color> — 할 일이 없으면 바로 턴을 넘기고, 적의 턴은 빠르게 진행합니다 (F3)"
                            : "자동 턴 넘기기 끔");
        }

        /// <summary>지금 배속 (자동 넘기기 중 적의 턴은 더 빠르게).</summary>
        internal float EffectiveSpeed => SpeedMult * (AutoPass && gm.Phase == GamePhase.Enemy ? 2f : 1f);

        /// <summary>아직 손을 써야 하는 유닛이 있는가 (굴리지 않음 / AP가 남음).</summary>
        internal bool PlayerNeedsInput()
        {
            foreach (var u in gm.Units)
            {
                if (!u.Controllable || u.Dead || u.Locked || u.StunnedThisTurn || u.SummonSick) continue;
                if (!u.Rolled && u.Order == null) return true;
                if (u.Rolled && u.Ap > 0 && gm.ActionSystem.CanAct(u)) return true;
            }
            return false;   // 손패는 자동 넘기기를 막지 않는다
        }

        internal void UpdateAutoPass()
        {
            if (AutoPass && gm.CanControl && gm.LevelUpSystem.Queue.Count > 0) gm.LevelUpSystem.PickAll();   // 자동 진행은 레벨 업 선택에서 멈추지 않는다
            if (!AutoPass || !gm.CanControl || gm.IsOver || gm.WorldSystem.ActiveNpc != null || gm.ui.MenuOpen || gm.ActionSystem.EndTurnConfirmOpen) { autoPassReadyAt = -1f; return; }
            if (PlayerNeedsInput()) { autoPassReadyAt = -1f; return; }
            if (autoPassReadyAt < 0f) { autoPassReadyAt = Time.unscaledTime + 0.7f; return; }
            if (Time.unscaledTime < autoPassReadyAt) return;
            autoPassReadyAt = -1f;
            gm.AddLog("<color=#9fe0ff>자동 턴 넘기기</color>");
            gm.EndTurn();
        }

        internal void HandleSpeedKeys(Keyboard kb)
        {
            if (kb == null) return;
            if (kb.f2Key.wasPressedThisFrame) CycleSpeed();
            if (kb.f3Key.wasPressedThisFrame) ToggleAutoPass();
            if (kb.uKey.wasPressedThisFrame && GemsOn) UpkeepOpen = !UpkeepOpen;
        }

        // ── 몬스터 구성 ───────────────────────────────────
        /// <summary>
        /// 맵 생성 때 놓는 몬스터 종류. "id" 또는 등급이 붙은 "id@2".
        /// 일반 54% · 일반+등급 20% · 룸 보스 15% · 에어리어 보스 10% · 황금 고블린 1%.
        /// 본진 가까이(t &lt; 0.25)에는 보스가 나오지 않는다.
        /// </summary>
        public static string PickMonster(float t, bool allowRoomBoss = true, bool allowAreaBoss = true)
        {
            // 가중치: 개발자 창 → 생성 탭의 "몬스터 구성" (기본 54 · 20 · 15 · 10 · 1)
            GenTuning.Load();
            var w = GenTuning.MonsterKindW;
            float r = Random.value * GenTuning.MonsterKindTotal;
            if ((r -= w[0]) < 0f) return DungeonMap.PickEnemy(t);
            if ((r -= w[1]) < 0f) return DungeonMap.PickEnemy(t) + "@" + MonsterGrade(t);
            bool nearBase = t < 0.25f;
            if ((r -= w[2]) < 0f)
                return allowRoomBoss && !nearBase ? Database.RoomBosses[Random.Range(0, Database.RoomBosses.Length)] : DungeonMap.PickEnemy(t) + "@" + MonsterGrade(t);
            if ((r -= w[3]) < 0f)
                return allowAreaBoss && !nearBase ? Database.AreaBosses[Random.Range(0, Database.AreaBosses.Length)] : DungeonMap.PickEnemy(t) + "@" + MonsterGrade(t);
            return "gold_goblin";
        }

        /// <summary>등급 몬스터의 등급: 멀수록 높다 (고급~영웅).</summary>
        internal static int MonsterGrade(float t)
        {
            float r = Random.value + t * 0.5f;
            return r < 0.7f ? 1 : r < 1.2f ? 2 : 3;
        }

        /// <summary>"id@g" → (id, g).</summary>
        public static (string id, int grade) ParseMonster(string key)
        {
            int at = key.IndexOf('@');
            if (at < 0) return (key, 0);
            int.TryParse(key.Substring(at + 1), out int g);
            return (key.Substring(0, at), g);
        }

        /// <summary>새로 생긴 몬스터에 등급/보스 정보를 붙인다.</summary>
        internal void SetupMonster(Unit m, int grade)
        {
            if (m == null) return;
            if (grade > 0) m.SetGrade(grade);
            if (m.Def.RoomBoss) m.HomeRoom = RoomIndexOf(m.Pos);
            if (m.Def.Fleer) m.LifeTurns = Database.GoblinLifeTurns;
            if (m.Def.Id == "shadow_assassin") m.Statuses.Add(new Status { Kind = StatusKind.Stealth, Turns = 99, Label = "은신" });
        }

        internal int RoomIndexOf(Vector2Int p)
        {
            for (int i = 0; i < gm.Map.Rooms.Count; i++) if (gm.Map.Rooms[i].Contains(p)) return i;
            return -1;
        }

        /// <summary>몬스터가 깨어날 조건 (일반: 5칸, 에어리어 보스: 9칸, 룸 보스: 자기 방에 들어오거나 2칸).</summary>
        internal bool ShouldAggro(Unit e)
        {
            if (e.Def.RoomBoss && e.HomeRoom >= 0 && e.HomeRoom < gm.Map.Rooms.Count)
            {
                var room = gm.Map.Rooms[e.HomeRoom];
                foreach (var u in gm.Units)
                    if (CombatSystem.Hostile(u.Team, e.Team) && !u.Dead && !HiddenFromFoes(u) && (room.Contains(u.Pos) || GameManager.Manhattan(u.Pos, e.Pos) <= 2)) return true;
                return false;
            }
            int range = e.Def.AreaBoss ? Database.AreaBossSense : GameManager.AggroRange;
            return gm.NearestHostileDistance(e) <= range;
        }

        /// <summary>에어리어 보스의 오라: 주변 몬스터 공격력 +.</summary>
        internal int EnemyAuraAtk(Unit u)
        {
            if (u.Team != Team.Enemy || u.IsBuilding) return 0;
            int best = 0;
            foreach (var b in gm.Units)
                if (b != u && !b.Dead && b.Team == Team.Enemy && b.Def.AreaBoss && b.Def.AtkAura > 0 && GameManager.Chebyshev(b.Pos, u.Pos) <= b.Def.AuraRange)
                    best = Mathf.Max(best, b.Def.AtkAura);
            return best;
        }

        /// <summary>
        /// 황금 고블린: 맞기 전에는 제자리에서 두리번거린다. 아군에게 한 번이라도 맞으면 매 턴 가까운 아군에게서 최대한 멀어진다.
        /// 보이던 상태에서 아군 시야 밖으로 벗어날 때마다 1번으로 세고, Database.GoblinEscapes번이 되면 가까운 벽 속으로 숨어 사라진다.
        /// </summary>
        internal IEnumerator GoblinAct(Unit e)
        {
            if (!e.Spooked) { e.Ap = 0; yield break; }
            yield return gm.RollDice(e);
            if (e.Dead) yield break;
            bool seenBefore = gm.FogSystem.Seen(e);
            var dist = new Dictionary<Vector2Int, int>();
            var par = new Dictionary<Vector2Int, Vector2Int>();
            gm.EnemyAI.ComputeReach(e, e.Ap, dist, par, true);
            Vector2Int best = e.Pos;
            int bestScore = gm.EnemyAI.NearestHostileDistance(e.Pos, e.Team);
            bool bestHidden = !gm.FogSystem.IsVisible(e.Pos);
            foreach (var kv in dist)
            {
                if (kv.Key == e.Pos || gm.UnitAtLayer(kv.Key, e.Flying) != null) continue;
                // 아군 시야 밖 칸을 먼저, 그다음 아군에게서 먼 칸
                bool hidden = !gm.FogSystem.IsVisible(kv.Key);
                int sc = gm.EnemyAI.NearestHostileDistance(kv.Key, e.Team);
                if ((hidden && !bestHidden) || (hidden == bestHidden && sc > bestScore)) { bestScore = sc; best = kv.Key; bestHidden = hidden; }
            }
            if (best != e.Pos)
            {
                var path = EnemyAI.BuildPath(best, par, e.Pos);
                e.Ap -= path.Count;
                if (gm.FogSystem.Seen(e)) gm.AddPopup(e, "히익!", new Color(1f, 0.85f, 0.3f));
                yield return gm.MoveAlong(e, path);
            }
            e.Ap = 0;
            if (e.Dead || !seenBefore || gm.FogSystem.Seen(e)) yield break;

            e.Escapes++;
            if (e.Escapes < Database.GoblinEscapes)
            {
                gm.AddLog($"<color=#ffd34d>황금 고블린이 시야 밖으로 달아났습니다 ({e.Escapes}/{Database.GoblinEscapes})</color>");
                yield break;
            }
            yield return GoblinIntoWall(e);
        }

        /// <summary>황금 고블린이 가까운 벽으로 파고들어 사라진다 (보상 없음).</summary>
        internal IEnumerator GoblinIntoWall(Unit e)
        {
            Vector2Int? wall = null;
            foreach (var d in BoardBuilder.Dirs)
                if (gm.Map.Get(e.Pos + d) == TileType.Wall) { wall = e.Pos + d; break; }
            if (wall.HasValue && e != null && e.transform != null)
            {
                var from = e.transform.position;
                var to = Vector3.Lerp(from, GameManager.GridToWorld(wall.Value), 0.75f) + Vector3.down * 0.3f;
                float dur = 0.5f;
                for (float t = 0f; t < dur; t += Time.deltaTime)
                {
                    float k = Mathf.Floor(t / dur * ModelAnimator.Fps) / ModelAnimator.Fps;   // 8fps로 끊어서
                    e.transform.position = Vector3.Lerp(from, to, k);
                    yield return null;
                }
            }
            gm.AddLog("<color=#ffd34d>황금 고블린이 보물을 안고 벽 속으로 숨어 사라졌습니다...</color>");
            gm.WorldSystem.RemoveQuietly(e);
        }

        // ── 방어력 ────────────────────────────────────────
        public int Defense(Unit u)
        {
            if (u == null) return 0;
            int d = u.Def.Defense + u.BonusDef + Grades.Def[Mathf.Clamp(u.Grade, 0, Grades.Count - 1)] + gm.ItemSystem.ItemDef(u);
            if (u.Starve > 0) d = Mathf.FloorToInt(d * u.StarveMult);
            d += gm.ItemSystem.LightDefMod(u);
            return Mathf.Max(0, d);
        }

        /// <summary>공격 피해에 방어력 적용 (최소 1).</summary>
        internal int ApplyDefense(Unit target, int dmg) => dmg <= 0 ? dmg : Mathf.Max(1, dmg - Defense(target));
    }
}
