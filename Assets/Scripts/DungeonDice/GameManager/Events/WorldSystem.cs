using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    public enum QuestKind { Escort, Bounty, Slay, Scout }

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
        public int Need, Count, Until;   // 소탕: 처치 수 · 소탕/정찰: 이 턴까지
    }

    /// <summary>
    /// 살아 있는 던전.
    /// - 몬스터 둥지: 아군이 반경 안에 들어오면 깨어나 몇 턴마다 몬스터를 낳는다. 본진에서 멀수록 강하고 보상이 크다.
    /// - 벽/빈 방 기습: 가끔 아군 근처 벽에서, 또는 처음 들어간 빈 방에서 적이 튀어나온다.
    /// - 대치: 오래(20턴) 싸우지 않으면 강력한 추적자가 나타나 제단으로 돌진한다 (보상 없음).
    /// - NPC: 떠돌이 상인, 의뢰인(마차 호위 / 현상수배), 떠돌이 검객(영입), 순례자(치유), 도적(적대, 통행료).
    /// </summary>
    public class WorldSystem
    {
        readonly GameManager gm;
        public WorldSystem(GameManager gm) { this.gm = gm; }

        internal int nextUid, buildingsBuilt, questSeq;
        internal int lastEngageTurn;
        internal Unit stalker;
        internal readonly HashSet<int> enteredRooms = new HashSet<int>();
        internal Dictionary<Vector2Int, int> portalDist;
        internal int maxPortalDist = 1;

        public readonly List<Quest> Quests = new List<Quest>();
        public Unit Stalker => stalker != null && !stalker.Dead ? stalker : null;
        /// <summary>마지막 교전 이후 지난 턴 수.</summary>
        public int TurnsWithoutFight => Mathf.Max(0, gm.Turn - lastEngageTurn);

        // 화면 중앙 큰 알림 (추적자 출현 등)
        public string AlertTitle { get; internal set; }
        public string AlertText { get; internal set; }
        public float AlertTime { get; internal set; } = -100f;

        internal void ResetWorldState()
        {
            gm.OrderSystem.Group.Clear();
            Quests.Clear();
            lastEngageTurn = 0;
            stalker = null;
            enteredRooms.Clear();
            ActiveNpc = null;
            NpcTalker = null;
            gm.OrderSystem.DisarmMode = false;
            gm.DevTools.DevKillMode = false;
            buildingsBuilt = 0;
            nextUid = 0;
            questSeq = 0;
            wallBurstDry = 0;
            portalDist = null;
            gm.DayNightSystem.cinematic = false;
            gm.DayNightSystem.lightRoutine = null;
            gm.InteractSystem.ClearSilhouettes();
            gm.InteractSystem.playerTraps.Clear();
            gm.BossGimmickSystem.ResetState();
            gm.mimicRevealed.Clear();
            gm.InteractSystem.PushMode = false;
            gm.InteractSystem.DevSpawnDef = null;
            gm.InteractSystem.turnStarting = false;
            gm.DayNightSystem.revealSpots.Clear();
            gm.DayNightSystem.fogSnapshot = null;
            if (gm.OrderSystem.arrowMesh != null) UnityEngine.Object.Destroy(gm.OrderSystem.arrowMesh);
            gm.OrderSystem.arrowMesh = null;
            AlertTime = -100f;
        }

        internal void ShowAlert(string title, string text)
        {
            AlertTitle = title;
            AlertText = text;
            AlertTime = Time.time;
            // 첫 판 안내: 처음 맞는 상황
            if (gm.ui != null)
            {
                if (title.Contains("밤이 찾아")) gm.ui.Tutorial("night");
                else if (title.Contains("웨이브 #") && title.StartsWith("⚠")) gm.ui.Tutorial("wave");
                else if (title == "거대 웜") gm.ui.Tutorial("worm");
            }
        }

        // ── 본진으로부터의 거리 (티어) ────────────────────
        internal void InitDistances()
        {
            portalDist = gm.Map.DistancesFrom(gm.Map.Portal);
            maxPortalDist = 1;
            foreach (var d in portalDist.Values) if (d > maxPortalDist) maxPortalDist = d;
            gm.BalanceSystem.InitFloorTiers();
            foreach (var u in gm.Units)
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
        internal void ApplyDistanceScaling(Unit u)
        {
            if (u.DistScaled || u.Team != Team.Enemy || u.Def.IsBuilding) return;
            u.DistScaled = true;
            if (RunConfig.Current.Easy)   // 쉬움: 보스 포함 모든 적
            {
                u.BonusMaxHp -= Mathf.RoundToInt(u.Def.MaxHp * Database.EasyHpCut);
                if (u.Def.Atk > 1) u.BonusAtk -= 1;
            }
            if (u.Def.Boss || u.Def.NoReward) { u.Hp = u.MaxHp; return; }
            float t = TierAt(u);
            int hp = Mathf.RoundToInt(u.Def.MaxHp * Database.DistHpScale * t);
            int atk = Mathf.RoundToInt(u.Def.Atk * Database.DistAtkScale * t);
            u.BonusMaxHp += hp;
            u.BonusAtk += atk;
            u.Hp = u.MaxHp;
        }

        /// <summary>거리 강화 수치 (%): 체력/보상.</summary>
        public int DistStrengthPct(Unit u) => u.Team == Team.Enemy && u.DistScaled && !u.Def.Boss && !u.Def.NoReward ? Mathf.RoundToInt(TierAt(u) * Database.DistHpScale * 100f) : 0;
        public int DistRewardPct(Unit u) => u.Team == Team.Enemy && u.DistScaled && !u.Def.Boss && !u.Def.NoReward ? Mathf.RoundToInt(TierAt(u) * Database.DistRewardScale * 100f) : 0;

        /// <summary>본진에서 이 칸까지 걸음 수 비율 (0 = 본진, 1 = 가장 먼 곳).</summary>
        public float TierAtPos(Vector2Int p)
        {
            if (gm.Map.MultiFloor && gm.BalanceSystem.localTier != null && gm.BalanceSystem.localTier.Count > 0) return gm.BalanceSystem.FloorTier(p);   // 다층: 위층일수록 강함
            if (portalDist != null && portalDist.TryGetValue(p, out int d)) return Mathf.Clamp01(d / (float)maxPortalDist);
            return Mathf.Clamp01(gm.Map.FloorDist(p, gm.Map.Portal) / (float)Mathf.Max(1, gm.Map.FloorRects[0].width + gm.Map.FloorRects[0].height) * 1.6f);
        }

        internal float TierAt(Unit u) => u.Tier > 0f ? u.Tier : TierAtPos(u.Pos);

        /// <summary>p 주변 r칸 이내에서 가장 가까운 빈 칸.</summary>
        internal Vector2Int? FreeSpotNear(Vector2Int p, int r, bool flying)
        {
            for (int d = 1; d <= r; d++)
            {
                var opts = new List<Vector2Int>();
                for (int dx = -d; dx <= d; dx++)
                for (int dy = -d; dy <= d; dy++)
                {
                    var q = p + new Vector2Int(dx, dy);
                    if (GameManager.Chebyshev(q, p) == d && gm.AbilitySystem.IsFreeTile(q, flying)) opts.Add(q);
                }
                if (opts.Count > 0) return opts[Random.Range(0, opts.Count)];
            }
            return null;
        }

        // ── 적 생성 (둥지 / 벽 / 빈 방) ───────────────────
        /// <summary>몬스터가 튀어나온다 (먼지 + 흔들림). why: "벽 속에서" 등.</summary>
        internal Unit SpawnBurst(Vector2Int p, string why, Unit from = null, float tier = -1f)
        {
            float t = tier >= 0f ? tier : TierAtPos(p);
            // 튀어나오는 몬스터: 일반 / 등급 / 아주 드물게 황금 고블린 (보스는 맵 생성 때만)
            var (sid, sgrade) = TacticsSystem.ParseMonster(TacticsSystem.PickMonster(t, false, false));
            if (System.Array.IndexOf(Database.RoomBosses, sid) >= 0 || System.Array.IndexOf(Database.AreaBosses, sid) >= 0) sid = gm.DayNightSystem.PickSpawnEnemy(t);
            if (sid != "gold_goblin" && sgrade == 0) sid = gm.DayNightSystem.PickSpawnEnemy(t);
            var def = Database.Unit(sid);
            if (def == null) return null;
            var m = gm.SpawnUnit(def, Team.Enemy, p);
            gm.TacticsSystem.SetupMonster(m, sgrade);
            m.Aggro = true;
            m.Tier = t;
            m.SpawnedBy = from;
            ApplyDistanceScaling(m);   // 먼 곳: 강화된 개체
            bool seen = gm.FogSystem.Seen(m);
            if (seen)
            {
                // 소환: 마법 폭발 / 벽에서 튀어나옴: 둥근 먼지 구름 대신 돌 파편 + 흙먼지 분사 (Debris에서 돌 파편 이펙트)
                if (from != null) Art.Vfx("vfx_summon", GameManager.GridToWorld(p), 0.5f, 2f, gm.root);
                else Art.VfxDir("vfx_sand", GameManager.GridToWorld(p) + Vector3.up * 0.2f, Vector3.up, 0.7f, 1.5f, gm.root);
                gm.AddPopup(m, from != null ? "출현!" : "튀어나왔다!", new Color(1f, 0.55f, 0.4f));
                gm.StartCoroutine(gm.AbilitySystem.PopIn(m));
                if (from == null) { gm.BoardBuilder.Shake(0.2f); AudioManager.Sfx(Sounds.WallBreak, 0.5f); gm.StartCoroutine(gm.BoardBuilder.Debris(GameManager.GridToWorld(p))); }
            }
            gm.AddLog($"<color=#ff8a5a>{why} {def.Name}이(가) 나타났습니다!</color>" + (seen ? "" : " (어둠 속)"));
            return m;
        }

        /// <summary>적 턴 끝: 몬스터 둥지 작동 + 가끔 벽에서 적이 튀어나옴.</summary>
        internal IEnumerator SpawnPhase()
        {
            foreach (var n in gm.Units.FindAll(x => x.Team == Team.Enemy && x.Def.IsSpawner))
            {
                if (n.Dead || gm.IsOver) continue;
                bool near = false;
                foreach (var u in gm.Units)
                    if (u.IsPlayer && !u.IsBuilding && !u.Dead && GameManager.Chebyshev(u.Pos, n.Pos) <= Database.SpawnerRadius) { near = true; break; }
                if (!near) continue;
                if (!n.SpawnerActive)
                {
                    n.SpawnerActive = true;
                    n.SpawnCooldown = 0;
                    if (gm.FogSystem.Seen(n)) gm.AddPopup(n, "꿈틀!", new Color(0.85f, 0.45f, 1f));
                    gm.AddLog("<color=#d080ff>몬스터 둥지가 깨어났습니다! 부수기 전까지 몬스터를 낳습니다.</color>");
                }
                if (n.SpawnCooldown > 0) { n.SpawnCooldown--; continue; }
                int kids = 0;
                foreach (var u in gm.Units) if (u.SpawnedBy == n && !u.Dead) kids++;
                if (kids >= Database.SpawnerMaxChildren || EnemiesNear(n.Pos, 14) >= Database.MaxEnemiesOnMap / 3) continue;   // 맵 전체가 아니라 주변 적 수로 제한
                var spot = FreeSpotNear(n.Pos, 2, false);
                if (!spot.HasValue) continue;
                SpawnBurst(spot.Value, "몬스터 둥지에서", n, n.Tier);
                n.SpawnCooldown = Database.SpawnerInterval - 1;
                if (gm.FogSystem.Seen(n)) yield return new WaitForSeconds(0.3f);
            }

            // 벽 기습: 맵 전체 적 수가 아니라 아군 주변의 적 수로 제한한다 (처음부터 맵에 적이 많아 기습이 사라지던 문제).
            // 한동안 기습이 없으면 확률이 조금씩 오른다.
            if (gm.Turn >= 3 && EventTuning.WallBurstOn && !gm.TestSceneSetup.EventsBlockedByTest)
            {
                float chance = (EventTuning.WallBurstPct / 100f + wallBurstDry * Database.WallBurstRamp) * (gm.DayNightSystem.IsNight ? 2f : 1f) * Database.Pressure;
                var players = gm.Units.FindAll(u => u.Controllable && !u.Dead && !u.IsBuilding);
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
                            if (gm.FogSystem.IsVisible(spot.Value)) yield return new WaitForSeconds(0.4f);
                        }
                    }
                }
                wallBurstDry = burst ? 0 : wallBurstDry + 1;
            }
        }

        internal int wallBurstDry;   // 벽 기습이 없었던 적 턴 수

        internal int EnemiesNear(Vector2Int p, int r)
        {
            int n = 0;
            foreach (var u in gm.Units)
                if (u.Team == Team.Enemy && !u.Dead && !u.IsBuilding && gm.Map.FloorDist(u.Pos, p) <= r) n++;
            return n;
        }

        /// <summary>벽 기습 위치는 본진에서 GenTuning.WallBurstMinDist(기본 10) 이상 떨어져야 한다 (다른 층은 계단을 거친 거리).</summary>
        internal bool FarFromPortal(Vector2Int q) => gm.Map.FloorDist(q, gm.Map.Portal) >= GenTuning.WallBurstMinDist;

        /// <summary>아군 근처(2~5칸)의 벽에 붙은 빈 바닥 칸 (본진에서 멀리).</summary>
        internal Vector2Int? WallBurstSpot(Vector2Int center)
        {
            var opts = new List<Vector2Int>();
            for (int dx = -5; dx <= 5; dx++)
            for (int dy = -5; dy <= 5; dy++)
            {
                var q = center + new Vector2Int(dx, dy);
                int d = GameManager.Manhattan(q, center);
                if (d < 2 || d > 5 || !gm.AbilitySystem.IsFreeTile(q) || gm.Map.Get(q) == TileType.Spawn || gm.Map.BossRoom.Contains(q) || gm.Map.Links.ContainsKey(q) || gm.Map.FloorOf(q) != gm.Map.FloorOf(center)) continue;
                if (!FarFromPortal(q)) continue;   // 본진 가까이에서는 튀어나오지 않음
                bool wall = false;
                foreach (var dir in BoardBuilder.Dirs) if (gm.Map.Get(q + dir) == TileType.Wall) { wall = true; break; }
                if (wall) opts.Add(q);
            }
            return opts.Count > 0 ? opts[Random.Range(0, opts.Count)] : (Vector2Int?)null;
        }

        /// <summary>아군이 처음 들어간 빈 방: 가끔 벽에서 적이 튀어나온다.</summary>
        internal void CheckRoomEnter(Unit u, Vector2Int p)
        {
            int r = gm.Map.RoomAt(p);
            if (r < 0 || r == gm.Map.SpawnRoom || !enteredRooms.Add(r)) return;
            gm.FloorGoalSystem.Progress(2, p);
            if (gm.Map.RoomThemeOf.TryGetValue(r, out var th))
            {
                gm.AddLog($"<color=#d8b0ff>{RoomThemes.Names[(int)th]}</color>에 들어섰습니다 — {RoomThemes.Desc[(int)th]}");
                gm.AddPopup(u, RoomThemes.Names[(int)th], new Color(0.85f, 0.7f, 1f));
            }
            var room = gm.Map.Rooms[r];
            foreach (var e in gm.Units) if (e.Team == Team.Enemy && !e.Dead && room.Contains(e.Pos)) return;   // 이미 적이 있는 방
            if (gm.Turn < 2 || EnemiesNear(p, 12) >= Database.WallBurstLocalCap || Random.value >= EventTuning.RoomAmbushPct / 100f * Database.Pressure) return;
            int count = Random.value < 0.35f ? 2 : 1;
            var opts = new List<Vector2Int>();
            foreach (var q in room.allPositionsWithin)
            {
                if (!gm.AbilitySystem.IsFreeTile(q) || GameManager.Manhattan(q, p) < 2 || !FarFromPortal(q)) continue;
                foreach (var dir in BoardBuilder.Dirs) if (gm.Map.Get(q + dir) == TileType.Wall) { opts.Add(q); break; }
            }
            for (int i = 0; i < count && opts.Count > 0; i++)
            {
                int k = Random.Range(0, opts.Count);
                SpawnBurst(opts[k], "빈 방의 벽 속에서");
                opts.RemoveAt(k);
            }
        }

        internal void OnNestDestroyed(Unit n)
        {
            float t = TierAt(n);
            int gold = 2 + Mathf.RoundToInt(5f * t);
            gm.Gold += gold;
            gm.AddPopup(n, $"둥지 파괴! +{gold} 골드", new Color(1f, 0.85f, 0.3f), true);
            gm.AddLog($"<color=#ffd34d>몬스터 둥지 파괴! +{gold} 골드 + 카드</color>");
            gm.RunEventSystem.GainRes(n, 0, 2, 2);
            gm.CardSystem.DrawCard("둥지 보상");
            gm.StartCoroutine(gm.BoardBuilder.Debris(n.transform.position));
            Achievements.Unlock("nest");
        }

        // ── 빈 방 건설 (전초 기지) ────────────────────────
        /// <summary>몬스터가 없는 빈 방 안, 아군 유닛이 들어가 있는 방의 보이는 빈 칸.</summary>
        internal bool EmptyRoomBuildTile(Vector2Int p, out string why)
        {
            why = null;
            int r = gm.Map.RoomAt(p);
            if (r < 0) { why = "방 안에만 지을 수 있습니다 (복도 불가)"; return false; }
            if (gm.Map.Rooms[r].Overlaps(gm.Map.BossRoom)) { why = "보스룸에는 지을 수 없습니다"; return false; }
            if (!gm.FogSystem.IsVisible(p)) { why = "보이는 칸이어야 합니다"; return false; }
            var room = gm.Map.Rooms[r];
            bool ally = false;
            foreach (var u in gm.Units)
            {
                if (u.Dead || !room.Contains(u.Pos)) continue;
                if (u.Team == Team.Enemy) { why = "방 안에 몬스터가 있습니다 — 먼저 처치하세요"; return false; }
                if (u.Controllable) ally = true;
            }
            if (!ally) { why = "아군 유닛이 그 방에 들어가 있어야 합니다"; return false; }
            return true;
        }

        /// <summary>빈 방 건설 후보: 아군 유닛이 있는 방의 모든 칸.</summary>
        internal IEnumerable<Vector2Int> EmptyRoomCandidates()
        {
            var seen = new HashSet<int>();
            foreach (var u in gm.Units)
            {
                if (!u.Controllable || u.Dead) continue;
                int r = gm.Map.RoomAt(u.Pos);
                if (r < 0 || !seen.Add(r)) continue;
                foreach (var p in gm.Map.Rooms[r].allPositionsWithin) yield return p;
            }
        }

        // ── 대치 → 추적자 ─────────────────────────────────
        internal IEnumerator CheckStalemate()
        {
            if (Stalker != null || gm.IsOver) yield break;
            int idle = TurnsWithoutFight;
            if (idle == Database.StalemateWarn)
                gm.AddLog($"<color=#c080ff>던전이 술렁입니다... {Database.StalemateTurns - idle}턴 안에 싸우지 않으면 무언가가 깨어납니다.</color>");
            if (idle < Database.StalemateTurns) yield break;
            yield return SpawnStalker();
        }

        internal IEnumerator SpawnStalker()
        {
            var def = Database.Unit("stalker");
            Vector2Int best = gm.Map.BossSpawn;
            int bestD = -1;
            if (portalDist != null)
                foreach (var kv in portalDist)
                    if (kv.Value > bestD && gm.AbilitySystem.IsFreeTile(kv.Key) && !gm.Map.BossRoom.Contains(kv.Key)) { bestD = kv.Value; best = kv.Key; }
            if (!gm.AbilitySystem.IsFreeTile(best)) { var s = FreeSpotNear(best, 4, false); if (!s.HasValue) yield break; best = s.Value; }
            stalker = gm.SpawnUnit(def, Team.Enemy, best);
            stalker.Aggro = true;
            lastEngageTurn = gm.Turn;
            gm.BoardBuilder.Shake(0.4f);
            AudioManager.Sfx(Sounds.Curse, 0.9f);
            ShowAlert("!!  심연의 추적자  !!", "너무 오래 싸우지 않았습니다 — 추적자가 벽을 부수며 제단으로 향합니다! (처치 보상 없음)");
            gm.AddLog("<color=#c080ff>심연의 추적자가 나타났습니다! 벽을 부수며 본진 제단으로 돌진합니다. (처치해도 보상 없음)</color>");
            // 카메라가 추적자를 비추고 원래 자리로 돌아온다
            yield return gm.DayNightSystem.CinematicLook(stalker.Pos, 2, 1.6f, Mathf.Max(BoardBuilder.MinOrtho, 4.5f), false);
        }

        // ── NPC ───────────────────────────────────────────
        public Unit ActiveNpc { get; internal set; }
        public Unit NpcTalker { get; internal set; }
        internal string npcLine;
        /// <summary>NPC의 지금 대사. 값을 넣으면 대화 기록(Dialog)에 NPC 대사로 쌓인다.</summary>
        public string NpcLine
        {
            get => npcLine;
            internal set
            {
                npcLine = value;
                if (ActiveNpc != null && !string.IsNullOrEmpty(value)) gm.DialogSystem.Dialog.Add(new DialogLine { Player = false, Text = value });
            }
        }

        internal void InitNpc(Unit u)
        {
            switch (u.Def.Npc)
            {
                case NpcKind.Merchant: RestockMerchant(u); break;
                case NpcKind.DarkMerchant: gm.DarkMerchantSystem.RestockDarkMerchant(u); break;
                case NpcKind.QuestGiver: OfferQuest(u); break;
            }
        }

        internal void RestockMerchant(Unit u)
        {
            u.Stock = new List<string>();
            for (int i = 0; i < 3; i++) u.Stock.Add(gm.CardSystem.RandomCard().Id);
            // 아이템도 판다: 횃불은 늘, 그 밖의 아이템 하나는 확률로
            u.Stock.Add("i_torch");
            if (Random.value < 0.6f) { var it = gm.ItemSystem.RandomItem(x => !x.Torch); if (it != null) u.Stock.Add(it.Id); }
        }

        internal void OfferQuest(Unit giver)
        {
            var kinds = gm.DayNightSystem.IsNight ? new[] { "bounty", "slay" } : new[] { "bounty", "escort", "slay", "scout" };   // 밤에는 사냥 의뢰만
            giver.Stock = new List<string> { kinds[Random.Range(0, kinds.Length)] };
            giver.QuestId = null;
        }

        internal void TickNpcs()
        {
            foreach (var u in gm.Units) if (u.IsNpc && u.NpcCooldown > 0) u.NpcCooldown--;
        }

        /// <summary>유닛 옆(대각 포함)의 대화 가능한 NPC.</summary>
        internal Unit AdjacentNpc(Unit u)
        {
            foreach (var n in gm.Units)
            {
                if (n.Dead || GameManager.Chebyshev(n.Pos, u.Pos) > 1 || n == u) continue;
                if (n.IsNpc && n.IsNeutral) return n;
            }
            return null;
        }

        /// <summary>제단처럼 옆에 유닛이 없어도 여는 대화창.</summary>
        internal void OpenDialog(Unit npc, Unit talker)
        {
            ActiveNpc = npc;
            NpcTalker = talker;
            gm.DialogSystem.Dialog.Clear();
            gm.DialogSystem.npcEnding = false;
            NpcLine = NpcGreeting(npc);
            gm.DialogSystem.DialogIndex = 0;
            gm.DialogSystem.DialogLineAt = Time.unscaledTime;
        }

        /// <summary>첫 싸움이 늦지 않게: 본진 층의 가까운 곳에 적이 없으면 약한 적 하나가 본진으로 찾아온다.</summary>
        internal void EnsureFirstFight()
        {
            int floor = gm.Map.FloorOf(gm.Map.Portal);
            foreach (var u in gm.Units)
                if (u.Team == Team.Enemy && !u.IsBuilding && !u.Def.Boss && portalDist.TryGetValue(u.Pos, out int d) && d <= ProgressTuning.FirstFightNear) return;
            var spots = new List<Vector2Int>();
            foreach (var kv in portalDist)
                if (kv.Value >= ProgressTuning.FirstFightMin && kv.Value <= ProgressTuning.FirstFightMax && gm.Map.FloorOf(kv.Key) == floor && gm.AbilitySystem.IsFreeTile(kv.Key) && !gm.Map.BossRoom.Contains(kv.Key) && !gm.Map.Links.ContainsKey(kv.Key)) spots.Add(kv.Key);
            if (spots.Count == 0) return;
            UnitDef def = null;
            for (int i = 0; i < 12 && def == null; i++)
            {
                var c = Database.Unit(DungeonMap.PickEnemy(0f));
                if (c != null && c.MaxHp <= ProgressTuning.FirstFightMaxHp && !c.IsBuilding) def = c;
            }
            def ??= Database.Unit("skeleton");
            var m = gm.SpawnUnit(def, Team.Enemy, spots[Random.Range(0, spots.Count)]);
            gm.TacticsSystem.SetupMonster(m, 0);
            m.Tier = 0.01f;
            ApplyDistanceScaling(m);
            m.Aggro = true;
        }

        /// <summary>NPC 클릭: 옆에 아군 유닛이 있으면 대화창을 연다.</summary>
        internal bool TryTalk(Unit npc)
        {
            Unit talker = null;
            if (gm.Selected != null && gm.Selected.Controllable && GameManager.Chebyshev(gm.Selected.Pos, npc.Pos) <= 1) talker = gm.Selected;
            else foreach (var u in gm.Units) if (u.Controllable && !u.Dead && GameManager.Chebyshev(u.Pos, npc.Pos) <= 1) { talker = u; break; }
            if (talker == null) return false;
            gm.InputController.ClearModes();
            ActiveNpc = npc;
            NpcTalker = talker;
            npc.FaceTowards(talker.transform.position);
            talker.FaceTowards(npc.transform.position);
            npc.Talked = true;
            AudioManager.Sfx(Sounds.Click, 0.6f);
            gm.DialogSystem.Dialog.Clear();
            gm.DialogSystem.npcEnding = false;
            // 대화 시작: (도적/비석이 아니면) 아군이 먼저 말을 건다 → NPC 인사 → NPC의 한마디
            string opener = gm.DialogSystem.PlayerOpener(npc);
            if (opener != null) gm.DialogSystem.PlayerSay(opener);
            NpcLine = NpcGreeting(npc);
            foreach (var extra in gm.DialogSystem.NpcSmallTalk(npc)) NpcLine = extra;
            gm.DialogSystem.DialogIndex = 0;
            gm.DialogSystem.DialogLineAt = Time.unscaledTime;
            return true;
        }

        public void CloseNpc()
        {
            var gone = EncounterSystem.Leaves(ActiveNpc) ? ActiveNpc : null;   // 다 쓴 만남은 사라진다
            ActiveNpc = null;
            if (gone != null) RemoveQuietly(gone);
            NpcTalker = null;
            gm.DialogSystem.Dialog.Clear();
            gm.DialogSystem.DialogIndex = 0;
            gm.DialogSystem.npcEnding = false;
        }

        /// <summary>마우스를 올렸을 때 보이는 NPC 설명.</summary>
        public string NpcHint(Unit n)
        {
            string talk = " — 아군 유닛을 옆에 두고 클릭해서 대화";
            if (EncounterSystem.Is(n)) return gm.EncounterSystem.Hint(n) + talk;
            switch (n.Def.Npc)
            {
                case NpcKind.Merchant: return "상인: 카드·회복 물약 판매" + talk;
                case NpcKind.DarkMerchant: return $"암흑 상인: 대가(체력·공격 등)를 받고 능력을 키워 줌 · 남은 거래 {(n.Stock != null ? n.Stock.Count : 0)}" + talk;
                case NpcKind.QuestGiver: return (QuestOf(n) != null ? "의뢰인: 의뢰 진행 중" : "의뢰인: 호위 · 현상수배 · 소탕 · 정찰 의뢰") + talk;
                case NpcKind.Recruit: return "떠돌이 검객: 동료로 영입 가능" + talk;
                case NpcKind.Pilgrim: return (n.NpcCooldown > 0 ? $"순례자: 기도 대기 {n.NpcCooldown}턴" : "순례자: 주변 아군 치유") + talk;
                case NpcKind.Bandit: return n.HuntTarget != null ? "도적단: 상인을 노리는 중 — 모두 쓰러뜨리면 상인 구출" : n.Aggro ? "도적: 적대 중" : "도적: 적대";
                case NpcKind.Shrine: return (n.NpcCooldown > 0 ? $"축복의 비석: 다시 빛나기까지 {n.NpcCooldown}턴" : "축복의 비석: 주변 2칸 아군 공격력 +1(3턴) · 보호막 3") + talk;
            }
            return "";
        }

        internal string NpcGreeting(Unit n)
        {
            if (n.Def.IsPortal) return "제단의 불꽃이 일렁입니다. 골드를 바치면 힘을 빌려줄 것 같습니다.";
            if (EncounterSystem.Is(n)) return gm.EncounterSystem.Greeting(n);
            switch (n.Def.Npc)
            {
                case NpcKind.Merchant: return "어서 오게, 모험가. 던전 깊은 곳에서 건진 물건들이야. 골드만 있으면 뭐든 팔지.";
                case NpcKind.DarkMerchant: return n.Stock != null && n.Stock.Count > 0
                    ? "흐흐... 골드? 그런 건 필요 없네. 내가 원하는 건 조금 더... 피와 살에 가까운 것이지."
                    : "오늘 장사는 끝났네. 그대들의 '대가'는 충분히 받았으니까. 크크...";
                case NpcKind.QuestGiver:
                {
                    var q = QuestOf(n);
                    if (q != null && q.Kind == QuestKind.Slay) return $"아직 {q.Need - q.Count}마리 남았네. 서둘러 주게.";
                    if (q != null && q.Kind == QuestKind.Scout) return "표시해 둔 곳까지 누구든 보내 주게. 살아 돌아오는 건 덤일세.";
                    if (q != null) return q.Kind == QuestKind.Escort ? "마차를 무사히 목적지까지 데려다주게. 호위가 곁에 있어야 마차가 움직인다네."
                                                                    : $"{(q.Target != null ? q.Target.Def.Name : "그 녀석")}을(를) 처치해 주게. 지도에 표시해 두었네.";
                    string kind = n.Stock != null && n.Stock.Count > 0 ? n.Stock[0] : "escort";
                    if (kind == "slay") return $"괴물이 너무 많아. {ContentTuning.SlayTurns}턴 안에 아무 놈이나 {ContentTuning.SlayNeed}마리 줄여 주면 보답하겠네.";
                    if (kind == "scout") return $"저 너머가 어떤지 알아야겠어. {ContentTuning.ScoutTurns}턴 안에 표시한 곳까지 가 봐 주겠나?";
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
            if (n.Def.IsPortal)
            {
                gm.AltarSystem.AddOptions(list);
                list.Add(new NpcOption { Id = "leave", Label = "물러난다", Enabled = true });
                return list;
            }
            if (EncounterSystem.Is(n)) gm.EncounterSystem.AddOptions(n, NpcTalker, list);
            switch (n.Def.Npc)
            {
                case NpcKind.Merchant:
                    if (n.Stock != null)
                        for (int i = 0; i < n.Stock.Count; i++)
                        {
                            var sit = ItemDb.Get(n.Stock[i]);
                            if (sit != null)
                            {
                                list.Add(new NpcOption { Id = "buy" + i, Label = $"<color=#ffc070>{sit.Name}</color> 아이템 카드 구매 — {sit.Price} 골드", Desc = sit.Desc, Enabled = gm.Gold >= sit.Price });
                                continue;
                            }
                            if (!Database.TryCard(n.Stock[i], out var c)) continue;
                            int price = gm.RunEventSystem.MerchantPrice(c);
                            bool blocked = gm.CardSystem.UniqueBlocked(c);
                            string grade = c.Grade > 0 ? $"[{Grades.Tag(c.Grade)}] " : "";
                            list.Add(new NpcOption { Id = "buy" + i, Label = $"{grade}{c.Name} 카드 구매 — {price} 골드" + (blocked ? " (이미 있음)" : ""), Enabled = gm.Gold >= price && !blocked });
                        }
                    list.Add(new NpcOption { Id = "potion", Label = $"회복 물약 — {Database.MerchantPotion} 골드 ({NpcTalker.Def.Name} 체력 전부 회복)",
                        Enabled = gm.Gold >= Database.MerchantPotion && NpcTalker.Hp < NpcTalker.MaxHp });
                    if (gm.TacticsSystem.GemsOn)
                        list.Add(new NpcOption { Id = "gems", Label = $"다운잼 {Database.MerchantGemCount}개 — {Database.MerchantGemPrice} 골드 (유지비)", Enabled = gm.Gold >= Database.MerchantGemPrice });
                    list.Add(new NpcOption { Id = "reroll", Label = $"다른 물건 보기 — {Database.MerchantReroll} 골드", Enabled = gm.Gold >= Database.MerchantReroll });
                    break;
                case NpcKind.QuestGiver:
                    if (QuestOf(n) == null)
                    {
                        string kind = n.Stock != null && n.Stock.Count > 0 ? n.Stock[0] : "escort";
                        list.Add(new NpcOption { Id = "accept", Label = kind == "escort" ? "수락: 마차 호위" : kind == "slay" ? "수락: 괴물 소탕" : kind == "scout" ? "수락: 정찰" : "수락: 현상수배 처치", Enabled = true });
                    }
                    break;
                case NpcKind.Recruit:
                    list.Add(new NpcOption { Id = "recruit", Label = "동료로 맞이한다 (무료)", Enabled = true });
                    break;
                case NpcKind.Pilgrim:
                    list.Add(new NpcOption { Id = "pray", Label = "치유를 부탁한다 (주변 2칸 아군 체력 +6)", Enabled = n.NpcCooldown <= 0 });
                    break;
                case NpcKind.DarkMerchant:
                    gm.DarkMerchantSystem.AddDarkMerchantOptions(n, list);
                    break;
                case NpcKind.Shrine:
                    list.Add(new NpcOption { Id = "bless", Label = "축복을 받는다 (주변 2칸 아군 공격력 +1 3턴 · 보호막 3)", Enabled = n.NpcCooldown <= 0 });
                    break;
                case NpcKind.Bandit:
                    list.Add(new NpcOption { Id = "toll", Label = $"통행료를 낸다 — {Database.BanditToll} 골드 (도적들이 물러남)", Enabled = gm.Gold >= Database.BanditToll });
                    list.Add(new NpcOption { Id = "fight", Label = "거절한다 (싸움)", Enabled = true });
                    break;
            }
            list.Add(new NpcOption { Id = "leave", Label = "떠난다", Enabled = true });
            return list;
        }

        /// <summary>선택지를 고른다: 아군의 대사 → 결과 → NPC의 대답 순으로 대화가 이어진다.</summary>
        public void ChooseNpcOption(string id)
        {
            if (ActiveNpc == null || gm.DialogSystem.npcEnding || !gm.DialogSystem.DialogChoosing) return;
            int mark = gm.DialogSystem.Dialog.Count;
            gm.DialogSystem.PlayerSay(gm.DialogSystem.PlayerLineFor(id, ActiveNpc));
            ChooseNpcOptionCore(id);
            if (ActiveNpc != null && gm.DialogSystem.Dialog.Count > mark) { gm.DialogSystem.DialogIndex = mark; gm.DialogSystem.DialogLineAt = Time.unscaledTime; }
        }

        internal void ChooseNpcOptionCore(string id)
        {
            var n = ActiveNpc;
            var t = NpcTalker;
            if (n == null || n.Dead || t == null || t.Dead || !gm.CanControl) { CloseNpc(); return; }
            AudioManager.Sfx(Sounds.Click, 0.6f);
            if (id == "leave") { NpcLine = gm.DialogSystem.NpcFarewell(n); gm.DialogSystem.npcEnding = true; return; }

            if (n.Def.IsPortal) { string reply = gm.AltarSystem.Choose(id); if (reply != null) NpcLine = reply; return; }
            if (EncounterSystem.Is(n)) { string reply = gm.EncounterSystem.Choose(n, t, id); if (reply != null) NpcLine = reply; return; }
            if (id.StartsWith("pact") && int.TryParse(id.Substring(4), out int pidx))
            {
                NpcLine = gm.DarkMerchantSystem.DoPact(n, pidx) ? DarkMerchantSystem.DarkPactReplies[Random.Range(0, DarkMerchantSystem.DarkPactReplies.Length)] : "그 몸으로는... 대가를 치를 수 없겠군.";
                return;
            }
            if (id.StartsWith("buy") && int.TryParse(id.Substring(3), out int iidx) && n.Stock != null && iidx < n.Stock.Count && ItemDb.Get(n.Stock[iidx]) != null)
            {
                var it = ItemDb.Get(n.Stock[iidx]);
                if (gm.Gold < it.Price) return;
                gm.Gold -= it.Price;
                n.Stock.RemoveAt(iidx);
                gm.ItemSystem.GiveItemCard(it, $"상인 -{it.Price} 골드");
                NpcLine = it.Torch ? "어둠 속에선 불이 곧 목숨이지. 잘 챙기게." : "좋은 물건이야. 잘 쓰게.";
                return;
            }
            if (id.StartsWith("buy") && int.TryParse(id.Substring(3), out int idx) && n.Stock != null && idx < n.Stock.Count)
            {
                var c = Database.Card(n.Stock[idx]);
                if (c == null || gm.CardSystem.UniqueBlocked(c)) return;
                int price = gm.RunEventSystem.MerchantPrice(c);
                if (gm.Gold < price) return;
                gm.Gold -= price;
                n.Stock.RemoveAt(idx);
                gm.CardSystem.AddToHand(c);
                gm.AddLog($"상인에게서 {c.Name} 카드 구매 (-{price} 골드)");
                NpcLine = "좋은 선택이야. 또 오게.";
                Achievements.Unlock("merchant");
                return;
            }
            switch (id)
            {
                case "gems":
                    if (gm.Gold < Database.MerchantGemPrice) return;
                    gm.Gold -= Database.MerchantGemPrice;
                    gm.TacticsSystem.GainGems(t, Database.MerchantGemCount, $"상인에게서 구매 (-{Database.MerchantGemPrice} 골드)");
                    NpcLine = "반짝이는 다운잼이지. 유닛들이 굶지 않게 하라고.";
                    break;
                case "potion":
                    if (gm.Gold < Database.MerchantPotion) return;
                    gm.Gold -= Database.MerchantPotion;
                    gm.AbilitySystem.HealUnit(t, t.MaxHp);
                    Art.Vfx("vfx_heal", t.transform.position + Vector3.up * 0.2f, 0.35f, 1.5f, gm.root);
                    gm.AddLog($"{t.Def.Name}: 회복 물약 (-{Database.MerchantPotion} 골드)");
                    NpcLine = "한 모금이면 씻은 듯이 낫지.";
                    break;
                case "reroll":
                    if (gm.Gold < Database.MerchantReroll) return;
                    gm.Gold -= Database.MerchantReroll;
                    RestockMerchant(n);
                    NpcLine = "이건 어떤가? 방금 들여온 물건이지.";
                    break;
                case "accept":
                {
                    string kind = n.Stock != null && n.Stock.Count > 0 ? n.Stock[0] : "escort";
                    bool ok = kind == "escort" ? StartEscort(n) : kind == "slay" ? StartSlay(n) : kind == "scout" ? StartScout(n) : StartBounty(n);
                    NpcLine = ok ? "고맙네! 부탁하지." : "지금은... 길이 막혀 있군. 나중에 다시 오게.";
                    if (ok) gm.DialogSystem.npcEnding = true;
                    break;
                }
                case "recruit":
                    n.SetTeam(Team.Player);
                    n.Aggro = true;
                    n.Rolled = true;
                    n.Ap = 0;
                    n.SummonSick = true;
                    n.SetHidden(false);
                    Art.Vfx("vfx_summon", n.transform.position, 0.45f, 2f, gm.root);
                    gm.AddPopup(n, "동료 합류!", new Color(0.5f, 0.85f, 1f));
                    gm.AddLog($"<color=#9fd0ff>{n.Def.Name}이(가) 동료가 되었습니다! (다음 턴부터 행동)</color>");
                    gm.CombatSystem.RefreshSynergies();
                    Achievements.Unlock("recruit");
                    NpcLine = "좋아. 오늘부터 내 검은 그대들의 것이다. 앞장서지.";
                    gm.DialogSystem.npcEnding = true;
                    break;
                case "pray":
                    if (n.NpcCooldown > 0) return;
                    n.NpcCooldown = 3;
                    foreach (var u in gm.Units.ToArray())
                        if (u.Controllable && !u.Dead && GameManager.Chebyshev(u.Pos, n.Pos) <= 2) gm.AbilitySystem.HealUnit(u, 6);
                    Art.Vfx("vfx_holy", n.transform.position + Vector3.up * 0.3f, 0.5f, 2f, gm.root);
                    gm.AddLog($"{n.Def.Name}의 기도: 주변 아군 체력 회복");
                    NpcLine = "상처가 아물기를...";
                    break;
                case "bless":
                    if (n.NpcCooldown > 0) return;
                    n.NpcCooldown = 4;
                    foreach (var u in gm.Units.ToArray())
                    {
                        if (!u.Controllable || u.Dead || GameManager.Chebyshev(u.Pos, n.Pos) > 2) continue;
                        u.Statuses.Add(new Status { Kind = StatusKind.AtkBuff, Amount = 1, Turns = 3, Label = "축복" });
                        u.Shield += GameManager.ShieldGain(u, 3);
                        gm.AddPopup(u, "축복!", new Color(0.7f, 0.9f, 1f));
                    }
                    Art.Vfx("vfx_buff", n.transform.position + Vector3.up * 0.4f, 0.5f, 2f, gm.root);
                    gm.AddLog($"{n.Def.Name}: 주변 아군에게 축복 (공격력 +1, 보호막 3)");
                    NpcLine = "빛이 그대들을 감쌉니다.";
                    break;
                case "toll":
                    if (gm.Gold < Database.BanditToll) return;
                    gm.Gold -= Database.BanditToll;
                    int left = 0;
                    foreach (var b in gm.Units.ToArray())
                    {
                        if (b.Def.Npc != NpcKind.Bandit || b.Team != Team.Enemy || b.Dead || GameManager.Chebyshev(b.Pos, n.Pos) > 8) continue;
                        RemoveQuietly(b);
                        left++;
                    }
                    gm.AddLog($"<color=#ffd34d>통행료 {Database.BanditToll}골드를 내자 도적 {left}명이 물러났습니다.</color>");
                    Achievements.Unlock("bribe");
                    NpcLine = "흥, 말이 통하는 놈이군. 얘들아, 길 비켜 줘라!";
                    gm.DialogSystem.npcEnding = true;
                    break;
                case "fight":
                    foreach (var b in gm.Units)
                        if (b.Def.Npc == NpcKind.Bandit && b.Team == Team.Enemy && GameManager.Chebyshev(b.Pos, n.Pos) <= 8) { b.Aggro = true; gm.AddPopup(b, "!", Color.yellow); }
                    gm.AddLog("<color=#ff8a5a>도적들이 덤벼듭니다!</color>");
                    NpcLine = "건방진 놈! 얘들아, 쳐라!";
                    gm.DialogSystem.npcEnding = true;
                    break;
            }
        }

        /// <summary>보상 없이 맵에서 사라진다 (통행료를 받은 도적, 목적지에 도착한 마차).</summary>
        internal void RemoveQuietly(Unit u)
        {
            Art.Vfx("vfx_dust", u.transform.position, 0.45f, 2f, gm.root);
            u.Dead = true;
            gm.Units.Remove(u);
            gm.OrderSystem.Group.Remove(u);
            if (gm.Selected == u) gm.Selected = null;
            UnityEngine.Object.Destroy(u.gameObject);
        }

        internal void OnNpcKilled(Unit u)
        {
            gm.AddLog($"<color=#aaaaaa>{u.Def.Name}이(가) 쓰러졌습니다...</color>");
            foreach (var q in Quests) if (q.Giver == u) q.Giver = null;
            gm.RunEventSystem.OnMerchantKilled(u);
        }

        /// <summary>도적은 대화 없이 일반 적처럼 싸운다 (GameManager 적 턴 호출부 유지용).</summary>
        internal bool BanditDemand(Unit e) => false;

        // ── 퀘스트 ────────────────────────────────────────
        internal Quest QuestOf(Unit giver)
        {
            foreach (var q in Quests) if (q.Giver == giver && !q.Done && !q.Failed) return q;
            return null;
        }

        public IEnumerable<Quest> ActiveQuests()
        {
            foreach (var q in Quests) if (!q.Done && !q.Failed) yield return q;
        }

        internal Quest QuestById(string id)
        {
            foreach (var q in Quests) if (q.Id == id) return q;
            return null;
        }

        /// <summary>마차 호위: 의뢰인 옆에 마차가 나타나고, 18~32칸 떨어진 방이 목적지.</summary>
        internal bool StartEscort(Unit giver)
        {
            var spot = FreeSpotNear(giver.Pos, 2, false);
            if (!spot.HasValue) return false;
            var dist = gm.Map.DistancesFrom(spot.Value);
            var opts = new List<Vector2Int>();
            Vector2Int far = spot.Value;
            int farD = 0;
            foreach (var kv in dist)
            {
                int r = gm.Map.RoomAt(kv.Key);
                if (r < 0 || !gm.AbilitySystem.IsFreeTile(kv.Key)) continue;
                if (kv.Value >= 18 && kv.Value <= 32) opts.Add(kv.Key);
                if (kv.Value <= 40 && kv.Value > farD) { farD = kv.Value; far = kv.Key; }
            }
            var dest = opts.Count > 0 ? opts[Random.Range(0, opts.Count)] : far;
            if (dest == spot.Value) return false;

            var q = new Quest { Id = "q" + (++questSeq), Kind = QuestKind.Escort, Title = "마차 호위", Giver = giver, Dest = dest };
            var wagon = gm.SpawnUnit(Database.Unit("wagon"), Team.Player, spot.Value);
            wagon.Rolled = true;
            wagon.QuestId = q.Id;
            q.Target = wagon;
            q.Marker = MakeQuestMarker(dest);
            Quests.Add(q);
            giver.QuestId = q.Id;
            gm.StartCoroutine(gm.AbilitySystem.PopIn(wagon));
            gm.AddLog($"<color=#ffd34d>퀘스트 수락 — 마차 호위</color>: 금빛 표시까지 마차를 데려가세요. 아군이 {Database.WagonEscortRange}칸 안에 있으면 매 턴 {Database.WagonSteps}칸씩 움직입니다.");
            return true;
        }

        /// <summary>현상수배: 의뢰인에게서 15~40칸 떨어진 방에 강화된 괴물이 나타난다.</summary>
        internal bool StartBounty(Unit giver)
        {
            var rooms = new List<int>();
            for (int i = 0; i < gm.Map.Rooms.Count; i++)
            {
                if (i == gm.Map.SpawnRoom) continue;
                var c = gm.Map.Rooms[i].center;
                int d = GameManager.Manhattan(new Vector2Int((int)c.x, (int)c.y), giver.Pos);
                if (d >= 15 && d <= 40) rooms.Add(i);
            }
            if (rooms.Count == 0) for (int i = 0; i < gm.Map.Rooms.Count; i++) if (i != gm.Map.SpawnRoom) rooms.Add(i);
            Vector2Int? spot = null;
            for (int tries = 0; tries < 10 && !spot.HasValue && rooms.Count > 0; tries++)
            {
                var r = gm.Map.Rooms[rooms[Random.Range(0, rooms.Count)]];
                var p = new Vector2Int(Random.Range(r.x, r.xMax), Random.Range(r.y, r.yMax));
                if (gm.AbilitySystem.IsFreeTile(p)) spot = p;
            }
            if (!spot.HasValue) return false;
            float t = Mathf.Max(0.6f, TierAtPos(spot.Value));
            var def = Database.Unit(gm.DayNightSystem.PickSpawnEnemy(t));
            var m = gm.SpawnUnit(def, Team.Enemy, spot.Value);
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
            gm.AddLog($"<color=#ffd34d>퀘스트 수락 — 현상수배</color>: 강화된 {def.Name}(체력 {m.MaxHp})을(를) 처치하세요. 미니맵에 금빛으로 표시됩니다.");
            return true;
        }

        /// <summary>소탕: 정해진 턴 안에 아무 적이나 여러 마리.</summary>
        internal bool StartSlay(Unit giver)
        {
            var q = new Quest { Id = "q" + (++questSeq), Kind = QuestKind.Slay, Title = "괴물 소탕", Giver = giver, Need = ContentTuning.SlayNeed, Until = gm.Turn + ContentTuning.SlayTurns };
            Quests.Add(q);
            giver.QuestId = q.Id;
            gm.AddLog($"<color=#ffd34d>퀘스트 수락 — 괴물 소탕</color>: {q.Until}턴까지 적 {q.Need}마리를 처치하세요.");
            return true;
        }

        /// <summary>정찰: 정해진 턴 안에 아군 하나가 표시된 곳에 닿으면 된다.</summary>
        internal bool StartScout(Unit giver)
        {
            var opts = new List<Vector2Int>();
            foreach (var kv in gm.Map.DistancesFrom(giver.Pos))
                if (kv.Value >= 14 && kv.Value <= 28 && gm.Map.RoomAt(kv.Key) >= 0 && gm.Map.RoomAt(kv.Key) != gm.Map.SpawnRoom && !gm.Map.BossRoom.Contains(kv.Key) && gm.AbilitySystem.IsFreeTile(kv.Key)) opts.Add(kv.Key);
            if (opts.Count == 0) return false;
            var q = new Quest { Id = "q" + (++questSeq), Kind = QuestKind.Scout, Title = "정찰", Giver = giver, Dest = opts[Random.Range(0, opts.Count)], Until = gm.Turn + ContentTuning.ScoutTurns };
            q.Marker = MakeQuestMarker(q.Dest);
            Quests.Add(q);
            giver.QuestId = q.Id;
            gm.AddLog($"<color=#ffd34d>퀘스트 수락 — 정찰</color>: {q.Until}턴까지 금빛 표시에 아군을 보내세요. 미니맵에도 표시됩니다.");
            return true;
        }

        internal void OnEnemySlain()
        {
            foreach (var q in new List<Quest>(Quests))
                if (q.Kind == QuestKind.Slay && !q.Done && !q.Failed && ++q.Count >= q.Need) CompleteQuest(q);
        }

        internal void CheckScout(Unit u)
        {
            foreach (var q in new List<Quest>(Quests))
                if (q.Kind == QuestKind.Scout && !q.Done && !q.Failed && GameManager.Chebyshev(u.Pos, q.Dest) <= 1 && gm.Map.FloorOf(u.Pos) == gm.Map.FloorOf(q.Dest)) CompleteQuest(q);
        }

        /// <summary>기한이 지난 소탕 · 정찰은 실패 (잃는 것은 없고, 의뢰인은 새 의뢰를 낸다).</summary>
        void ExpireQuests()
        {
            foreach (var q in Quests)
            {
                if (q.Until <= 0 || q.Done || q.Failed || gm.Turn <= q.Until) continue;
                q.Failed = true;
                if (q.Marker != null) UnityEngine.Object.Destroy(q.Marker);
                gm.AddLog($"<color=#ff7a6a>퀘스트 실패 — {q.Title}: 기한이 지났습니다.</color>");
                if (q.Giver != null && !q.Giver.Dead) OfferQuest(q.Giver);
            }
        }

        internal GameObject MakeQuestMarker(Vector2Int p)
        {
            var go = new GameObject("QuestMarker");
            go.transform.SetParent(gm.root, false);
            go.transform.position = GameManager.GridToWorld(p);
            Gfx.Prim(PrimitiveType.Cylinder, go.transform, new Vector3(0, 0.6f, 0), new Vector3(0.08f, 0.6f, 0.08f), new Color(0.35f, 0.25f, 0.15f), false);
            var flag = Gfx.Prim(PrimitiveType.Cube, go.transform, new Vector3(0.18f, 1.05f, 0), new Vector3(0.34f, 0.22f, 0.03f), new Color(1f, 0.8f, 0.25f), false, 1.5f, "Flag");
            flag.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Gfx.PointLight(go.transform, new Vector3(0, 1.1f, 0), new Color(1f, 0.85f, 0.4f), 3f, 1.6f);
            return go;
        }

        /// <summary>플레이어 턴 시작: 호위 중인 마차가 목적지로 움직인다.</summary>
        internal IEnumerator AdvanceWagons()
        {
            ExpireQuests();
            foreach (var q in new List<Quest>(Quests))
            {
                if (q.Kind != QuestKind.Escort || q.Done || q.Failed || gm.IsOver) continue;
                var w = q.Target;
                if (w == null || w.Dead) continue;
                bool escorted = false;
                foreach (var u in gm.Units)
                    if (u.Controllable && !u.Dead && GameManager.Chebyshev(u.Pos, w.Pos) <= Database.WagonEscortRange) { escorted = true; break; }
                if (gm.DayNightSystem.IsNight) { gm.AddPopup(w, "밤에는 쉬어 가요", new Color(0.6f, 0.7f, 1f)); continue; }   // 밤: 마차 정지
                if (!escorted) { gm.AddPopup(w, "호위가 필요해요!", new Color(1f, 0.85f, 0.4f)); continue; }

                List<Vector2Int> path = null;
                for (int pass = 0; pass < 2 && path == null; pass++)
                {
                    var dist = new Dictionary<Vector2Int, int>();
                    var par = new Dictionary<Vector2Int, Vector2Int>();
                    gm.EnemyAI.ComputeReach(w, 400, dist, par, pass == 0);
                    if (dist.ContainsKey(q.Dest)) path = EnemyAI.BuildPath(q.Dest, par, w.Pos);
                }
                if (path == null) { gm.AddPopup(w, "길이 막혔어요!", new Color(1f, 0.6f, 0.4f)); continue; }
                int k = Mathf.Min(Database.WagonSteps, path.Count);
                while (k > 0 && gm.UnitAtLayer(path[k - 1], false) != null) k--;
                if (k > 0)
                {
                    if (gm.FogSystem.Seen(w)) gm.FogSystem.LookAtTile(w.Pos);
                    yield return gm.MoveAlong(w, path.GetRange(0, k));
                }
                if (!w.Dead && w.Pos == q.Dest) CompleteQuest(q);
            }
        }

        internal void CompleteQuest(Quest q)
        {
            if (q.Done || q.Failed) return;
            q.Done = true;
            int gold = q.Kind == QuestKind.Escort ? Database.EscortReward : q.Kind == QuestKind.Slay ? ContentTuning.SlayReward : q.Kind == QuestKind.Scout ? ContentTuning.ScoutReward : Database.BountyReward;
            if (q.Kind == QuestKind.Bounty && gm.DayNightSystem.IsNight) gold = Mathf.RoundToInt(gold * Database.NightBountyMult);   // 밤 사냥 보너스
            // 보상은 골드 또는 카드 중 하나 (캠프 자원은 주지 않음, 난이도 · 층과 무관)
            bool card = Random.value < 0.5f;
            if (card) { gm.CardSystem.DrawCard("퀘스트 보상"); gold = 0; } else gm.Gold += gold;
            if (q.Kind == QuestKind.Escort && q.Target != null && !q.Target.Dead)
            {
                gm.AddPopup(q.Target, gold > 0 ? $"도착! +{gold} 골드" : "도착! 보상 카드", new Color(1f, 0.85f, 0.3f), true);
                RemoveQuietly(q.Target);
            }
            if (q.Marker != null) UnityEngine.Object.Destroy(q.Marker);
            AudioManager.Sfx(Sounds.ChestOpen, 0.9f);
            gm.AddLog($"<color=#ffd34d>퀘스트 완료 — {q.Title}! {(card ? "보상 카드" : $"+{gold} 골드")}</color>");
            if (q.Giver != null && !q.Giver.Dead) OfferQuest(q.Giver);   // 새 의뢰
            Achievements.Unlock("quest");
        }

        internal void OnWagonDestroyed(Unit w)
        {
            var q = QuestById(w.QuestId);
            if (q == null || q.Done) return;
            q.Failed = true;
            if (q.Marker != null) UnityEngine.Object.Destroy(q.Marker);
            gm.AddLog("<color=#ff7a6a>퀘스트 실패 — 마차가 부서졌습니다.</color>");
            if (gm.Hand.Count > 0)   // 실패 페널티: 가진 카드 중 하나를 잃는다
            {
                int lost = Random.Range(0, gm.Hand.Count);
                gm.AddLog($"<color=#ff7a6a>페널티: 카드 한 장을 잃었습니다.</color>");
                var lc = gm.Hand[lost];
                gm.Hand.RemoveAt(lost);
                gm.ActionSystem.OnHandRemoved(lost, true);
                if (gm.InputController.SelectedCard == lost) gm.InputController.SelectedCard = -1;
                else if (gm.InputController.SelectedCard > lost) gm.InputController.SelectedCard--;
                gm.ui.OnCardRemoved(lost, lc, true);
            }
            if (q.Giver != null && !q.Giver.Dead) OfferQuest(q.Giver);
        }

        internal void OnBountyKilled(Unit m)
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
                return $"마차 호위 — 목적지까지 {GameManager.Manhattan(w.Pos, q.Dest)}칸 · 마차 체력 {w.Hp}/{w.MaxHp}";
            }
            if (q.Kind == QuestKind.Slay) return $"괴물 소탕 — {q.Count}/{q.Need} · {q.Until}턴까지";
            if (q.Kind == QuestKind.Scout) return $"정찰 — 금빛 표시에 도착 · {q.Until}턴까지";
            var m = q.Target;
            return m == null || m.Dead ? "현상수배 — 완료" : $"현상수배 — {m.Def.Name} 처치 (체력 {m.Hp}/{m.MaxHp})";
        }
    }

    public struct NpcOption
    {
        public string Label;
        public bool Enabled;
        public string Id;
        public string Desc;
    }
}
