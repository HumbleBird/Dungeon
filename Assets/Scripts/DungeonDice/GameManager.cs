using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    public enum GamePhase { Player, Enemy, Victory, Defeat }

    public class Popup
    {
        public Vector3 World;
        public string Text;
        public Color Color;
        public float Age;
    }

    /// <summary>
    /// 게임 상태와 턴 진행 (코어). 보드/스킬/카드/AI/입력은 같은 클래스의 다른 partial 파일에 있다.
    /// </summary>
    public partial class GameManager : MonoBehaviour
    {
        public const int AggroRange = 5;
        const int MaxLog = 80;

        /// <summary>바닥 윗면 높이 (키트 타일 사용 시 약간 올라감).</summary>
        public static float FloorY;

        // ── 상태 ──────────────────────────────────────────
        public DungeonMap Map { get; private set; }
        public Camera Cam { get; private set; }
        public readonly List<Unit> Units = new List<Unit>();
        public readonly List<CardDef> Hand = new List<CardDef>();
        public readonly List<string> Log = new List<string>();
        public readonly List<Popup> Popups = new List<Popup>();

        public GamePhase Phase { get; private set; }
        public int Turn { get; private set; }
        public Unit Selected { get; private set; }
        public Unit PortalUnit { get; private set; }
        public bool Busy { get; private set; }
        public bool TreasureTaken { get; private set; }
        public int Gold { get; private set; }
        public int BonusCardsThisTurn { get; private set; }

        // 주사위 연출 (GameUI가 읽음). 삼각 주사위(d4) 2개를 굴려 합만큼 AP.
        // 굴리는 유닛마다 주사위 개수/면/상한이 다르다 (UnitDef.DiceCount / DiceSides / MaxAp)
        public int DiceCount { get; private set; } = 2;
        public int DiceSides { get; private set; } = 4;
        public int DiceCap { get; private set; }
        public int DiceRaw { get; private set; }            // 눈의 합 (상한 적용 전)
        public int DiceValue { get; private set; }          // 상한 적용 후 AP
        public int[] DiceFaces { get; private set; } = new int[2];
        public bool DiceRolling { get; private set; }
        public float DiceStartTime { get; private set; }
        public float DiceRollDuration { get; private set; }
        public float DiceLandTime { get; private set; }
        public float DiceShowUntil { get; private set; }
        public string DiceOwner { get; private set; }
        public bool DiceIsEnemy { get; private set; }
        public int DiceBonus { get; private set; }

        public int EnemyCount => CountUnits(Team.Enemy, false);
        public bool CanControl => Phase == GamePhase.Player && !Busy;

        GameUI ui;
        Transform root;

        public static Vector3 GridToWorld(Vector2Int p) => new Vector3(p.x, FloorY, -p.y);
        public static int Manhattan(Vector2Int a, Vector2Int b) => Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y);
        public static int Chebyshev(Vector2Int a, Vector2Int b) => Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y));

        // ── 초기화 ────────────────────────────────────────
        void Awake()
        {
            ui = gameObject.AddComponent<GameUI>();
            ui.GM = this;
            SetupScene();
        }

        void Start()
        {
            AudioManager.PlayBgm(Sounds.DungeonBgm);
            NewGame();
        }

        // ── 조명 (어두운 던전: 횃불이 주 광원) ───────────
        static readonly Color AmbientColor = new Color(0.13f, 0.12f, 0.17f);
        static readonly Color MoonColor = new Color(0.55f, 0.62f, 0.9f);
        const float MoonIntensity = 0.28f;

        void SetupScene()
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
        void SetupPixelizer()
        {
            var ppc = Cam.GetComponent<ProPixelizer.ProPixelizerCamera>();
            if (ppc == null) ppc = Cam.gameObject.AddComponent<ProPixelizer.ProPixelizerCamera>();
            ppc.Mode = ProPixelizer.ProPixelizerCamera.PixelSizeMode.FixedTargetResolution;
            ppc.FixedTargetResolution = PixelResolution;
            ppc.PixelizationFilter = ProPixelizer.PixelizationFilter.FullScene;
            ppc.UsePixelArtUpscalingFilter = true;
            ppc.EnableProPixelizer = true;
        }

        public void NewGame()
        {
            StopAllCoroutines();
            Busy = false;
            // 이전 판의 보드는 즉시 숨기고 제거한다 (Destroy는 프레임 끝에 처리되므로 그 사이에 보이지 않도록).
            if (root != null)
            {
                root.gameObject.SetActive(false);
                Destroy(root.gameObject);
            }
            ClearBoardState();
            root = new GameObject("Board").transform;

            Units.Clear(); Hand.Clear(); Log.Clear(); Popups.Clear(); Reservations.Clear(); EndTurnConfirmOpen = false;
            ui.ResetHand();
            Selected = null; ClearModes();
            TreasureTaken = false; Turn = 0; Gold = Database.StartGold; BonusCardsThisTurn = 0;
            DiceShowUntil = 0f; DiceRolling = false;

            Map = DungeonMap.CreateRandom();
            BuildBoard();

            PortalUnit = SpawnUnit(Database.Unit("portal"), Team.Player, Map.Portal);
            foreach (var es in Map.EnemySpawns)
            {
                var def = Database.Unit(es.Key);
                if (def != null) SpawnUnit(def, Team.Enemy, es.Value);
            }

            InitBoss();

            // 시작 손패: 유닛 카드 2장
            for (int i = 0; i < 2; i++) AddToHand(RandomCard(c => c.Type == CardType.Unit && !c.Unique));

            AddLog("던전에 입장했습니다.");
            AddLog($"던전 크기 {Map.Width}x{Map.Height}. 어둠 속은 직접 가 봐야 보입니다.");
            AddLog("목표: 오크 족장 처치 + 보물상자 획득. 본진 제단이 파괴되면 패배.");
            AddLog($"<color=#ff8a5a>오크 족장은 보스룸에서 잠들어 있습니다. 보스룸에 들어가거나, 적 {Database.BossWakeKills}마리를 처치하거나, {Database.BossWakeTurn}턴이 되면 깨어나 본진으로 돌진합니다.</color>");
            FrameCamera();
            StartCoroutine(PlayerTurnStart());
        }

        Unit SpawnUnit(UnitDef def, Team team, Vector2Int pos)
        {
            var u = new GameObject().AddComponent<Unit>();
            u.Init(def, team, pos, root);
            Units.Add(u);
            if (team == Team.Enemy && !IsVisible(pos)) u.SetHidden(true);
            return u;
        }

        // ── 턴 흐름 ───────────────────────────────────────
        IEnumerator PlayerTurnStart()
        {
            Busy = true;
            Turn++;
            Phase = GamePhase.Player;
            BonusCardsThisTurn = 0;
            AddLog($"── 턴 {Turn} ──");

            int income = Income;
            Gold += income;
            if (PortalUnit != null) AddPopup(PortalUnit, $"+{income} 골드", new Color(1f, 0.85f, 0.3f));

            yield return TickStatuses(Team.Player);
            if (IsOver) { Busy = false; yield break; }
            RegenMp(Team.Player);
            ClearStances(Team.Player);

            foreach (var u in Units)
            {
                if (u.Team != Team.Player || u.IsBuilding) continue;
                u.ResetTurnLog();
                u.Ap = 0;
                u.Rolled = u.StunnedThisTurn;   // 기절한 유닛은 이번 턴 행동 불가
                if (u.StunnedThisTurn) AddPopup(u, "기절", new Color(0.6f, 0.75f, 1f));
            }

            yield return BuildingTurnEffects();
            if (IsOver) { Busy = false; yield break; }

            for (int i = 0; i < Database.CardsPerTurn; i++) DrawCard("턴 보급");
            CheckBossWake();
            if (Reservations.Count > 0) yield return RunReservations();
            if (IsOver) { Busy = false; yield break; }

            Busy = false;
            if (Selected == null || Selected.Dead) Selected = FirstPlayerUnit(u => !u.Rolled);
            CheckVictory();
        }

        public void EndTurn()
        {
            if (!CanControl) return;
            ClearModes();
            EndTurnConfirmOpen = false;
            ResolveRest(Team.Player);
            LogTurnSummary();
            Selected = null;
            StartCoroutine(EnemyTurn());
        }

        IEnumerator EnemyTurn()
        {
            Phase = GamePhase.Enemy;
            Busy = true;
            AddLog("적의 턴");
            foreach (var u in Units) if (u.Team == Team.Player) u.Ap = 0;

            yield return TickStatuses(Team.Enemy);
            if (IsOver) { Busy = false; yield break; }
            RegenMp(Team.Enemy);
            ClearStances(Team.Enemy);
            foreach (var u in Units) if (u.Team == Team.Enemy) u.ResetTurnLog();

            var enemies = Units.FindAll(u => u.Team == Team.Enemy && !u.IsBuilding);
            foreach (var e in enemies)
            {
                if (e == null || e.Dead) continue;
                if (CountUnits(Team.Player, true) == 0) break;

                bool seen = Seen(e);
                if (e.Def.Boss && BossState == BossPhase.Dormant) continue;   // 잠든 보스는 움직이지 않음
                if (e.StunnedThisTurn)
                {
                    AddPopup(e, "기절", new Color(0.6f, 0.75f, 1f));
                    if (seen) yield return new WaitForSeconds(0.3f);
                    continue;
                }
                // 먼저 발견했으면 매복
                if (EnemyTryAmbush(e)) continue;
                if (!e.Aggro)
                {
                    if (NearestHostileDistance(e) > AggroRange) { EnemyPostStance(e); continue; }
                    e.Aggro = true;
                    AddPopup(e, "!", Color.yellow);
                    if (seen) yield return new WaitForSeconds(0.25f);
                }

                yield return RollDice(e);
                yield return EnemyAct(e);
                if (!e.Dead) e.Ap = 0;
                if (!e.Dead) EnemyPostStance(e);
                if (IsOver) { Busy = false; yield break; }
                if (Seen(e)) yield return new WaitForSeconds(0.1f);
            }

            ResolveRest(Team.Enemy);
            Busy = false;
            if (IsOver) yield break;
            StartCoroutine(PlayerTurnStart());
        }

        bool IsOver => Phase == GamePhase.Victory || Phase == GamePhase.Defeat;

        void CheckVictory()
        {
            if (IsOver) return;
            if (BossDead && TreasureTaken)
            {
                Phase = GamePhase.Victory;
                ClearModes();
                Selected = null;
                AddLog("던전 클리어!");
            }
        }

        // ── 주사위 ────────────────────────────────────────
        void SetupDice(Unit u)
        {
            DiceCount = Mathf.Clamp(u.Def.DiceCount, 1, 6);
            DiceSides = Mathf.Max(2, u.Def.DiceSides);
            DiceCap = u.Def.MaxAp;
            if (DiceFaces.Length != DiceCount) DiceFaces = new int[DiceCount];
        }

        IEnumerator RollDice(Unit u)
        {
            SetupDice(u);
            if (!Seen(u))
            {
                // 시야 밖의 적: 연출 없이 바로 굴림
                RollFaces();
                u.Ap = DiceValue + u.BonusAp + u.BonusApPerTurn;
                u.BonusAp = 0;
                u.Rolled = true;
                yield break;
            }
            DiceOwner = u.Def.Name;
            DiceIsEnemy = !u.IsPlayer;
            DiceRolling = true;
            DiceStartTime = Time.time;
            DiceRollDuration = u.IsPlayer ? 0.9f : 0.5f;
            DiceBonus = u.BonusAp;
            DiceShowUntil = float.MaxValue;
            u.FaceTowards(Cam.transform.position);

            while (Time.time - DiceStartTime < DiceRollDuration)
            {
                RollFaces();
                yield return new WaitForSeconds(0.07f);
            }

            RollFaces();
            int v = DiceValue;
            DiceRolling = false;
            DiceLandTime = Time.time;
            DiceShowUntil = Time.time + (u.IsPlayer ? 1.2f : 0.7f);
            AudioManager.Sfx(Sounds.DiceLand, u.IsPlayer ? 0.8f : 0.5f);

            int extra = u.BonusAp + u.BonusApPerTurn;
            u.Ap = v + extra;
            string bonus = extra > 0 ? $" (+{extra})" : "";
            u.BonusAp = 0;
            u.Rolled = true;
            AddPopup(u, $"AP {u.Ap}", new Color(1f, 0.9f, 0.4f));
            string capped = DiceRaw > v ? $" (최대 {DiceCap})" : "";
            AddLog($"{u.Def.Name} 주사위 {u.Def.DiceText}: {string.Join(" + ", DiceFaces)} = {v}{capped}{bonus}");
            yield return new WaitForSeconds(u.IsPlayer ? 0.35f : 0.3f);
        }

        void RollFaces()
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
        IEnumerator MoveAlong(Unit u, List<Vector2Int> path)
        {
            u.SetMoving(true);
            float stepTime = u.HasAnimation ? 0.24f : 0.13f;
            foreach (var step in path)
            {
                if (u == null || u.Dead) yield break;
                Vector3 from = u.transform.position, to = GridToWorld(step);
                u.FaceTowards(to);
                // 시야 밖에서 시야 밖으로 움직이는 적은 즉시 이동 (보이지 않는 적 때문에 턴이 늘어지지 않게)
                bool hiddenStep = !u.IsPlayer && !IsVisible(u.Pos) && !IsVisible(step);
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
                OnEnterTile(u, step);
                if (u.IsPlayer) { UpdateFog(); CheckBossWake(u); }
                if (!u.Dead) yield return CheckAmbush(u);
            }
            u.SetMoving(false);
        }

        void OnEnterTile(Unit u, Vector2Int p)
        {
            if (!u.Flying && Map.Traps.TryGetValue(p, out var trap)) TriggerTrap(u, p, trap);
            if (u.Dead || !u.IsPlayer) return;
            if (!TreasureTaken && p == Map.Treasure) TakeTreasure(u);
            if (Map.Items.TryGetValue(p, out var item)) PickupItem(u, p, item);
        }

        void TakeTreasure(Unit u)
        {
            TreasureTaken = true;
            RemoveBoardObject(Map.Treasure);
            Gold += Database.TreasureGold;
            Art.Vfx("vfx_buff", GridToWorld(Map.Treasure), 0.5f, 2f, root);
            AudioManager.Sfx(Sounds.ChestOpen, 0.9f);
            AddPopup(u, $"보물 획득! +{Database.TreasureGold} 골드", new Color(1f, 0.85f, 0.25f));
            AddLog($"{u.Def.Name}이(가) 보물상자를 획득했습니다!");
            if (!BossDead) AddLog("이제 오크 족장을 쓰러뜨리세요.");
        }

        void PickupItem(Unit u, Vector2Int p, ItemType item)
        {
            Map.Items.Remove(p);
            RemoveBoardObject(p);
            AudioManager.Sfx(Sounds.ChestOpen, 0.8f);

            if (item == ItemType.Chest)
            {
                Gold += Database.ChestGold;
                Art.Vfx("vfx_buff", GridToWorld(p), 0.35f, 1.5f, root);
                AddPopup(u, $"상자! +{Database.ChestGold} 골드 + 카드", new Color(1f, 0.85f, 0.3f));
                DrawCard("보물 상자");
                AddLog($"보물 상자: +{Database.ChestGold} 골드");
            }
            else StartTrial(u, p);
        }

        // ── 저주 상자: 시련 ───────────────────────────────
        void StartTrial(Unit u, Vector2Int p)
        {
            int trial = Random.Range(0, Database.Trials.GetLength(0));
            int reward = Random.Range(0, Database.TrialRewards.GetLength(0));
            string tname = Database.Trials[trial, 0];
            int turns = Database.TrialTurns;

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
                        if (Chebyshev(q, p) != r || !IsFreeTile(q, true)) continue;
                        var w = SpawnUnit(def, Team.Enemy, q);
                        w.Aggro = true;
                        AddPopup(w, "출현!", new Color(0.7f, 0.6f, 1f));
                        StartCoroutine(PopIn(w));
                        made++;
                    }
                    break;
                }
                default:
                    u.Statuses.Add(new Status { Kind = StatusKind.AtkBuff, Amount = -2, Turns = turns, Label = "쇠약" });
                    break;
            }
        }

        void GrantTrialReward(Unit u, Status trial)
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
            AddLog($"<color=#ffd34d>{u.Def.Name}: {trial.Label} 극복 → {Database.TrialRewards[reward, 0]} ({Database.TrialRewards[reward, 1]})</color>");
        }

        // ── 함정 ──────────────────────────────────────────
        void TriggerTrap(Unit u, Vector2Int p, TrapType trap)
        {
            if (trap == TrapType.Spike)
            {
                AudioManager.Sfx(Sounds.SpikeTrap, 0.8f);
                AnimateSpike(p);
                AddLog($"{u.Def.Name}이(가) 가시 함정을 밟았습니다!");
                DealDamage(u, Database.SpikeDamage, "가시 함정", GridToWorld(p) + Vector3.down);
            }
            else
            {
                AudioManager.Sfx(Sounds.PoisonTrap, 0.8f);
                Art.Vfx("vfx_poison_small", GridToWorld(p) + Vector3.up * 0.1f, 0.3f, 2f, root);
                if (!u.IsBuilding)
                {
                    u.Statuses.Add(new Status { Kind = StatusKind.Dot, Amount = Database.PoisonTrapDamage, Turns = Database.PoisonTrapTurns, Label = "독" });
                    AddPopup(u, "독 함정!", new Color(0.6f, 1f, 0.3f));
                    AddLog($"{u.Def.Name}이(가) 독 함정을 밟았습니다! (독 {Database.PoisonTrapDamage}, {Database.PoisonTrapTurns}턴)");
                }
            }
        }

        // ── 사망 ──────────────────────────────────────────
        void Kill(Unit u)
        {
            if (u.Dead) return;
            u.Dead = true;
            Units.Remove(u);
            if (Selected == u) Selected = null;
            AddLog($"{u.Def.Name} 쓰러짐!");

            if (u.Def.Boss) AddLog($"<color=#ffd34d>보스 {u.Def.Name} 처치!</color>");
            if (u.Def.IsPortal)
            {
                Phase = GamePhase.Defeat;
                ClearModes();
                AddLog("본진 제단이 파괴되었습니다...");
            }
            else if (u.Team == Team.Enemy && !u.IsBuilding)
            {
                GiveKillReward(u);
                OnEnemyKilled(u);
                if (u.Def.Boss && !TreasureTaken) AddLog("오크 족장을 쓰러뜨렸습니다! 보물상자를 획득하세요.");
            }
            StartCoroutine(DeathAnim(u));
        }

        IEnumerator DeathAnim(Unit u)
        {
            float wait = u.PlayDeath();
            if (u.IsBuilding) Art.Vfx("vfx_dust", u.transform.position, 0.6f, 2f, root);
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

        int CountUnits(Team team, bool includeBuildings)
        {
            int n = 0;
            foreach (var u in Units) if (u.Team == team && (includeBuildings || !u.IsBuilding)) n++;
            return n;
        }

        Unit FirstPlayerUnit(System.Predicate<Unit> pred)
        {
            foreach (var u in Units) if (u.IsPlayer && !u.IsBuilding && pred(u)) return u;
            return null;
        }

        int NearestHostileDistance(Unit u)
        {
            int best = int.MaxValue;
            foreach (var o in Units) if (o.Team != u.Team) best = Mathf.Min(best, Manhattan(u.Pos, o.Pos));
            return best;
        }

        public int EffectiveAtk(Unit u)
        {
            if (u == null) return 0;
            int atk = u.Def.Atk + u.BonusAtk + u.StatusSum(StatusKind.AtkBuff);
            if (u.IsPlayer && !u.IsBuilding)
                foreach (var b in Units)
                    if (b.IsPlayer && b.IsBuilding) atk += b.Def.AtkAura;
            return Mathf.Max(0, atk);
        }

        // ── 로그 / 팝업 ───────────────────────────────────
        public void AddPopup(Unit u, string text, Color color)
        {
            Popups.Add(new Popup
            {
                World = u.transform.position + Vector3.up * (u.VisualHeight + 0.45f),
                Text = text,
                Color = color
            });
        }

        void UpdatePopups()
        {
            for (int i = Popups.Count - 1; i >= 0; i--)
            {
                var p = Popups[i];
                p.Age += Time.deltaTime;
                p.World += Vector3.up * (Time.deltaTime * 0.6f);
                if (p.Age > 1.4f) Popups.RemoveAt(i);
            }
        }

        public void AddLog(string msg)
        {
            Log.Add(msg);
            if (Log.Count > MaxLog) Log.RemoveAt(0);
        }
    }
}
