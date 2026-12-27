using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 판 진행 이벤트와 캠프 연동.
    /// - 몬스터 웨이브: 몇 턴마다 먼 곳에서 몬스터 떼가 생겨 본진으로 행군한다.
    ///   도착 몇 턴 전에 출발 지점 · 본진까지의 길 · 몬스터 실루엣을 미리 보여 준다 (안개 속에서도).
    /// - 떠돌이 상인 습격: 5~15턴 사이에 상인이 어느 방에 나타나고(그 방은 보임), 멀리서 도적단이 상인을 죽이러 온다.
    ///   상인과 도적단은 보스 첫 등장처럼 카메라로 비추고, 주변 1칸이 항상 보인다. 도적단을 모두 쓰러뜨리면 상인 구출.
    /// - 캠프 효과: 시작 골드, 시작 감시탑, 약초, 축복의 비석, 보급 상자.
    /// - 던전 자원(목재/석재/마정석): 판이 끝나면 캠프로 가져간다 (승리 100%, 패배·귀환 50%).
    /// - 플레이 타임.
    /// </summary>
    public class RunEventSystem
    {
        readonly GameManager gm;
        public RunEventSystem(GameManager gm) { this.gm = gm; }

        // ── 플레이 타임 ───────────────────────────────────
        internal float playTime;
        public float PlayTime => playTime;

        public static string FormatTime(float t)
        {
            int s = Mathf.Max(0, (int)t);
            return $"{s / 3600:00}:{s / 60 % 60:00}:{s % 60:00}";
        }

        internal void TickPlayTime()
        {
            // 실제로 게임이 돌아가는 시간만: 메뉴/일시정지(timeScale 0) · 창이 포커스를 잃음 · 로딩 중은 세지 않는다.
            // 에디터 일시정지나 창 전환 뒤 첫 프레임처럼 한 프레임이 비정상적으로 길면 잘라낸다.
            if (!gm.IsOver && !gm.FeelSystem.Paused && !SceneLoader.IsLoading && Application.isFocused && Time.timeScale > 0f)
                playTime += Mathf.Min(Time.unscaledDeltaTime, 0.25f);
            CheckRunTimeLimit();
        }

        // ── 판당 시간 상한 (30분) ─────────────────────────
        internal int timeWarnStage;
        public bool RunCollapsed => timeWarnStage >= 3;
        /// <summary>이번 판이 진 까닭 (결과 창). 전멸 · 제단 파괴 · 시간 초과마다 다르다.</summary>
        public string DefeatReason { get; internal set; }
        public RunStats Stats { get; internal set; } = new RunStats();
        /// <summary>판이 끝난 뒤 결과 창에: 찾은 유물과 캠프로 가져갔는지 · 새로 열린 난이도.</summary>
        public readonly List<(string id, bool kept)> EndRelics = new List<(string id, bool kept)>();
        public string OpenedDifficulty { get; internal set; }

        /// <summary>남은 시간 (초). 상한이 지나면 0.</summary>
        public float RunTimeLeft => Mathf.Max(0f, Database.RunLimitMinutes * 60f - playTime);

        /// <summary>실제 시간 제한이 켜져 있는가 (타임 어택 / 고난이도 전용, 기본 꺼짐).</summary>
        public bool TimeLimitOn => RunConfig.Current.TimeAttack;

        internal void CheckRunTimeLimit()
        {
            if (gm.IsOver || gm.Map == null || !TimeLimitOn) return;
            float min = playTime / 60f;
            if (timeWarnStage < 1 && min >= Database.RunWarnMinutes)
            {
                timeWarnStage = 1;
                gm.WorldSystem.ShowAlert("⚠  던전이 흔들립니다", $"{Database.RunLimitMinutes - Database.RunWarnMinutes:0}분 뒤 던전이 무너집니다 — 서둘러 보스를 쓰러뜨리세요!");
                gm.AddLog($"<color=#ff9a5a>던전이 흔들립니다! {Database.RunLimitMinutes:0}분이 되면 무너져 자동으로 귀환합니다 (자원 50%).</color>");
                gm.BoardBuilder.Shake(0.3f);
            }
            if (timeWarnStage < 2 && min >= Database.RunLimitMinutes - 1f)
            {
                timeWarnStage = 2;
                gm.WorldSystem.ShowAlert("⚠  1분 남았습니다", "던전이 곧 무너집니다!");
                gm.BoardBuilder.Shake(0.4f);
            }
            if (min >= Database.RunLimitMinutes && !gm.Busy && gm.Phase == GamePhase.Player && !gm.DayNightSystem.cinematic)
            {
                timeWarnStage = 3;
                gm.Phase = GamePhase.Defeat;
                DefeatReason = "탐험 시간이 다 되어 던전이 무너졌습니다 (타임 어택).";
                gm.InputController.ClearModes();
                gm.WorldSystem.CloseNpc();
                gm.BoardBuilder.Shake(0.8f);
                gm.WorldSystem.ShowAlert("던전이 무너졌습니다", "탐험 시간이 끝나 캠프로 돌아갑니다");
                gm.AddLog("<color=#ff7a6a>던전이 무너져 탐험이 끝났습니다. (판당 30분)</color>");
                BankRun(false);
            }
        }

        // ── 던전 자원 ─────────────────────────────────────
        public int RunWood { get; internal set; }
        public int RunStone { get; internal set; }
        public int RunCrystal { get; internal set; }
        public bool RunBanked { get; internal set; }
        internal string runId;   // 이 판의 번호 (저장에 남아, 다시 불러와도 같은 판으로 센다)
        public int BankedWood { get; internal set; }
        public int BankedStone { get; internal set; }
        public int BankedCrystal { get; internal set; }

        internal static readonly Color WoodCol = new Color(0.85f, 0.62f, 0.38f);
        internal static readonly Color StoneCol = new Color(0.78f, 0.8f, 0.86f);
        internal static readonly Color CrystalCol = new Color(0.55f, 0.85f, 1f);

        /// <summary>이번 판에 찾은 유물 (아직 캠프에 안 옮김). 클리어 100%, 포기 · 패배 때 하나마다 50%, 새 던전을 시작하면 사라짐.</summary>
        internal readonly List<string> RunRelics = new List<string>();

        /// <summary>유물 획득 (판이 끝날 때 캠프로). 이미 다 가졌으면 마정석 2로 바뀐다.</summary>
        internal void GainRelic(Unit at, string why)
        {
            if (TestSceneSetup.TestMode || RunBanked) return;
            var d = Relics.RollNew(RunRelics);
            if (d == null) { GainRes(at, 0, 0, 2); gm.AddLog($"유물 ({why}): 이미 모든 유물을 가졌습니다 — 마정석 +2"); return; }
            RunRelics.Add(d.Id);
            if (at != null) gm.AddPopup(at, $"유물! {d.Name}", d.Color, true);
            Art.Vfx("vfx_buff", at != null ? at.transform.position : Vector3.zero, 0.4f, 2f, gm.root);
            AudioManager.Sfx(Sounds.ChestOpen, 0.9f);
            gm.WorldSystem.ShowAlert($"유물 발견: {d.Name}", $"{d.Desc}\n\n던전을 클리어하면 캠프로 가져갑니다 (포기 · 패배하면 50% 확률로 잃음). ({why})");
            gm.AddLog($"<color=#c58cff>유물 발견: <b>{d.Name}</b> — {d.Desc} ({why})</color>");
        }

        internal void GainRes(Unit at, int wood, int stone, int crystal)
        {
            if (RunBanked || !Meta.ResourcesEnabled) return;
            RunWood += wood; RunStone += stone; RunCrystal += crystal;
            if (at == null) return;
            if (wood > 0) gm.AddPopup(at, $"+{wood} 목재", WoodCol);
            if (stone > 0) gm.AddPopup(at, $"+{stone} 석재", StoneCol);
            if (crystal > 0) gm.AddPopup(at, $"+{crystal} 마정석", CrystalCol);
        }

        /// <summary>몬스터 처치 자원: 본진에서 멀수록 많다.</summary>
        internal void GainKillRes(Unit dead)
        {
            int n = 1 + Mathf.RoundToInt(gm.WorldSystem.TierAt(dead) * 1.5f);
            float r = Random.value;
            if (r < 0.5f) GainRes(dead, n, 0, 0);
            else if (r < 0.85f) GainRes(dead, 0, n, 0);
            else GainRes(dead, 0, 0, Mathf.Max(1, n - 1));
        }

        /// <summary>판이 끝나면 자원을 캠프로 옮긴다 (한 번만). 승리 100%, 패배/귀환 50%.</summary>
        // ── 밸런스 기록: 판이 끝날 때마다 한 줄 (목표 = 한 판 30분) ──
        internal int bossWokeTurn, playerLosses;
        internal float bossWokeTime;

        internal void WriteRunLog(bool win)
        {
            float min = PlayTime / 60f;
            string line = $"{{\"date\":\"{System.DateTime.Now:yyyy-MM-dd HH:mm}\",\"win\":{(win ? "true" : "false")},\"test\":{(TestSceneSetup.TestMode ? "true" : "false")}," +
                          $"\"minutes\":{min:0.0},\"turns\":{gm.Turn},\"secPerTurn\":{(gm.Turn > 0 ? PlayTime / gm.Turn : 0f):0},\"floors\":{gm.Map.FloorCount}," +
                          $"\"kills\":{gm.BossSystem.Kills},\"bossWokeTurn\":{bossWokeTurn},\"bossWokeMin\":{bossWokeTime / 60f:0.0},\"losses\":{playerLosses}," +
                          $"\"difficulty\":{RunConfig.Current.Difficulty},\"themes\":{gm.Map.RoomThemeOf.Count}," +
                          $"\"version\":\"{Application.version}\",\"leader\":\"{RunConfig.Current.LeaderId}\",\"waves\":{waveCount},\"enemiesLeft\":{gm.CountUnits(Team.Enemy, false)}," +
                          $"\"units\":{gm.CountUnits(Team.Player, false)},\"maxLevel\":{MaxUnitLevel()},\"platform\":\"{Application.platform}\"}}";
            try { System.IO.File.AppendAllText(System.IO.Path.Combine(Application.persistentDataPath, "runlog.jsonl"), line + "\n"); }
            catch (System.Exception e) { Debug.LogWarning("[DungeonDice] 판 기록 실패: " + e.Message); }
            if (!TestSceneSetup.TestMode) CloudSave.UploadRunLog(line);   // 다른 유저들의 판 기록 → 레벨 디자인 자료 (설정에서 끌 수 있음)
            gm.AddLog($"<color=#aaaaaa>판 기록: {min:0.0}분 · {gm.Turn}턴 · 턴당 {(gm.Turn > 0 ? PlayTime / gm.Turn : 0f):0}초 · 처치 {gm.BossSystem.Kills} · 아군 손실 {playerLosses} (목표 30분)</color>");
        }

        int MaxUnitLevel() { int m = 1; foreach (var u in gm.Units) if (u.UsesLevels && u.Level > m) m = u.Level; return m; }

        internal void BankRun(bool win)
        {
            if (RunBanked) return;
            RunBanked = true;
            WriteRunLog(win);
            if (TestSceneSetup.TestMode) { gm.AddLog("<color=#aaaaaa>[테스트 씬] 자원은 캠프로 옮겨지지 않습니다.</color>"); return; }
            float m = win ? 1f : 0.5f;
            int w = Mathf.FloorToInt(RunWood * m), st = Mathf.FloorToInt(RunStone * m), c = Mathf.FloorToInt(RunCrystal * m);
            var paid = Meta.PayRun(runId, w, st, c);
            BankedWood = paid.Wood; BankedStone = paid.Stone; BankedCrystal = paid.Crystal;
            if (w + st + c > paid.Wood + paid.Stone + paid.Crystal) gm.AddLog("<color=#aaaaaa>이 판에서 전에 이미 받은 자원은 빼고 가져갑니다.</color>");
            foreach (var id in RunRelics)
            {
                var rd = Relics.Get(id);
                if (rd == null || Meta.Data.relics.Contains(id)) continue;
                bool keep = win || Random.value < 0.5f;
                EndRelics.Add((id, keep));
                if (keep) Meta.Data.relics.Add(id);
                gm.AddLog(keep ? $"<color=#c58cff>유물 {rd.Name}: 캠프로 가져갑니다</color>" : $"<color=#ff9a7a>유물 {rd.Name}: 잃어버렸습니다 (50%)</color>");
            }
            RunRelics.Clear();
            Meta.Data.runs++;
            if (win) Meta.Data.wins++;
            Meta.RollNextDungeon();   // 다음 던전 구성(단층/다층)을 새로 정해 캠프에 보여 준다
            Meta.Save();
            if (Meta.ResourcesEnabled) gm.AddLog($"<color=#9fd0ff>캠프로 가져갈 자원: 목재 {BankedWood} · 석재 {BankedStone} · 마정석 {BankedCrystal}{(win ? "" : " (50%)")}</color>");
        }

        /// <summary>승리: 지금 난이도를 깼으면 다음 난이도를 연다.</summary>
        internal void UnlockNextDifficulty()
        {
            int opened = Meta.RecordClear(RunConfig.Current.Difficulty);
            if (opened < 0) return;
            string name = opened < Meta.DifficultyNames.Length ? Meta.DifficultyNames[opened] : "다음";
            OpenedDifficulty = name;
            gm.WorldSystem.ShowAlert($"새 난이도 해금: {name}", $"{Meta.DifficultyNames[RunConfig.Current.Difficulty]} 난이도를 클리어했습니다! 캠프에서 {name} 난이도로 출정할 수 있습니다.");
            gm.AddLog($"<color=#ffb855>새 난이도 해금: {name} — 캠프 위쪽 난이도 버튼에서 고를 수 있습니다.</color>");
        }

        /// <summary>캠프로 돌아간다. 판이 끝나지 않았으면 자원의 50%만 가져가고 던전은 포기한다.</summary>
        public void ReturnToCamp()
        {
            if (!RunBanked) BankRun(gm.Phase == GamePhase.Victory);
            if (!TestSceneSetup.TestMode && SaveSystem.CurrentSlot > 0) SaveSystem.DeleteRun(SaveSystem.CurrentSlot);   // 끝났거나 포기한 던전은 이어하지 않는다 (캠프에서 계속)
            Time.timeScale = 1f;
            SceneLoader.Load(SceneLoader.CampScene);
        }

        // ── 판 시작: 캠프 효과 ────────────────────────────
        internal void ResetEventState()
        {
            playTime = 0f;
            timeWarnStage = 0;
            DefeatReason = OpenedDifficulty = null;
            Stats = new RunStats();
            EndRelics.Clear();
            gm.LevelUpSystem.Reset();
            gm.RelicSystem.Reset();
            gm.FloorGoalSystem.Reset();
            gm.AltarSystem.Reset();
            gm.BossSystem.WarnedBits = 0;
            gm.EnemyAI.chargeProgress.Clear();
            RunWood = RunStone = RunCrystal = 0;
            RunRelics.Clear();
            RunBanked = false;
            BankedWood = BankedStone = BankedCrystal = 0;
            merchantTurn = Random.Range(EventTuning.MerchantMin, EventTuning.MerchantMax + 1);
            merchantState = 0;
            eventMerchant = null;
            merchantRoom = null;
            merchantDiscount = false;
            huntField = null;
            ClearWaves();
            nextWaveTurn = EventTuning.FirstWaveTurn;
            waveCount = 0;
            marchField = null;
            gm.WormSystem.ResetWorm();
        }

        internal int StartingGold => Database.StartGold + RunConfig.Current.StartGoldBonus + RunConfig.Current.LeaderStartGold;

        /// <summary>
        /// 시작 손패: 덱에서 무작위 전위 1장 + 후위 1장 (개발자 창 → 생성 → 카드에서 조정).
        /// + 지휘 막사 Lv3 유닛 카드 + 지도자 보너스 카드. 이후 카드는 자동으로 들어오지 않는다.
        /// </summary>
        internal void DealStartingHand()
        {
            var rc = RunConfig.Current;
            GenTuning.Load();
            System.Predicate<CardDef> any = c => c.Type == CardType.Unit && !c.Unique;
            void Deal(int n, System.Predicate<CardDef> want)
            {
                // 덱에 그 줄의 유닛이 없으면(대마법사 기본 덱에는 전위가 없다) 그 지도자가 쓸 수 있는 카드에서 뽑는다
                bool inDeck = rc.Deck.Count == 0 || rc.Deck.Exists(id => Database.Cards.TryGetValue(id, out var c) && want(c));
                for (int i = 0; i < n; i++) gm.CardSystem.AddToHand(gm.CardSystem.RandomCard(c => want(c) && (inDeck || rc.Leader == null || System.Array.IndexOf(rc.Leader.Pool, c.Id) >= 0)));
            }
            Deal(GenTuning.StartFront, c => any(c) && !Database.Unit(c.Ref).BackRow);
            Deal(GenTuning.StartBack, c => any(c) && Database.Unit(c.Ref).BackRow);
            Deal(GenTuning.StartAny + rc.ExtraStartUnits, any);
            if (rc.BonusStartCard != null && Database.Cards.TryGetValue(rc.BonusStartCard, out var bonus)) gm.CardSystem.AddToHand(gm.CardSystem.WithGrade(bonus));
            var l = rc.Leader;
            if (l != null) gm.AddLog($"<color=#9fd0ff>지도자 {l.Title} {l.Name}: {l.Passive}</color>");
        }

        internal void ApplyCampBonuses()
        {
            var rc = RunConfig.Current;
            // 시작 감시탑 (본진 2칸 이내)
            int towers = 0;
            var tdef = Database.Unit("tower");
            for (int r = 2; r <= 3 && towers < rc.FreeTowers; r++)
            foreach (var p in Shuffle(TilesAround(gm.Map.Portal, r)))
            {
                if (towers >= rc.FreeTowers) break;
                if (GameManager.Manhattan(p, gm.Map.Portal) < 2 || !gm.AbilitySystem.IsFreeTile(p)) continue;
                gm.SpawnUnit(tdef, Team.Player, p);
                towers++;
            }
            gm.ItemSystem.ScatterTorches();   // 버려진 횃불
            gm.ItemSystem.GiveItemCard(ItemDb.Get("i_torch"), "출정 지급");   // 시작 횃불 1개
            // 약초 / 보급 상자
            int herbs = 0, supplies = 0;
            for (int i = 0; i < rc.Herbs; i++)
            {
                var p = RandomRoomTile(0.05f, 0.95f);
                if (!p.HasValue) break;
                gm.Map.Items[p.Value] = ItemType.Herb;
                gm.BoardBuilder.BuildItem(p.Value, ItemType.Herb);
                herbs++;
            }
            for (int i = 0; i < rc.Supplies; i++)
            {
                var p = RandomRoomTile(0.1f, 0.9f);
                if (!p.HasValue) break;
                gm.Map.Items[p.Value] = ItemType.Chest;
                gm.BoardBuilder.BuildItem(p.Value, ItemType.Chest);
                supplies++;
            }
            // 축복의 비석 (중립 NPC 건물)
            int shrines = 0;
            var sdef = Database.Unit("blessing_stone");
            for (int i = 0; i < rc.Shrines; i++)
            {
                var p = RandomRoomTile(0.1f, 0.75f);
                if (!p.HasValue) break;
                gm.SpawnUnit(sdef, Team.Neutral, p.Value);
                shrines++;
            }
            if (towers + herbs + supplies + shrines > 0)
            {
                var parts = new List<string>();
                if (towers > 0) parts.Add($"감시탑 {towers}");
                if (herbs > 0) parts.Add($"약초 {herbs}");
                if (supplies > 0) parts.Add($"보급 상자 {supplies}");
                if (shrines > 0) parts.Add($"축복의 비석 {shrines}");
                gm.AddLog($"<color=#9fe89f>캠프의 지원: {string.Join(" · ", parts)}</color>");
            }
            gm.FogSystem.minimapDirty = true;
        }

        internal IEnumerable<Vector2Int> TilesAround(Vector2Int c, int r)
        {
            for (int dx = -r; dx <= r; dx++)
            for (int dy = -r; dy <= r; dy++)
                yield return c + new Vector2Int(dx, dy);
        }

        internal static List<T> Shuffle<T>(IEnumerable<T> src)
        {
            var l = new List<T>(src);
            for (int i = l.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (l[i], l[j]) = (l[j], l[i]);
            }
            return l;
        }

        /// <summary>본진 방/보스룸을 뺀 방 안의 빈 칸 (본진 거리 비율 minT~maxT).</summary>
        internal Vector2Int? RandomRoomTile(float minT, float maxT)
        {
            var rooms = new List<int>();
            for (int i = 0; i < gm.Map.Rooms.Count; i++)
                if (i != gm.Map.SpawnRoom && !gm.Map.Rooms[i].Overlaps(gm.Map.BossRoom)) rooms.Add(i);
            foreach (int i in Shuffle(rooms))
            {
                var r = gm.Map.Rooms[i];
                for (int k = 0; k < 14; k++)
                {
                    var p = new Vector2Int(Random.Range(r.x, r.xMax), Random.Range(r.y, r.yMax));
                    if (!gm.AbilitySystem.IsFreeTile(p) || gm.BoardBuilder.cells[p.x, p.y] == null) continue;
                    float t = gm.WorldSystem.TierAtPos(p);
                    if (t < minT || t > maxT) continue;
                    return p;
                }
            }
            return null;
        }

        internal readonly List<Wave> waves = new List<Wave>();
        internal int nextWaveTurn, waveCount;
        internal Dictionary<Vector2Int, int> marchField;   // 본진까지 걸음 수 (웨이브 행군용, 적 턴마다 새로)
        internal static Material waveGhostMat, wavePathMat;

        /// <summary>UI: 다가오는(아직 나타나지 않은) 웨이브까지 남은 턴. 없으면 -1.</summary>
        public int WaveEta
        {
            get
            {
                foreach (var w in waves) if (!w.Spawned) return Mathf.Max(0, w.Arrive - gm.Turn);
                return -1;
            }
        }
        public int WaveUnitsAlive
        {
            get
            {
                int n = 0;
                foreach (var u in gm.Units) if (u.WaveId > 0 && !u.Dead) n++;
                return n;
            }
        }
        /// <summary>미니맵 표시용 웨이브 경로/출발점.</summary>
        public IEnumerable<(Vector2Int spawn, List<Vector2Int> path, bool spawned)> WaveRoutes()
        {
            foreach (var w in waves) yield return (w.Spawn, w.Path, w.Spawned);
        }

        internal int WaveWarnTurns => EventTuning.WaveWarnTurns + RunConfig.Current.WaveWarnBonus;

        internal void ClearWaves()
        {
            foreach (var w in waves) DestroyWaveVisuals(w, true);
            waves.Clear();
        }

        internal void DestroyWaveVisuals(Wave w, bool path)
        {
            foreach (var g in w.Ghosts) if (g != null) UnityEngine.Object.Destroy(g);
            w.Ghosts.Clear();
            if (path && w.PathGo != null) { UnityEngine.Object.Destroy(w.PathGo); w.PathGo = null; }
        }

        /// <summary>플레이어 턴 시작: 웨이브 예고 / 출현, 상인 이벤트.</summary>
        internal IEnumerator WorldEventsTurnStart()
        {
            // 행군 중인 웨이브 몬스터는 시야 밖에서도 실루엣이 보인다
            foreach (var u in gm.Units) if (u.WaveId > 0 && !u.Dead) gm.InteractSystem.MarkSilhouette(u);

            foreach (var w in new List<Wave>(waves))
            {
                if (w.Spawned || gm.Turn < w.Arrive || gm.IsOver) continue;
                SpawnWave(w);
                if (gm.FogSystem.Seen(gm.PortalUnit)) yield return new WaitForSeconds(0.3f);
            }
            if (gm.IsOver) yield break;

            if (EventTuning.WavesOn && !gm.TestSceneSetup.EventsBlockedByTest && gm.PortalUnit != null && !gm.PortalUnit.Dead && gm.Turn >= nextWaveTurn - WaveWarnTurns && !WavePending())
                yield return PlanWave(nextWaveTurn);

            if (EventTuning.MerchantOn && !gm.TestSceneSetup.EventsBlockedByTest && merchantState == 0 && gm.Turn >= merchantTurn && !WaveNear(gm.Turn)) yield return MerchantEvent();   // 웨이브와 겹치면 미룸
            gm.WormSystem.WormTurnStart();   // 거대 웜 예고
        }

        internal bool WavePending()
        {
            foreach (var w in waves) if (!w.Spawned) return true;
            return false;
        }

        /// <summary>다음 웨이브를 정해 경로와 실루엣을 보여 준다.</summary>
        internal IEnumerator PlanWave(int arrive)
        {
            var field = gm.Map.DistancesFrom(gm.Map.Portal);
            int maxD = 1;
            foreach (var d in field.Values) if (d > maxD) maxD = d;
            // 첫 웨이브는 가까이서 (본진 쪽으로 금방 닿음), 회차가 오를수록 멀리서 더 많이
            int idxNext = waveCount + 1;
            float k01 = Mathf.Clamp01((idxNext - 1) / (float)Mathf.Max(1, Database.WaveFarAt - 1));
            float want = Mathf.Lerp(Database.WaveNearFrac, Database.WaveFarFrac, k01);
            var opts = new List<Vector2Int>();
            var fallback = new List<Vector2Int>();
            for (int pass = 0; pass < 2 && opts.Count == 0; pass++)   // 먼저 아직 가 보지 않은 곳에서, 없으면 지나온 길이라도 (눈에 안 보이는 곳)
            for (float slack = 0.08f; slack <= 0.5f && opts.Count == 0; slack += 0.08f)
            {
                fallback.Clear();
                foreach (var kv in field)
                {
                    var p = kv.Key;
                    if (kv.Value < Database.WaveMinSteps || gm.Map.BossRoom.Contains(p) || gm.Map.Get(p) == TileType.Spawn || !gm.AbilitySystem.IsFreeTile(p) || (pass == 0 ? gm.FogSystem.IsExplored(p) : gm.FogSystem.IsVisible(p))) continue;
                    if (gm.Map.Links.ContainsKey(p)) continue;
                    float t = kv.Value / (float)maxD;
                    if (Mathf.Abs(t - want) > slack) continue;
                    if (gm.Map.RoomAt(p) >= 0) opts.Add(p);
                    else fallback.Add(p);
                }
                if (opts.Count == 0 && fallback.Count > 0) opts.AddRange(fallback);
            }
            if (opts.Count == 0) { nextWaveTurn += EventTuning.WaveInterval; yield break; }
            // 떠돌이 상인과 같은 방향(같은 선상)은 피한다. 길이 상인 방을 지나가도 다른 곳을 고른다. (안 되면 그냥)
            var spawn = opts[Random.Range(0, opts.Count)];
            var merchants = MerchantSpots();
            if (merchants.Count > 0)
            {
                var apart = opts.FindAll(p => !merchants.Exists(m => SameLine(p, m)));
                bool found = false;
                foreach (var cand in Shuffle(apart.Count > 0 ? apart : opts))
                {
                    if (PathNearMerchant(DescendPath(cand, field), merchants)) continue;
                    spawn = cand;
                    found = true;
                    break;
                }
                if (!found && apart.Count > 0) spawn = apart[Random.Range(0, apart.Count)];
            }

            int idx = ++waveCount;
            arrive = Mathf.Max(arrive, gm.Turn + 1);
            // 상인(도적 습격)과 같은 때 나오지 않게: 습격이 났던/날 턴에서 EventGap 턴 넘게 떨어뜨린다
            int mTurn = merchantState == 0 ? merchantTurn : merchantFiredTurn;
            if (EventTuning.EventGap > 0 && mTurn > 0 && Mathf.Abs(arrive - mTurn) <= EventTuning.EventGap) arrive = mTurn + EventTuning.EventGap + 1;
            var w = new Wave { Index = idx, Spawn = spawn, Arrive = arrive };
            w.Tier = Mathf.Clamp(0.1f + (idx - 1) * 0.13f, 0.1f, 1f);   // 개체 강화: 첫 웨이브는 거의 기본 능력치, 8회차부터 최대
            w.Path = DescendPath(spawn, field);
            int size = Mathf.Min(EventTuning.WaveBaseSize + (idx - 1) * Database.WaveGrowth, EventTuning.WaveMaxSize);
            w.UnitIds.AddRange(WaveRoster(idx, size));
            waves.Add(w);
            nextWaveTurn = w.Arrive + EventTuning.WaveInterval;
            BuildWaveVisuals(w);
            gm.FogSystem.minimapDirty = true;

            int eta = w.Arrive - gm.Turn;
            string fromFloor = gm.Map.MultiFloor ? $" [{gm.Map.FloorName(gm.Map.FloorOf(spawn))}에서]" : "";
            gm.WorldSystem.ShowAlert($"⚠  몬스터 웨이브 #{idx}{fromFloor}", $"{eta}턴 뒤 몬스터 {size}마리가 몰려와 붉은 길을 따라 한 무리로 야영지까지 행군합니다!");
            gm.AddLog($"<color=#ff7a5a>몬스터 웨이브 #{idx} 예고{fromFloor}: {eta}턴 뒤 {size}마리 (야영지까지 {w.Path.Count}칸). 무리는 싸움이 붙기 전까지 함께 움직입니다.</color>");
            AudioManager.Sfx(Sounds.Curse, 0.7f);
            yield return gm.DayNightSystem.CinematicLook(spawn, 2, 1.3f, Mathf.Max(BoardBuilder.MinOrtho, 4.5f), false);
        }

        // 약한 것부터 강한 것 순서. 회차가 오르면 뒤쪽이 풀리고 앞쪽은 빠진다
        internal static readonly string[] WaveMobs = { "ghoul", "bat", "slime", "zombie", "skeleton", "skel_archer", "wraith", "skel_mage" };
        internal static readonly string[] WaveCaptains = { "vampire", "bone_knight", "plague_lord", "ghoul_matron" };
        internal static readonly string[] WaveWarlords = { "orc_warlord", "wraith_lord" };

        /// <summary>
        /// 웨이브 구성 ("id" 또는 "id@등급", 맨 앞이 우두머리). 초반은 약한 한두 종류, 갈수록 종류 · 등급 · 우두머리가 는다.
        /// 1: 1종 · 2: 2종 · 3: 3종 + 고급 우두머리 · 4~5: 대장 · 6 이상: 군주 + 대장, 6종.
        /// </summary>
        internal static List<string> WaveRoster(int idx, int size)
        {
            var pool = new List<string>();
            for (int i = Mathf.Clamp(idx - 3, 0, 2); i < Mathf.Min(idx + 2, WaveMobs.Length); i++) pool.Add(WaveMobs[i]);
            while (pool.Count > Mathf.Max(1, idx)) pool.RemoveAt(Random.Range(0, pool.Count));   // 이번 회차의 종류 수

            var list = new List<string>();
            float eliteP = Mathf.Clamp((idx - 2) * 0.12f, 0f, 0.7f);
            for (int i = 0; i < size; i++)
            {
                string id = i < pool.Count ? pool[i] : pool[Random.Range(0, pool.Count)];   // 고른 종류는 하나씩은 꼭 나온다
                int g = Random.value >= eliteP ? 0 : idx >= 8 && Random.value < 0.2f ? 3 : idx >= 6 && Random.value < 0.4f ? 2 : 1;
                list.Add(g > 0 ? id + "@" + g : id);
            }
            if (idx == 3) list[0] = pool[pool.Count - 1] + "@1";
            else if (idx >= 6) list[0] = WaveWarlords[Random.Range(0, WaveWarlords.Length)];
            else if (idx >= 4) list[0] = WaveCaptains[Random.Range(0, WaveCaptains.Length)];
            if (idx >= 6 && size > 1) list[1] = WaveCaptains[Random.Range(0, WaveCaptains.Length)];
            return list;
        }

        /// <summary>거리장(field)을 따라 내려가는 길 (출발 → 본진 옆).</summary>
        internal List<Vector2Int> DescendPath(Vector2Int from, Dictionary<Vector2Int, int> field)
        {
            var path = new List<Vector2Int> { from };
            var cur = from;
            Vector2Int lastDir = Vector2Int.zero;
            for (int guard = 0; guard < 2000; guard++)
            {
                if (!field.TryGetValue(cur, out int d) || d <= 1) break;
                Vector2Int best = cur;
                foreach (var dir in BoardBuilder.Dirs)
                {
                    var n = cur + dir;
                    if (!field.TryGetValue(n, out int nd) || nd != d - 1) continue;
                    if (best == cur || dir == lastDir) best = n;   // 가능하면 곧게
                }
                if (best == cur && gm.Map.TryLink(cur, out var ln) && field.TryGetValue(ln, out int lnd) && lnd == d - 1) best = ln;   // 계단 / 문양
                if (best == cur) break;
                lastDir = best - cur;
                cur = best;
                path.Add(cur);
            }
            return path;
        }

        internal void BuildWaveVisuals(Wave w)
        {
            if (waveGhostMat == null) waveGhostMat = Gfx.TransparentMat(new Color(1f, 0.2f, 0.15f, 0.5f));
            if (wavePathMat == null) wavePathMat = Gfx.TransparentMat(new Color(1f, 0.25f, 0.15f, 0.6f));
            if (w.PathGo == null) w.PathGo = BuildPathMesh(w.Path);
            if (w.Spawned) return;

            // 출발 지점 표시 + 몬스터 실루엣 (안개 속에서도 보임)
            var marker = new GameObject("WaveSpawn");
            marker.transform.SetParent(gm.root, false);
            marker.transform.position = GameManager.GridToWorld(w.Spawn);
            var ring = Gfx.Prim(PrimitiveType.Cylinder, marker.transform, new Vector3(0, 0.04f, 0), new Vector3(2.2f, 0.01f, 2.2f), Color.white, false, 0f, "Ring");
            ring.GetComponent<Renderer>().sharedMaterial = wavePathMat;
            ring.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Gfx.PointLight(marker.transform, new Vector3(0, 1.2f, 0), new Color(1f, 0.3f, 0.2f), 4f, 2.2f);
            w.Ghosts.Add(marker);

            SpawnWaveUnits(w);   // 몬스터는 예고 때 미리 나와 대기 (진군은 출현 턴부터). 아군이 가면 볼 수 있다
        }

        /// <summary>웨이브 몬스터를 출발 지점에 실제로 만든다 (대기 상태: 출현 턴 전에는 움직이지 않음). 만든 수를 돌려준다.</summary>
        int SpawnWaveUnits(Wave w)
        {
            foreach (var o in gm.Units) if (o.WaveId == w.Index && !o.Dead) return 0;
            var spots = WaveSpots(w.Spawn, w.UnitIds.Count, false);
            int made = 0;
            for (int i = 0; i < w.UnitIds.Count && i < spots.Count; i++)
            {
                var (id, grade) = TacticsSystem.ParseMonster(w.UnitIds[i]);
                var def = Database.Unit(id);
                if (def == null) continue;
                var m = gm.SpawnUnit(def, Team.Enemy, spots[i]);
                gm.TacticsSystem.SetupMonster(m, grade);
                m.WaveId = w.Index;
                m.Tier = w.Tier;
                gm.WorldSystem.ApplyDistanceScaling(m);
                gm.InteractSystem.MarkSilhouette(m);
                made++;
            }
            return made;
        }

        /// <summary>출현 턴 전까지 대기 중인 웨이브인가.</summary>
        internal bool WaveDormant(int id) => waves.Exists(x => x.Index == id && !x.Spawned);

        /// <summary>몬스터 실루엣: 실제 유닛 외형(대기 동작 포함)을 반투명 붉은 색으로.</summary>
        internal GameObject MakeGhost(UnitDef def, Vector2Int p, Vector3 face)
        {
            if (def == null) return null;
            var u = new GameObject("WaveGhost").AddComponent<Unit>();
            u.Init(def, Team.Enemy, p, gm.root);
            u.enabled = false;   // 게임 로직/색 갱신 없음 (모델 애니메이터는 계속 대기 동작)
            var disc = u.transform.Find("TeamDisc");
            if (disc != null) UnityEngine.Object.Destroy(disc.gameObject);
            foreach (var c in u.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.Destroy(c);
            foreach (var l in u.GetComponentsInChildren<Light>(true)) l.enabled = false;
            u.FaceTowards(face);
            InteractSystem.SetSilhouetteMat(u.gameObject, waveGhostMat);
            return u.gameObject;
        }

        /// <summary>출발 지점 주변의 빈 칸들.</summary>
        internal List<Vector2Int> WaveSpots(Vector2Int c, int n, bool ignoreUnits)
        {
            var list = new List<Vector2Int>();
            for (int r = 0; r <= 4 && list.Count < n; r++)
            foreach (var q in TilesAround(c, r))
            {
                if (list.Count >= n) break;
                if (GameManager.Chebyshev(q, c) != r || list.Contains(q) || !gm.Map.IsGround(q)) continue;
                if (!ignoreUnits && !gm.AbilitySystem.IsFreeTile(q)) continue;
                if (ignoreUnits && (gm.Map.Traps.ContainsKey(q) || gm.Map.Items.ContainsKey(q))) continue;
                list.Add(q);
            }
            return list;
        }

        /// <summary>바닥 위 경로 표시 (칸마다 작은 붉은 마름모, 본진 쪽으로 갈수록 진하게).</summary>
        internal GameObject BuildPathMesh(List<Vector2Int> path)
        {
            var verts = new List<Vector3>();
            var cols = new List<Color>();
            var tris = new List<int>();
            for (int i = 0; i < path.Count; i++)
            {
                var o = BoardBuilder.CellCenter(path[i]);
                float y = GameManager.FloorY + BoardBuilder.OverlayLift + 0.03f;
                Vector2Int dir = i + 1 < path.Count ? path[i + 1] - path[i] : (i > 0 ? path[i] - path[i - 1] : Vector2Int.right);
                if (Mathf.Abs(dir.x) + Mathf.Abs(dir.y) != 1) dir = i > 0 && GameManager.Manhattan(path[i], path[i - 1]) == 1 ? path[i] - path[i - 1] : Vector2Int.right;   // 계단을 건너는 칸
                var f = new Vector3(dir.x, 0f, -dir.y).normalized;
                var side = new Vector3(f.z, 0f, -f.x);
                float a = Mathf.Lerp(0.45f, 0.85f, i / (float)Mathf.Max(1, path.Count - 1));
                var col = new Color(1f, 0.22f, 0.12f, a);
                // 화살촉 모양 (앞 0.28, 뒤 -0.18, 옆 0.22)
                int b = verts.Count;
                verts.Add(new Vector3(o.x, y, o.z) + f * 0.3f);
                verts.Add(new Vector3(o.x, y, o.z) - f * 0.16f + side * 0.24f);
                verts.Add(new Vector3(o.x, y, o.z) - f * 0.04f);
                verts.Add(new Vector3(o.x, y, o.z) - f * 0.16f - side * 0.24f);
                for (int k = 0; k < 4; k++) cols.Add(col);
                tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
                tris.Add(b); tris.Add(b + 2); tris.Add(b + 3);
                tris.Add(b); tris.Add(b + 2); tris.Add(b + 1);   // 양면
                tris.Add(b); tris.Add(b + 3); tris.Add(b + 2);
            }
            var mesh = new Mesh { name = "WavePath" };
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            var go = new GameObject("WavePath");
            go.transform.SetParent(gm.root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = Gfx.TransparentMat(Color.white);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        /// <summary>실루엣 깜빡임.</summary>
        internal void UpdateWaveVisuals()
        {
            if (waves.Count == 0 || waveGhostMat == null) return;
            float pulse = 0.38f + 0.14f * Mathf.Sin(Time.time * 3.5f);
            waveGhostMat.color = new Color(1f, 0.2f, 0.15f, pulse);
            wavePathMat.color = new Color(1f, 0.25f, 0.15f, 0.35f + 0.2f * Mathf.Sin(Time.time * 2.5f));
        }

        internal void SpawnWave(Wave w)
        {
            w.Spawned = true;
            DestroyWaveVisuals(w, false);
            SpawnWaveUnits(w);   // 예고 때 이미 만들어 뒀으면 아무것도 안 함
            int made = 0;
            foreach (var m in gm.Units)
                if (m.WaveId == w.Index && !m.Dead) { m.Aggro = true; made++; if (gm.FogSystem.Seen(m)) gm.StartCoroutine(gm.AbilitySystem.PopIn(m)); }
            if (made == 0) { waves.Remove(w); DestroyWaveVisuals(w, true); return; }
            gm.BoardBuilder.Shake(0.3f);
            AudioManager.Sfx(Sounds.WallBreak, 0.6f);
            gm.WorldSystem.ShowAlert($"!!  웨이브 #{w.Index} 출현  !!", $"몬스터 {made}마리가 야영지로 행군을 시작했습니다!");
            gm.AddLog($"<color=#ff7a5a>웨이브 #{w.Index}: 몬스터 {made}마리가 야영지로 행군합니다!</color>");
        }

        /// <summary>웨이브 몬스터가 쓰러짐: 그 웨이브가 전멸했으면 보상.</summary>
        internal void OnWaveUnitKilled(Unit u)
        {
            foreach (var o in gm.Units) if (o.WaveId == u.WaveId && !o.Dead && o != u) return;
            var w = waves.Find(x => x.Index == u.WaveId);
            if (w != null) { DestroyWaveVisuals(w, true); waves.Remove(w); }
            int gold = 2 + u.WaveId;
            gm.Gold += gold;
            GainRes(gm.PortalUnit, 3, 3, 1);
            gm.WorldSystem.ShowAlert($"웨이브 #{u.WaveId} 격퇴!", $"+{gold} 골드 · 목재 3 · 석재 3 · 마정석 1");
            gm.AddLog($"<color=#ffb855>웨이브 #{u.WaveId} 격퇴! +{gold} 골드</color>");
            AudioManager.Sfx(Sounds.ChestOpen, 0.9f);
            gm.FogSystem.minimapDirty = true;
        }

        // ── 행군 / 사냥 이동 ──────────────────────────────
        /// <summary>적 턴 시작: 웨이브 행군용 거리장 갱신 (벽이 부서졌을 수 있음).</summary>
        internal void RefreshEventFields()
        {
            marchField = null;
            foreach (var u in gm.Units)
                if (u.WaveId > 0 && !u.Dead) { marchField = BuildMarchField(); break; }
            foreach (var w in waves) WaveSearchTurn(w);
        }

        /// <summary>웨이브/도적단이 따라가는 거리장 (없으면 일반 AI).</summary>
        internal Dictionary<Vector2Int, int> EventField(Unit e)
        {
            if (e.HuntTarget != null && !e.HuntTarget.Dead && huntField != null) return huntField;
            if (e.WaveId > 0) return WaveFoeField(e) ?? WaveSearchField(e) ?? marchField;
            return null;
        }

        internal bool HostileUnitNear(Unit e, int r)
        {
            foreach (var u in gm.Units)
                if (!u.Dead && !u.IsBuilding && CombatSystem.Hostile(u.Team, e.Team) && !TacticsSystem.HiddenFromFoes(u) && GameManager.Manhattan(u.Pos, e.Pos) <= r) return true;
            return false;
        }

        /// <summary>
        /// 행군 이동: 가까이(3칸, 도적단은 2칸) 적대 유닛이 있으면 null(평소처럼 싸움),
        /// 아니면 거리장을 따라 이번 AP로 갈 수 있는 가장 가까운 칸으로.
        /// </summary>
        internal List<Vector2Int> EventMovePath(Unit e, out Dictionary<Vector2Int, int> field)
        {
            field = EventField(e);
            if (field == null) return null;
            var foes = WaveFoes(e);
            if (foes != null && field != marchField ? foes.Exists(f => GameManager.Manhattan(f.Pos, e.Pos) <= 3) : !WaveHunting(e) && HostileUnitNear(e, e.HuntTarget != null ? 2 : 3)) { field = null; return null; }
            var f0 = field;
            var safe = EventMovePathCore(e, f0, true, out int safeF);
            if (e.Flying || gm.Map.Traps.Count == 0) return safe;
            // 함정을 밟고 가는 길: 함정 값(MarchTrapPenalty)을 쳐도 더 가까워질 때만
            var risky = EventMovePathCore(e, f0, false, out int riskyF);
            return riskyF < safeF && risky.Count > 0 ? risky : safe;
        }

        /// <summary>행군하는 웨이브에서 앞장선 몬스터가 맨 뒤보다 앞설 수 있는 최대 칸 수.</summary>
        public const int WaveSpread = 3;

        internal List<Vector2Int> EventMovePathCore(Unit e, Dictionary<Vector2Int, int> field, bool avoidTraps, out int bestF)
        {
            int here = field.TryGetValue(e.Pos, out int h) ? h : int.MaxValue;
            var dist = new Dictionary<Vector2Int, int>();
            var parent = new Dictionary<Vector2Int, Vector2Int>();
            gm.EnemyAI.ComputeReach(e, Mathf.Max(1, e.Ap), dist, parent, avoidTraps);
            Vector2Int best = e.Pos;
            int bestC = 0;
            bestF = here;
            // 행군 중인 웨이브: 주사위는 각자 굴려도 맨 뒤 무리보다 WaveSpread칸 넘게 앞서 가지 않는다 (싸움이 붙으면 풀림)
            int floorF = int.MinValue;
            if (e.WaveId > 0 && field == marchField && waves.Find(x => x.Index == e.WaveId) is Wave mw && !mw.Engaged)
            {
                int rear = int.MinValue;
                foreach (var m in gm.Units)
                    if (m.WaveId == e.WaveId && !m.Dead && field.TryGetValue(m.Pos, out int mf)) rear = Mathf.Max(rear, mf);
                if (rear != int.MinValue) floorF = rear - WaveSpread;
            }
            foreach (var kv in dist)
            {
                if (kv.Key == e.Pos || gm.UnitAtLayer(kv.Key, e.Flying) != null) continue;
                if (!field.TryGetValue(kv.Key, out int f)) continue;
                if (f < floorF) continue;
                if (!avoidTraps)
                    for (var c = kv.Key; c != e.Pos && parent.TryGetValue(c, out var pr); c = pr)
                        if (KnownTrapFor(e, c)) f += MarchTrapPenalty;
                if (f < bestF || (f == bestF && best != e.Pos && kv.Value < bestC)) { best = kv.Key; bestF = f; bestC = kv.Value; }
            }
            if (best == e.Pos) return new List<Vector2Int>();
            return EnemyAI.BuildPath(best, parent, e.Pos);
        }

        // ── 웨이브 무리 행군 ──────────────────────────────
        /// <summary>이 웨이브가 아직 한 덩어리로 행군 중인가 (싸움이 붙으면 각자 싸운다).</summary>
        internal bool WaveMarching(int id)
        {
            var w = waves.Find(x => x.Index == id);
            if (w == null || !w.Spawned || w.Engaged) return false;
            foreach (var m in gm.Units)
            {
                if (m.WaveId != id || m.Dead) continue;
                bool nearPortal = gm.PortalUnit != null && !gm.PortalUnit.Dead && gm.Map.FloorDist(m.Pos, gm.PortalUnit.Pos) <= Database.WaveEngageRange + 1;
                if (nearPortal || HostileUnitNear(m, Database.WaveEngageRange) || BlockedByHostileBuilding(m))
                {
                    EngageWave(id, m);
                    return false;
                }
            }
            return true;
        }

        internal bool BlockedByHostileBuilding(Unit m)
        {
            foreach (var d in BoardBuilder.Dirs)
            {
                var o = gm.UnitAtLayer(m.Pos + d, false);
                if (o != null && o.IsBuilding && CombatSystem.Hostile(o.Team, m.Team)) return true;
            }
            return false;
        }

        internal const float WaveFoeBonus = 50f;   // 표적을 때리는 공격의 점수 덤: 다른 어떤 공격보다 앞선다

        /// <summary>웨이브가 아군 유닛에게 맞음: 때린 유닛과 그 파티(같은 번호 부대 + 4칸 안의 아군 유닛)를 무리 전체의 표적으로.</summary>
        internal void ProvokeWave(Unit hit, Unit by)
        {
            if (by == null || !by.IsPlayer || by.IsBuilding) return;
            var w = waves.Find(x => x.Index == hit.WaveId);
            if (w == null) return;
            EngageWave(w.Index, hit);
            bool fresh = w.Foes.Count == 0;
            w.LastSeen = by.Pos;   // 안 보이는 곳에서 맞아도 날아온 쪽을 뒤진다
            w.SearchLeft = Database.WaveSearchTurns;
            foreach (var u in gm.Units)
            {
                if (u.Dead || !u.IsPlayer || u.IsBuilding || w.Foes.Contains(u.Uid)) continue;
                bool party = u == by || (by.Hotkey > 0 && u.Hotkey == by.Hotkey) || (gm.Map.FloorOf(u.Pos) == gm.Map.FloorOf(by.Pos) && GameManager.Chebyshev(u.Pos, by.Pos) <= 4);
                if (party) w.Foes.Add(u.Uid);
            }
            if (fresh) gm.AddLog($"<color=#ff9a7a>웨이브 #{w.Index}이(가) 야영지 대신 {by.Def.Name}의 파티를 노립니다!</color>");
        }

        /// <summary>
        /// 무리가 주위를 둘러본다 (한 마리가 보면 모두 안다). 표적이 보이면 위치를 기억하고,
        /// 표적이 안 보이는데 다른 아군 유닛이 보이거나, 표적 없이 3칸 안에 아군 유닛이 있으면 그 유닛이 표적이 된다.
        /// </summary>
        internal void WaveLook(Wave w)
        {
            if (w == null || !w.Engaged) return;
            w.Seen.Clear();
            w.Foes.RemoveAll(id => !gm.Units.Exists(u => u.Uid == id && !u.Dead));
            var members = gm.Units.FindAll(m => m.WaveId == w.Index && !m.Dead);
            bool idle = w.Foes.Count == 0;
            var others = new List<Unit>();
            foreach (var u in gm.Units)
            {
                if (u.Dead || !u.IsPlayer || u.IsBuilding || TacticsSystem.HiddenFromFoes(u)) continue;
                if (!members.Exists(m => gm.Map.FloorOf(m.Pos) == gm.Map.FloorOf(u.Pos) && GameManager.RangeDist(m.Pos, u.Pos) <= (idle ? Database.WaveEngageRange : gm.FogSystem.SightOf(m)) && gm.FogSystem.LineOfSight(m.Pos, u.Pos))) continue;
                (w.Foes.Contains(u.Uid) ? w.Seen : others).Add(u);
            }
            if (w.Seen.Count == 0 && others.Count > 0)
            {
                foreach (var u in others) w.Foes.Add(u.Uid);
                w.Seen.AddRange(others);
                if (!idle)
                {
                    if (gm.FogSystem.Seen(others[0])) gm.AddPopup(others[0], "발각!", new Color(1f, 0.45f, 0.3f));
                    gm.AddLog($"<color=#ff9a7a>웨이브 #{w.Index}이(가) 수색 중에 {others[0].Def.Name}을(를) 찾아냈습니다!</color>");
                }
            }
            if (w.Seen.Count == 0) return;
            w.LastSeen = w.Seen[0].Pos;
            w.SearchLeft = Database.WaveSearchTurns;
        }

        /// <summary>적 턴 시작: 표적을 놓쳤으면 마지막으로 본 곳 근처를 나눠서 뒤지고, 다 뒤졌으면 포기하고 본진으로.</summary>
        internal void WaveSearchTurn(Wave w)
        {
            w.SearchSpots.Clear();
            WaveLook(w);
            if (w.Foes.Count == 0 || w.Seen.Count > 0) return;
            if (w.SearchLeft-- <= 0)
            {
                w.Foes.Clear();
                gm.AddLog($"<color=#ff9a7a>웨이브 #{w.Index}이(가) 수색을 포기하고 다시 야영지로 향합니다.</color>");
                return;
            }
            if (w.SearchLeft == Database.WaveSearchTurns - 1) gm.AddLog($"<color=#ff9a7a>웨이브 #{w.Index}이(가) 표적을 놓쳤습니다 — 근처를 수색합니다.</color>");
            // 한 마리는 마지막으로 본 칸, 나머지는 거기서 걸어서 6칸 안의 서로 다른 칸으로
            var spots = new List<Vector2Int>();
            foreach (var kv in gm.Map.DistancesFrom(w.LastSeen)) if (kv.Value > 0 && kv.Value <= 6) spots.Add(kv.Key);
            spots = Shuffle(spots);
            int i = -1;
            foreach (var m in gm.Units)
            {
                if (m.WaveId != w.Index || m.Dead) continue;
                w.SearchSpots[m.Uid] = i < 0 || spots.Count == 0 ? w.LastSeen : spots[i % spots.Count];
                i++;
                if (gm.FogSystem.Seen(m)) gm.AddPopup(m, "?", Color.yellow);
            }
        }

        /// <summary>표적을 쫓거나 찾는 중인가.</summary>
        internal bool WaveHunting(Unit e) => e.WaveId > 0 && waves.Exists(w => w.Index == e.WaveId && w.Foes.Count > 0);

        /// <summary>표적이 안 보일 때: 이번 턴에 뒤질 칸까지의 거리장.</summary>
        internal Dictionary<Vector2Int, int> WaveSearchField(Unit e)
        {
            var w = waves.Find(x => x.Index == e.WaveId);
            if (w == null || w.Foes.Count == 0 || WaveFoes(e) != null) return null;
            var field = gm.Map.DistancesFrom(w.SearchSpots.TryGetValue(e.Uid, out var p) ? p : w.LastSeen);
            return field.ContainsKey(e.Pos) ? field : null;
        }

        /// <summary>이 웨이브 몬스터가 본진보다 먼저 노리는 유닛들 (살아 있고 지금 보이는 것만). 없으면 null.</summary>
        internal List<Unit> WaveFoes(Unit e)
        {
            if (e == null || e.WaveId <= 0) return null;
            var w = waves.Find(x => x.Index == e.WaveId);
            if (w == null || w.Seen.Count == 0) return null;
            var list = w.Seen.FindAll(u => u != null && !u.Dead && CombatSystem.Hostile(u.Team, e.Team) && !TacticsSystem.HiddenFromFoes(u));
            return list.Count > 0 ? list : null;
        }

        /// <summary>가장 가까운 표적까지의 거리장. 걸어서 갈 수 있는 표적이 없으면 null (본진으로 행군).</summary>
        internal Dictionary<Vector2Int, int> WaveFoeField(Unit e)
        {
            var foes = WaveFoes(e);
            if (foes == null) return null;
            foes.Sort((a, b) => gm.Map.FloorDist(e.Pos, a.Pos).CompareTo(gm.Map.FloorDist(e.Pos, b.Pos)));
            foreach (var f in foes)
            {
                var field = gm.Map.DistancesFrom(f.Pos);
                if (field.ContainsKey(e.Pos)) return field;
            }
            return null;
        }

        /// <summary>웨이브에 싸움이 붙음: 이제 무리가 흩어져 각자 싸운다.</summary>
        internal void EngageWave(int id, Unit at = null)
        {
            var w = waves.Find(x => x.Index == id);
            if (w == null || w.Engaged) return;
            w.Engaged = true;
            if (at != null && gm.FogSystem.Seen(at)) gm.AddPopup(at, "돌격!", new Color(1f, 0.45f, 0.3f));
            gm.AddLog($"<color=#ff9a7a>웨이브 #{id}와(과) 교전 시작 — 무리가 흩어져 싸웁니다.</color>");
            if (at != null) gm.FloorSystem.NoteBattleAt(at.Pos);
        }

        /// <summary>
        /// 웨이브 무리의 한 턴: 우두머리가 주사위를 굴려 나온 만큼 무리 전체가 함께 본진 쪽으로 움직인다.
        /// 나머지는 우두머리 바로 뒤를 따라 붙는다 (서로를 지나갈 수 있고, 다른 유닛이 있는 칸에는 서지 않음).
        /// </summary>
        internal IEnumerator WaveMarch(int id)
        {
            var members = gm.Units.FindAll(u => u.WaveId == id && !u.Dead);
            if (members.Count == 0) yield break;
            if (marchField == null) marchField = BuildMarchField();
            var field = marchField;
            var leader = members.Find(m => !m.StunnedThisTurn);   // 맨 앞 = 우두머리 (WaveRoster)
            if (leader == null) yield break;
            yield return gm.RollDiceMany(new List<Unit> { leader });
            if (leader.Dead || gm.IsOver) yield break;
            int steps = Mathf.Max(1, leader.Ap);

            var reserved = new HashSet<Vector2Int>();
            var plans = new List<(Unit u, List<Vector2Int> path)>();
            // 1) 우두머리: 거리장을 따라 이번 AP로 갈 수 있는 가장 본진에 가까운 칸
            var lpath = MarchPlan(leader, steps, field, reserved, null);
            if (lpath.Count == 0)
            {
                var ob = MarchObstacle(leader, field);
                var basic = gm.InputController.BasicOf(leader);
                if (basic != null && basic.MinRange > 0) basic = OrderSystem.MeleeFallback(leader, basic);   // 방해물은 바로 옆: 원거리 유닛은 단검으로
                if (ob != null && basic != null && leader.Ap >= basic.ApCost) yield return gm.AbilitySystem.Cast(basic, leader, leader.Team, ob.Pos, ob);
                foreach (var m in members) if (!m.Dead) { m.Ap = 0; gm.ActionSystem.EnemyPostStance(m); }
                yield break;
            }
            var lead = lpath[lpath.Count - 1];
            reserved.Add(lead);
            plans.Add((leader, lpath));

            // 2) 나머지: 본진에 가까운 순으로, 우두머리 도착 칸 바로 뒤쪽에
            var rest = members.FindAll(m => m != leader && !m.StunnedThisTurn);
            rest.Sort((a, b) => (field.TryGetValue(a.Pos, out int fa) ? fa : 9999).CompareTo(field.TryGetValue(b.Pos, out int fb) ? fb : 9999));
            foreach (var m in rest)
            {
                var path = MarchPlan(m, steps + 1, field, reserved, lead);
                var end = path.Count > 0 ? path[path.Count - 1] : m.Pos;
                reserved.Add(end);
                if (path.Count > 0) plans.Add((m, path));
            }

            // 3) 다 함께 움직인다
            int running = 0;
            foreach (var (u, path) in plans)
            {
                u.Ap = Mathf.Max(0, u.Ap - path.Count);
                running++;
                gm.StartCoroutine(RunAndCount(gm.MoveAlong(u, path), () => running--));
            }
            float guard = 0f;
            while (running > 0 && guard < 12f) { guard += Time.deltaTime; yield return null; }
            foreach (var m in members) if (m != null && !m.Dead) { m.Ap = 0; gm.ActionSystem.EnemyPostStance(m); }
            foreach (var m in members) if (m != null && !m.Dead && m.WaveId > 0) gm.InteractSystem.MarkSilhouette(m);
        }

        internal IEnumerator RunAndCount(IEnumerator body, System.Action done)
        {
            yield return body;
            done();
        }

        /// <summary>행군 경로. anchor가 없으면 거리장을 따라 가장 멀리, 있으면 anchor 바로 뒤쪽(본진에서 더 먼 쪽) 가까이.</summary>
        /// <summary>함정 한 칸을 밟는 것 = 이만큼 더 돌아가는 것으로 친다. 이보다 많이 돌아가야 하면 그냥 밟고 직진.</summary>
        internal const int MarchTrapPenalty = 6;

        /// <summary>적이 아는 함정인가 (아군이 깐 덫은 모른다).</summary>
        internal bool KnownTrapFor(Unit u, Vector2Int p) => !u.Flying && gm.Map.Traps.ContainsKey(p) && !gm.InteractSystem.playerTraps.Contains(p);

        /// <summary>
        /// 본진까지의 행군 거리장. 함정 칸은 MarchTrapPenalty만큼 먼 길로 친다:
        /// 돌아갈 길이 짧으면 돌아가고, 너무 멀거나 길이 하나뿐이면 함정을 밟고 지나간다.
        /// </summary>
        internal Dictionary<Vector2Int, int> BuildMarchField()
        {
            var d = new Dictionary<Vector2Int, int> { [gm.Map.Portal] = 0 };
            var closed = new HashSet<Vector2Int>();
            var heap = new MinHeap();
            heap.Push(gm.Map.Portal, 0);
            while (heap.Count > 0)
            {
                var c = heap.Pop();
                if (!closed.Add(c)) continue;
                // 본진 쪽으로 걸을 때 c에 들어서는 비용 (c가 함정이면 비쌈)
                int step = 1 + (c != gm.Map.Portal && gm.Map.Traps.ContainsKey(c) && !gm.InteractSystem.playerTraps.Contains(c) ? MarchTrapPenalty : 0);
                for (int k = 0; k < 5; k++)
                {
                    Vector2Int n;
                    if (k < 4) n = c + BoardBuilder.Dirs[k];
                    else if (!gm.Map.TryLink(c, out n)) break;
                    if (!gm.Map.IsGround(n) || closed.Contains(n)) continue;
                    int nd = d[c] + step;
                    if (d.TryGetValue(n, out int old) && old <= nd) continue;
                    d[n] = nd;
                    heap.Push(n, nd);
                }
            }
            return d;
        }

        /// <summary>함정을 피하는 길과 밟고 가는 길을 둘 다 짜 보고, 함정 값을 쳐도 더 나은 쪽.</summary>
        internal List<Vector2Int> MarchPlan(Unit u, int steps, Dictionary<Vector2Int, int> field, HashSet<Vector2Int> reserved, Vector2Int? anchor)
        {
            var safe = MarchPlanCore(u, steps, field, reserved, anchor, true, out float safeScore);
            if (u.Flying || gm.Map.Traps.Count == 0) return safe;
            var risky = MarchPlanCore(u, steps, field, reserved, anchor, false, out float riskyScore);
            if (riskyScore < safeScore - 0.001f && risky.Count > 0)
            {
                if (gm.FogSystem.Seen(u) && risky.Exists(p => KnownTrapFor(u, p))) gm.AddPopup(u, "함정 무시!", new Color(1f, 0.6f, 0.3f));
                return risky;
            }
            return safe;
        }

        internal List<Vector2Int> MarchPlanCore(Unit u, int steps, Dictionary<Vector2Int, int> field, HashSet<Vector2Int> reserved, Vector2Int? anchor, bool avoidTraps, out float bestScore)
        {
            var dist = new Dictionary<Vector2Int, int>();
            var parent = new Dictionary<Vector2Int, Vector2Int>();
            gm.EnemyAI.ghostAllies = true;   // 같은 무리끼리는 서로 지나간다
            gm.EnemyAI.ComputeReach(u, steps, dist, parent, avoidTraps);
            gm.EnemyAI.ghostAllies = false;
            int TrapsTo(Vector2Int p)
            {
                int n = 0;
                for (var c = p; c != u.Pos && parent.TryGetValue(c, out var pr); c = pr) if (KnownTrapFor(u, c)) n++;
                return n;
            }
            int here = field.TryGetValue(u.Pos, out int h) ? h : 9999;
            int anchorF = anchor.HasValue && field.TryGetValue(anchor.Value, out int af) ? af : 0;
            Vector2Int best = u.Pos;
            float bestS = anchor.HasValue ? Score(u.Pos, 0) : here;
            float Score(Vector2Int p, int cost)
            {
                int f = field.TryGetValue(p, out int v) ? v : 9999;
                if (!anchor.HasValue) return f + cost * 0.01f;
                int gap = gm.Map.FloorDist(p, anchor.Value);
                return gap * 10f + (f < anchorF ? 25f : 0f) + cost * 0.1f;   // 우두머리보다 앞서지 않게
            }
            foreach (var kv in dist)
            {
                var p = kv.Key;
                if (p == u.Pos || reserved.Contains(p)) continue;
                var o = gm.UnitAtLayer(p, u.Flying);
                if (o != null && o != u) continue;
                if (!field.ContainsKey(p) && !u.Flying) continue;
                float sc = Score(p, kv.Value);
                if (!avoidTraps) sc += TrapsTo(p) * MarchTrapPenalty * (anchor.HasValue ? 10f : 1f);   // 거리장과 같은 잣대로 함정 값
                if (sc < bestS - 0.001f) { bestS = sc; best = p; }
            }
            bestScore = bestS;
            if (best == u.Pos) return new List<Vector2Int>();
            return EnemyAI.BuildPath(best, parent, u.Pos);
        }

        /// <summary>행군 길을 막는 옆 칸의 방해물.</summary>
        internal Unit MarchObstacle(Unit e, Dictionary<Vector2Int, int> field)
        {
            int here = field.TryGetValue(e.Pos, out int h) ? h : int.MaxValue;
            Unit best = null;
            int bestF = here;
            foreach (var d in BoardBuilder.Dirs)
            {
                var q = e.Pos + d;
                var o = gm.UnitAtLayer(q, false);
                if (o == null || !(o.IsObstacle || (o.IsBuilding && CombatSystem.Hostile(o.Team, e.Team)))) continue;
                if (!field.TryGetValue(q, out int f) || f >= bestF) continue;
                best = o;
                bestF = f;
            }
            return best;
        }

        // ── 떠돌이 상인 습격 ──────────────────────────────
        internal int merchantTurn, merchantState;          // 0 = 아직, 1 = 습격 중, 2 = 끝남
        internal Unit eventMerchant;
        internal RectInt? merchantRoom;                    // 습격 중에는 상인이 있는 방이 보인다
        internal bool merchantDiscount;
        internal Dictionary<Vector2Int, int> huntField;    // 상인까지 걸음 수 (도적단 이동용)

        public Unit EventMerchant => eventMerchant != null && !eventMerchant.Dead ? eventMerchant : null;
        public bool MerchantUnderAttack => merchantState == 1 && EventMerchant != null;

        internal int MerchantPrice(CardDef c) => Mathf.Max(1, c.Cost + Database.MerchantMarkup - (merchantDiscount ? 1 : 0));

        /// <summary>아군 무리에서 볼 때 이 지점이 본진 쪽(뒤쪽)인가. 떠돌이 상인은 앞쪽(본진 반대편)에만 나타난다.</summary>
        internal bool TowardBase(Vector2Int p)
        {
            Vector2 c = Vector2.zero;
            int n = 0;
            foreach (var u in gm.Units) if (u.Controllable && !u.Dead) { c += (Vector2)gm.Map.Local(u.Pos); n++; }
            if (n == 0) return false;
            c /= n;
            // 다층: 방향은 층 안의 지역 좌표로 비교한다
            Vector2 toBase = (Vector2)gm.Map.Local(gm.Map.Portal) - c, toP = (Vector2)gm.Map.Local(p) - c;
            if (toBase.sqrMagnitude < 9f) toBase = -((Vector2)gm.Map.BossRoom.center - (Vector2)gm.Map.FloorRects[Mathf.Max(0, gm.Map.FloorOf(new Vector2Int((int)gm.Map.BossRoom.center.x, (int)gm.Map.BossRoom.center.y)))].position - c);   // 아직 본진에 모여 있으면: 보스룸 반대쪽이 '본진 방향'
            if (toP.sqrMagnitude < 1f) return true;
            return Vector2.Angle(toBase, toP) < 70f;
        }

        // ── 출몰지 나누기: 몬스터 웨이브 ↔ 떠돌이 상인 ───────
        // (나중에 난이도를 추가하면 어려운 난이도에서는 붙여 놓을 수 있게 Database.SpawnApartAngle로 조절)

        /// <summary>본진에서 본 두 지점의 방향이 비슷한가 (같은 선상).</summary>
        internal bool SameLine(Vector2Int a, Vector2Int b)
        {
            var lp = gm.Map.Local(gm.Map.Portal);
            Vector2 da = gm.Map.Local(a) - lp, db = gm.Map.Local(b) - lp;
            if (da.sqrMagnitude < 4f || db.sqrMagnitude < 4f) return true;
            return Vector2.Angle(da, db) < Database.SpawnApartAngle;
        }

        /// <summary>상인이 있는(또는 있을) 자리: 떠돌이 상인 + 맵에 놓인 상인 NPC.</summary>
        internal List<Vector2Int> MerchantSpots()
        {
            var l = new List<Vector2Int>();
            foreach (var u in gm.Units) if (!u.Dead && (u.Def.Npc == NpcKind.Merchant || u.Def.Npc == NpcKind.DarkMerchant)) l.Add(u.Pos);
            return l;
        }

        internal static bool PathNearMerchant(List<Vector2Int> path, List<Vector2Int> merchants)
        {
            foreach (var p in path)
                foreach (var m in merchants)
                    if (Mathf.Abs(p.x - m.x) + Mathf.Abs(p.y - m.y) <= 4) return true;
            return false;
        }

        /// <summary>이 방이 예고/진행 중인 웨이브의 출발지와 같은 방향이거나, 행군 길이 지나가는가.</summary>
        internal bool WaveConflict(RectInt room)
        {
            var c = new Vector2Int((int)room.center.x, (int)room.center.y);
            var grown = new RectInt(room.x - 2, room.y - 2, room.width + 4, room.height + 4);
            foreach (var w in waves)
            {
                if (SameLine(c, w.Spawn)) return true;
                foreach (var p in w.Path) if (grown.Contains(p)) return true;
            }
            return false;
        }

        internal int merchantFiredTurn;

        /// <summary>이 턴 앞뒤 EventGap 턴 안에 나타나는(나타난) 웨이브가 있는가.</summary>
        internal bool WaveNear(int turn)
        {
            if (EventTuning.EventGap <= 0) return false;
            foreach (var w in waves) if (Mathf.Abs(w.Arrive - turn) <= EventTuning.EventGap) return true;
            return false;
        }

        internal IEnumerator MerchantEvent()
        {
            merchantState = 2;   // 실패해도 다시 시도하지 않음
            merchantFiredTurn = gm.Turn;
            // 다층: 상인은 아군이 가장 많은 층에, 또는 다른 층이면 그 층의 입구(아군 층과 이어진 계단) 가까이에
            int allyFloor = 0;
            if (gm.Map.MultiFloor)
            {
                var cnt = new int[gm.Map.FloorCount];
                foreach (var u in gm.Units) if (u.Controllable && !u.Dead && gm.Map.FloorOf(u.Pos) >= 0) cnt[gm.Map.FloorOf(u.Pos)]++;
                for (int f = 1; f < cnt.Length; f++) if (cnt[f] > cnt[allyFloor]) allyFloor = f;
            }
            // 다른 층의 입구에서 걸어서 잰 거리 (아군 층에 바로 닿는 계단만)
            var entranceDist = new Dictionary<Vector2Int, int>();
            if (gm.Map.MultiFloor)
                foreach (var (lo, hi) in gm.Map.StairPairs)
                {
                    Vector2Int? gate = gm.Map.FloorOf(lo) == allyFloor ? hi : gm.Map.FloorOf(hi) == allyFloor ? lo : (Vector2Int?)null;
                    if (!gate.HasValue) continue;
                    int gf = gm.Map.FloorOf(gate.Value);
                    foreach (var kv in gm.Map.DistancesFrom(gate.Value))
                        if (gm.Map.FloorOf(kv.Key) == gf && (!entranceDist.TryGetValue(kv.Key, out int old) || kv.Value < old)) entranceDist[kv.Key] = kv.Value;
                }
            // 1) 상인이 나타날 방: 본진/보스룸/보물방이 아니고 적이 없는 방
            var rooms = new List<int>();
            var fallbackRooms = new List<int>();
            for (int i = 0; i < gm.Map.Rooms.Count; i++)
            {
                var r = gm.Map.Rooms[i];
                if (i == gm.Map.SpawnRoom || r.Overlaps(gm.Map.BossRoom) || r.Contains(gm.Map.Treasure)) continue;
                var rc = new Vector2Int((int)r.center.x, (int)r.center.y);
                bool enemy = false;
                foreach (var u in gm.Units) if ((u.Team == Team.Enemy || u.IsNpc) && !u.Dead && r.Contains(u.Pos)) { enemy = true; break; }   // 적이나 다른 NPC가 있는 방은 피함
                if (enemy) continue;
                int rf = gm.Map.FloorOf(new Vector2Int(r.x, r.y));
                if (gm.Map.MultiFloor && rf != allyFloor)
                {
                    // 다른 층: 입구에서 가까운 방만 (멀리 숨어 있지 않게)
                    int best = int.MaxValue;
                    foreach (var q in r.allPositionsWithin) if (entranceDist.TryGetValue(q, out int d) && d < best) best = d;
                    if (best <= Database.MerchantEntranceDist) rooms.Add(i);
                    else if (best != int.MaxValue) fallbackRooms.Add(i);
                    continue;
                }
                float t = gm.Map.MultiFloor ? gm.BalanceSystem.LocalTierAtPos(rc) : gm.WorldSystem.TierAtPos(rc);
                if (t < 0.35f || t > 0.85f) { fallbackRooms.Add(i); continue; }   // 본진 근처에는 나타나지 않는다
                if (TowardBase(rc)) { fallbackRooms.Add(i); continue; }
                rooms.Add(i);
            }
            if (rooms.Count == 0) rooms = fallbackRooms;
            // 몬스터 웨이브 출발지/행군 길과 같은 방향(같은 선상)인 방은 피한다 (그런 방밖에 없으면 그냥)
            var apart = rooms.FindAll(i => !WaveConflict(gm.Map.Rooms[i]));
            if (apart.Count > 0) rooms = apart;
            Vector2Int? spot = null;
            int roomIdx = -1;
            foreach (int i in Shuffle(rooms))
            {
                var r = gm.Map.Rooms[i];
                var c = new Vector2Int((int)r.center.x, (int)r.center.y);
                spot = gm.AbilitySystem.IsFreeTile(c) ? c : gm.WorldSystem.FreeSpotNear(c, 3, false);
                if (spot.HasValue && r.Contains(spot.Value)) { roomIdx = i; break; }
                spot = null;
            }
            if (!spot.HasValue) yield break;

            var mdef = Database.Unit("merchant");
            var m = gm.SpawnUnit(mdef, Team.Neutral, spot.Value);
            gm.WorldSystem.InitNpc(m);
            m.Beacon = true;
            eventMerchant = m;
            var room = gm.Map.Rooms[roomIdx];
            merchantRoom = new RectInt(room.x - 1, room.y - 1, room.width + 2, room.height + 2);
            gm.FogSystem.fogDirty = true;

            // 2) 도적단: 상인에게서 (상인 ↔ 가장 가까운 아군 거리) × 배율만큼 떨어진 (보이지 않는) 곳.
            //    곧장 상인에게 달려가면 도적보다 먼저 닿는다 → 상인을 구하러 갈지, 웨이브를 막을지 고르게 된다.
            huntField = gm.Map.DistancesFrom(m.Pos);
            int allyDist = int.MaxValue;
            foreach (var u in gm.Units)
                if (u.Controllable && !u.Dead && huntField.TryGetValue(u.Pos, out int ad)) allyDist = Mathf.Min(allyDist, ad);
            if (allyDist == int.MaxValue) allyDist = 20;
            int want = Mathf.Max(8, Mathf.RoundToInt(allyDist * Database.BanditDistMult(RunConfig.Current.Hard)));
            var opts = new List<Vector2Int>();
            Vector2Int far = m.Pos;
            int farD = 0, bestGap = int.MaxValue;
            for (int slack = 2; slack <= 8 && opts.Count == 0; slack += 3)
                foreach (var kv in huntField)
                {
                    var p = kv.Key;
                    if (gm.Map.BossRoom.Contains(p) || gm.Map.Get(p) == TileType.Spawn || !gm.AbilitySystem.IsFreeTile(p) || gm.FogSystem.IsVisible(p)) continue;
                    if (Mathf.Abs(kv.Value - want) <= slack && gm.Map.RoomAt(p) >= 0) opts.Add(p);
                    int gap = Mathf.Abs(kv.Value - want);
                    if (gap < bestGap) { bestGap = gap; far = p; farD = kv.Value; }
                }
            var bspot = opts.Count > 0 ? opts[Random.Range(0, opts.Count)] : far;
            var gang = new List<Unit>();
            if (bspot != m.Pos)
            {
                gang.Add(SpawnHunter("bandit_boss", bspot, m));
                int n = 2 + (gm.Turn >= 10 ? 1 : 0);
                for (int i = 0; i < n; i++)
                {
                    var q = gm.WorldSystem.FreeSpotNear(bspot, 3, false);
                    if (!q.HasValue) break;
                    gang.Add(SpawnHunter("bandit", q.Value, m));
                }
            }
            gang.RemoveAll(g => g == null);
            merchantState = gang.Count > 0 ? 1 : 2;
            gm.FogSystem.fogDirty = true;
            gm.FogSystem.UpdateFog();

            // 3) 연출: 상인 → 도적단 (보스 첫 등장처럼 카메라로 비춤)
            AudioManager.Sfx(Sounds.ChestOpen, 0.7f);
            gm.WorldSystem.ShowAlert("떠돌이 상인 등장", gang.Count > 0 ? "상인이 던전에 들어왔습니다 — 그런데 누군가 뒤를 쫓고 있습니다..." : "상인이 던전에 들어왔습니다. 아군 유닛을 옆에 두고 말을 걸어 보세요.");
            gm.AddLog("<color=#ffd890>떠돌이 상인이 나타났습니다! 그 방이 보입니다. 아군 유닛을 옆에 두고 클릭하면 거래합니다.</color>");
            yield return gm.DayNightSystem.CinematicLook(m.Pos, 3, 1.5f, Mathf.Max(BoardBuilder.MinOrtho, 3.6f), false);
            if (gang.Count == 0) yield break;

            gm.WorldSystem.ShowAlert("!!  도적단 습격  !!", $"도적단 {gang.Count}명이 상인을 죽이러 옵니다! 모두 쓰러뜨리면 상인 구출 (보상 + 할인)");
            gm.AddLog($"<color=#ff8a5a>도적단 {gang.Count}명이 상인을 노리고 다가옵니다! (도적 → 상인 {huntField[gang[0].Pos]}칸 · 가장 가까운 아군 → 상인 {allyDist}칸) 상인과 도적단은 주변 1칸이 항상 보입니다.</color>");
            yield return gm.DayNightSystem.CinematicLook(gang[0].Pos, 3, 1.8f, Mathf.Max(BoardBuilder.MinOrtho, 3.4f), true);
        }

        internal Unit SpawnHunter(string id, Vector2Int p, Unit target)
        {
            var def = Database.Unit(id);
            if (def == null) return null;
            var b = gm.SpawnUnit(def, Team.Enemy, p);
            b.Aggro = true;
            b.Talked = true;
            b.HuntTarget = target;
            b.Beacon = true;
            b.DistScaled = true;
            b.Tier = gm.WorldSystem.TierAtPos(p);
            b.SetHidden(false);
            return b;
        }

        /// <summary>상인이 쓰러짐 (Kill → OnNpcKilled).</summary>
        internal void OnMerchantKilled(Unit m)
        {
            if (m != eventMerchant) return;
            bool attacked = merchantState == 1;
            merchantState = 2;
            merchantRoom = null;
            foreach (var u in gm.Units) if (u.HuntTarget == m) u.HuntTarget = null;   // 남은 도적단은 평범한 적이 됨
            gm.FogSystem.fogDirty = true;
            if (attacked)
            {
                gm.WorldSystem.ShowAlert("상인이 쓰러졌습니다...", "도적단이 이제 아군을 노립니다.");
                gm.AddLog("<color=#ff7a6a>떠돌이 상인이 도적단에게 당했습니다...</color>");
            }
        }

        /// <summary>도적단원이 쓰러짐: 남은 도적이 없고 상인이 살아 있으면 구출.</summary>
        internal void OnHunterKilled(Unit b)
        {
            if (merchantState != 1) return;
            foreach (var u in gm.Units) if (u != b && !u.Dead && u.HuntTarget != null) return;
            merchantState = 2;
            merchantRoom = null;
            gm.FogSystem.fogDirty = true;
            var m = EventMerchant;
            if (m == null) return;
            merchantDiscount = true;
            gm.Gold += 3;
            GainRes(m, 0, 0, 3);
            gm.WorldSystem.RestockMerchant(m);
            gm.AddPopup(m, "구해 줘서 고맙네!", new Color(1f, 0.85f, 0.4f), true);
            gm.WorldSystem.ShowAlert("상인 구출!", "+3 골드 · 마정석 3 · 상인 물건 1골드 할인");
            gm.AddLog("<color=#ffb855>도적단을 물리치고 상인을 구했습니다! +3 골드, 마정석 3, 앞으로 상인 물건이 1골드 싸집니다.</color>");
            AudioManager.Sfx(Sounds.ChestOpen, 0.9f);
        }

        /// <summary>시야: 상인/도적단 주변 1칸, 습격 중인 상인의 방.</summary>
        internal void RevealEventTiles()
        {
            if (merchantRoom.HasValue && MerchantUnderAttack)
            {
                var r = merchantRoom.Value;
                for (int x = r.x; x < r.xMax; x++)
                for (int y = r.y; y < r.yMax; y++) RevealTile(new Vector2Int(x, y));
            }
            foreach (var u in gm.Units)
            {
                if (!u.Beacon || u.Dead) continue;
                for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++) RevealTile(u.Pos + new Vector2Int(dx, dy));
            }
        }

        internal void RevealTile(Vector2Int t)
        {
            if (!gm.Map.InBounds(t) || gm.FogSystem.fog[t.x, t.y] == FogSystem.FogVisible) return;
            gm.FogSystem.fog[t.x, t.y] = FogSystem.FogVisible;
            gm.FogSystem.visibleTiles.Add(t);
        }

        internal int EventFogHash()
        {
            int h = MerchantUnderAttack ? 5 : 1;
            foreach (var u in gm.Units)
                if (u.Beacon && !u.Dead) h = h * 31 + u.Pos.x * 613 + u.Pos.y * 11;
            return h;
        }

        // ── 저장 ──────────────────────────────────────────
        internal void CaptureEvents(GameSave s)
        {
            s.playTime = playTime;
            s.stats = Stats;
            s.altar = gm.AltarSystem.Capture();
            s.bossWarn = gm.BossSystem.WarnedBits;
            gm.LevelUpSystem.Capture(s);
            s.relicDodge = gm.RelicSystem.dodgeTurn; s.relicCandle = gm.RelicSystem.candleUsed;
            s.goals = gm.FloorGoalSystem.Goals;
            s.centipede = gm.BossGimmickSystem.CaptureCentipede();
            s.runId = runId; s.runWood = RunWood; s.runStone = RunStone; s.runCrystal = RunCrystal;
            s.runRelics.AddRange(RunRelics);
            s.leader = RunConfig.Current.LeaderId;
            s.hard = RunConfig.Current.Hard;
            s.difficulty = RunConfig.Current.Difficulty;
            s.diffVersion = 2;
            s.timeAttack = RunConfig.Current.TimeAttack;
            s.deck = new List<string>(RunConfig.Current.Deck);
            s.merchantTurn = merchantTurn; s.merchantState = merchantState; s.merchantDiscount = merchantDiscount;
            s.merchantUid = EventMerchant != null ? EventMerchant.Uid : 0;
            s.hasMerchantRoom = merchantRoom.HasValue;
            if (merchantRoom.HasValue) { var r = merchantRoom.Value; s.merchantRoom = new Vector4(r.x, r.y, r.width, r.height); }
            s.nextWaveTurn = nextWaveTurn; s.waveCount = waveCount;
            gm.WormSystem.SaveWorm(s);
            foreach (var w in waves)
                s.waves.Add(new WaveSave { index = w.Index, spawn = w.Spawn, arrive = w.Arrive, tier = w.Tier, spawned = w.Spawned, engaged = w.Engaged,
                    units = new List<string>(w.UnitIds), path = new List<Vector2Int>(w.Path), foes = new List<int>(w.Foes), lastSeen = w.LastSeen, searchLeft = w.SearchLeft });
        }

        internal void RestoreEvents(GameSave s, Dictionary<int, Unit> byUid)
        {
            playTime = s.playTime;
            Stats = s.stats ?? new RunStats();
            gm.AltarSystem.Restore(s.altar);
            gm.BossSystem.WarnedBits = s.bossWarn;
            gm.LevelUpSystem.Restore(s, byUid);
            gm.RelicSystem.dodgeTurn = s.relicDodge; gm.RelicSystem.candleUsed = s.relicCandle;
            if (s.goals != null && s.goals.Count > 0) gm.FloorGoalSystem.Goals = s.goals; else gm.FloorGoalSystem.Setup();   // 예전 저장: 지금 남은 것으로 정한다
            gm.BossGimmickSystem.RestoreCentipede(s.centipede);
            if (gm.BossSystem.BossDead) gm.BossSystem.PointToTreasure();
            runId = !string.IsNullOrEmpty(s.runId) ? s.runId : "old " + s.savedAt;
            RunWood = s.runWood; RunStone = s.runStone; RunCrystal = s.runCrystal;
            RunRelics.Clear(); if (s.runRelics != null) RunRelics.AddRange(s.runRelics);
            merchantTurn = s.merchantTurn > 0 ? s.merchantTurn : merchantTurn;
            merchantState = s.merchantState;
            merchantDiscount = s.merchantDiscount;
            if (s.merchantUid != 0) byUid.TryGetValue(s.merchantUid, out eventMerchant);
            merchantRoom = s.hasMerchantRoom ? new RectInt((int)s.merchantRoom.x, (int)s.merchantRoom.y, (int)s.merchantRoom.z, (int)s.merchantRoom.w) : (RectInt?)null;
            if (EventMerchant != null) huntField = gm.Map.DistancesFrom(EventMerchant.Pos);
            nextWaveTurn = s.nextWaveTurn > 0 ? s.nextWaveTurn : EventTuning.FirstWaveTurn;
            waveCount = s.waveCount;
            gm.WormSystem.RestoreWorm(s);
            if (s.waves != null)
                foreach (var ws in s.waves)
                {
                    var w = new Wave { Index = ws.index, Spawn = ws.spawn, Arrive = ws.arrive, Tier = ws.tier, Spawned = ws.spawned, Engaged = ws.engaged, LastSeen = ws.lastSeen, SearchLeft = ws.searchLeft };
                    if (ws.units != null) w.UnitIds.AddRange(ws.units);
                    if (ws.path != null) w.Path.AddRange(ws.path);
                    if (ws.foes != null) w.Foes.AddRange(ws.foes);
                    waves.Add(w);
                    BuildWaveVisuals(w);
                }
        }
    }

    // ── 몬스터 웨이브 ─────────────────────────────────
    internal class Wave
    {
        public int Index;
        public Vector2Int Spawn;
        public List<Vector2Int> Path = new List<Vector2Int>();
        public List<string> UnitIds = new List<string>();
        public int Arrive;            // 이 턴 시작에 나타난다
        public float Tier;
        public bool Spawned;
        /// <summary>싸움이 붙었다 (적대 유닛이 가까이 오거나 공격받음). 그 전까지는 한 덩어리로 행군한다.</summary>
        public bool Engaged;
        /// <summary>이 무리를 때린 유닛과 그 파티 (Uid). 살아 있는 동안 본진보다 먼저 노린다.</summary>
        public readonly List<int> Foes = new List<int>();
        /// <summary>표적 중 지금 무리의 눈에 보이는 것 (WaveLook이 갱신).</summary>
        public readonly List<Unit> Seen = new List<Unit>();
        public Vector2Int LastSeen;   // 표적을 마지막으로 본 칸
        public int SearchLeft;        // 놓친 뒤 수색할 수 있는 남은 턴
        public readonly Dictionary<int, Vector2Int> SearchSpots = new Dictionary<int, Vector2Int>();   // 이번 턴에 각자 뒤질 칸 (Uid)
        public readonly List<GameObject> Ghosts = new List<GameObject>();
        public GameObject PathGo;
    }
}
