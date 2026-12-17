using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 개발자 모드 (F1). 맵 전체 보기, 골드/카드 지급, 특정 유닛·종류 처치, 회복, 보스/추적자 호출 등.
    /// 창은 GameUI가 그리고, 실제 동작은 여기.
    /// </summary>
    public class DevTools
    {
        readonly GameManager gm;
        public DevTools(GameManager gm) { this.gm = gm; }

        public bool DevReveal { get; internal set; }
        /// <summary>켜져 있으면 다음에 클릭한 유닛을 즉시 처치.</summary>
        public bool DevKillMode { get; internal set; }

        public void DevToggleReveal()
        {
            DevReveal = !DevReveal;
            if (DevReveal) gm.DayNightSystem.SnapshotFog();      // 켜기 전 탐험 상태를 기억했다가
            else gm.DayNightSystem.RestoreFogSnapshot();         // 끌 때 그대로 되돌린다 (본 적 없는 곳은 다시 어둠)
            gm.FogSystem.fogDirty = true;
            gm.FogSystem.fogSourceHash = 0;
            gm.FogSystem.UpdateFog();
            gm.AddLog(DevReveal ? "[개발자] 맵 전체 보기 켬" : "[개발자] 맵 전체 보기 끔");
        }

        /// <summary>개발자 창 → 몬스터 · 아군: 표의 한 줄을 바로 적용. 체력이 가득 찼던 몬스터는 새 최대 체력으로 채우고, 넘치면 깎는다.</summary>
        public void DevApplyMonster(MonsterTable.Entry e)
        {
            if (e == null) return;
            var full = new HashSet<Unit>();
            foreach (var u in gm.Units) if (!u.Dead && u.Def.Id == e.monster && u.Hp >= u.MaxHp) full.Add(u);
            if (!MonsterTable.Current.entries.Contains(e)) MonsterTable.Current.entries.Add(e);   // 처음 바꿀 때 표에 넣는다
            MonsterTable.Current.ApplyOne(e);
            MonsterTable.Current.MarkDirty();
            foreach (var u in gm.Units)
            {
                if (u.Dead || u.Def.Id != e.monster) continue;
                if (full.Contains(u) || u.Hp > u.MaxHp) u.Hp = u.MaxHp;
                if (u.Mp > u.MaxMp) u.Mp = u.MaxMp;
            }
        }

        public void DevAddGold(int n)
        {
            gm.Gold += n;
            gm.AddLog($"[개발자] 골드 +{n}");
        }

        /// <summary>개발자: 다운잼 (보통 난이도에서도 보유량은 늘어남).</summary>
        public void DevAddGems(int n)
        {
            gm.TacticsSystem.Gems += n;
            gm.AddLog($"[개발자] 다운잼 +{n}{(gm.TacticsSystem.GemsOn ? "" : " (보통 난이도: 유지비 없음)")}");
        }

        /// <summary>개발자: 던전 자원 (목재/석재/마정석).</summary>
        public void DevAddRes(int wood, int stone, int crystal)
        {
            gm.RunEventSystem.GainRes(gm.PortalUnit, wood, stone, crystal);
            gm.AddLog($"[개발자] 목재 +{wood} · 석재 +{stone} · 마정석 +{crystal}");
        }

        public void DevGiveCard(string id)
        {
            if (!Database.Cards.TryGetValue(id, out var c)) return;
            gm.CardSystem.AddToHand(c);
            gm.AddLog($"[개발자] 카드 지급: {c.Name}");
        }

        /// <summary>개발자: 아군 무적 (피해를 받지 않음).</summary>
        public static bool DevInvincible;
        /// <summary>개발자: 순간이동 모드 — 유닛을 고른 뒤 빈 칸을 클릭.</summary>
        public bool DevTeleportMode { get; internal set; }
        public Unit DevTeleportUnit { get; internal set; }

        public void DevToggleInvincible()
        {
            DevInvincible = !DevInvincible;
            gm.AddLog(DevInvincible ? "[개발자] 아군 무적 켬" : "[개발자] 아군 무적 끔");
        }

        public void DevStartTeleport()
        {
            gm.InputController.ClearModes();
            DevTeleportMode = true;
            DevTeleportUnit = gm.Selected != null && !gm.Selected.Dead && !gm.Selected.IsBuilding ? gm.Selected : null;
            gm.AddLog(DevTeleportUnit != null ? $"[개발자] {DevTeleportUnit.Def.Name}: 옮길 칸을 클릭하세요 (다른 층은 미니맵 층 탭으로 · 우클릭 취소)" : "[개발자] 옮길 유닛을 클릭하세요 (우클릭 취소)");
        }

        internal void DevTeleportClick(Vector2Int p, Unit clicked)
        {
            if (DevTeleportUnit == null || DevTeleportUnit.Dead)
            {
                if (clicked == null || clicked.IsBuilding) { gm.AddLog("[개발자] 옮길 유닛을 클릭하세요"); return; }
                DevTeleportUnit = clicked;
                gm.AddLog($"[개발자] {clicked.Def.Name}: 옮길 칸을 클릭하세요");
                return;
            }
            var u = DevTeleportUnit;
            if (!gm.AbilitySystem.IsFreeTile(p, u.Flying)) { gm.AddLog("[개발자] 빈 칸이 아닙니다"); return; }
            u.Pos = p;
            u.transform.position = GameManager.GridToWorld(p);
            Art.Vfx("vfx_arcane", u.transform.position, 0.35f, 1.2f, gm.root);
            gm.AddPopup(u, "순간이동", new Color(0.7f, 0.5f, 1f));
            gm.AddLog($"[개발자] {u.Def.Name} → {p}{(gm.Map.MultiFloor ? $" ({gm.Map.FloorName(gm.Map.FloorOf(p))})" : "")}");
            DevTeleportMode = false;
            DevTeleportUnit = null;
            gm.FogSystem.fogDirty = true;
            gm.FogSystem.UpdateFog();
            gm.CombatSystem.synDirty = true;
        }

        public void DevStartKillMode()
        {
            gm.InputController.ClearModes();
            DevKillMode = true;
            gm.AddLog("[개발자] 처치할 유닛을 클릭하세요 (우클릭 취소)");
        }

        public void DevKill(Unit u)
        {
            DevKillMode = false;
            if (u == null || u.Dead) return;
            gm.AddLog($"[개발자] {u.Def.Name} 처치");
            u.Hp = 0;
            gm.Kill(u);
            if (!u.Dead && u.Broken) { u.Hp = 0; gm.Kill(u); }   // 아군 건물은 망가짐을 거쳐 바로 제거
        }

        /// <summary>해당 종류의 적을 모두 처치.</summary>
        public void DevKillType(string id)
        {
            int n = 0;
            foreach (var u in gm.Units.ToArray())
                if (u.Team == Team.Enemy && u.Def.Id == id && !u.Dead) { u.Hp = 0; gm.Kill(u); n++; }
            gm.AddLog($"[개발자] {Database.Unit(id)?.Name} {n}마리 처치");
        }

        public void DevKillVisibleEnemies()
        {
            int n = 0;
            foreach (var u in gm.Units.ToArray())
                if (u.Team == Team.Enemy && gm.FogSystem.Seen(u) && !u.Dead && !u.Def.Boss) { u.Hp = 0; gm.Kill(u); n++; }
            gm.AddLog($"[개발자] 보이는 적 {n}마리 처치");
        }

        /// <summary>맵 위 적 종류별 마릿수 (개발자 창 목록).</summary>
        public List<KeyValuePair<string, int>> DevEnemyTypes()
        {
            var counts = new Dictionary<string, int>();
            foreach (var u in gm.Units)
                if (u.Team == Team.Enemy && !u.Dead) counts[u.Def.Id] = counts.TryGetValue(u.Def.Id, out int c) ? c + 1 : 1;
            var list = new List<KeyValuePair<string, int>>(counts);
            list.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            return list;
        }

        public void DevHealAll()
        {
            foreach (var u in gm.Units)
                if (u.IsPlayer && !u.Dead) { u.Hp = u.MaxHp; u.Mp = u.MaxMp; }
            gm.AddLog("[개발자] 아군 전원 회복");
        }

        public void DevGiveAp(int n)
        {
            var u = gm.Selected;
            if (u == null || !u.Controllable) { gm.AddLog("[개발자] 아군 유닛을 선택하세요"); return; }
            u.Rolled = true;
            u.MoveSpent = false;
            u.Locked = false;
            u.Ap += n;
            gm.AddLog($"[개발자] {u.Def.Name} AP +{n} (이동 다시 가능)");
        }
        public static readonly string[] DevPlaceNames = { "", "가시 함정", "독 함정" };
        /// <summary>켜져 있으면 클릭한 칸에 함정을 놓는다 (우클릭으로 끌 때까지 계속). 임시 벽/상자는 방해물 유닛이라 소환으로.</summary>
        public DevPlaceKind DevPlace { get; internal set; }

        public void DevBeginPlace(DevPlaceKind k)
        {
            gm.InputController.ClearModes();
            DevPlace = k;
            gm.AddLog($"[개발자] {DevPlaceNames[(int)k]}: 칸을 클릭 (계속 가능 · 우클릭 취소)");
        }

        internal void DevPlaceAt(Vector2Int p)
        {
            var k = DevPlace;
            bool free = gm.AbilitySystem.IsFreeTile(p) && gm.BoardBuilder.cells[p.x, p.y] != null && !gm.Map.Links.ContainsKey(p) && !gm.Map.Gimmicks.ContainsKey(p);
            switch (k)
            {
                case DevPlaceKind.SpikeTrap:
                case DevPlaceKind.PoisonTrap:
                {
                    if (!free) { gm.AddLog("[개발자] 빈 바닥 칸을 클릭하세요"); return; }
                    var t = k == DevPlaceKind.SpikeTrap ? TrapType.Spike : TrapType.Poison;
                    gm.Map.Traps[p] = t;
                    gm.BoardBuilder.BuildTrap(p, t);
                    break;
                }
                default: return;
            }
            gm.FogSystem.minimapDirty = true;
            gm.FogSystem.fogDirty = true;
            gm.FogSystem.UpdateFog();
            gm.AddLog($"[개발자] {DevPlaceNames[(int)k]} {p}");
        }

        public void DevWakeBoss() => gm.BossSystem.WakeBoss("[개발자] 강제 각성");

        public void DevSpawnStalker()
        {
            if (gm.WorldSystem.Stalker != null) { gm.AddLog("[개발자] 추적자가 이미 있습니다"); return; }
            gm.StartCoroutine(gm.WorldSystem.SpawnStalker());
        }

        public void DevTakeTreasure()
        {
            if (gm.TreasureTaken) return;
            var u = gm.FirstPlayerUnit(x => true);
            if (u != null) gm.TakeTreasure(u);
            gm.CheckVictory();
        }

        // ── 돌발 이벤트 조절 (개발자 창 → 이벤트 탭) ─────────
        /// <summary>다음 웨이브가 오는 턴 (예고된 웨이브가 있으면 그 도착 턴).</summary>
        public int DevNextWaveTurn
        {
            get
            {
                foreach (var w in gm.RunEventSystem.waves) if (!w.Spawned) return w.Arrive;
                return gm.RunEventSystem.nextWaveTurn;
            }
        }
        public bool DevWavePlanned => gm.RunEventSystem.WavePending();
        public int DevMerchantTurn => gm.RunEventSystem.merchantTurn;
        public string DevMerchantState => gm.RunEventSystem.merchantState == 0 ? (EventTuning.MerchantOn ? "대기" : "꺼짐") : gm.RunEventSystem.merchantState == 1 ? "습격 중" : "끝남";

        /// <summary>다음 웨이브를 d턴 당기거나 미룬다 (이미 예고된 웨이브면 도착 턴을).</summary>
        public void DevShiftWave(int d)
        {
            var w = gm.RunEventSystem.waves.Find(x => !x.Spawned);
            if (w != null)
            {
                w.Arrive = Mathf.Max(gm.Turn + 1, w.Arrive + d);
                gm.RunEventSystem.nextWaveTurn = w.Arrive + EventTuning.WaveInterval;
                gm.AddLog($"[개발자] 웨이브 #{w.Index} 도착: {w.Arrive}턴");
                return;
            }
            gm.RunEventSystem.nextWaveTurn = Mathf.Max(gm.Turn + 1, gm.RunEventSystem.nextWaveTurn + d);
            gm.AddLog($"[개발자] 다음 웨이브: {gm.RunEventSystem.nextWaveTurn}턴 (예고는 {gm.RunEventSystem.WaveWarnTurns}턴 전)");
        }

        /// <summary>웨이브를 지금 바로: 예고된 웨이브가 있으면 출현, 없으면 정해서 바로 출현.</summary>
        public void DevWaveNow()
        {
            if (!gm.CanControl) return;
            gm.StartCoroutine(gm.InputController.PlayerAction(DevWaveNowRoutine()));
        }

        internal IEnumerator DevWaveNowRoutine()
        {
            var w = gm.RunEventSystem.waves.Find(x => !x.Spawned);
            if (w == null)
            {
                yield return gm.RunEventSystem.PlanWave(gm.Turn + 1);
                w = gm.RunEventSystem.waves.Find(x => !x.Spawned);
            }
            if (w == null) { gm.AddLog("[개발자] 웨이브를 놓을 곳이 없습니다"); yield break; }
            w.Arrive = gm.Turn;
            gm.RunEventSystem.SpawnWave(w);
            gm.AddLog($"[개발자] 웨이브 #{w.Index} 출현");
        }

        public void DevShiftMerchant(int d)
        {
            if (gm.RunEventSystem.merchantState != 0) { gm.AddLog("[개발자] 상인 이벤트가 이미 지나갔습니다 ('지금 상인'으로 다시)"); return; }
            gm.RunEventSystem.merchantTurn = Mathf.Max(gm.Turn, gm.RunEventSystem.merchantTurn + d);
            gm.AddLog($"[개발자] 상인 이벤트: {gm.RunEventSystem.merchantTurn}턴");
        }

        public void DevMerchantNow()
        {
            if (!gm.CanControl) return;
            if (gm.RunEventSystem.eventMerchant != null && !gm.RunEventSystem.eventMerchant.Dead) { gm.AddLog("[개발자] 떠돌이 상인이 이미 맵에 있습니다"); return; }
            gm.StartCoroutine(gm.InputController.PlayerAction(gm.RunEventSystem.MerchantEvent()));
        }

        public void DevWallBurstNow()
        {
            if (!gm.CanControl) return;
            var players = gm.Units.FindAll(u => u.Controllable && !u.Dead && !u.IsBuilding);
            var target = gm.Selected != null && gm.Selected.Controllable ? gm.Selected : players.Count > 0 ? players[Random.Range(0, players.Count)] : null;
            var spot = target != null ? gm.WorldSystem.WallBurstSpot(target.Pos) : null;
            if (!spot.HasValue) { gm.AddLog("[개발자] 근처에 튀어나올 벽이 없습니다"); return; }
            gm.WorldSystem.SpawnBurst(spot.Value, "벽 속에서");
        }
    }

    // ── 설치 (함정) ───────────────────────────────────
    public enum DevPlaceKind { None, SpikeTrap, PoisonTrap }
}
