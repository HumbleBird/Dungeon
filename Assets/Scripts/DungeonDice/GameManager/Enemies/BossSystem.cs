using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    public enum BossPhase { Dormant, Awake }

    /// <summary>
    /// 보스(Database.Bosses 중 무작위: 오크 족장 · 보스 슬라임) 진행.
    /// - 처음에는 보스룸에서 잠들어 있다.
    /// - 깨어나는 조건: 플레이어 유닛이 보스룸에 들어감 / 적을 일정 수 처치 / 일정 턴 경과 / 보스가 공격받음
    /// - 깨어나면 소환 제단으로 돌진하고, 가까이 있는 유닛과는 먼저 싸운다 (GameManager.AI의 ChargeAct).
    /// </summary>
    public class BossSystem
    {
        readonly GameManager gm;
        public BossSystem(GameManager gm) { this.gm = gm; }

        public Unit Boss { get; internal set; }
        public BossPhase BossState { get; internal set; }
        public int Kills { get; internal set; }
        /// <summary>보스 · 거대 웜 등장 경고 (화면 중앙 붉은 띠): 제목 / 아랫줄.</summary>
        public string BossAlertTitle { get; internal set; }
        public string BossAlert { get; internal set; }
        public float BossAlertTime { get; internal set; } = -100f;
        /// <summary>보스와 (분열하는 보스면) 그 조각이 모두 쓰러졌는가.</summary>
        public bool BossDead
        {
            get
            {
                if (Boss == null)
                {
                    // 불러오기 후: 보스 본체는 없고 조각만 남은 경우
                    foreach (var u in gm.Units)
                        if (!u.Dead && u.SplitRoot != null && Database.Unit(u.SplitRoot) is UnitDef rd && rd.Boss) return false;
                    return true;
                }
                if (!Boss.Dead) return false;
                if (Boss.SplitFamily == 0) return true;
                foreach (var u in gm.Units) if (!u.Dead && u.SplitFamily == Boss.SplitFamily) return false;
                return true;
            }
        }

        /// <summary>이번 판 보스의 이름 (오크 족장 · 보스 슬라임 …).</summary>
        public string BossName => BossId != null && Database.Unit(BossId) is UnitDef d ? d.Name : "보스";
        /// <summary>이번 판 보스의 Id. 쓰러져 사라진 뒤에도 남는다 (저장에도 들어감).</summary>
        public string BossId { get; internal set; }
        /// <summary>"보스 오크 족장", "보스 슬라임": 이름이 이미 '보스'로 시작하면 겹쳐 쓰지 않는다.</summary>
        public static string Titled(string name) => name.StartsWith("보스") ? name : "보스 " + name;

        /// <summary>살아 있는 보스 본체 또는 (분열했으면) 그 조각 전부.</summary>
        public List<Unit> LivingBossParts()
        {
            var l = new List<Unit>();
            foreach (var u in gm.Units)
                if (!u.Dead && u.Team == Team.Enemy && (u.Def.Boss || (u.SplitRoot != null && Database.Unit(u.SplitRoot) is UnitDef rd && rd.Boss))) l.Add(u);
            return l;
        }

        /// <summary>보스 각성 게이지 중 처치가 채운 부분 / 턴이 채운 부분 (합이 1이 되면 깨어남).</summary>
        public float BossKillPart => GenTuning.BossWakeKills > 0 ? Kills / (float)GenTuning.BossWakeKills : 0f;
        public float BossTurnPart => GenTuning.BossWakeTurn > 0 ? Mathf.Max(0, gm.Turn - 1) / (float)GenTuning.BossWakeTurn : 0f;
        /// <summary>[타임 어택 전용] 실제 시간이 채우는 몫 (BossWakeMinutes분이면 시간만으로 가득). 기본은 0.</summary>
        public float BossTimePart => gm.RunEventSystem.TimeLimitOn ? gm.RunEventSystem.PlayTime / (GenTuning.BossWakeMinutes * 60f) : 0f;
        public float BossProgress => Mathf.Clamp01(BossKillPart + Mathf.Max(BossTurnPart, BossTimePart));
        public bool BossBattle => BossState == BossPhase.Awake && !BossDead;

        internal void InitBoss()
        {
            Boss = null;
            foreach (var u in gm.Units) if (u.Def.Boss) { Boss = u; break; }
            BossId = Boss != null ? Boss.Def.Id : LivingBossParts() is { Count: > 0 } parts ? parts[0].SplitRoot : null;
            BossState = BossPhase.Dormant;
            Kills = 0;
            gm.RunEventSystem.bossWokeTurn = 0; gm.RunEventSystem.bossWokeTime = 0f; gm.RunEventSystem.playerLosses = 0;
            BossAlert = null;
            BossAlertTime = -100f;
        }

        internal void WakeBoss(string reason)
        {
            if (BossState == BossPhase.Awake || Boss == null || Boss.Dead || gm.IsOver) return;
            BossState = BossPhase.Awake;
            Boss.Aggro = true;
            BigAlert($"{BossName}이(가) 깨어났다!", $"{reason} — 본진으로 진군합니다!");
            gm.RunEventSystem.bossWokeTurn = gm.Turn; gm.RunEventSystem.bossWokeTime = gm.RunEventSystem.PlayTime;
            gm.BoardBuilder.Shake(0.4f);
            AudioManager.Sfx(Sounds.WallBreak, 0.6f);
            gm.AddLog($"<color=#ff8a5a>{reason} — {BossName}이(가) 깨어나 소환 제단으로 진군합니다!</color>");
            gm.StartCoroutine(gm.DayNightSystem.BossCinematic());   // 보스와 주변을 잠깐 보여 주는 카메라 연출
        }

        internal void BigAlert(string title, string sub)
        {
            BossAlertTitle = title;
            BossAlert = sub;
            BossAlertTime = Time.time;
        }

        /// <summary>보스 각성 조건 검사 (유닛 이동/처치/턴 시작 때 호출).</summary>
        internal void CheckBossWake(Unit mover = null)
        {
            if (BossState != BossPhase.Dormant || Boss == null || Boss.Dead) return;
            WarnBeforeWake(mover);
            if (GenTuning.BossWakeRoom && mover != null && mover.IsPlayer && gm.Map.BossRoom.Contains(mover.Pos))
                WakeBoss($"{mover.Def.Name}이(가) 보스룸에 들어섰습니다. 보스 전투 시작");
            else if (BossProgress >= 1f)
                WakeBoss(BossTimePart > BossTurnPart ? $"던전에 머문 시간이 길어지자 ({RunEventSystem.FormatTime(gm.RunEventSystem.PlayTime)})" : $"부하 {Kills}마리가 쓰러지고 {gm.Turn}턴이 흐르자");
        }

        /// <summary>이미 띄운 경고 (1 = 게이지, 2 = 보스룸 앞). 판마다 한 번씩만.</summary>
        internal int WarnedBits;

        void WarnBeforeWake(Unit mover)
        {
            if ((WarnedBits & 2) == 0 && GenTuning.BossWakeRoom && mover != null && mover.Controllable && !gm.Map.BossRoom.Contains(mover.Pos))
            {
                var r = gm.Map.BossRoom; int k = ProgressTuning.BossRoomWarnRange;
                if (new RectInt(r.x - k, r.y - k, r.width + k * 2, r.height + k * 2).Contains(mover.Pos))
                {
                    WarnedBits |= 2;
                    gm.WorldSystem.ShowAlert("보스룸 바로 앞", $"안에 들어서면 {BossName}이(가) 깨어나 본진으로 진군합니다. 준비가 되면 들어가세요.");
                }
            }
            if ((WarnedBits & 1) == 0 && BossProgress >= ProgressTuning.BossWarnAt && BossProgress < 1f)
            {
                WarnedBits |= 1;
                int left = GenTuning.BossWakeTurn > 0 ? Mathf.Max(1, Mathf.CeilToInt((1f - BossProgress) * GenTuning.BossWakeTurn)) : 0;
                string when = left > 0 ? $"늦어도 {left}턴 뒤에 깨어납니다." : "곧 깨어납니다.";
                gm.WorldSystem.ShowAlert("보스가 뒤척입니다", $"{when} 적을 처치하면 더 빨라집니다 — 본진 지킬 준비를 하세요.");
                gm.AddLog($"<color=#ff8a5a>{BossName}이(가) 뒤척입니다. {when}</color>");
                AudioManager.Sfx(Sounds.Curse, 0.6f);
            }
        }

        /// <summary>보스 각성 조건 문구 (꺼진 조건은 뺌).</summary>
        public List<string> BossWakeParts()
        {
            var l = new List<string>();
            if (GenTuning.BossWakeRoom) l.Add("보스룸 진입");
            if (GenTuning.BossWakeHit) l.Add("공격");
            if (GenTuning.BossWakeKills > 0) l.Add($"처치 {Kills}/{GenTuning.BossWakeKills}");
            if (GenTuning.BossWakeTurn > 0) l.Add($"턴 {Mathf.Max(0, gm.Turn - 1)}/{GenTuning.BossWakeTurn}");
            if (gm.RunEventSystem.TimeLimitOn) l.Add($"{GenTuning.BossWakeMinutes}분");
            return l;
        }

        /// <summary>보스(분열 보스는 마지막 조각까지) 처치: 업적 · 자원 · 안내.</summary>
        internal void OnBossSlain(Unit at)
        {
            Achievements.Unlock("boss");
            gm.RunEventSystem.GainRes(at, 0, 5, 8);
            gm.RunEventSystem.GainRelic(at, "보스 처치");
            if (gm.TreasureTaken) return;
            gm.AddLog($"{BossName}을(를) 쓰러뜨렸습니다! 보물상자를 획득하세요.");
            gm.AddLog($"<color=#ffb855>보물상자의 위치가 지도에 표시되었습니다{(gm.Map.MultiFloor ? $" ({gm.Map.FloorName(gm.Map.FloorOf(gm.Map.Treasure))})" : "")}.</color>");
            PointToTreasure();
        }

        /// <summary>보스가 쓰러진 뒤: 보물 둘레의 안개를 걷고 금빛 깃발을 세운다 (불러온 판에서도 다시).</summary>
        internal void PointToTreasure()
        {
            if (gm.TreasureTaken || gm.IsOver) return;
            gm.FogSystem.RevealArea(gm.Map.Treasure, 2);
            if (treasureMark != null) UnityEngine.Object.Destroy(treasureMark);   // 불러올 때: 예전 보드의 것은 곧 사라지므로 늘 새로 세운다
            treasureMark = gm.WorldSystem.MakeQuestMarker(gm.Map.Treasure);
        }
        GameObject treasureMark;   // 판이 바뀌면 보드와 함께 사라진다

        internal void OnEnemyKilled(Unit u)
        {
            if (u.Def.Boss) return;
            Kills++;
            CheckBossWake();
        }
    }
}
