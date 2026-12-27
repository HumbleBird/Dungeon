using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DungeonDice
{
    public enum GamePhase { Player, Enemy, Victory, Defeat }

    public class Popup
    {
        public Vector3 World;
        public string Text;
        public Color Color;
        public float Age;
        public bool Big;       // 치명타 등 강조 (크게)
        public int Stack;      // 같은 곳에 동시에 뜬 팝업 중 몇 번째 (화면에서 그만큼 위로)
    }

    /// <summary>
    /// 게임 상태와 턴 진행 (코어). 나머지 기능은 하위 폴더의 시스템 클래스가 맡고, 맨 아래 속성으로 접근한다.
    /// Board 맵 생성 · Combat 전투/스킬 · Enemies 적/보스 · Input 입력/명령 · CardsItems 카드/아이템 · Events 이벤트/NPC · Visuals 시야/연출 · Dev 개발자 도구
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public const int AggroRange = 5;
        internal const int MaxLog = 80;

        /// <summary>바닥 윗면 높이 (키트 타일 사용 시 약간 올라감).</summary>
        public static float FloorY;

        // ── 상태 ──────────────────────────────────────────
        public DungeonMap Map { get; internal set; }
        public Camera Cam { get; internal set; }
        public readonly List<Unit> Units = new List<Unit>();
        public readonly List<CardDef> Hand = new List<CardDef>();
        public readonly List<string> Log = new List<string>();
        public readonly List<Popup> Popups = new List<Popup>();

        public GamePhase Phase { get; internal set; }
        public int Turn { get; internal set; }
        public Unit Selected { get; internal set; }
        public Unit PortalUnit { get; internal set; }
        public bool Busy { get; internal set; }
        public bool TreasureTaken { get; internal set; }
        public int Gold { get; internal set; }
        public int BonusCardsThisTurn { get; internal set; }

        // 주사위 연출 (GameUI가 읽음). 삼각 주사위(d4) 2개를 굴려 합만큼 AP.
        // 굴리는 유닛마다 주사위 개수/면/상한이 다르다 (UnitDef.DiceCount / DiceSides / MaxAp)
        public int DiceCount { get; internal set; } = 2;
        public int DiceSides { get; internal set; } = 4;
        public int DiceCap { get; internal set; }
        public int DiceRaw { get; internal set; }            // 눈의 합 (상한 적용 전)
        public int DiceValue { get; internal set; }          // 상한 적용 후 AP
        public int[] DiceFaces { get; internal set; } = new int[2];
        public bool DiceRolling { get; internal set; }
        public float DiceStartTime { get; internal set; }
        public float DiceRollDuration { get; internal set; }
        public float DiceLandTime { get; internal set; }
        public float DiceShowUntil { get; internal set; }
        public string DiceOwner { get; internal set; }
        public bool DiceIsEnemy { get; internal set; }
        public int DiceBonus { get; internal set; }
        /// <summary>지금 주사위를 굴리는 유닛 (주사위는 이 유닛 옆에 작게 그려진다).</summary>
        public Unit DiceUnit { get; internal set; }

        public int EnemyCount => CountUnits(Team.Enemy, false);
        public bool CanControl => Phase == GamePhase.Player && !Busy && !DayNightSystem.cinematic;

        internal GameUI ui;
        internal Transform root;

        public static Vector3 GridToWorld(Vector2Int p) => new Vector3(p.x, FloorY, -p.y);
        public static int Manhattan(Vector2Int a, Vector2Int b) => Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y);
        public static int Chebyshev(Vector2Int a, Vector2Int b) => Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y));
        /// <summary>스킬/공격 사거리 거리: 대각선도 1칸 (체비셰프). 사거리 1 = 주변 8칸.</summary>
        public static int RangeDist(Vector2Int a, Vector2Int b) => Chebyshev(a, b);

        // ── 초기화 ────────────────────────────────────────
        internal void Awake()
        {
            ui = gameObject.AddComponent<GameUI>();
            ui.GM = this;
            SetupScene();
        }

        internal void Start()
        {
            AudioManager.PlayBgm(Sounds.DungeonBgm);
            FeelSystem.LoadSettings();
            // 타이틀의 CONTINUE: 가장 최근 저장을 불러온다
            if (SaveSystem.PendingLoadSlot >= 0 && !TestSceneSetup.TestMode)
            {
                int slot = SaveSystem.PendingLoadSlot;
                SaveSystem.PendingLoadSlot = -1;
                if (RunSaveSystem.LoadGame(slot)) return;
                StartCoroutine(BackToTitle());   // 새 판을 시작하면 첫 자동 저장이 읽지 못한 저장을 덮어쓴다
                return;
            }
            NewGame();
        }

        /// <summary>저장을 읽지 못했을 때: 지금 로딩이 끝나면 타이틀로 돌아간다 (이유는 타이틀에서 보여 준다).</summary>
        IEnumerator BackToTitle()
        {
            SaveSystem.ReturnReason = SaveSystem.LastError ?? "던전 저장을 읽을 수 없습니다.";
            while (SceneLoader.IsLoading) yield return null;
            SceneLoader.Load(SceneLoader.TitleScene);
        }

        // ── 조명 (어두운 던전: 횃불이 주 광원) ───────────
        internal static readonly Color AmbientColor = new Color(0.075f, 0.07f, 0.1f);   // 더 어두운 던전 (횃불로 밝힌다)
        internal static readonly Color MoonColor = new Color(0.55f, 0.62f, 0.9f);
        internal const float MoonIntensity = 0.28f;

        internal void SetupScene()
        {
            Cam = Camera.main;
            if (Cam == null)
            {
                var go = new GameObject("Main Camera") { tag = "MainCamera" };
                Cam = go.AddComponent<Camera>();
            }
            Cam.clearFlags = CameraClearFlags.SolidColor;
            Cam.backgroundColor = new Color(0.012f, 0.01f, 0.018f);
            Cam.orthographic = true;
            Cam.nearClipPlane = 0.1f;
            Cam.farClipPlane = 80f;
            SetupPixelizer();
            TacticsSystem.SetupDiceTray();
            FeelSystem.SetupFeel();

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = AmbientColor;

            var sun = FindAnyObjectByType<Light>();
            if (sun == null || sun.type != LightType.Directional)
            {
                sun = new GameObject("Directional Light").AddComponent<Light>();
                sun.type = LightType.Directional;
            }
            sun.color = MoonColor;
            sun.intensity = MoonIntensity;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(62f, -35f, 0f);
        }

        /// <summary>ProPixelizer: 화면 전체를 저해상도로 렌더링해 픽셀아트처럼 보이게 한다.</summary>
        public void SetupPixelizer()
        {
            var ppc = Cam.GetComponent<ProPixelizer.ProPixelizerCamera>();
            if (ppc == null) ppc = Cam.gameObject.AddComponent<ProPixelizer.ProPixelizerCamera>();
            ppc.Mode = ProPixelizer.ProPixelizerCamera.PixelSizeMode.FixedTargetResolution;
            ppc.FixedTargetResolution = BoardBuilder.PixelResolution;
            ppc.PixelizationFilter = ProPixelizer.PixelizationFilter.FullScene;
            ppc.UsePixelArtUpscalingFilter = true;
            ppc.EnableProPixelizer = true;
        }

        /// <summary>새 던전. 지금 슬롯을 그대로 쓴다 (첫 턴 시작 때 자동 저장으로 덮어씀).</summary>
        public void NewGame()
        {
            StopAllCoroutines();
            FeelSystem.ResetFeel();
            Busy = false;
            // 이전 판의 보드는 즉시 숨기고 제거한다 (Destroy는 프레임 끝에 처리되므로 그 사이에 보이지 않도록).
            if (root != null)
            {
                root.gameObject.SetActive(false);
                Destroy(root.gameObject);
            }
            BoardBuilder.ClearBoardState();
            root = new GameObject("Board").transform;

            Units.Clear(); Hand.Clear(); ItemSystem.ItemHand.Clear(); Log.Clear(); Popups.Clear(); ActionSystem.EndTurnConfirmOpen = false;
            WorldSystem.ResetWorldState();
            RunEventSystem.ResetEventState();
            RunEventSystem.runId = System.Guid.NewGuid().ToString("N");
            ui.ResetHand();
            Selected = null; InputController.ClearModes();
            TreasureTaken = false; Escaped = false; Turn = 0; Gold = RunEventSystem.StartingGold; BonusCardsThisTurn = 0; EntranceSystem.ClearState();
            TacticsSystem.Gems = Database.StartGems + RunConfig.Current.StartGemBonus;
            DiceShowUntil = 0f; DiceRolling = false;
            if (TacticsSystem.diceTray != null) TacticsSystem.diceTray.Clear();

            ItemDb.LoadKinds();                // 개발자 창: 무기 한손 / 양손 조정
            AbilityTuning.Apply();             // 개발자 창: 공격 · 스킬 수치 조정 (몬스터 표가 복사하기 전에)
            MonsterTable.Current.ApplyAll();   // 몬스터 능력치 표 (인스펙터 / 개발자 창에서 편집)
            Map = DungeonMap.CreateRandom(TestSceneSetup.TestMode ? GenTuning.TestFloors : RunConfig.Current.Floors);   // 테스트 씬: 개발자 창에서 정한 층 수 (기본 3층)
            BoardBuilder.BuildBoard();

            PortalUnit = SpawnUnit(Database.Unit("portal"), Team.Player, Map.Portal);
            foreach (var es in Map.EnemySpawns)
            {
                var (id, grade) = TacticsSystem.ParseMonster(es.Key);   // "ghoul@2" = 등급 몬스터
                var def = Database.Unit(id);
                if (def != null) TacticsSystem.SetupMonster(SpawnUnit(def, Team.Enemy, es.Value), grade);
            }

            foreach (var ob in Map.Obstacles)
            {
                var def = Database.Unit(ob.Key);
                if (def != null) SpawnUnit(def, Team.Neutral, ob.Value);
            }
            foreach (var n in Map.Npcs)
            {
                var def = Database.Unit(n.Key);
                if (def != null) WorldSystem.InitNpc(SpawnUnit(def, Team.Neutral, n.Value));
            }
            WorldSystem.InitDistances();
            BalanceSystem.AssignPatrols();
            if (!TestSceneSetup.TestMode) WorldSystem.EnsureFirstFight();
            RunEventSystem.ApplyCampBonuses();
            TacticsSystem.PlaceGemVeins();

            BossSystem.InitBoss();
            FloorGoalSystem.Setup();
            CombatSystem.synSignature = "";
            CombatSystem.RefreshSynergies(false);
            DayNightSystem.lastNight = false;
            DayNightSystem.ApplyLighting(true);

            // 시작 손패: 덱의 전위 1장 · 후위 1장 (+ 지도자/캠프 보너스)
            RunEventSystem.DealStartingHand();

            AddLog("던전에 입장했습니다.");
            if (Map.MultiFloor)
            {
                var fr = Map.FloorRects;
                AddLog($"<color=#9fd8ff>다층 던전 ({Map.FloorCount}층): 야영지는 {Map.FloorName(Map.FloorOf(Map.Portal))}, {BossSystem.BossName}은(는) {Map.FloorName(Map.FloorOf(Map.BossSpawn))}{(Map.FloorOf(Map.BossSpawn) == Map.FloorOf(Map.Portal) ? " (같은 층!)" : "")}에. 야영지 층에서 멀수록 강함. 층 크기 {fr[0].width}x{fr[0].height} 안팎. 계단(빛 기둥)으로 오르내리고, 미니맵 위 층 탭으로 다른 층을 봅니다.</color>");
            }
            else AddLog($"던전 크기 {Map.Width}x{Map.Height}. 어둠 속은 직접 가 봐야 보입니다.");
            AddLog("<color=#aaaaaa>던전 기믹: 불 함정(3턴마다 분출) · 낡은 바닥(밟으면 금, 떠나면 무너짐) · 회복의 샘 · 순간이동 문양. 칸에 마우스를 올리면 설명.</color>");
            AddLog($"목표: {BossSystem.BossName} 처치 + 보물상자 획득. 야영지 모닥불이 꺼지면 패배.");
            if (!TestSceneSetup.TestMode) AddLog($"<color=#aaaaaa>자동 저장: 슬롯 {SaveSystem.CurrentSlot} (내 턴마다)</color>");
            AddLog($"<color=#ff8a5a>{BossSystem.BossName}은(는) 보스룸에서 잠들어 있습니다. 화면 위 해골 게이지(처치 수 + 턴)가 가득 차거나 보스룸에 들어가면 깨어나 야영지로 돌진합니다.</color>");
            AddLog("<color=#aaaaaa>NPC(의뢰인/검객/순례자)는 아군 유닛을 옆에 두고 클릭하면 대화합니다. 떠돌이 상인은 도중에 나타납니다.</color>");
            if (TacticsSystem.GemsOn)
                AddLog($"<color=#c58cff>[어려움] 다운잼: 유닛과 건물은 매 턴 다운잼(유지비)을 먹습니다. 야영지의 샘에서 매 턴 +{Database.GemIncome}. 못 먹어도 {Database.StarveGrace}턴은 버티고, 그 뒤로 10%씩 약해지다 소멸. 처치·퀘스트·상인·카드·결정/조각 채취로 얻습니다. (U: 유지비 설정)</color>");
            AddLog("<color=#aaaaaa>F2 배속 · F3 자동 턴 넘기기</color>");
            AddLog($"<color=#ff9a7a>몬스터 웨이브: {EventTuning.FirstWaveTurn}턴부터 {EventTuning.WaveInterval}턴마다 몬스터 떼가 야영지로 몰려옵니다. {RunEventSystem.WaveWarnTurns}턴 전에 길과 실루엣이 보입니다.</color>");
            TestSceneSetup.SetupTestRun();   // 테스트 씬이면 시험용 아군/연습 상대/골드
            BoardBuilder.FrameCamera();
            StartCoroutine(PlayerTurnStart());
        }

        internal Unit SpawnUnit(UnitDef def, Team team, Vector2Int pos)
        {
            var u = new GameObject().AddComponent<Unit>();
            u.Init(def, team, pos, root);
            u.Uid = ++WorldSystem.nextUid;
            if (team == Team.Player && !def.IsBuilding) { u.Hp = u.MaxHp; u.Mp = u.MaxMp; }   // 지도자 체력 보너스 포함
            Units.Add(u);
            if (team == Team.Enemy && !FogSystem.IsVisible(pos)) u.SetHidden(true);
            else if (team == Team.Neutral && !FogSystem.IsExplored(pos)) u.SetHidden(true);
            if (team == Team.Player && !def.IsBuilding) CombatSystem.RefreshSynergies();
            return u;
        }

        // ── 턴 흐름 ───────────────────────────────────────
        internal IEnumerator PlayerTurnStart()
        {
            Busy = true;
            Turn++;
            Phase = GamePhase.Player;
            BalanceSystem.ResetGangUp();
            InteractSystem.turnStarting = true;   // 턴 시작 효과(도트/회복/건물)는 '이번 턴 변화'로 치지 않음
            BonusCardsThisTurn = 0;
            EntranceSystem.UsedThisTurn = 0;
            AddLog($"── 턴 {Turn} ── {(DayNightSystem.IsNight ? "☾ 밤" : "☀ 낮")}");
            DayNightSystem.UpdateDayNight(true);
            ActionSystem.ResolveRest(Team.Player);   // 휴식 회복: 적의 턴까지 다 버틴 뒤, 다음 내 턴이 시작될 때

            // 기본 턴 수입은 없다. 금광 같은 수입 건물만 골드를 낸다.
            CardSystem.PayBuildingIncome();
            if (Turn == 1) AddLog("<color=#ffb855>골드와 카드는 턴마다 들어오지 않습니다 — 적 처치 · 퀘스트 · 거래 · 상자에서 얻으세요.</color>");
            yield return TacticsSystem.ProcessUpkeep();
            if (IsOver) { Busy = false; yield break; }

            yield return AbilitySystem.TickStatuses(Team.Player);
            BossGimmickSystem.CheckRelease();   // 삼켜진 시간이 끝났으면 뱉어냄
            if (IsOver) { Busy = false; yield break; }
            yield return FloorSystem.TickGimmicks();   // 불 함정 분출 · 샘 회복
            if (IsOver) { Busy = false; yield break; }
            ActionSystem.RegenMp(Team.Player);
            CombatSystem.RefreshSynergies();
            CombatSystem.ApplyTurnSynergies();
            ActionSystem.ClearStances(Team.Player);

            foreach (var u in Units)
            {
                if (u.Team != Team.Player || u.IsBuilding) continue;
                u.ResetTurnLog();
                u.Ap = 0;
                u.MoveSpent = false;
                u.SummonSick = false;
                u.LockedFresh = false;
                u.VigilAp = 0;                                   // 새 턴: 경계를 풀면 굴리기 전 상태
                u.Rolled = u.StunnedThisTurn || u.Def.IsWagon;   // 기절한 유닛은 이번 턴 행동 불가
                if (u.StunnedThisTurn) AddPopup(u, "기절", new Color(0.6f, 0.75f, 1f));
                else if (u.Locked) OrderSystem.ApplyLockedTurn(u);           // 잠긴 유닛: 행동 완료 + 잠글 때의 태세
                else if (u.Vigil) { u.Rolled = true; u.Ap = 0; }  // 경계: 행동 완료 (반격 목표가 있으면 아래에서 자동 반격)
            }
            WorldSystem.TickNpcs();

            yield return CardSystem.BuildingTurnEffects();
            if (IsOver) { Busy = false; yield break; }

            yield return WorldSystem.AdvanceWagons();
            if (IsOver) { Busy = false; yield break; }
            yield return WorldSystem.CheckStalemate();
            yield return RunEventSystem.WorldEventsTurnStart();
            if (IsOver) { Busy = false; yield break; }
            BossSystem.CheckBossWake();
            yield return CommandSystem.RunVigils();
            if (IsOver) { Busy = false; yield break; }

            InteractSystem.turnStarting = false;
            Busy = false;
            if (Selected == null || Selected.Dead) Selected = FirstPlayerUnit(u => !u.Rolled);
            CheckVictory();
            // 내 턴이 돌아올 때마다 지금 하는 판의 슬롯에 자동 저장
            if (!IsOver && !TestSceneSetup.TestMode && SaveSystem.CurrentSlot > 0) RunSaveSystem.SaveGame(SaveSystem.CurrentSlot, true);
        }

        public void EndTurn()
        {
            if (!CanControl) return;
            InputController.ClearModes();
            ActionSystem.EndTurnConfirmOpen = false;
            StartCoroutine(EndTurnRoutine());
        }

        /// <summary>턴 종료: 예약된 행동(이동/공격)이 있는 미행동 유닛을 자동으로 굴려 실행한 뒤 적의 턴.</summary>
        internal IEnumerator EndTurnRoutine()
        {
            Busy = true;
            yield return OrderSystem.RunUnitOrders();
            if (IsOver) { Busy = false; yield break; }
            if (OrderSystem.ordersAwaitingInput.Count > 0)
            {
                // 예약 공격 대상이 먼저 쓰러진 유닛이 있다: 턴을 넘기지 않고 명령을 기다린다
                var first = OrderSystem.ordersAwaitingInput.Find(x => x != null && !x.Dead);
                OrderSystem.ordersAwaitingInput.Clear();
                Busy = false;
                if (first != null) ActionSystem.FocusUnit(first);
                WorldSystem.ShowAlert("명령 대기", "예약한 공격 대상이 먼저 쓰러졌습니다. 새 명령을 내리거나 턴 종료를 다시 누르세요.");
                yield break;
            }
            ActionSystem.LogTurnSummary();
            Selected = null;
            OrderSystem.Group.Clear();
            yield return EnemyTurn();
        }

        internal IEnumerator EnemyTurn()
        {
            Phase = GamePhase.Enemy;
            Busy = true;
            BalanceSystem.ResetGangUp();
            AddLog("적의 턴");
            foreach (var u in Units) if (u.Team == Team.Player) u.Ap = 0;
            ActionSystem.ResolveRest(Team.Enemy);   // 적도 같은 규칙: 휴식 회복은 다음 자기 턴 시작에
            yield return WormSystem.WormEnemyPhase();   // 예고한 거대 웜이 지나감
            if (IsOver) { Busy = false; yield break; }

            yield return AbilitySystem.TickStatuses(Team.Enemy);
            if (IsOver) { Busy = false; yield break; }
            ActionSystem.RegenMp(Team.Enemy);
            ActionSystem.ClearStances(Team.Enemy);
            RunEventSystem.RefreshEventFields();
            foreach (var u in Units) if (u.Team == Team.Enemy) u.ResetTurnLog();

            BossGimmickSystem.OnEnemyTurnStart();   // 보스 기믹: 독 웅덩이 · 삼킨 유닛
            var enemies = Units.FindAll(u => u.Team == Team.Enemy && !u.IsBuilding);
            var marched = new HashSet<int>();
            foreach (var e in enemies)
            {
                if (e == null || e.Dead) continue;
                if (CountUnits(Team.Player, true) == 0) break;

                bool seen = FogSystem.Seen(e);
                if (e.Def.Boss && BossSystem.BossState == BossPhase.Dormant) continue;   // 잠든 보스는 움직이지 않음
                // 웨이브: 싸움이 붙기 전까지는 무리 전체가 한 번에 함께 움직인다
                if (e.WaveId > 0 && RunEventSystem.WaveDormant(e.WaveId)) continue;   // 출현 턴 전의 웨이브 몬스터는 대기
                if (e.WaveId > 0 && (marched.Contains(e.WaveId) || RunEventSystem.WaveMarching(e.WaveId)))
                {
                    if (marched.Add(e.WaveId)) yield return RunEventSystem.WaveMarch(e.WaveId);
                    if (IsOver) { Busy = false; yield break; }
                    continue;
                }
                if (e.StunnedThisTurn)
                {
                    AddPopup(e, "기절", new Color(0.6f, 0.75f, 1f));
                    if (seen) yield return new WaitForSeconds(0.3f);
                    continue;
                }
                if (e.Def.Fleer) { yield return TacticsSystem.GoblinAct(e); continue; }   // 황금 고블린: 도망
                // 도적: 처음엔 통행료를 요구하며 기다린다
                if (WorldSystem.BanditDemand(e)) continue;
                // 먼저 발견했으면 매복 (행군 중인 웨이브 / 상인을 노리는 도적단은 매복하지 않음)
                if (e.WaveId == 0 && e.HuntTarget == null && ActionSystem.EnemyTryAmbush(e)) continue;
                if (!e.Aggro)
                {
                    if (!TacticsSystem.ShouldAggro(e))
                    {
                        if (e.PatrolPoints != null) { yield return BalanceSystem.PatrolStep(e); if (IsOver) { Busy = false; yield break; } }   // 순찰
                        if (!e.Dead) ActionSystem.EnemyPostStance(e);
                        continue;
                    }
                    e.Aggro = true;
                    AddPopup(e, "!", Color.yellow);
                    if (seen) yield return new WaitForSeconds(0.25f);
                }

                yield return RollDice(e);
                yield return EnemyAI.EnemyAct(e);
                if (!e.Dead) e.Ap = 0;
                if (!e.Dead) ActionSystem.EnemyPostStance(e);
                if (IsOver) { Busy = false; yield break; }
                if (FogSystem.Seen(e)) yield return new WaitForSeconds(0.1f);
            }
            if (BoardBuilder.camHome.HasValue) { BoardBuilder.camPan = BoardBuilder.camHome; BoardBuilder.camHome = null; }   // 적(도적단 등)을 비추러 갔던 카메라를 원래 자리로

            yield return WorldSystem.SpawnPhase();
            if (IsOver) { Busy = false; yield break; }
            Busy = false;
            if (IsOver) yield break;
            StartCoroutine(PlayerTurnStart());
        }

        internal bool IsOver => Phase == GamePhase.Victory || Phase == GamePhase.Defeat;

        internal void CheckVictory()
        {
            if (IsOver) return;
            if (BossSystem.BossDead && TreasureTaken)
            {
                Phase = GamePhase.Victory;
                InputController.ClearModes();
                Selected = null;
                AddLog("던전 클리어!");
                RunEventSystem.GainRelic(null, "던전 클리어");
                RunEventSystem.BankRun(true);
                if (!TestSceneSetup.TestMode) RunEventSystem.UnlockNextDifficulty();
                Achievements.Unlock("clear");
                if (Turn <= 25) Achievements.Unlock("speedrun");
            }
            else CheckNoForces();
        }

        /// <summary>패배: 싸울 아군 유닛도, 건물(제단 제외)도, 손패 카드도 없으면 더 할 수 있는 게 없다.</summary>
        internal void CheckNoForces()
        {
            if (IsOver || TestSceneSetup.TestMode || Hand.Count > 0) return;
            foreach (var u in Units)
                if (u.IsPlayer && !u.Dead && !u.Def.IsPortal && !u.Def.IsWagon && !u.IsObstacle) return;   // 망가진 건물은 셈하지 않음
            if (AltarSystem.CanRescue())   // 제단에서 유닛 카드를 살 골드가 있으면 아직 끝이 아니다
            {
                if (AltarSystem.RescueTold) return;
                AltarSystem.RescueTold = true;
                WorldSystem.ShowAlert("마지막 기회", "아군이 모두 쓰러졌습니다 — 야영지에서 골드로 유닛 카드를 받으세요.");
                AddLog("<color=#ffb855>아군도 손패도 없습니다. 오른쪽 아래 [야영지 정비]에서 유닛 카드를 살 수 있습니다.</color>");
                return;
            }
            Phase = GamePhase.Defeat;
            InputController.ClearModes();
            Selected = null;
            AddLog("아군 유닛 · 건물 · 카드가 모두 없습니다... 패배");
            RunEventSystem.DefeatReason = "남은 아군 · 건물 · 카드가 없습니다.";
            WorldSystem.ShowAlert("패배", RunEventSystem.DefeatReason);
            RunEventSystem.BankRun(false);
        }

        // ── 주사위 ────────────────────────────────────────
        internal void SetupDice(Unit u)
        {
            DiceCount = Mathf.Clamp(u.Def.DiceCount, 1, 6);
            DiceSides = Mathf.Max(2, u.Def.DiceSides);
            DiceCap = u.Def.MaxAp;
            if (DiceFaces.Length != DiceCount) DiceFaces = new int[DiceCount];
        }

        internal IEnumerator RollDice(Unit u)
        {
            yield return RollDiceMany(new List<Unit> { u });
        }

        /// <summary>
        /// 여러 유닛의 주사위를 한 번에 굴린다 (3D 주사위가 각자 던진 자리에 떨어짐). 카메라는 움직이지 않는다
        /// (적의 턴에는 보이는 적에게 카메라를 옮김).
        /// </summary>
        internal IEnumerator RollDiceMany(List<Unit> list)
        {
            var rolls = new List<(Unit u, int[] faces, int raw, int value, int cap)>();
            float longest = 0f;
            bool anyPlayer = false, anySeen = false;
            for (int i = 0; i < list.Count; i++)
            {
                var u = list[i];
                if (u == null || u.Dead) continue;
                SetupDice(u);
                RollFaces();
                var faces = (int[])DiceFaces.Clone();
                rolls.Add((u, faces, DiceRaw, DiceValue, DiceCap));
                DiceUnit = u;
                if (!FogSystem.Seen(u)) continue;   // 시야 밖의 적: 연출 없이 바로
                anySeen = true;
                anyPlayer |= u.IsPlayer;
                if (!u.IsPlayer && list.Count == 1) FogSystem.PanCameraTo(u.Pos, true);
                float dur = (u.IsPlayer ? 0.95f : 0.6f) + i * 0.08f;
                longest = Mathf.Max(longest, dur);
                if (TacticsSystem.diceTray != null && Cam != null)
                {
                    TacticsSystem.diceTray.ViewRotation = Cam.transform.rotation;
                    var anchor = u.transform.position + Vector3.up * (u.VisualHeight + 0.2f);
                    TacticsSystem.diceTray.Begin(u, DiceSides, faces, !u.IsPlayer, dur, u.IsPlayer ? 1.4f : 0.8f, anchor).Bonus = u.BonusAp + u.BonusApPerTurn;
                }
            }
            if (anySeen)
            {
                DiceRolling = true;
                DiceStartTime = Time.time;
                DiceRollDuration = longest;
                AudioManager.Sfx(Sounds.DiceRoll, anyPlayer ? 0.45f : 0.25f);
                yield return new WaitForSeconds(longest);
                DiceRolling = false;
                DiceLandTime = Time.time;
                AudioManager.Sfx(Sounds.DiceLand, anyPlayer ? 0.4f : 0.22f);
            }

            foreach (var (u, faces, raw, value, cap) in rolls)
            {
                if (u == null || u.Dead) continue;
                int extra = u.BonusAp + u.BonusApPerTurn;
                u.Ap = value + extra;
                u.BonusAp = 0;
                u.Rolled = true;
                RelicSystem.OnRoll(u, raw);
                if (!FogSystem.Seen(u)) continue;
                AddPopup(u, $"AP {u.Ap}", new Color(1f, 0.9f, 0.4f));
                string capped = raw > value ? $" (최대 {cap})" : "";
                AddLog($"{u.Def.Name} 주사위 {u.Def.DiceText}: {string.Join(" + ", faces)} = {value}{capped}{(extra > 0 ? $" (+{extra})" : "")}");
            }
            if (anySeen) yield return new WaitForSeconds(anyPlayer ? 0.35f : 0.25f);
        }

        internal void RollFaces()
        {
            int sum = 0;
            for (int i = 0; i < DiceCount; i++)
            {
                DiceFaces[i] = Random.Range(1, DiceSides + 1);
                sum += DiceFaces[i];
            }
            DiceRaw = sum;
            DiceValue = DiceCap > 0 ? Mathf.Min(sum, DiceCap) : sum;
        }

        // ── 이동 ──────────────────────────────────────────
        internal IEnumerator MoveAlong(Unit u, List<Vector2Int> path)
        {
            // 공격 동작이 다 끝나고 잠깐 텀을 둔 뒤에 걷기 시작
            if (!u.Hidden) while (u != null && !u.Dead && Time.time < u.ActionEndsAt + 0.3f) yield return null;
            if (u == null || u.Dead) yield break;
            u.EndEntrance();
            u.SetMoving(true);
            float stepTime = u.HasAnimation ? 0.24f : 0.13f;
            for (int si = 0; si < path.Count; si++)
            {
                var step = path[si];
                if (u == null || u.Dead) yield break;
                var prev = u.Pos;
                // 숨어 있던 적과 부딪힘: 거기서 멈춘다 (못 간 걸음의 AP도 잃는다 — 어둠 속 이동의 대가)
                var block = Manhattan(prev, step) == 1 ? UnitAtLayer(step, u.Flying) : null;
                if (block != null && block != u && (block.Team != u.Team || block.IsBuilding) && !block.Dead)
                {
                    u.FaceTowards(GridToWorld(step));
                    FogSystem.ApplyFogToUnits();
                    if (u.IsPlayer || FogSystem.Seen(u)) AddPopup(u, "길이 막혔다!", new Color(1f, 0.7f, 0.35f));
                    if (u.IsPlayer) AddLog($"{u.Def.Name}: 숨어 있던 {block.Def.Name}에 길이 막혔습니다.");
                    break;
                }
                if (Manhattan(prev, step) != 1)
                {
                    // 계단 / 순간이동 문양: 옆 칸이 아닌 링크 칸으로 건너간다
                    yield return LinkStep(u, step);
                    if (u == null || u.Dead) yield break;
                    FloorSystem.GimmickLeave(u, prev);
                    continue;
                }
                Vector3 from = u.transform.position, to = GridToWorld(step);
                u.FaceTowards(to);
                // 시야 밖에서 시야 밖으로 움직이는 적은 즉시 이동 (보이지 않는 적 때문에 턴이 늘어지지 않게)
                bool hiddenStep = !u.IsPlayer && !FogSystem.IsVisible(u.Pos) && !FogSystem.IsVisible(step);
                for (float t = hiddenStep ? 1f : 0f; t < 1f;)
                {
                    t = Mathf.Min(1f, t + Time.deltaTime / stepTime);
                    var pos = Vector3.Lerp(from, to, t);
                    if (!u.HasAnimation && !u.Flying) pos.y += Mathf.Sin(t * Mathf.PI) * 0.15f;
                    u.transform.position = pos;
                    yield return null;
                }
                u.transform.position = to;
                u.Pos = step;
                FloorSystem.GimmickLeave(u, prev);
                OnEnterTile(u, step);
                if (!u.Dead && FloorSystem.OnTrapDoor(u, step)) { yield return FloorSystem.DropThroughDoor(u, step); break; }   // 함정문: 아래층으로 떨어지고 걸음은 끝
                if (u.IsPlayer) { FogSystem.UpdateFog(); BossSystem.CheckBossWake(u); }
                if (!u.Dead) yield return ActionSystem.CheckAmbush(u);
            }
            if (u != null) u.SetMoving(false);
            if (u != null && u.IsPlayer && !u.Dead) CombatSystem.RefreshSynergies();
        }

        /// <summary>링크(계단/문양)를 건너는 한 걸음: 작아지며 사라졌다가 건너편에서 나타난다. 아군이면 카메라가 따라간다.</summary>
        internal IEnumerator LinkStep(Unit u, Vector2Int step)
        {
            bool stairs = Map.IsStairs(u.Pos);
            bool seenFrom = FogSystem.Seen(u);
            var s0 = u.transform.localScale;
            if (seenFrom)
            {
                if (stairs) AudioManager.Sfx(Sounds.Click, 0.5f);
                else { Art.Vfx("vfx_arcane", u.transform.position, 0.35f, 1.2f, root); AudioManager.Sfx(Sounds.Curse, 0.35f); }
                for (float t = 0f; t < 1f; t += Time.deltaTime / 0.18f)
                {
                    u.transform.localScale = s0 * (1f - t * 0.8f);
                    if (stairs) u.transform.position += Vector3.up * (Time.deltaTime * (Map.LinkKinds[u.Pos] == LinkKind.StairsUp ? 2f : -2f));
                    yield return null;
                }
            }
            int fromFloor = Map.FloorOf(u.Pos);
            bool follow = u.IsPlayer && (Selected == u || Map.FloorOf(FogSystem.CameraTile) == fromFloor) && Phase == GamePhase.Player;
            u.Pos = step;
            u.transform.position = GridToWorld(step);
            if (follow) { if (Map.FloorOf(step) != fromFloor) FloorSystem.JumpCamera(step); else FogSystem.PanCameraTo(step); }
            else if (!u.IsPlayer && FogSystem.Seen(u) && Phase == GamePhase.Enemy && Map.FloorOf(step) != fromFloor) FloorSystem.NoteBattleAt(step);
            if (u.IsPlayer) { FogSystem.fogDirty = true; FogSystem.UpdateFog(); }
            if (FogSystem.Seen(u))
            {
                if (!stairs) Art.Vfx("vfx_arcane", u.transform.position, 0.35f, 1.2f, root);
                for (float t = 0f; t < 1f; t += Time.deltaTime / 0.18f)
                {
                    u.transform.localScale = s0 * (0.2f + t * 0.8f);
                    yield return null;
                }
            }
            u.transform.localScale = s0;
            if (Map.FloorOf(step) != fromFloor && (u.IsPlayer || FogSystem.Seen(u)))
                AddLog($"{u.Def.Name}: {Map.FloorName(fromFloor)} → {Map.FloorName(Map.FloorOf(step))}");
            OnEnterTile(u, step);
            if (u.IsPlayer) BossSystem.CheckBossWake(u);
        }

        internal void OnEnterTile(Unit u, Vector2Int p)
        {
            if (!u.Flying && Map.Traps.TryGetValue(p, out var trap) && !(u.IsPlayer && InteractSystem.playerTraps.Contains(p)))
            {
                bool mine = InteractSystem.playerTraps.Contains(p);
                TriggerTrap(u, p, trap);
                if (mine) { BoardBuilder.RemoveTrap(p); AddLog($"<color=#9fd0ff>아군 덫이 {u.Def.Name}을(를) 잡았습니다!</color>"); }   // 아군 덫은 한 번 쓰면 사라짐
            }
            if (!u.Dead) FloorSystem.GimmickEnter(u, p);
            if (u.Dead || !u.IsPlayer) return;
            if (!TreasureTaken && p == Map.Treasure && u.Controllable) TakeTreasure(u);
            if (p == Map.Escape && u.Controllable && !u.IsBuilding && !IsOver) { TryEscape(u); return; }
            if (Map.Items.TryGetValue(p, out var item) && u.Controllable) PickupItem(u, p, item);
            if (u.Controllable) { WorldSystem.CheckRoomEnter(u, p); WorldSystem.CheckScout(u); }
            if (u.Controllable) RogueSense(u);
        }

        /// <summary>탈출 성공 (판 끝): 자원은 50%만 캠프로. 유닛은 캠프로 따라가지 않는다.</summary>
        internal bool Escaped;

        internal void TryEscape(Unit u)
        {
            Escaped = true;
            Phase = GamePhase.Victory;
            InputController.ClearModes();
            Selected = null;
            AudioManager.Sfx(Sounds.ChestOpen, 0.8f);
            AddPopup(u, "탈출!", new Color(0.5f, 0.75f, 1f));
            AddLog($"<color=#8fc8ff>{u.Def.Name}이(가) 탈출구로 빠져나갔습니다! 탈출 성공 (자원 50%)</color>");
            RunEventSystem.BankRun(false);
        }

        internal void TakeTreasure(Unit u)
        {
            TreasureTaken = true;
            BoardBuilder.RemoveBoardObject(Map.Treasure);
            Gold += Database.TreasureGold;
            Art.Vfx("vfx_buff", GridToWorld(Map.Treasure), 0.5f, 2f, root);
            AudioManager.Sfx(Sounds.ChestOpen, 0.9f);
            AddPopup(u, $"보물 획득! +{Database.TreasureGold} 골드", new Color(1f, 0.85f, 0.25f));
            AddLog($"{u.Def.Name}이(가) 보물상자를 획득했습니다!");
            RunEventSystem.GainRes(u, 4, 4, 4);
            Achievements.Unlock("treasure");
            if (!BossSystem.BossDead) AddLog($"이제 {BossSystem.BossName}을(를) 쓰러뜨리세요.");
        }

        const int MimicPct = 10, MimicSenseRange = 4;   // 일반 상자가 미믹일 확률 % · 도적이 알아채는 거리
        internal readonly HashSet<Vector2Int> mimicRevealed = new HashSet<Vector2Int>();

        /// <summary>이 상자가 미믹인가: 칸 + 맵 모양으로 정해져 (저장 없이) 같은 판에서는 늘 같다.</summary>
        internal bool IsMimic(Vector2Int p)
        {
            if (!Database.Units.ContainsKey("mimic")) return false;
            unchecked { return (uint)((p.x * 73856093) ^ (p.y * 19349663) ^ (Map.Treasure.x * 83492791) ^ (Map.Treasure.y * 2654435761u) ^ Map.Portal.x * 40503) % 100u < (uint)MimicPct; }
        }

        /// <summary>도적의 관찰: 가까이 오면 근처 미믹 상자를 간파한다 (한 번 알리고, 열 때 기습당하지 않음).</summary>
        void RogueSense(Unit u)
        {
            if (u.Def.Id != "rogue") return;
            foreach (var kv in Map.Items)
            {
                if (kv.Value != ItemType.Chest || Chebyshev(kv.Key, u.Pos) > MimicSenseRange || Map.FloorOf(kv.Key) != Map.FloorOf(u.Pos) || !IsMimic(kv.Key) || !mimicRevealed.Add(kv.Key)) continue;
                AddPopup(u, "미믹 간파!", new Color(1f, 0.45f, 0.35f));
                AddLog($"<color=#ff8a5a>{u.Def.Name}의 관찰: 저 상자는 미믹입니다!</color>");
                if (BoardBuilder.boardObjects.TryGetValue(kv.Key, out var go) && go != null) Gfx.PointLight(go.transform, new Vector3(0, 0.6f, 0), new Color(1f, 0.2f, 0.15f), 2.5f, 2f);
            }
        }

        IEnumerator MimicAmbush(Unit victim, Vector2Int p, bool ambush)
        {
            var spot = AbilitySystem.IsFreeTile(p, false) ? p : WorldSystem.FreeSpotNear(p, 1, false);
            if (!spot.HasValue) yield break;
            var m = SpawnUnit(Database.Unit("mimic"), Team.Enemy, spot.Value);
            TacticsSystem.SetupMonster(m, 1);
            WorldSystem.ApplyDistanceScaling(m);
            m.Aggro = true;
            AddPopup(m, "미믹!", new Color(1f, 0.4f, 0.3f));
            AddLog(ambush ? "<color=#ff8a5a>상자가 미믹이었다! 기습!</color>" : "<color=#ff8a5a>미믹이 정체를 드러냈다! (간파해서 기습은 당하지 않음)</color>");
            AudioManager.Sfx(Sounds.Curse, 0.7f);
            if (!ambush) yield break;
            var basic = InputController.BasicOf(m);
            if (basic == null || victim.Dead) yield break;
            var bonus = new Status { Kind = StatusKind.AtkBuff, Amount = 2, Turns = 1, Label = "기습" };
            m.Statuses.Add(bonus);
            m.Ap += CombatSystem.ApCostOf(basic, m);
            ActionSystem.ambushStrike = true;
            try { yield return AbilitySystem.Cast(basic, m, m.Team, victim.Pos, victim); }
            finally { ActionSystem.ambushStrike = false; }
            m.Statuses.Remove(bonus);
        }

        internal void PickupItem(Unit u, Vector2Int p, ItemType item)
        {
            Map.Items.Remove(p);
            BoardBuilder.RemoveBoardObject(p);
            FogSystem.minimapDirty = true;
            if (item == ItemType.Gem)
            {
                AudioManager.Sfx(Sounds.ChestOpen, 0.6f);
                Art.Vfx("vfx_arcane", GridToWorld(p), 0.3f, 1.5f, root);
                TacticsSystem.GainGems(u, Database.GemPickup, "다운잼 결정 채취");
                return;
            }
            if (item == ItemType.GemShard)
            {
                AudioManager.Sfx(Sounds.Click, 0.55f);
                TacticsSystem.GainGems(u, Database.GemShardPickup);
                return;
            }
            if (item == ItemType.Torch)
            {
                AudioManager.Sfx(Sounds.Click, 0.7f);
                AddPopup(u, "버려진 횃불!", new Color(1f, 0.7f, 0.3f));
                ItemSystem.GiveItemCard(ItemDb.Get("i_torch"), "버려진 횃불");
                return;
            }
            if (item == ItemType.Herb)
            {
                AudioManager.Sfx(Sounds.Click, 0.7f);
                int cured = u.Statuses.RemoveAll(s => s.Kind == StatusKind.Dot && s.Label == "독");
                AbilitySystem.HealUnit(u, 4);
                Art.Vfx("vfx_heal", GridToWorld(p), 0.3f, 1.5f, root);
                AddPopup(u, cured > 0 ? "약초! 해독" : "약초!", new Color(0.55f, 1f, 0.5f));
                AddLog($"{u.Def.Name}: 약초 — 체력 4 회복{(cured > 0 ? " + 독 해제" : "")}");
                return;
            }
            AudioManager.Sfx(Sounds.ChestOpen, 0.8f);

            if (item == ItemType.Chest && IsMimic(p))
            {
                StartCoroutine(MimicAmbush(u, p, !mimicRevealed.Contains(p)));   // 상자가 아니었다: 열려는 순간 기습 (도적이 간파했으면 선공 못 함)
                return;
            }
            if (item is ItemType.Chest or ItemType.CursedChest) FloorGoalSystem.Progress(1, p);
            if (item == ItemType.Chest)
            {
                // 보상 수치는 개발자 창(F1 → 생성 → 함정 · 보물 상자)에서 조정
                Gold += GenTuning.ChestGold;
                Art.Vfx("vfx_buff", GridToWorld(p), 0.35f, 1.5f, root);
                AddPopup(u, GenTuning.ChestCards > 0 ? $"상자! +{GenTuning.ChestGold} 골드 + 카드" : $"상자! +{GenTuning.ChestGold} 골드", new Color(1f, 0.85f, 0.3f));
                for (int i = 0; i < GenTuning.ChestCards; i++) CardSystem.DrawCard("보물 상자");
                if (Random.value * 100f < GenTuning.ChestTorchPct) ItemSystem.GiveItemCard(ItemDb.Get("i_torch"), "보물 상자");   // 상자에는 횃불이 자주 들어 있다
                AddLog($"보물 상자: +{GenTuning.ChestGold} 골드");
                if (Random.value * 100f < Relics.ObjectDropPct) RunEventSystem.GainRelic(u, "보물 상자");
                ActionSystem.GainXp(u, Leveling.ChestXp, "보물 상자");
                RunEventSystem.GainRes(u, GenTuning.ChestWood, GenTuning.ChestStone, 0);
            }
            else StartTrial(u, p);
        }

        // ── 저주 상자: 시련 ───────────────────────────────
        internal void StartTrial(Unit u, Vector2Int p)
        {
            int trial = Random.Range(0, Database.Trials.GetLength(0));
            int reward = Random.Range(0, Database.TrialRewards.GetLength(0));
            string tname = Database.Trials[trial, 0];
            int turns = GenTuning.TrialTurns;

            AudioManager.Sfx(Sounds.Curse, 0.8f);
            Art.Vfx("vfx_curse", GridToWorld(p), 0.4f, 2f, root);
            u.Flash(new Color(0.7f, 0.3f, 1f));
            u.Statuses.Add(new Status { Kind = StatusKind.Trial, Turns = turns, Amount = reward, Label = tname });
            AddPopup(u, $"저주! {tname}", new Color(0.8f, 0.45f, 1f));
            AddLog($"<color=#c080ff>저주 상자 — {tname}: {Database.Trials[trial, 1]}</color>");
            AddLog($"{turns}턴을 버티면 보상: {Database.TrialRewards[reward, 0]} ({Database.TrialRewards[reward, 1]})");

            switch (trial)
            {
                case 0:
                    u.Statuses.Add(new Status { Kind = StatusKind.Dot, Amount = 2, Turns = turns, Label = "저주" });
                    break;
                case 1:
                {
                    var def = Database.Unit("wraith");
                    int made = 0;
                    for (int r = 1; r <= 2 && made < 2; r++)
                    for (int dx = -r; dx <= r && made < 2; dx++)
                    for (int dy = -r; dy <= r && made < 2; dy++)
                    {
                        var q = p + new Vector2Int(dx, dy);
                        if (Chebyshev(q, p) != r || !AbilitySystem.IsFreeTile(q, true)) continue;
                        var w = SpawnUnit(def, Team.Enemy, q);
                        w.Aggro = true;
                        AddPopup(w, "출현!", new Color(0.7f, 0.6f, 1f));
                        StartCoroutine(AbilitySystem.PopIn(w));
                        made++;
                    }
                    break;
                }
                default:
                    u.Statuses.Add(new Status { Kind = StatusKind.AtkBuff, Amount = -2, Turns = turns, Label = "쇠약" });
                    break;
            }
        }

        internal void GrantTrialReward(Unit u, Status trial)
        {
            int reward = trial.Amount;
            switch (reward)
            {
                case 0: u.BonusAtk += 2; break;
                case 1: u.BonusMaxHp += 5; u.Hp = u.MaxHp; break;
                default: u.BonusApPerTurn += 1; break;
            }
            Art.Vfx("vfx_holy", u.transform.position + Vector3.up * 0.3f, 0.45f, 2f, root);
            AudioManager.Sfx(Sounds.ChestOpen, 0.9f);
            u.Flash(new Color(1f, 0.85f, 0.3f));
            AddPopup(u, $"시련 극복! {Database.TrialRewards[reward, 0]}", new Color(1f, 0.85f, 0.3f));
            RunEventSystem.GainRes(u, 0, 0, GenTuning.TrialCrystal);
            AddLog($"<color=#ffb855>{u.Def.Name}: {trial.Label} 극복 → {Database.TrialRewards[reward, 0]} ({Database.TrialRewards[reward, 1]})</color>");
            ActionSystem.GainXp(u, Leveling.TrialXp, "시련");
        }

        // ── 함정 ──────────────────────────────────────────
        /// <summary>함정 발동. power = 피해 배율 (해제 실패 시 2배).</summary>
        internal void TriggerTrap(Unit u, Vector2Int p, TrapType trap, int power = 1)
        {
            if (trap == TrapType.Spike)
            {
                AudioManager.Sfx(Sounds.SpikeTrap, 0.8f);
                BoardBuilder.AnimateSpike(p);
                AddLog(power > 1 ? $"<color=#ff8a6a>{u.Def.Name}: 가시 함정 해제 실패!</color>" : $"{u.Def.Name}이(가) 가시 함정을 밟았습니다!");
                int spike = InteractSystem.playerTraps.Contains(p) ? GenTuning.PlayerTrapDmg : GenTuning.SpikeDmg;   // 아군 덫은 따로
                AbilitySystem.DealDamage(u, spike * power, "가시 함정", GridToWorld(p) + Vector3.down);
            }
            else
            {
                AudioManager.Sfx(Sounds.PoisonTrap, 0.8f);
                Art.Vfx("vfx_poison_small", GridToWorld(p) + Vector3.up * 0.1f, 0.3f, 2f, root);
                if (!u.IsBuilding)
                {
                    int dmg = GenTuning.PoisonDmg * power, turns = GenTuning.PoisonTurns + (power - 1);
                    u.Statuses.Add(new Status { Kind = StatusKind.Dot, Amount = dmg, Turns = turns, Label = "독" });
                    AddPopup(u, "독 함정!", new Color(0.6f, 1f, 0.3f));
                    AddLog($"{u.Def.Name}이(가) 독 함정을 {(power > 1 ? "해제하다 터뜨렸습니다" : "밟았습니다")}! (독 {dmg}, {turns}턴)");
                    if (power > 1) AbilitySystem.DealDamage(u, power, "독 함정", GridToWorld(p) + Vector3.down);
                }
            }
        }

        // ── 사망 ──────────────────────────────────────────
        internal void Kill(Unit u)
        {
            if (u.Dead) return;
            // 아군 건물(본진 제외)은 바로 사라지지 않고 망가짐 상태가 된다
            if (u.IsBuilding && u.IsPlayer && !u.Def.IsPortal && !u.Broken && !u.Depleted) { ObstacleSystem.BreakBuilding(u); return; }
            if (ItemSystem.TryRevive(u)) return;   // 불사조 깃털
            ItemSystem.DropItemsOnDeath(u);   // 들고 있던 아이템은 떨어져 사라진다 (물약은 깨짐)
            if (u.Controllable) RunEventSystem.playerLosses++;
            u.Dead = true;
            Units.Remove(u);
            OrderSystem.Group.Remove(u);
            if (Selected == u) Selected = null;
            if (WorldSystem.ActiveNpc == u) WorldSystem.CloseNpc();
            if (u.IsNeutral) { if (u.IsNpc) WorldSystem.OnNpcKilled(u); else ObstacleSystem.OnObstacleDestroyed(u); }
            else AddLog($"{u.Def.Name} 쓰러짐!");
            if (u.IsPlayer && !u.IsBuilding) CombatSystem.RefreshSynergies();
            if (u.Def.IsWagon) WorldSystem.OnWagonDestroyed(u);
            if (u.QuestId != null && u.Team == Team.Enemy) WorldSystem.OnBountyKilled(u);
            if (u.WaveId > 0) RunEventSystem.OnWaveUnitKilled(u);
            BossGimmickSystem.OnUnitKilled(u);
            RunEventSystem.Stats.OnKill(u, ActionSystem.lastAttacker);
            RelicSystem.OnKill(u, ActionSystem.lastAttacker);
            if (u.Team == Team.Enemy && !u.IsBuilding) { WorldSystem.OnEnemySlain(); FloorGoalSystem.Progress(0, u.Pos); }
            if (u.Team == Team.Enemy && !SlimeSystem.IsSplitFamily(u) && (u.Def.Boss || u.Def.RoomBoss || u.Def.AreaBoss)) RunEventSystem.Stats.bosses.Add(u.Def.Id);
            if (u.Team == Team.Enemy && !u.Def.Boss && (u.Def.RoomBoss || u.Def.AreaBoss) && Random.value * 100f < Relics.RoomBossDropPct) RunEventSystem.GainRelic(u, "룸 보스");
            if (u.Team == Team.Enemy && !u.IsBuilding && ActionSystem.lastAttacker != null && ActionSystem.lastAttacker.IsPlayer)
                ActionSystem.GainXp(ActionSystem.lastAttacker, Leveling.KillXp(u), "처치");
            if (u.HuntTarget != null) RunEventSystem.OnHunterKilled(u);

            if (u.Def.Boss && !SlimeSystem.IsSplitFamily(u)) AddLog($"<color=#ffb855>{DungeonDice.BossSystem.Titled(u.Def.Name)} 처치!</color>");
            if (u.IsPlayer && !u.Def.IsPortal) CheckNoForces();
            if (u.Def.IsPortal)
            {
                Phase = GamePhase.Defeat;
                InputController.ClearModes();
                AddLog("야영지 모닥불이 꺼졌습니다...");
                RunEventSystem.DefeatReason = ActionSystem.lastAttacker != null ? $"{ActionSystem.lastAttacker.Def.Name}의 공격으로 야영지 모닥불이 꺼졌습니다." : "야영지 모닥불이 꺼졌습니다.";
                RunEventSystem.BankRun(false);
            }
            else if (u.Team == Team.Enemy && u.Def.IsSpawner) WorldSystem.OnNestDestroyed(u);
            else if (u.Team == Team.Enemy && !u.IsBuilding)
            {
                if (u.Def.NoReward) AddLog($"<color=#aaaaaa>{u.Def.Name}은(는) 보상을 남기지 않습니다.</color>");
                else if (SlimeSystem.IsSplitFamily(u)) SlimeSystem.SplitFamilyKilled(u);   // 대왕 슬라임: 쪼개지고, 가족이 모두 쓰러지면 그때 보상
                else ActionSystem.GiveKillReward(u);
                if (u == WorldSystem.stalker) { WorldSystem.stalker = null; Achievements.Unlock("stalker"); }
                BossSystem.OnEnemyKilled(u);
                Achievements.AddKill();
                if (u.Def.Boss && !SlimeSystem.IsSplitFamily(u)) BossSystem.OnBossSlain(u);
            }
            StartCoroutine(DeathAnim(u));
        }

        internal IEnumerator DeathAnim(Unit u)
        {
            float wait = u.PlayDeath();
            if (!u.Hidden && !u.IsBuilding && !u.IsObstacle)
            {
                AudioManager.SfxAny(Sounds.Death, 0.6f);
                if (u.Def.Id.StartsWith("skel") || u.Def.Id == "bone_knight") AudioManager.SfxAny(Sounds.DeathBone, 0.6f);
                else if (u.Def.Id == "zombie" || u.Def.Id.StartsWith("ghoul")) AudioManager.SfxAny(Sounds.DeathZombie, 0.45f);
            }
            if (u.IsBuilding && !u.IsObstacle) Art.Vfx("vfx_dust", u.transform.position, 0.6f, 2f, root);   // 방해물은 부서지는 파편(Debris)만
            if (u.IsBuilding) u.SetBroken(false);   // 잔불 이펙트 정리
            yield return new WaitForSeconds(wait > 0 ? wait * 0.8f : 0.05f);
            Vector3 s0 = u != null ? u.transform.localScale : Vector3.one;
            Vector3 p0 = u != null ? u.transform.position : Vector3.zero;
            for (float x = 0; x < 1f;)
            {
                x = Mathf.Min(1f, x + Time.deltaTime / 0.4f);
                if (u == null) yield break;
                u.transform.localScale = s0 * (1f - x * 0.6f);
                u.transform.position = p0 + Vector3.down * (x * 0.6f);
                yield return null;
            }
            if (u != null) Destroy(u.gameObject);
        }

        // ── 질의 ──────────────────────────────────────────
        /// <summary>칸 위의 유닛 (지상 유닛 우선). 한 칸에는 지상 1 + 공중 1 유닛이 있을 수 있다.</summary>
        public Unit UnitAt(Vector2Int p)
        {
            Unit air = null;
            foreach (var u in Units)
            {
                if (u.Pos != p || u.Dead) continue;
                if (!u.Flying) return u;
                air = u;
            }
            return air;
        }

        /// <summary>해당 층(지상/공중)의 유닛.</summary>
        public Unit UnitAtLayer(Vector2Int p, bool flying)
        {
            foreach (var u in Units) if (u.Pos == p && !u.Dead && u.Flying == flying) return u;
            return null;
        }

        public List<Unit> UnitsAt(Vector2Int p)
        {
            var list = new List<Unit>(2);
            foreach (var u in Units) if (u.Pos == p && !u.Dead) list.Add(u);
            return list;
        }

        /// <summary>조건에 맞는 칸 위의 유닛 중 체력이 가장 낮은 것.</summary>
        public Unit PickAt(Vector2Int p, System.Predicate<Unit> pred)
        {
            Unit best = null;
            foreach (var u in Units)
            {
                if (u.Pos != p || u.Dead || !pred(u)) continue;
                if (best == null || u.Hp < best.Hp) best = u;
            }
            return best;
        }

        internal int CountUnits(Team team, bool includeBuildings)
        {
            int n = 0;
            foreach (var u in Units) if (u.Team == team && (includeBuildings || !u.IsBuilding)) n++;
            return n;
        }

        internal Unit FirstPlayerUnit(System.Predicate<Unit> pred)
        {
            foreach (var u in Units) if (u.Controllable && !u.Locked && pred(u)) return u;
            return null;
        }

        internal int NearestHostileDistance(Unit u)
        {
            int best = int.MaxValue;
            foreach (var o in Units) if (CombatSystem.Hostile(o.Team, u.Team)) best = Mathf.Min(best, Map.FloorDist(u.Pos, o.Pos));
            return best;
        }

        /// <summary>보호막과 일시적인 공격력 버프의 상한: 최대 체력의 절반.</summary>
        internal static int BuffCap(Unit u) => Mathf.Max(1, u.MaxHp / 2);
        internal static int AtkBuffOf(Unit u) => Mathf.Min(u.StatusSum(StatusKind.AtkBuff), BuffCap(u));
        /// <summary>보호막을 n 얻을 때 실제로 늘어나는 양.</summary>
        internal static int ShieldGain(Unit u, int n) => Mathf.Clamp(BuffCap(u) - u.Shield, 0, n);

        public int EffectiveAtk(Unit u)
        {
            if (u == null) return 0;
            int atk = u.Def.Atk + u.BonusAtk + AtkBuffOf(u) + CombatSystem.SynergyOf(u).Atk + DayNightSystem.TimeAtkBonus(u) + Grades.Atk[CombatSystem.GradeOf(u)];
            if (u.IsPlayer && u.Def.Id == "skeleton") atk += RunConfig.Current.SkeletonAtk;   // 사령군주
            atk += TacticsSystem.EnemyAuraAtk(u);                                                              // 에어리어 보스 오라
            if (u.IsPlayer && !u.IsBuilding)
                foreach (var b in Units)
                    if (b.IsPlayer && b.IsBuilding && b.Def.AtkAura != 0 && Chebyshev(b.Pos, u.Pos) <= b.Def.AuraRange) atk += b.Def.AtkAura;
            atk += ItemSystem.ItemAtk(u);                                                                   // 장비
            if (u.UsesLevels) atk += Leveling.LevelAtk(u.Level, u.Def.Atk);                                            // 레벨
            if (u.UsingAlt && u.Def.AltAtkPct != 100) atk = Mathf.Max(1, atk * u.Def.AltAtkPct / 100);   // 광전사: 한 손 무기는 공격력 절반
            if (u.Starve > 0) atk = Mathf.FloorToInt(atk * u.StarveMult);                        // 굶주림 -10%/단계
            atk += ItemSystem.LightAtkMod(u, atk);                                                          // 광원: 어두우면 몬스터가 강해짐
            return Mathf.Max(u.Def.Atk > 0 && !u.IsBuilding ? 1 : 0, atk);   // 쇠약 등으로 깎여도 공격하는 유닛은 최소 1
        }

        // ── 로그 / 팝업 ───────────────────────────────────
        public void AddPopup(Unit u, string text, Color color, bool big = false)
        {
            var at = u.transform.position + Vector3.up * (u.VisualHeight + 0.45f);
            // 같은 곳에 막 뜬 팝업(처치 보상 골드 · 자원 · 보석 …)이 있으면 그 위로 한 줄씩 쌓는다
            int stack = 0;
            foreach (var q in Popups)
                if (q.Age < 0.6f && Mathf.Abs(q.World.x - at.x) < 0.3f && Mathf.Abs(q.World.z - at.z) < 0.3f) stack++;
            Popups.Add(new Popup
            {
                World = at,
                Stack = stack,
                Text = text,
                Color = color,
                Big = big
            });
        }

        internal void UpdatePopups()
        {
            for (int i = Popups.Count - 1; i >= 0; i--)
            {
                var p = Popups[i];
                p.Age += Time.unscaledDeltaTime;
                p.World += Vector3.up * (Time.unscaledDeltaTime * 0.6f);
                if (p.Age > 1.4f) Popups.RemoveAt(i);
            }
        }

        public void AddLog(string msg)
        {
            Log.Add(msg);
            if (Log.Count > MaxLog) Log.RemoveAt(0);
        }

        // ── 하위 시스템 (처음 쓸 때 생성) ──
        AbilitySystem _abilitySystem; public AbilitySystem AbilitySystem => _abilitySystem ??= new AbilitySystem(this);
        ActionSystem _actionSystem; public ActionSystem ActionSystem => _actionSystem ??= new ActionSystem(this);
        EnemyAI _enemyAI; public EnemyAI EnemyAI => _enemyAI ??= new EnemyAI(this);
        BalanceSystem _balanceSystem; public BalanceSystem BalanceSystem => _balanceSystem ??= new BalanceSystem(this);
        BoardBuilder _boardBuilder; public BoardBuilder BoardBuilder => _boardBuilder ??= new BoardBuilder(this);
        BossSystem _bossSystem; public BossSystem BossSystem => _bossSystem ??= new BossSystem(this);
        CardSystem _cardSystem; public CardSystem CardSystem => _cardSystem ??= new CardSystem(this);
        RelicSystem _relicSystem; public RelicSystem RelicSystem => _relicSystem ??= new RelicSystem(this);
        EncounterSystem _encounterSystem; public EncounterSystem EncounterSystem => _encounterSystem ??= new EncounterSystem(this);
        FloorGoalSystem _floorGoalSystem; public FloorGoalSystem FloorGoalSystem => _floorGoalSystem ??= new FloorGoalSystem(this);
        LevelUpSystem _levelUpSystem; public LevelUpSystem LevelUpSystem => _levelUpSystem ??= new LevelUpSystem(this);
        CampSystem _campSystem; public CampSystem CampSystem => _campSystem ??= new CampSystem(this);
        AltarSystem _altarSystem; public AltarSystem AltarSystem => _altarSystem ??= new AltarSystem(this);
        CombatSystem _combatSystem; public CombatSystem CombatSystem => _combatSystem ??= new CombatSystem(this);
        CommandSystem _commandSystem; public CommandSystem CommandSystem => _commandSystem ??= new CommandSystem(this);
        DarkMerchantSystem _darkMerchantSystem; public DarkMerchantSystem DarkMerchantSystem => _darkMerchantSystem ??= new DarkMerchantSystem(this);
        DayNightSystem _dayNightSystem; public DayNightSystem DayNightSystem => _dayNightSystem ??= new DayNightSystem(this);
        DevTools _devTools; public DevTools DevTools => _devTools ??= new DevTools(this);
        DialogSystem _dialogSystem; public DialogSystem DialogSystem => _dialogSystem ??= new DialogSystem(this);
        RunEventSystem _runEventSystem; public RunEventSystem RunEventSystem => _runEventSystem ??= new RunEventSystem(this);
        FeelSystem _feelSystem; public FeelSystem FeelSystem => _feelSystem ??= new FeelSystem(this);
        FloorSystem _floorSystem; public FloorSystem FloorSystem => _floorSystem ??= new FloorSystem(this);
        FogSystem _fogSystem; public FogSystem FogSystem => _fogSystem ??= new FogSystem(this);
        EntranceSystem _entranceSystem; public EntranceSystem EntranceSystem => _entranceSystem ??= new EntranceSystem(this);
        FxSystem _fxSystem; public FxSystem FxSystem => _fxSystem ??= new FxSystem(this);
        InputController _inputController; public InputController InputController => _inputController ??= new InputController(this);
        InteractSystem _interactSystem; public InteractSystem InteractSystem => _interactSystem ??= new InteractSystem(this);
        ItemSystem _itemSystem; public ItemSystem ItemSystem => _itemSystem ??= new ItemSystem(this);
        ObstacleSystem _obstacleSystem; public ObstacleSystem ObstacleSystem => _obstacleSystem ??= new ObstacleSystem(this);
        OrderSystem _orderSystem; public OrderSystem OrderSystem => _orderSystem ??= new OrderSystem(this);
        PreviewSystem _previewSystem; public PreviewSystem PreviewSystem => _previewSystem ??= new PreviewSystem(this);
        PropSystem _propSystem; public PropSystem PropSystem => _propSystem ??= new PropSystem(this);
        RunSaveSystem _runSaveSystem; public RunSaveSystem RunSaveSystem => _runSaveSystem ??= new RunSaveSystem(this);
        SlimeSystem _slimeSystem; public SlimeSystem SlimeSystem => _slimeSystem ??= new SlimeSystem(this);
        SurroundingsBuilder _surroundingsBuilder; public SurroundingsBuilder SurroundingsBuilder => _surroundingsBuilder ??= new SurroundingsBuilder(this);
        TacticsSystem _tacticsSystem; public TacticsSystem TacticsSystem => _tacticsSystem ??= new TacticsSystem(this);
        TestSceneSetup _testSceneSetup; public TestSceneSetup TestSceneSetup => _testSceneSetup ??= new TestSceneSetup(this);
        WorldSystem _worldSystem; public WorldSystem WorldSystem => _worldSystem ??= new WorldSystem(this);
        WormSystem _wormSystem; public WormSystem WormSystem => _wormSystem ??= new WormSystem(this);
        WormFxSystem _wormFxSystem; public WormFxSystem WormFxSystem => _wormFxSystem ??= new WormFxSystem(this);
        BossGimmickSystem _bossGimmickSystem; public BossGimmickSystem BossGimmickSystem => _bossGimmickSystem ??= new BossGimmickSystem(this);

        internal void Update()
        {
            if (Map == null) return;
            RunEventSystem.TickPlayTime();
            bool bossMusic = BossSystem.BossBattle && !IsOver;
            if (bossMusic != InputController.bossMusicOn)
            {
                InputController.bossMusicOn = bossMusic;
                if (bossMusic) AudioManager.PlayBgm(Sounds.BossBgm); else AudioManager.PlayBgm(Sounds.DungeonBgm);
            }
            RunEventSystem.UpdateWaveVisuals();
            FloorSystem.UpdateGimmickVisuals();
            FeelSystem.UpdateFeel();
            UpdatePopups();
            BoardBuilder.UpdateCamera();
            FogSystem.UpdateFog();
            InputController.UpdateHover();
            InputController.UpdateHighlights();
            InputController.ComputeHoverInfo();
            PreviewSystem.ComputePreviews();
            PreviewSystem.AppendPreviewInfo();
            InputController.UpdateSelectionRing();
            OrderSystem.UpdateGroupRings();
            InteractSystem.UpdateSilhouettes();
            InteractSystem.UpdatePlacementPreview();
            OrderSystem.UpdateArrows(InputController.ShowMoveOptions);
            TacticsSystem.UpdateOutlines();
            TacticsSystem.UpdateAutoPass();
            if (CombatSystem.synDirty && !Busy) { CombatSystem.synDirty = false; CombatSystem.RefreshSynergies(); }

            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (ui.TickKeyScreen()) return;   // 조작키 화면이 열려 있으면 키는 그 화면만 받는다
            if (kb != null && kb.escapeKey.wasPressedThisFrame) { InputController.Escape(); return; }
            if (kb != null && kb.f1Key.wasPressedThisFrame && DevAccess.Allowed) ui.DevOpen = !ui.DevOpen;   // 개발자 PC에서만
            if (KeyBinds.Pressed(KeyAct.Items) && !ui.MenuOpen && !ui.TypingText) ui.ToggleItemHand();          // 아이템 카드 ↔ 유닛·스킬·건물 카드
            ItemSystem.SyncHeldTorches();
            if (ui.MenuOpen) { InputController.dragStart = null; InputController.DragScreenRect = null; return; }
            if (ui.GearOpen)   // 장비 화면: 다음 유닛 말고는 단축키를 받지 않는다
            {
                InputController.dragStart = null; InputController.DragScreenRect = null;
                if (KeyBinds.Pressed(KeyAct.NextUnit)) InputController.CycleUnit();
                return;
            }
            if (!ui.TypingText) TacticsSystem.HandleSpeedKeys();
            // 빠른 저장(F5) · 빠른 불러오기(F9): 지금 슬롯
            if (!ui.TypingText && KeyBinds.Pressed(KeyAct.QuickSave)) RunSaveSystem.SaveGame(SaveSystem.CurrentSlot);
            if (!ui.TypingText && KeyBinds.Pressed(KeyAct.QuickLoad)) { int q = SaveSystem.CurrentSlot; if (SaveSystem.HasRun(q)) RunSaveSystem.LoadGame(q); else AddLog($"슬롯 {q}에 저장이 없습니다."); return; }
            if (kb != null && !ui.TypingText) CommandSystem.HandleSquadKeys(kb);   // Ctrl+숫자 지정 · Alt+숫자 = 그 부대로 카메라 즉시 이동 (적 턴 · 연출 중에도)
            if (!CanControl)
            {
                InputController.dragStart = null; InputController.DragScreenRect = null;
                // 몬스터 턴에도 유닛을 클릭하면 상세 정보창을 본다 (선택만 바꾸고 명령은 못 내림)
                if (Phase == GamePhase.Enemy && !IsOver && mouse != null && mouse.leftButton.wasPressedThisFrame && !ui.IsPointerOverUI())
                {
                    var hu = InputController.hoverUnit;
                    if (hu != null && !hu.Dead && FogSystem.Seen(hu)) Selected = hu;
                }
                return;
            }
            if (WorldSystem.ActiveNpc != null)
            {
                if (WorldSystem.ActiveNpc.Dead || WorldSystem.NpcTalker == null || WorldSystem.NpcTalker.Dead) WorldSystem.CloseNpc();
                if ((mouse != null && mouse.rightButton.wasPressedThisFrame) || TouchInput.LongPressThisFrame) WorldSystem.CloseNpc();
                return;
            }

            if (kb != null && !ui.TypingText)   // 개발자 창 입력칸에 숫자를 치는 중이면 단축키 무시
            {
                if (KeyBinds.Pressed(KeyAct.Roll)) InputController.RollSelected();
                if (KeyBinds.Pressed(KeyAct.EndTurn)) { ActionSystem.RequestEndTurn(); return; }
                if (KeyBinds.Pressed(KeyAct.Skip)) ActionSystem.SkipSelected();
                if (KeyBinds.Pressed(KeyAct.Guard)) ActionSystem.Defend();
                if (KeyBinds.Pressed(KeyAct.Normal)) ActionSystem.NormalStance();
                if (KeyBinds.Pressed(KeyAct.Rest)) ActionSystem.Rest();
                if (KeyBinds.Pressed(KeyAct.Ambush)) ActionSystem.Ambush();
                if (KeyBinds.Pressed(KeyAct.Lock)) OrderSystem.ToggleLock();
                if (KeyBinds.Pressed(KeyAct.Disarm)) OrderSystem.BeginDisarm();
                if (KeyBinds.Pressed(KeyAct.Push)) InteractSystem.BeginPush();
                if (KeyBinds.Pressed(KeyAct.Skill4))
                {
                    var cd = CardSystem.SelectedCardDef;
                    if ((cd != null && cd.Type != CardType.Skill) || InteractSystem.DevSpawnDef != null) InteractSystem.RotatePlacement();   // 설치 실루엣 회전
                    else InputController.SelectAbility(3);
                }
                if (KeyBinds.Pressed(KeyAct.CancelOrder)) OrderSystem.CancelSelectedOrders();
                if (KeyBinds.Pressed(KeyAct.NextUnit)) InputController.CycleUnit();
                if (KeyBinds.Pressed(KeyAct.Vigil)) CommandSystem.ToggleVigil();
                CommandSystem.HandleNumberKeys(kb);   // 숫자: 손패 카드
                if (KeyBinds.Pressed(KeyAct.Skill1)) InputController.SelectAbility(0);
                if (KeyBinds.Pressed(KeyAct.Skill2)) InputController.SelectAbility(1);
                if (KeyBinds.Pressed(KeyAct.Skill3)) InputController.SelectAbility(2);
            }

            // 터치: 탭 = 클릭, 길게 누르기 = 취소, 끌기 = 카메라 이동 (범위 선택 대신)
            if (TouchInput.Active)
            {
                InputController.dragStart = null;
                InputController.DragScreenRect = null;
                if (TouchInput.PressedThisFrame) InputController.touchOnUi = ui.IsPointerOverUI();
                if (TouchInput.LongPressThisFrame && !InputController.touchOnUi) InputController.Cancel();
                if (TouchInput.TapThisFrame && !InputController.touchOnUi && !ui.IsPointerOverUI()) InputController.HandleClick();
            }
            else if (mouse != null)
            {
                if (mouse.rightButton.wasPressedThisFrame && !ui.PointerOverItemSlots()) { InputController.dragStart = null; InputController.DragScreenRect = null; InputController.Cancel(); }   // 아이템 칸 위에서는 꺼내기
                var mp = mouse.position.ReadValue();
                if (mouse.leftButton.wasPressedThisFrame && !ui.IsPointerOverUI()) InputController.dragStart = mp;
                if (InputController.dragStart.HasValue && mouse.leftButton.isPressed)
                {
                    var a = InputController.dragStart.Value;
                    InputController.DragScreenRect = (mp - a).magnitude > InputController.DragThreshold && InputController.SelectedCard < 0 && InputController.SelectedAbility < 0
                        ? Rect.MinMaxRect(Mathf.Min(a.x, mp.x), Mathf.Min(a.y, mp.y), Mathf.Max(a.x, mp.x), Mathf.Max(a.y, mp.y))
                        : (Rect?)null;
                }
                if (InputController.dragStart.HasValue && mouse.leftButton.wasReleasedThisFrame)
                {
                    var box = InputController.DragScreenRect;
                    InputController.dragStart = null;
                    InputController.DragScreenRect = null;
                    if (box.HasValue) OrderSystem.BoxSelect(box.Value);
                    else InputController.HandleClick();
                }
            }
        }
    }
}
