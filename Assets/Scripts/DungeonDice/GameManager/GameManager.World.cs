using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    public enum QuestKind { Escort, Bounty }

    /// <summary>의뢰인에게 받은 퀘스트.</summary>
    public class Quest
    {
        public string Id;
        public QuestKind Kind;
        public string Title;
        public Unit Giver;
        public Unit Target;          // 호위 마차 / 현상수배 몬스터
        public Vector2Int Dest;      // 호위 목적지
        public GameObject Marker;
        public bool Done, Failed;
    }

    /// <summary>
    /// 살아 있는 던전.
    /// - 몬스터 둥지: 아군이 반경 안에 들어오면 깨어나 몇 턴마다 몬스터를 낳는다. 본진에서 멀수록 강하고 보상이 크다.
    /// - 벽/빈 방 기습: 가끔 아군 근처 벽에서, 또는 처음 들어간 빈 방에서 적이 튀어나온다.
    /// - 대치: 오래(20턴) 싸우지 않으면 강력한 추적자가 나타나 제단으로 돌진한다 (보상 없음).
    /// - NPC: 떠돌이 상인, 의뢰인(마차 호위 / 현상수배), 떠돌이 검객(영입), 순례자(치유), 도적(적대, 통행료).
    /// </summary>
    public partial class GameManager
    {
        int nextUid, buildingsBuilt, questSeq;
        int lastEngageTurn;
        Unit stalker;
        readonly HashSet<int> enteredRooms = new HashSet<int>();
        Dictionary<Vector2Int, int> portalDist;
        int maxPortalDist = 1;

        public readonly List<Quest> Quests = new List<Quest>();
        public Unit Stalker => stalker != null && !stalker.Dead ? stalker : null;
        /// <summary>마지막 교전 이후 지난 턴 수.</summary>
        public int TurnsWithoutFight => Mathf.Max(0, Turn - lastEngageTurn);

        // 화면 중앙 큰 알림 (추적자 출현 등)
        public string AlertTitle { get; private set; }
        public string AlertText { get; private set; }
        public float AlertTime { get; private set; } = -100f;

        void ResetWorldState()
        {
            Group.Clear();
            Quests.Clear();
            lastEngageTurn = 0;
            stalker = null;
            enteredRooms.Clear();
            ActiveNpc = null;
            NpcTalker = null;
            DisarmMode = false;
            DevKillMode = false;
            buildingsBuilt = 0;
            nextUid = 0;
            questSeq = 0;
            wallBurstDry = 0;
            portalDist = null;
            cinematic = false;
            lightRoutine = null;
            ClearSilhouettes();
            playerTraps.Clear();
            PushMode = false;
            DevSpawnDef = null;
            turnStarting = false;
            revealSpots.Clear();
            fogSnapshot = null;
            if (arrowMesh != null) Destroy(arrowMesh);
            arrowMesh = null;
            AlertTime = -100f;
        }

        void ShowAlert(string title, string text)
        {
            AlertTitle = title;
            AlertText = text;
            AlertTime = Time.time;
            // 첫 판 안내: 처음 맞는 상황
            if (ui != null)
            {
                if (title.Contains("밤이 찾아")) ui.Tutorial("night");
                else if (title.Contains("웨이브 #") && title.StartsWith("⚠")) ui.Tutorial("wave");
                else if (title == "거대 웜") ui.Tutorial("worm");
            }
        }

        // ── 본진으로부터의 거리 (티어) ────────────────────
        void InitDistances()
        {
            portalDist = Map.DistancesFrom(Map.Portal);
            maxPortalDist = 1;
            foreach (var d in portalDist.Values) if (d > maxPortalDist) maxPortalDist = d;
            InitFloorTiers();
            foreach (var u in Units)
                if (u.Team == Team.Enemy)
                {
                    if (u.Tier <= 0f) u.Tier = TierAtPos(u.Pos);
                    ApplyDistanceScaling(u);
                }
        }

        /// <summary>
        /// 본진에서 멀수록 강해진다 (체력 최대 +100%, 공격력 +60%).
        /// 보상은 그보다 덜 늘어난다 (골드 최대 +50%) — 강해지는 비율이 보상 비율보다 높다.
        /// </summary>
        void ApplyDistanceScaling(Unit u)
        {
            if (u.DistScaled || u.Team != Team.Enemy || u.Def.Boss || u.Def.NoReward || u.Def.IsBuilding) return;
            u.DistScaled = true;
            float t = TierAt(u);
            int hp = Mathf.RoundToInt(u.Def.MaxHp * Database.DistHpScale * t);
            int atk = Mathf.RoundToInt(u.Def.Atk * Database.DistAtkScale * t);
            u.BonusMaxHp += hp;
            u.BonusAtk += atk;
            u.Hp = u.MaxHp;
        }

        /// <summary>거리 강화 수치 (%): 체력/보상.</summary>
        public int DistStrengthPct(Unit u) => u.Team == Team.Enemy && u.DistScaled ? Mathf.RoundToInt(TierAt(u) * Database.DistHpScale * 100f) : 0;
        public int DistRewardPct(Unit u) => u.Team == Team.Enemy && u.DistScaled ? Mathf.RoundToInt(TierAt(u) * Database.DistRewardScale * 100f) : 0;

        /// <summary>본진에서 이 칸까지 걸음 수 비율 (0 = 본진, 1 = 가장 먼 곳).</summary>
        public float TierAtPos(Vector2Int p)
        {
            if (Map.MultiFloor && localTier != null && localTier.Count > 0) return FloorTier(p);   // 다층: 위층일수록 강함
            if (portalDist != null && portalDist.TryGetValue(p, out int d)) return Mathf.Clamp01(d / (float)maxPortalDist);
            return Mathf.Clamp01(Map.FloorDist(p, Map.Portal) / (float)Mathf.Max(1, Map.FloorRects[0].width + Map.FloorRects[0].height) * 1.6f);
        }

        float TierAt(Unit u) => u.Tier > 0f ? u.Tier : TierAtPos(u.Pos);

        /// <summary>p 주변 r칸 이내에서 가장 가까운 빈 칸.</summary>
        Vector2Int? FreeSpotNear(Vector2Int p, int r, bool flying)
        {
            for (int d = 1; d <= r; d++)
            {
                var opts = new List<Vector2Int>();
                for (int dx = -d; dx <= d; dx++)
                for (int dy = -d; dy <= d; dy++)
                {
                    var q = p + new Vector2Int(dx, dy);
                    if (Chebyshev(q, p) == d && IsFreeTile(q, flying)) opts.Add(q);
                }
                if (opts.Count > 0) return opts[Random.Range(0, opts.Count)];
            }
            return null;
        }

        // ── 적 생성 (둥지 / 벽 / 빈 방) ───────────────────
        /// <summary>몬스터가 튀어나온다 (먼지 + 흔들림). why: "벽 속에서" 등.</summary>
        Unit SpawnBurst(Vector2Int p, string why, Unit from = null, float tier = -1f)
        {
            float t = tier >= 0f ? tier : TierAtPos(p);
            // 튀어나오는 몬스터: 일반 / 등급 / 아주 드물게 황금 고블린 (보스는 맵 생성 때만)
            var (sid, sgrade) = ParseMonster(PickMonster(t, false, false));
            if (System.Array.IndexOf(Database.RoomBosses, sid) >= 0 || System.Array.IndexOf(Database.AreaBosses, sid) >= 0) sid = PickSpawnEnemy(t);
            if (sid != "gold_goblin" && sgrade == 0) sid = PickSpawnEnemy(t);
            var def = Database.Unit(sid);
            if (def == null) return null;
            var m = SpawnUnit(def, Team.Enemy, p);
            SetupMonster(m, sgrade);
            m.Aggro = true;
            m.Tier = t;
            m.SpawnedBy = from;
            ApplyDistanceScaling(m);   // 먼 곳: 강화된 개체
            bool seen = Seen(m);
            if (seen)
            {
                // 소환: 마법 폭발 / 벽에서 튀어나옴: 둥근 먼지 구름 대신 돌 파편 + 흙먼지 분사 (Debris에서 돌 파편 이펙트)
                if (from != null) Art.Vfx("vfx_summon", GridToWorld(p), 0.5f, 2f, root);
                else Art.VfxDir("vfx_sand", GridToWorld(p) + Vector3.up * 0.2f, Vector3.up, 0.7f, 1.5f, root);
                AddPopup(m, from != null ? "출현!" : "튀어나왔다!", new Color(1f, 0.55f, 0.4f));
                StartCoroutine(PopIn(m));
                if (from == null) { Shake(0.2f); AudioManager.Sfx(Sounds.WallBreak, 0.5f); StartCoroutine(Debris(GridToWorld(p))); }
            }
            AddLog($"<color=#ff8a5a>{why} {def.Name}이(가) 나타났습니다!</color>" + (seen ? "" : " (어둠 속)"));
            return m;
        }

        /// <summary>적 턴 끝: 몬스터 둥지 작동 + 가끔 벽에서 적이 튀어나옴.</summary>
        IEnumerator SpawnPhase()
        {
            foreach (var n in Units.FindAll(x => x.Team == Team.Enemy && x.Def.IsSpawner))
            {
                if (n.Dead || IsOver) continue;
                bool near = false;
                foreach (var u in Units)
                    if (u.IsPlayer && !u.IsBuilding && !u.Dead && Chebyshev(u.Pos, n.Pos) <= Database.SpawnerRadius) { near = true; break; }
                if (!near) continue;
                if (!n.SpawnerActive)
                {
                    n.SpawnerActive = true;
                    n.SpawnCooldown = 0;
                    if (Seen(n)) AddPopup(n, "꿈틀!", new Color(0.85f, 0.45f, 1f));
                    AddLog("<color=#d080ff>몬스터 둥지가 깨어났습니다! 부수기 전까지 몬스터를 낳습니다.</color>");
                }
                if (n.SpawnCooldown > 0) { n.SpawnCooldown--; continue; }
                int kids = 0;
                foreach (var u in Units) if (u.SpawnedBy == n && !u.Dead) kids++;
                if (kids >= Database.SpawnerMaxChildren || EnemiesNear(n.Pos, 14) >= Database.MaxEnemiesOnMap / 3) continue;   // 맵 전체가 아니라 주변 적 수로 제한
                var spot = FreeSpotNear(n.Pos, 2, false);
                if (!spot.HasValue) continue;
                SpawnBurst(spot.Value, "몬스터 둥지에서", n, n.Tier);
                n.SpawnCooldown = Database.SpawnerInterval - 1;
                if (Seen(n)) yield return new WaitForSeconds(0.3f);
            }

            // 벽 기습: 맵 전체 적 수가 아니라 아군 주변의 적 수로 제한한다 (처음부터 맵에 적이 많아 기습이 사라지던 문제).
            // 한동안 기습이 없으면 확률이 조금씩 오른다.
            if (Turn >= 3 && EventTuning.WallBurstOn && !EventsBlockedByTest)
            {
                float chance = (EventTuning.WallBurstPct / 100f + wallBurstDry * Database.WallBurstRamp) * (IsNight ? 2f : 1f);
                var players = Units.FindAll(u => u.Controllable && !u.Dead && !u.IsBuilding);
                bool burst = false;
                if (players.Count > 0 && Random.value < chance)
                {
                    var target = players[Random.Range(0, players.Count)];
                    if (EnemiesNear(target.Pos, 12) < Database.WallBurstLocalCap)
                    {
                        var spot = WallBurstSpot(target.Pos);
                        if (spot.HasValue)
                        {
                            SpawnBurst(spot.Value, "벽 속에서");
                            burst = true;
                            if (IsVisible(spot.Value)) yield return new WaitForSeconds(0.4f);
                        }
                    }
                }
                wallBurstDry = burst ? 0 : wallBurstDry + 1;
            }
        }

        int wallBurstDry;   // 벽 기습이 없었던 적 턴 수

        int EnemiesNear(Vector2Int p, int r)
        {
            int n = 0;
            foreach (var u in Units)
                if (u.Team == Team.Enemy && !u.Dead && !u.IsBuilding && Map.FloorDist(u.Pos, p) <= r) n++;
            return n;
        }

        /// <summary>벽 기습 위치는 본진에서 GenTuning.WallBurstMinDist(기본 10) 이상 떨어져야 한다 (다른 층은 계단을 거친 거리).</summary>
        bool FarFromPortal(Vector2Int q) => Map.FloorDist(q, Map.Portal) >= GenTuning.WallBurstMinDist;

        /// <summary>아군 근처(2~5칸)의 벽에 붙은 빈 바닥 칸 (본진에서 멀리).</summary>
        Vector2Int? WallBurstSpot(Vector2Int center)
        {
            var opts = new List<Vector2Int>();
            for (int dx = -5; dx <= 5; dx++)
            for (int dy = -5; dy <= 5; dy++)
            {
                var q = center + new Vector2Int(dx, dy);
                int d = Manhattan(q, center);
                if (d < 2 || d > 5 || !IsFreeTile(q) || Map.Get(q) == TileType.Spawn || Map.BossRoom.Contains(q) || Map.Links.ContainsKey(q) || Map.FloorOf(q) != Map.FloorOf(center)) continue;
                if (!FarFromPortal(q)) continue;   // 본진 가까이에서는 튀어나오지 않음
                bool wall = false;
                foreach (var dir in Dirs) if (Map.Get(q + dir) == TileType.Wall) { wall = true; break; }
                if (wall) opts.Add(q);
            }
            return opts.Count > 0 ? opts[Random.Range(0, opts.Count)] : (Vector2Int?)null;
        }

        /// <summary>아군이 처음 들어간 빈 방: 가끔 벽에서 적이 튀어나온다.</summary>
        void CheckRoomEnter(Unit u, Vector2Int p)
        {
            int r = Map.RoomAt(p);
            if (r < 0 || r == Map.SpawnRoom || !enteredRooms.Add(r)) return;
            if (Map.RoomThemeOf.TryGetValue(r, out var th))
            {
                AddLog($"<color=#d8b0ff>{RoomThemes.Names[(int)th]}</color>에 들어섰습니다 — {RoomThemes.Desc[(int)th]}");
                AddPopup(u, RoomThemes.Names[(int)th], new Color(0.85f, 0.7f, 1f));
            }
            var room = Map.Rooms[r];
            foreach (var e in Units) if (e.Team == Team.Enemy && !e.Dead && room.Contains(e.Pos)) return;   // 이미 적이 있는 방
            if (Turn < 2 || EnemiesNear(p, 12) >= Database.WallBurstLocalCap || Random.value >= EventTuning.RoomAmbushPct / 100f) return;
            int count = Random.value < 0.35f ? 2 : 1;
            var opts = new List<Vector2Int>();
            foreach (var q in room.allPositionsWithin)
            {
                if (!IsFreeTile(q) || Manhattan(q, p) < 2 || !FarFromPortal(q)) continue;
                foreach (var dir in Dirs) if (Map.Get(q + dir) == TileType.Wall) { opts.Add(q); break; }
            }
            for (int i = 0; i < count && opts.Count > 0; i++)
            {
                int k = Random.Range(0, opts.Count);
                SpawnBurst(opts[k], "빈 방의 벽 속에서");
                opts.RemoveAt(k);
            }
        }

        void OnNestDestroyed(Unit n)
        {
            float t = TierAt(n);
            int gold = 4 + Mathf.RoundToInt(10f * t);
            Gold += gold;
            AddPopup(n, $"둥지 파괴! +{gold} 골드", new Color(1f, 0.85f, 0.3f), true);
            AddLog($"<color=#ffd34d>몬스터 둥지 파괴! +{gold} 골드 + 카드</color>");
            GainRes(n, 0, 2, 2);
            DrawCard("둥지 보상");
            StartCoroutine(Debris(n.transform.position));
            Achievements.Unlock("nest");
        }

        // ── 빈 방 건설 (전초 기지) ────────────────────────
        /// <summary>몬스터가 없는 빈 방 안, 아군 유닛이 들어가 있는 방의 보이는 빈 칸.</summary>
        bool EmptyRoomBuildTile(Vector2Int p, out string why)
        {
            why = null;
            int r = Map.RoomAt(p);
            if (r < 0) { why = "방 안에만 지을 수 있습니다 (복도 불가)"; return false; }
            if (Map.Rooms[r].Overlaps(Map.BossRoom)) { why = "보스룸에는 지을 수 없습니다"; return false; }
            if (!IsVisible(p)) { why = "보이는 칸이어야 합니다"; return false; }
            var room = Map.Rooms[r];
            bool ally = false;
            foreach (var u in Units)
            {
                if (u.Dead || !room.Contains(u.Pos)) continue;
                if (u.Team == Team.Enemy) { why = "방 안에 몬스터가 있습니다 — 먼저 처치하세요"; return false; }
                if (u.Controllable) ally = true;
            }
            if (!ally) { why = "아군 유닛이 그 방에 들어가 있어야 합니다"; return false; }
            return true;
        }

        /// <summary>빈 방 건설 후보: 아군 유닛이 있는 방의 모든 칸.</summary>
        IEnumerable<Vector2Int> EmptyRoomCandidates()
        {
            var seen = new HashSet<int>();
            foreach (var u in Units)
            {
                if (!u.Controllable || u.Dead) continue;
                int r = Map.RoomAt(u.Pos);
                if (r < 0 || !seen.Add(r)) continue;
                foreach (var p in Map.Rooms[r].allPositionsWithin) yield return p;
            }
        }

        // ── 대치 → 추적자 ─────────────────────────────────
        IEnumerator CheckStalemate()
        {
            if (Stalker != null || IsOver) yield break;
            int idle = TurnsWithoutFight;
            if (idle == Database.StalemateWarn)
                AddLog($"<color=#c080ff>던전이 술렁입니다... {Database.StalemateTurns - idle}턴 안에 싸우지 않으면 무언가가 깨어납니다.</color>");
            if (idle < Database.StalemateTurns) yield break;
            yield return SpawnStalker();
        }

        IEnumerator SpawnStalker()
        {
            var def = Database.Unit("stalker");
            Vector2Int best = Map.BossSpawn;
            int bestD = -1;
            if (portalDist != null)
                foreach (var kv in portalDist)
                    if (kv.Value > bestD && IsFreeTile(kv.Key) && !Map.BossRoom.Contains(kv.Key)) { bestD = kv.Value; best = kv.Key; }
            if (!IsFreeTile(best)) { var s = FreeSpotNear(best, 4, false); if (!s.HasValue) yield break; best = s.Value; }
            stalker = SpawnUnit(def, Team.Enemy, best);
            stalker.Aggro = true;
            lastEngageTurn = Turn;
            Shake(0.4f);
            AudioManager.Sfx(Sounds.Curse, 0.9f);
            ShowAlert("!!  심연의 추적자  !!", "너무 오래 싸우지 않았습니다 — 추적자가 벽을 부수며 제단으로 향합니다! (처치 보상 없음)");
            AddLog("<color=#c080ff>심연의 추적자가 나타났습니다! 벽을 부수며 본진 제단으로 돌진합니다. (처치해도 보상 없음)</color>");
            // 카메라가 추적자를 비추고 원래 자리로 돌아온다
            yield return CinematicLook(stalker.Pos, 2, 1.6f, Mathf.Max(MinOrtho, 4.5f), false);
        }

        // ── NPC ───────────────────────────────────────────
        public Unit ActiveNpc { get; private set; }
        public Unit NpcTalker { get; private set; }
        string npcLine;
        /// <summary>NPC의 지금 대사. 값을 넣으면 대화 기록(Dialog)에 NPC 대사로 쌓인다.</summary>
        public string NpcLine
        {
            get => npcLine;
            private set
            {
                npcLine = value;
                if (ActiveNpc != null && !string.IsNullOrEmpty(value)) Dialog.Add(new DialogLine { Player = false, Text = value });
            }
        }

        public struct NpcOption
        {
            public string Label;
            public bool Enabled;
            public string Id;
        }

        void InitNpc(Unit u)
        {
            switch (u.Def.Npc)
            {
                case NpcKind.Merchant: RestockMerchant(u); break;
                case NpcKind.DarkMerchant: RestockDarkMerchant(u); break;
                case NpcKind.QuestGiver: OfferQuest(u); break;
            }
        }

        void RestockMerchant(Unit u)
        {
            u.Stock = new List<string>();
            for (int i = 0; i < 3; i++) u.Stock.Add(RandomCard().Id);
            // 아이템도 판다: 횃불은 늘, 그 밖의 아이템 하나는 확률로
            u.Stock.Add("i_torch");
            if (Random.value < 0.6f) { var it = RandomItem(x => !x.Torch); if (it != null) u.Stock.Add(it.Id); }
        }

        void OfferQuest(Unit giver)
        {
            giver.Stock = new List<string> { IsNight || Random.value < 0.5f ? "bounty" : "escort" };   // 밤에는 현상수배(밤 사냥)만
            giver.QuestId = null;
        }

        void TickNpcs()
        {
            foreach (var u in Units) if (u.IsNpc && u.NpcCooldown > 0) u.NpcCooldown--;
        }

        /// <summary>유닛 옆(대각 포함)의 대화 가능한 NPC.</summary>
        Unit AdjacentNpc(Unit u)
        {
            foreach (var n in Units)
            {
                if (n.Dead || Chebyshev(n.Pos, u.Pos) > 1 || n == u) continue;
                if ((n.IsNpc && n.IsNeutral) || (n.Def.Npc == NpcKind.Bandit && n.Team == Team.Enemy && !n.Aggro)) return n;
            }
            return null;
        }

        /// <summary>NPC 클릭: 옆에 아군 유닛이 있으면 대화창을 연다.</summary>
        bool TryTalk(Unit npc)
        {
            Unit talker = null;
            if (Selected != null && Selected.Controllable && Chebyshev(Selected.Pos, npc.Pos) <= 1) talker = Selected;
            else foreach (var u in Units) if (u.Controllable && !u.Dead && Chebyshev(u.Pos, npc.Pos) <= 1) { talker = u; break; }
            if (talker == null) return false;
            ClearModes();
            ActiveNpc = npc;
            NpcTalker = talker;
            npc.FaceTowards(talker.transform.position);
            talker.FaceTowards(npc.transform.position);
            npc.Talked = true;
            AudioManager.Sfx(Sounds.Click, 0.6f);
            Dialog.Clear();
            npcEnding = false;
            // 대화 시작: (도적/비석이 아니면) 아군이 먼저 말을 건다 → NPC 인사 → NPC의 한마디
            string opener = PlayerOpener(npc);
            if (opener != null) PlayerSay(opener);
            NpcLine = NpcGreeting(npc);
            foreach (var extra in NpcSmallTalk(npc)) NpcLine = extra;
            DialogIndex = 0;
            DialogLineAt = Time.unscaledTime;
            return true;
        }

        public void CloseNpc()
        {
            ActiveNpc = null;
            NpcTalker = null;
            Dialog.Clear();
            DialogIndex = 0;
            npcEnding = false;
        }

        /// <summary>마우스를 올렸을 때 보이는 NPC 설명.</summary>
        public string NpcHint(Unit n)
        {
            string talk = " — 아군 유닛을 옆에 두고 클릭해서 대화";
            switch (n.Def.Npc)
            {
                case NpcKind.Merchant: return "상인: 카드·회복 물약 판매" + talk;
                case NpcKind.DarkMerchant: return $"암흑 상인: 대가(체력·공격 등)를 받고 능력을 키워 줌 · 남은 거래 {(n.Stock != null ? n.Stock.Count : 0)}" + talk;
                case NpcKind.QuestGiver: return (QuestOf(n) != null ? "의뢰인: 의뢰 진행 중" : "의뢰인: 마차 호위 / 현상수배 의뢰") + talk;
                case NpcKind.Recruit: return "떠돌이 검객: 동료로 영입 가능" + talk;
                case NpcKind.Pilgrim: return (n.NpcCooldown > 0 ? $"순례자: 기도 대기 {n.NpcCooldown}턴" : "순례자: 주변 아군 치유") + talk;
                case NpcKind.Bandit: return n.HuntTarget != null ? "도적단: 상인을 노리는 중 — 모두 쓰러뜨리면 상인 구출" : n.Aggro ? "도적: 적대 중" : $"도적: 통행료 {Database.BanditToll}골드를 요구 — 대화로 지불하거나, Shift+클릭으로 공격";
                case NpcKind.Shrine: return (n.NpcCooldown > 0 ? $"축복의 비석: 다시 빛나기까지 {n.NpcCooldown}턴" : "축복의 비석: 주변 2칸 아군 공격력 +1(3턴) · 보호막 3") + talk;
            }
            return "";
        }

        string NpcGreeting(Unit n)
        {
            switch (n.Def.Npc)
            {
                case NpcKind.Merchant: return "어서 오게, 모험가. 던전 깊은 곳에서 건진 물건들이야. 골드만 있으면 뭐든 팔지.";
                case NpcKind.DarkMerchant: return n.Stock != null && n.Stock.Count > 0
                    ? "흐흐... 골드? 그런 건 필요 없네. 내가 원하는 건 조금 더... 피와 살에 가까운 것이지."
                    : "오늘 장사는 끝났네. 그대들의 '대가'는 충분히 받았으니까. 크크...";
                case NpcKind.QuestGiver:
                {
                    var q = QuestOf(n);
                    if (q != null) return q.Kind == QuestKind.Escort ? "마차를 무사히 목적지까지 데려다주게. 호위가 곁에 있어야 마차가 움직인다네."
                                                                    : $"{(q.Target != null ? q.Target.Def.Name : "그 녀석")}을(를) 처치해 주게. 지도에 표시해 두었네.";
                    string kind = n.Stock != null && n.Stock.Count > 0 ? n.Stock[0] : "escort";
                    return kind == "escort"
                        ? $"내 상인 마차를 저 너머 방까지 호위해 주겠나? 무사히 도착하면 {Database.EscortReward}골드와 카드를 주지."
                        : $"이 근처에 악명 높은 괴물이 날뛰고 있네. 처치해 주면 {Database.BountyReward}골드와 카드를 주겠네.";
                }
                case NpcKind.Recruit: return "혼자 싸우는 것도 지겹군. 네 편이 되어 주지. 같이 가겠나?";
                case NpcKind.Pilgrim: return n.NpcCooldown > 0 ? $"기도의 힘이 아직 돌아오지 않았네... ({n.NpcCooldown}턴 후)" : "빛이 그대들과 함께하기를. 상처를 보여 주게.";
                case NpcKind.Bandit: return $"멈춰! 이 길을 지나가려면 통행료 {Database.BanditToll}골드를 내라. 싫으면... 알지?";
                case NpcKind.Shrine: return n.NpcCooldown > 0 ? $"비석의 빛이 희미합니다... ({n.NpcCooldown}턴 후)" : "캠프의 기도가 깃든 비석이 은은하게 빛납니다.";
            }
            return "...";
        }

        public List<NpcOption> NpcOptions()
        {
            var list = new List<NpcOption>();
            var n = ActiveNpc;
            if (n == null) return list;
            switch (n.Def.Npc)
            {
                case NpcKind.Merchant:
                    if (n.Stock != null)
                        for (int i = 0; i < n.Stock.Count; i++)
                        {
                            var sit = ItemDb.Get(n.Stock[i]);
                            if (sit != null)
                            {
                                list.Add(new NpcOption { Id = "buy" + i, Label = $"<color=#ffc070>{sit.Name}</color> 아이템 카드 구매 — {sit.Price} 골드", Enabled = Gold >= sit.Price });
                                continue;
                            }
                            if (!Database.TryCard(n.Stock[i], out var c)) continue;
                            int price = MerchantPrice(c);
                            bool blocked = UniqueBlocked(c);
                            string grade = c.Grade > 0 ? $"[{Grades.Tag(c.Grade)}] " : "";
                            list.Add(new NpcOption { Id = "buy" + i, Label = $"{grade}{c.Name} 카드 구매 — {price} 골드" + (blocked ? " (이미 있음)" : ""), Enabled = Gold >= price && !blocked });
                        }
                    list.Add(new NpcOption { Id = "potion", Label = $"회복 물약 — {Database.MerchantPotion} 골드 ({NpcTalker.Def.Name} 체력 전부 회복)",
                        Enabled = Gold >= Database.MerchantPotion && NpcTalker.Hp < NpcTalker.MaxHp });
                    if (GemsOn)
                        list.Add(new NpcOption { Id = "gems", Label = $"다운잼 {Database.MerchantGemCount}개 — {Database.MerchantGemPrice} 골드 (유지비)", Enabled = Gold >= Database.MerchantGemPrice });
                    list.Add(new NpcOption { Id = "reroll", Label = $"다른 물건 보기 — {Database.MerchantReroll} 골드", Enabled = Gold >= Database.MerchantReroll });
                    break;
                case NpcKind.QuestGiver:
                    if (QuestOf(n) == null)
                    {
                        string kind = n.Stock != null && n.Stock.Count > 0 ? n.Stock[0] : "escort";
                        list.Add(new NpcOption { Id = "accept", Label = kind == "escort" ? "수락: 마차 호위" : "수락: 현상수배 처치", Enabled = true });
                    }
                    break;
                case NpcKind.Recruit:
                    list.Add(new NpcOption { Id = "recruit", Label = "동료로 맞이한다 (무료)", Enabled = true });
                    break;
                case NpcKind.Pilgrim:
                    list.Add(new NpcOption { Id = "pray", Label = "치유를 부탁한다 (주변 2칸 아군 체력 +6)", Enabled = n.NpcCooldown <= 0 });
                    break;
                case NpcKind.DarkMerchant:
                    AddDarkMerchantOptions(n, list);
                    break;
                case NpcKind.Shrine:
                    list.Add(new NpcOption { Id = "bless", Label = "축복을 받는다 (주변 2칸 아군 공격력 +1 3턴 · 보호막 3)", Enabled = n.NpcCooldown <= 0 });
                    break;
                case NpcKind.Bandit:
                    list.Add(new NpcOption { Id = "toll", Label = $"통행료를 낸다 — {Database.BanditToll} 골드 (도적들이 물러남)", Enabled = Gold >= Database.BanditToll });
                    list.Add(new NpcOption { Id = "fight", Label = "거절한다 (싸움)", Enabled = true });
                    break;
            }
            list.Add(new NpcOption { Id = "leave", Label = "떠난다", Enabled = true });
            return list;
        }

        /// <summary>선택지를 고른다: 아군의 대사 → 결과 → NPC의 대답 순으로 대화가 이어진다.</summary>
        public void ChooseNpcOption(string id)
        {
            if (ActiveNpc == null || npcEnding || !DialogChoosing) return;
            int mark = Dialog.Count;
            PlayerSay(PlayerLineFor(id, ActiveNpc));
            ChooseNpcOptionCore(id);
            if (ActiveNpc != null && Dialog.Count > mark) { DialogIndex = mark; DialogLineAt = Time.unscaledTime; }
        }

        void ChooseNpcOptionCore(string id)
        {
            var n = ActiveNpc;
            var t = NpcTalker;
            if (n == null || n.Dead || t == null || t.Dead || !CanControl) { CloseNpc(); return; }
            AudioManager.Sfx(Sounds.Click, 0.6f);
            if (id == "leave") { NpcLine = NpcFarewell(n); npcEnding = true; return; }

            if (id.StartsWith("pact") && int.TryParse(id.Substring(4), out int pidx))
            {
                NpcLine = DoPact(n, pidx) ? DarkPactReplies[Random.Range(0, DarkPactReplies.Length)] : "그 몸으로는... 대가를 치를 수 없겠군.";
                return;
            }
            if (id.StartsWith("buy") && int.TryParse(id.Substring(3), out int iidx) && n.Stock != null && iidx < n.Stock.Count && ItemDb.Get(n.Stock[iidx]) != null)
            {
                var it = ItemDb.Get(n.Stock[iidx]);
                if (Gold < it.Price) return;
                Gold -= it.Price;
                n.Stock.RemoveAt(iidx);
                GiveItemCard(it, $"상인 -{it.Price} 골드");
                NpcLine = it.Torch ? "어둠 속에선 불이 곧 목숨이지. 잘 챙기게." : "좋은 물건이야. 잘 쓰게.";
                return;
            }
            if (id.StartsWith("buy") && int.TryParse(id.Substring(3), out int idx) && n.Stock != null && idx < n.Stock.Count)
            {
                var c = Database.Card(n.Stock[idx]);
                if (c == null || UniqueBlocked(c)) return;
                int price = MerchantPrice(c);
                if (Gold < price) return;
                Gold -= price;
                n.Stock.RemoveAt(idx);
                AddToHand(c);
                AddLog($"상인에게서 {c.Name} 카드 구매 (-{price} 골드)");
                NpcLine = "좋은 선택이야. 또 오게.";
                Achievements.Unlock("merchant");
                return;
            }
            switch (id)
            {
                case "gems":
                    if (Gold < Database.MerchantGemPrice) return;
                    Gold -= Database.MerchantGemPrice;
                    GainGems(t, Database.MerchantGemCount, $"상인에게서 구매 (-{Database.MerchantGemPrice} 골드)");
                    NpcLine = "반짝이는 다운잼이지. 유닛들이 굶지 않게 하라고.";
                    break;
                case "potion":
                    if (Gold < Database.MerchantPotion) return;
                    Gold -= Database.MerchantPotion;
                    HealUnit(t, t.MaxHp);
                    Art.Vfx("vfx_heal", t.transform.position + Vector3.up * 0.2f, 0.35f, 1.5f, root);
                    AddLog($"{t.Def.Name}: 회복 물약 (-{Database.MerchantPotion} 골드)");
                    NpcLine = "한 모금이면 씻은 듯이 낫지.";
                    break;
                case "reroll":
                    if (Gold < Database.MerchantReroll) return;
                    Gold -= Database.MerchantReroll;
                    RestockMerchant(n);
                    NpcLine = "이건 어떤가? 방금 들여온 물건이지.";
                    break;
                case "accept":
                {
                    string kind = n.Stock != null && n.Stock.Count > 0 ? n.Stock[0] : "escort";
                    bool ok = kind == "escort" ? StartEscort(n) : StartBounty(n);
                    NpcLine = ok ? "고맙네! 부탁하지." : "지금은... 길이 막혀 있군. 나중에 다시 오게.";
                    if (ok) npcEnding = true;
                    break;
                }
                case "recruit":
                    n.SetTeam(Team.Player);
                    n.Aggro = true;
                    n.Rolled = true;
                    n.Ap = 0;
                    n.SummonSick = true;
                    n.SetHidden(false);
                    Art.Vfx("vfx_summon", n.transform.position, 0.45f, 2f, root);
                    AddPopup(n, "동료 합류!", new Color(0.5f, 0.85f, 1f));
                    AddLog($"<color=#9fd0ff>{n.Def.Name}이(가) 동료가 되었습니다! (다음 턴부터 행동)</color>");
                    RefreshSynergies();
                    Achievements.Unlock("recruit");
                    NpcLine = "좋아. 오늘부터 내 검은 그대들의 것이다. 앞장서지.";
                    npcEnding = true;
                    break;
                case "pray":
                    if (n.NpcCooldown > 0) return;
                    n.NpcCooldown = 3;
                    foreach (var u in Units.ToArray())
                        if (u.Controllable && !u.Dead && Chebyshev(u.Pos, n.Pos) <= 2) HealUnit(u, 6);
                    Art.Vfx("vfx_holy", n.transform.position + Vector3.up * 0.3f, 0.5f, 2f, root);
                    AddLog($"{n.Def.Name}의 기도: 주변 아군 체력 회복");
                    NpcLine = "상처가 아물기를...";
                    break;
                case "bless":
                    if (n.NpcCooldown > 0) return;
                    n.NpcCooldown = 4;
                    foreach (var u in Units.ToArray())
                    {
                        if (!u.Controllable || u.Dead || Chebyshev(u.Pos, n.Pos) > 2) continue;
                        u.Statuses.Add(new Status { Kind = StatusKind.AtkBuff, Amount = 1, Turns = 3, Label = "축복" });
                        u.Shield += 3;
                        AddPopup(u, "축복!", new Color(0.7f, 0.9f, 1f));
                    }
                    Art.Vfx("vfx_buff", n.transform.position + Vector3.up * 0.4f, 0.5f, 2f, root);
                    AddLog($"{n.Def.Name}: 주변 아군에게 축복 (공격력 +1, 보호막 3)");
                    NpcLine = "빛이 그대들을 감쌉니다.";
                    break;
                case "toll":
                    if (Gold < Database.BanditToll) return;
                    Gold -= Database.BanditToll;
                    int left = 0;
                    foreach (var b in Units.ToArray())
                    {
                        if (b.Def.Npc != NpcKind.Bandit || b.Team != Team.Enemy || b.Dead || Chebyshev(b.Pos, n.Pos) > 8) continue;
                        RemoveQuietly(b);
                        left++;
                    }
                    AddLog($"<color=#ffd34d>통행료 {Database.BanditToll}골드를 내자 도적 {left}명이 물러났습니다.</color>");
                    Achievements.Unlock("bribe");
                    NpcLine = "흥, 말이 통하는 놈이군. 얘들아, 길 비켜 줘라!";
                    npcEnding = true;
                    break;
                case "fight":
                    foreach (var b in Units)
                        if (b.Def.Npc == NpcKind.Bandit && b.Team == Team.Enemy && Chebyshev(b.Pos, n.Pos) <= 8) { b.Aggro = true; AddPopup(b, "!", Color.yellow); }
                    AddLog("<color=#ff8a5a>도적들이 덤벼듭니다!</color>");
                    NpcLine = "건방진 놈! 얘들아, 쳐라!";
                    npcEnding = true;
                    break;
            }
        }

        /// <summary>보상 없이 맵에서 사라진다 (통행료를 받은 도적, 목적지에 도착한 마차).</summary>
        void RemoveQuietly(Unit u)
        {
            Art.Vfx("vfx_dust", u.transform.position, 0.45f, 2f, root);
            u.Dead = true;
            Units.Remove(u);
            Group.Remove(u);
            if (Selected == u) Selected = null;
            Destroy(u.gameObject);
        }

        void OnNpcKilled(Unit u)
        {
            AddLog($"<color=#aaaaaa>{u.Def.Name}이(가) 쓰러졌습니다...</color>");
            foreach (var q in Quests) if (q.Giver == u) q.Giver = null;
            OnMerchantKilled(u);
        }

        /// <summary>적 턴: 도적은 처음 다가온 아군에게 통행료를 요구하고 한 턴 기다린다.</summary>
        bool BanditDemand(Unit e)
        {
            if (e.Def.Npc != NpcKind.Bandit || e.Aggro) return false;
            if (NearestHostileDistance(e) > AggroRange) return true;   // 멀면 그냥 대기
            if (!e.Talked)
            {
                e.Talked = true;
                if (Seen(e)) AddPopup(e, $"통행료 {Database.BanditToll}골드!", new Color(1f, 0.8f, 0.3f));
                if (e.Def.Id == "bandit_boss")
                    AddLog($"<color=#ffb040>{e.Def.Name}: \"통행료 {Database.BanditToll}골드를 내라!\" — 옆에서 클릭해 대화 (다음 턴엔 덤벼듭니다)</color>");
                return true;
            }
            e.Aggro = true;
            return false;
        }

        // ── 퀘스트 ────────────────────────────────────────
        Quest QuestOf(Unit giver)
        {
            foreach (var q in Quests) if (q.Giver == giver && !q.Done && !q.Failed) return q;
            return null;
        }

        public IEnumerable<Quest> ActiveQuests()
        {
            foreach (var q in Quests) if (!q.Done && !q.Failed) yield return q;
        }

        Quest QuestById(string id)
        {
            foreach (var q in Quests) if (q.Id == id) return q;
            return null;
        }

        /// <summary>마차 호위: 의뢰인 옆에 마차가 나타나고, 18~32칸 떨어진 방이 목적지.</summary>
        bool StartEscort(Unit giver)
        {
            var spot = FreeSpotNear(giver.Pos, 2, false);
            if (!spot.HasValue) return false;
            var dist = Map.DistancesFrom(spot.Value);
            var opts = new List<Vector2Int>();
            Vector2Int far = spot.Value;
            int farD = 0;
            foreach (var kv in dist)
            {
                int r = Map.RoomAt(kv.Key);
                if (r < 0 || !IsFreeTile(kv.Key)) continue;
                if (kv.Value >= 18 && kv.Value <= 32) opts.Add(kv.Key);
                if (kv.Value <= 40 && kv.Value > farD) { farD = kv.Value; far = kv.Key; }
            }
            var dest = opts.Count > 0 ? opts[Random.Range(0, opts.Count)] : far;
            if (dest == spot.Value) return false;

            var q = new Quest { Id = "q" + (++questSeq), Kind = QuestKind.Escort, Title = "마차 호위", Giver = giver, Dest = dest };
            var wagon = SpawnUnit(Database.Unit("wagon"), Team.Player, spot.Value);
            wagon.Rolled = true;
            wagon.QuestId = q.Id;
            q.Target = wagon;
            q.Marker = MakeQuestMarker(dest);
            Quests.Add(q);
            giver.QuestId = q.Id;
            StartCoroutine(PopIn(wagon));
            AddLog($"<color=#ffd34d>퀘스트 수락 — 마차 호위</color>: 금빛 표시까지 마차를 데려가세요. 아군이 {Database.WagonEscortRange}칸 안에 있으면 매 턴 {Database.WagonSteps}칸씩 움직입니다.");
            return true;
        }

        /// <summary>현상수배: 의뢰인에게서 15~40칸 떨어진 방에 강화된 괴물이 나타난다.</summary>
        bool StartBounty(Unit giver)
        {
            var rooms = new List<int>();
            for (int i = 0; i < Map.Rooms.Count; i++)
            {
                if (i == Map.SpawnRoom) continue;
                var c = Map.Rooms[i].center;
                int d = Manhattan(new Vector2Int((int)c.x, (int)c.y), giver.Pos);
                if (d >= 15 && d <= 40) rooms.Add(i);
            }
            if (rooms.Count == 0) for (int i = 0; i < Map.Rooms.Count; i++) if (i != Map.SpawnRoom) rooms.Add(i);
            Vector2Int? spot = null;
            for (int tries = 0; tries < 10 && !spot.HasValue && rooms.Count > 0; tries++)
            {
                var r = Map.Rooms[rooms[Random.Range(0, rooms.Count)]];
                var p = new Vector2Int(Random.Range(r.x, r.xMax), Random.Range(r.y, r.yMax));
                if (IsFreeTile(p)) spot = p;
            }
            if (!spot.HasValue) return false;
            float t = Mathf.Max(0.6f, TierAtPos(spot.Value));
            var def = Database.Unit(PickSpawnEnemy(t));
            var m = SpawnUnit(def, Team.Enemy, spot.Value);
            m.Tier = t;
            ApplyDistanceScaling(m);
            m.BonusMaxHp += 8;
            m.BonusAtk += 1;
            m.Hp = m.MaxHp;
            m.Tier = t;
            var q = new Quest { Id = "q" + (++questSeq), Kind = QuestKind.Bounty, Title = "현상수배", Giver = giver, Target = m };
            m.QuestId = q.Id;
            Quests.Add(q);
            giver.QuestId = q.Id;
            AddLog($"<color=#ffd34d>퀘스트 수락 — 현상수배</color>: 강화된 {def.Name}(체력 {m.MaxHp})을(를) 처치하세요. 미니맵에 금빛으로 표시됩니다.");
            return true;
        }

        GameObject MakeQuestMarker(Vector2Int p)
        {
            var go = new GameObject("QuestMarker");
            go.transform.SetParent(root, false);
            go.transform.position = GridToWorld(p);
            Gfx.Prim(PrimitiveType.Cylinder, go.transform, new Vector3(0, 0.6f, 0), new Vector3(0.08f, 0.6f, 0.08f), new Color(0.35f, 0.25f, 0.15f), false);
            var flag = Gfx.Prim(PrimitiveType.Cube, go.transform, new Vector3(0.18f, 1.05f, 0), new Vector3(0.34f, 0.22f, 0.03f), new Color(1f, 0.8f, 0.25f), false, 1.5f, "Flag");
            flag.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Gfx.PointLight(go.transform, new Vector3(0, 1.1f, 0), new Color(1f, 0.85f, 0.4f), 3f, 1.6f);
            return go;
        }

        /// <summary>플레이어 턴 시작: 호위 중인 마차가 목적지로 움직인다.</summary>
        IEnumerator AdvanceWagons()
        {
            foreach (var q in new List<Quest>(Quests))
            {
                if (q.Kind != QuestKind.Escort || q.Done || q.Failed || IsOver) continue;
                var w = q.Target;
                if (w == null || w.Dead) continue;
                bool escorted = false;
                foreach (var u in Units)
                    if (u.Controllable && !u.Dead && Chebyshev(u.Pos, w.Pos) <= Database.WagonEscortRange) { escorted = true; break; }
                if (IsNight) { AddPopup(w, "밤에는 쉬어 가요", new Color(0.6f, 0.7f, 1f)); continue; }   // 밤: 마차 정지
                if (!escorted) { AddPopup(w, "호위가 필요해요!", new Color(1f, 0.85f, 0.4f)); continue; }

                List<Vector2Int> path = null;
                for (int pass = 0; pass < 2 && path == null; pass++)
                {
                    var dist = new Dictionary<Vector2Int, int>();
                    var par = new Dictionary<Vector2Int, Vector2Int>();
                    ComputeReach(w, 400, dist, par, pass == 0);
                    if (dist.ContainsKey(q.Dest)) path = BuildPath(q.Dest, par, w.Pos);
                }
                if (path == null) { AddPopup(w, "길이 막혔어요!", new Color(1f, 0.6f, 0.4f)); continue; }
                int k = Mathf.Min(Database.WagonSteps, path.Count);
                while (k > 0 && UnitAtLayer(path[k - 1], false) != null) k--;
                if (k > 0)
                {
                    if (Seen(w)) LookAtTile(w.Pos);
                    yield return MoveAlong(w, path.GetRange(0, k));
                }
                if (!w.Dead && w.Pos == q.Dest) CompleteQuest(q);
            }
        }

        void CompleteQuest(Quest q)
        {
            if (q.Done || q.Failed) return;
            q.Done = true;
            int gold = q.Kind == QuestKind.Escort ? Database.EscortReward : Database.BountyReward;
            if (q.Kind == QuestKind.Bounty && IsNight) gold = Mathf.RoundToInt(gold * Database.NightBountyMult);   // 밤 사냥 보너스
            Gold += gold;
            GainGems(q.Target != null && !q.Target.Dead ? q.Target : PortalUnit, Database.QuestGems, "퀘스트 보상");
            DrawCard("퀘스트 보상");
            if (q.Kind == QuestKind.Escort && q.Target != null && !q.Target.Dead)
            {
                AddPopup(q.Target, $"도착! +{gold} 골드", new Color(1f, 0.85f, 0.3f), true);
                RemoveQuietly(q.Target);
            }
            if (q.Marker != null) Destroy(q.Marker);
            AudioManager.Sfx(Sounds.ChestOpen, 0.9f);
            AddLog($"<color=#ffd34d>퀘스트 완료 — {q.Title}! +{gold} 골드 + 보상 카드</color>");
            if (q.Giver != null && !q.Giver.Dead) OfferQuest(q.Giver);   // 새 의뢰
            Achievements.Unlock("quest");
        }

        void OnWagonDestroyed(Unit w)
        {
            var q = QuestById(w.QuestId);
            if (q == null || q.Done) return;
            q.Failed = true;
            if (q.Marker != null) Destroy(q.Marker);
            AddLog("<color=#ff7a6a>퀘스트 실패 — 마차가 부서졌습니다.</color>");
            if (q.Giver != null && !q.Giver.Dead) OfferQuest(q.Giver);
        }

        void OnBountyKilled(Unit m)
        {
            var q = QuestById(m.QuestId);
            if (q != null && q.Kind == QuestKind.Bounty) CompleteQuest(q);
        }

        /// <summary>퀘스트 진행 상황 한 줄 (UI).</summary>
        public string QuestStatus(Quest q)
        {
            if (q.Kind == QuestKind.Escort)
            {
                var w = q.Target;
                if (w == null || w.Dead) return "마차 호위 — 실패";
                return $"마차 호위 — 목적지까지 {Manhattan(w.Pos, q.Dest)}칸 · 마차 체력 {w.Hp}/{w.MaxHp}";
            }
            var m = q.Target;
            return m == null || m.Dead ? "현상수배 — 완료" : $"현상수배 — {m.Def.Name} 처치 (체력 {m.Hp}/{m.MaxHp})";
        }
    }
}
