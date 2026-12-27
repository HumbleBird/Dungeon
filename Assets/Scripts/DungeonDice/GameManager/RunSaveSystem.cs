using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 세이브 &amp; 로드. 플레이어 턴(조작 가능한 상태)에서만 저장한다.
    /// 맵(부서진 벽 포함), 유닛 전체(상태 이상·태세·예약·잠금), 손패, 카드 예약, 안개(탐험 여부), 퀘스트, 보스 진행을 담는다.
    /// </summary>
    public class RunSaveSystem
    {
        readonly GameManager gm;
        public RunSaveSystem(GameManager gm) { this.gm = gm; }

        public bool CanSave => gm.CanControl && !gm.IsOver && gm.Map != null && !TestSceneSetup.TestMode;   // 테스트 씬은 저장하지 않음

        public bool SaveGame(int slot, bool silent = false)
        {
            if (!CanSave) { if (!silent) gm.AddLog("지금은 저장할 수 없습니다. (플레이어 턴에만 가능)"); return false; }
            try
            {
                SaveSystem.Write(slot, Capture());
                if (slot != SaveSystem.CurrentSlot) { SaveSystem.CurrentSlot = slot; Meta.Save(); }   // 빈 슬롯에 복사: 캠프도 같이 담고 이제 그 슬롯으로 이어 간다
                if (!silent) gm.AddLog($"<color=#9fe89f>슬롯 {slot}에 저장했습니다.</color> <color=#aaaaaa>(이제 내 턴마다 이 슬롯에 자동 저장)</color>");
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[DungeonDice] 저장 실패: {e}");
                gm.AddLog("<color=#ff7a6a>저장에 실패했습니다.</color>");
                return false;
            }
        }

        /// <summary>자동 저장은 턴 시작 때뿐이므로, 그 뒤에 돌린 카메라 방향만 이 판의 저장에 덧쓴다 (나머지 진행은 그대로).</summary>
        internal void SaveCameraYaw()
        {
            if (TestSceneSetup.TestMode || gm.IsOver || SaveSystem.CurrentSlot <= 0) return;
            var s = SaveSystem.Read(SaveSystem.CurrentSlot);
            if (s == null) return;   // 아직 저장 전인 새 판: 첫 자동 저장에 같이 담긴다
            s.camYaw = gm.BoardBuilder.camYaw;
            try { SaveSystem.Write(SaveSystem.CurrentSlot, s); }
            catch (System.Exception e) { Debug.LogWarning($"[DungeonDice] 카메라 방향 저장 실패: {e.Message}"); }
        }

        internal GameSave Capture()
        {
            var s = new GameSave
            {
                map = gm.Map.ToSave(),
                gold = gm.Gold, turn = gm.Turn, kills = gm.BossSystem.Kills, bossState = (int)gm.BossSystem.BossState, bossId = gm.BossSystem.BossId, bonusCards = gm.BonusCardsThisTurn, unitCards = gm.EntranceSystem.UsedThisTurn,
                lastEngageTurn = gm.WorldSystem.lastEngageTurn, stalkerUid = gm.WorldSystem.Stalker != null ? gm.WorldSystem.Stalker.Uid : 0,
                buildingsBuilt = gm.WorldSystem.buildingsBuilt, questSeq = gm.WorldSystem.questSeq, treasureTaken = gm.TreasureTaken,
                camTarget = gm.BoardBuilder.camTarget, camYaw = gm.BoardBuilder.camYaw, ortho = gm.BoardBuilder.orthoSize,
                gems = gm.TacticsSystem.Gems, hasGems = true,
            };
            foreach (var u in gm.Units)
            {
                if (u.Dead) continue;
                var us = new UnitSave
                {
                    uid = u.Uid, id = u.Def.Id, team = (int)u.Team, pos = u.Pos,
                    hp = u.Hp, mp = u.Mp, shield = u.Shield, stance = (int)u.Stance, ap = u.Ap, bonusAp = u.BonusAp,
                    bonusAtk = u.BonusAtk, bonusMaxHp = u.BonusMaxHp, bonusApPerTurn = u.BonusApPerTurn, bonusDef = u.BonusDef, bonusEvasion = u.BonusEvasion,
                    distScaled = u.DistScaled, rolled = u.Rolled, aggro = u.Aggro, stunned = u.StunnedThisTurn, broken = u.Broken,
                    locked = u.Locked, lockedFresh = u.LockedFresh, vigilAp = u.VigilAp, hasMoved = u.MoveSpent, summonSick = u.SummonSick,
                    lockedStance = (int)u.LockedStance,
                    tier = u.Tier, spawnCooldown = u.SpawnCooldown, spawnedBy = u.SpawnedBy != null ? u.SpawnedBy.Uid : 0,
                    npcCooldown = u.NpcCooldown, incomePaid = u.IncomePaid, spawnerActive = u.SpawnerActive, talked = u.Talked, questId = u.QuestId,
                    grade = u.Grade, waveId = u.WaveId, beacon = u.Beacon, hunt = u.HuntTarget != null,
                    starve = u.Starve, starveRecover = u.StarveRecover, hunger = u.Hunger, homeRoom = u.HomeRoom, lifeTurns = u.LifeTurns, spooked = u.Spooked, escapes = u.Escapes,
                    noFeed = !u.AutoFeed, feedFirst = u.FeedFirst,
                    vigil = u.Vigil, hotkey = u.Hotkey, lastAbility = u.LastAbility, splitFamily = u.SplitFamily, splitRoot = u.SplitRoot,
                    patrol = u.PatrolPoints != null, patrolIdx = u.PatrolIdx,
                    patrolPts = u.PatrolPoints != null ? new List<Vector2Int>(u.PatrolPoints) : new List<Vector2Int>(),
                };
                foreach (var st in u.Statuses) us.statuses.Add(new StatusSave { kind = (int)st.Kind, amount = st.Amount, turns = st.Turns, label = st.Label });
                if (u.Order != null)
                {
                    us.orderKind = (int)u.Order.Kind;
                    us.orderDest = u.Order.Dest;
                    us.orderTarget = u.Order.Target != null ? u.Order.Target.Uid : 0;
                }
                if (u.Stock != null) us.stock.AddRange(u.Stock);
                us.bag.AddRange(u.Bag); us.hand1 = u.Hand1; us.hand2 = u.Hand2; us.altWeapon = u.UsingAlt;
                us.level = u.Level; us.xp = u.Xp; us.learned.AddRange(u.Learned);
                if (u.StashedHands != null) { us.stash1 = u.StashedHands[0]; us.stash2 = u.StashedHands[1]; }
                us.handItems = true;
                s.units.Add(us);
            }
            foreach (var c in gm.Hand) s.hand.Add(c.Id);
            foreach (var it in gm.ItemSystem.ItemHand) s.itemHand.Add(it.Id);
            if (gm.ItemSystem.PendingSwap != null) s.itemHand.Add(gm.ItemSystem.PendingSwap.Value.item.Id);   // 어느 손에 들지 고르던 것도 잃지 않게
            s.gearRules = 2;
            var sb = new StringBuilder(gm.Map.Width * gm.Map.Height);
            for (int y = 0; y < gm.Map.Height; y++)
            for (int x = 0; x < gm.Map.Width; x++) sb.Append(gm.FogSystem.fog[x, y] != FogSystem.FogUnknown ? '1' : '0');
            s.fog = sb.ToString();
            s.enteredRooms.AddRange(gm.WorldSystem.enteredRooms);
            s.playerTraps.AddRange(gm.InteractSystem.playerTraps);
            foreach (var q in gm.WorldSystem.Quests)
            {
                if (q.Done || q.Failed) continue;
                s.quests.Add(new QuestSave { id = q.Id, title = q.Title, kind = (int)q.Kind, dest = q.Dest, need = q.Need, count = q.Count, until = q.Until,
                    giver = q.Giver != null ? q.Giver.Uid : 0, target = q.Target != null ? q.Target.Uid : 0 });
            }
            gm.RunEventSystem.CaptureEvents(s);
            int from = Mathf.Max(0, gm.Log.Count - 30);
            for (int i = from; i < gm.Log.Count; i++) s.log.Add(gm.Log[i]);
            return s;
        }

        public bool LoadGame(int slot)
        {
            var s = SaveSystem.Read(slot);
            if (s == null || s.map == null || s.map.tiles == null) { gm.AddLog(SaveSystem.LastError ?? "불러올 저장이 없습니다."); return false; }
            SaveSystem.CurrentSlot = slot;   // 불러온 슬롯에 이어서 자동 저장
            Meta.Load();                     // 그 슬롯의 캠프
            if (!string.IsNullOrEmpty(s.leader)) RunConfig.Current = RunConfig.Make(s.leader, s.deck);   // 이 판의 지도자/덱
            RunConfig.Current.Hard = s.hard;
            RunConfig.Current.Difficulty = s.diffVersion >= 2 ? s.difficulty : (s.hard ? 2 : 1);   // 예전 저장: 보통 0 · 어려움 1
            RunConfig.Current.TimeAttack = s.timeAttack;

            gm.StopAllCoroutines();
            gm.FeelSystem.ResetFeel();
            gm.Busy = false;
            if (gm.root != null) { gm.root.gameObject.SetActive(false); UnityEngine.Object.Destroy(gm.root.gameObject); }
            gm.BoardBuilder.ClearBoardState();
            gm.root = new GameObject("Board").transform;
            gm.Units.Clear(); gm.Hand.Clear(); gm.Log.Clear(); gm.Popups.Clear(); gm.ActionSystem.EndTurnConfirmOpen = false;
            gm.WorldSystem.ResetWorldState();
            gm.RunEventSystem.ResetEventState();
            gm.ui.ResetHand();
            gm.Selected = null; gm.InputController.ClearModes();
            gm.DiceShowUntil = 0f; gm.DiceRolling = false;
            if (gm.TacticsSystem.diceTray != null) gm.TacticsSystem.diceTray.Clear();
            gm.TacticsSystem.Gems = s.hasGems ? s.gems : Database.StartGems;

            MonsterTable.Current.ApplyAll();
            gm.Map = DungeonMap.FromSave(s.map);
            var stood = new HashSet<Vector2Int>();
            foreach (var us in s.units) stood.Add(us.pos);
            gm.Map.PlaceCamp(stood);   // 야영지가 없던 예전 저장
            gm.BoardBuilder.BuildBoard();

            // 탐험한 칸 복원 (유닛 생성 전에 해야 숨김 여부가 맞다)
            if (!string.IsNullOrEmpty(s.fog) && s.fog.Length == gm.Map.Width * gm.Map.Height)
                for (int y = 0; y < gm.Map.Height; y++)
                for (int x = 0; x < gm.Map.Width; x++)
                    if (s.fog[y * gm.Map.Width + x] == '1') { gm.FogSystem.fog[x, y] = FogSystem.FogExplored; gm.FogSystem.everSeen[x, y] = true; }

            var byUid = new Dictionary<int, Unit>();
            var toHand = new List<string>();   // 새 규칙에서 손에 둘 수 없는 것 → 아이템 카드
            foreach (var us in s.units)
            {
                var def = Database.Unit(us.id);
                if (def == null) continue;
                var u = gm.SpawnUnit(def, (Team)us.team, us.pos);
                u.Uid = us.uid;
                byUid[us.uid] = u;
                u.Grade = us.grade; u.WaveId = us.waveId; u.Beacon = us.beacon;
                u.Starve = us.starve; u.StarveRecover = us.starveRecover; u.Hunger = us.hunger; u.HomeRoom = us.homeRoom; u.LifeTurns = us.lifeTurns; u.Spooked = us.spooked; u.Escapes = us.escapes;
                u.AutoFeed = !us.noFeed; u.FeedFirst = us.feedFirst;
                u.Vigil = us.vigil; u.Hotkey = us.hotkey; u.LastAbility = us.lastAbility;
                u.SplitFamily = us.splitFamily; u.SplitRoot = string.IsNullOrEmpty(us.splitRoot) ? null : us.splitRoot;
                if (us.bag != null) foreach (var id in us.bag) if (ItemDb.Get(id) != null) u.Bag.Add(id);
                u.Hand1 = ItemDb.Get(us.hand1) != null ? us.hand1 : null; u.Hand2 = ItemDb.Get(us.hand2) != null ? us.hand2 : null;
                if (s.gearRules < 2) FixOldGear(u, us, toHand);
                else if (u.Def.StartHands != null && us.level == 0 && u.Hand1 == null && u.Hand2 == null)   // 예전 저장: 처음 든 무기 · 방패
                { if (us.altWeapon) u.StashedHands = (string[])u.Def.StartHands.Clone(); else { u.Hand1 = u.Def.StartHands[0]; u.Hand2 = u.Def.StartHands[1]; } }
                if (ItemDb.Get(us.stash1) != null || ItemDb.Get(us.stash2) != null) u.StashedHands = new[] { ItemDb.Get(us.stash1) != null ? us.stash1 : null, ItemDb.Get(us.stash2) != null ? us.stash2 : null };
                u.UsingAlt = us.altWeapon && u.Def.CanSwitchWeapon;
                if (u.UsingAlt || u.Def.StartHands != null || u.Def.TwoHandGear) u.ApplyWeaponVisual();
                u.Level = Mathf.Max(1, us.level); u.Xp = us.xp;
                if (us.level == 0) { foreach (var id in u.Def.Abilities) if (u.SkillLocked(id)) u.Learned.Add(id); }   // 예전 저장: 기술을 잃지 않게
                else if (us.learned != null) u.Learned.AddRange(us.learned);
                if (us.patrol && us.patrolPts != null && us.patrolPts.Count >= 2) { u.PatrolPoints = new List<Vector2Int>(us.patrolPts); u.PatrolIdx = us.patrolIdx; }
                u.Hp = us.hp; u.Mp = us.mp; u.Shield = us.shield; u.Stance = (Stance)us.stance; u.Ap = us.ap; u.BonusAp = us.bonusAp;
                u.BonusAtk = us.bonusAtk; u.BonusMaxHp = us.bonusMaxHp; u.BonusApPerTurn = us.bonusApPerTurn; u.BonusDef = us.bonusDef; u.BonusEvasion = us.bonusEvasion;
                if (u.Controllable) u.Hp = Mathf.Min(u.Hp, u.MaxHp);   // 최대 체력 수치가 줄어든 뒤의 예전 저장
                u.DistScaled = us.distScaled; u.Rolled = us.rolled; u.Aggro = us.aggro; u.StunnedThisTurn = us.stunned;
                if (us.broken) u.SetBroken(true);
                u.Locked = us.locked; u.LockedFresh = us.lockedFresh; u.VigilAp = us.vigilAp; u.MoveSpent = us.hasMoved; u.SummonSick = us.summonSick;
                u.LockedStance = (Stance)us.lockedStance;
                u.Tier = us.tier; u.SpawnCooldown = us.spawnCooldown; u.NpcCooldown = us.npcCooldown; u.IncomePaid = us.incomePaid;
                u.SpawnerActive = us.spawnerActive; u.Talked = us.talked; u.QuestId = string.IsNullOrEmpty(us.questId) ? null : us.questId;
                foreach (var st in us.statuses) u.Statuses.Add(new Status { Kind = (StatusKind)st.kind, Amount = st.amount, Turns = st.turns, Label = st.label });
                if (us.stock != null && us.stock.Count > 0) u.Stock = new List<string>(us.stock);
                else if (def.Npc == NpcKind.Merchant || def.Npc == NpcKind.QuestGiver) u.Stock = new List<string>();
                if (def.IsPortal) gm.PortalUnit = u;
                gm.WorldSystem.nextUid = Mathf.Max(gm.WorldSystem.nextUid, us.uid);
            }
            // 서로를 가리키는 참조 (둥지/예약 대상)
            foreach (var us in s.units)
            {
                if (!byUid.TryGetValue(us.uid, out var u)) continue;
                if (us.spawnedBy != 0 && byUid.TryGetValue(us.spawnedBy, out var sp)) u.SpawnedBy = sp;
                if (us.hunt && s.merchantUid != 0 && byUid.TryGetValue(s.merchantUid, out var mt)) u.HuntTarget = mt;
                if (us.orderKind != 0)
                {
                    Unit tg = null;
                    if (us.orderTarget != 0) byUid.TryGetValue(us.orderTarget, out tg);
                    if (us.orderKind == (int)OrderKind.Move || tg != null)
                        u.Order = new UnitOrder { Kind = (OrderKind)us.orderKind, Dest = us.orderDest, Target = tg };
                }
            }

            gm.ItemSystem.ItemHand.Clear();
            if (s.itemHand != null) foreach (var id in s.itemHand) { var it = ItemDb.Get(id); if (it != null) gm.ItemSystem.ItemHand.Add(it); }
            foreach (var id in toHand) gm.ItemSystem.ItemHand.Add(ItemDb.Get(id));
            foreach (var id in s.hand)
                if (Database.TryCard(id, out var c)) { gm.Hand.Add(c); gm.ui.OnCardAdded(gm.Hand.Count - 1); }

            gm.Gold = s.gold; gm.Turn = s.turn; gm.BonusCardsThisTurn = s.bonusCards; gm.EntranceSystem.UsedThisTurn = s.unitCards; gm.TreasureTaken = s.treasureTaken;
            if (gm.TreasureTaken) gm.BoardBuilder.RemoveBoardObject(gm.Map.Treasure);
            gm.BossSystem.InitBoss();
            gm.BossSystem.Kills = s.kills;
            if (!string.IsNullOrEmpty(s.bossId)) gm.BossSystem.BossId = s.bossId;
            if ((BossPhase)s.bossState == BossPhase.Awake)   // 본체 없이 분열 조각만 남은 저장도 전투 중으로
            {
                gm.BossSystem.BossState = BossPhase.Awake;
                if (gm.BossSystem.Boss != null) gm.BossSystem.Boss.Aggro = true;
            }
            gm.WorldSystem.lastEngageTurn = s.lastEngageTurn;
            if (s.stalkerUid != 0) byUid.TryGetValue(s.stalkerUid, out gm.WorldSystem.stalker);
            gm.WorldSystem.buildingsBuilt = s.buildingsBuilt;
            gm.WorldSystem.questSeq = s.questSeq;
            foreach (var r in s.enteredRooms) gm.WorldSystem.enteredRooms.Add(r);
            foreach (var t in s.playerTraps) if (gm.Map.Traps.ContainsKey(t)) gm.InteractSystem.playerTraps.Add(t);
            foreach (var qs in s.quests)
            {
                var q = new Quest { Id = qs.id, Title = qs.title, Kind = (QuestKind)qs.kind, Dest = qs.dest, Need = qs.need, Count = qs.count, Until = qs.until };
                if (qs.giver != 0) byUid.TryGetValue(qs.giver, out q.Giver);
                if (qs.target != 0) byUid.TryGetValue(qs.target, out q.Target);
                if (q.Target == null && (q.Kind is QuestKind.Escort or QuestKind.Bounty)) continue;   // 소탕 · 정찰은 대상 유닛이 없다
                if (q.Kind is QuestKind.Escort or QuestKind.Scout) q.Marker = gm.WorldSystem.MakeQuestMarker(q.Dest);
                gm.WorldSystem.Quests.Add(q);
            }
            gm.WorldSystem.InitDistances();
            gm.RunEventSystem.RestoreEvents(s, byUid);
            gm.BossGimmickSystem.RestoreSwallowed();
            gm.CombatSystem.synSignature = "";
            gm.CombatSystem.RefreshSynergies(false);
            gm.Log.AddRange(s.log);

            gm.Phase = GamePhase.Player;
            gm.DayNightSystem.lastNight = gm.DayNightSystem.IsNight;
            gm.DayNightSystem.ApplyLighting(true);
            gm.BoardBuilder.camTarget = s.camTarget;
            gm.FloorSystem.viewFloor = gm.FloorSystem.FloorAtWorld(gm.BoardBuilder.camTarget);
            gm.BoardBuilder.camYaw = s.camYaw;
            gm.BoardBuilder.camRotating = false;     // 회전 도중에 불러오면 위의 StopAllCoroutines로 회전이 끊긴다
            gm.BoardBuilder.ApplyWallVisibility();   // 낮출 벽을 불러온 방향에 맞춘다
            if (s.ortho > 0f) gm.BoardBuilder.orthoSize = s.ortho;
            gm.FogSystem.fogDirty = true;
            gm.FogSystem.fogSourceHash = 0;
            gm.FogSystem.UpdateFog();
            gm.Selected = gm.FirstPlayerUnit(u => !u.Rolled);
            gm.AddLog($"<color=#9fe89f>슬롯 {slot}을 불러왔습니다 ({s.savedAt}).</color>");
            return true;
        }

        /// <summary>예전 규칙으로 저장한 판: 처음 무기를 손 칸에 쥐여 주고, 이제 들 수 없는 장비와 부적은 아이템 카드로 돌린다.</summary>
        static void FixOldGear(Unit u, UnitSave us, List<string> toHand)
        {
            if (!u.Controllable) return;
            var held = new List<string>();
            foreach (var h in new[] { u.Hand1, u.Hand2 })
            {
                if (h == null) continue;
                var d = ItemDb.Get(h);
                if (u.IsStartItem(h) || d.IsEquip && Database.GearRule(u.Def.Id, d) != null) held.Add(h);
                else toHand.Add(h);
            }
            var start = u.Def.StartHands;
            bool alt = us.altWeapon && u.Def.CanSwitchWeapon;
            bool knightLike = start != null && start.Length > 1 && start[1] != null;   // 기사 · 성기사는 예전에도 손 칸 장비였다
            if (start != null && !knightLike)
            {
                if (alt) u.StashedHands = (string[])start.Clone();
                else held.Insert(0, start[0]);
            }
            else if (knightLike && us.level == 0 && held.Count == 0)
            {
                if (alt) u.StashedHands = (string[])start.Clone(); else held.AddRange(start);
            }
            int room = alt ? (u.Def.AltTwoHand ? 0 : 1) : held.Count > 0 && ItemDb.Get(held[0]).Kind == ItemKind.TwoHand ? 1 : 2;
            while (held.Count > room) { toHand.Add(held[held.Count - 1]); held.RemoveAt(held.Count - 1); }
            u.Hand1 = held.Count > 0 ? held[0] : null;
            u.Hand2 = held.Count > 1 ? held[1] : null;
        }
    }
}
