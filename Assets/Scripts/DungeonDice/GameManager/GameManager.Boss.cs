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
    public partial class GameManager
    {
        public Unit Boss { get; private set; }
        public BossPhase BossState { get; private set; }
        public int Kills { get; private set; }
        /// <summary>보스 · 거대 웜 등장 경고 (화면 중앙 붉은 띠): 제목 / 아랫줄.</summary>
        public string BossAlertTitle { get; private set; }
        public string BossAlert { get; private set; }
        public float BossAlertTime { get; private set; } = -100f;
        /// <summary>보스와 (분열하는 보스면) 그 조각이 모두 쓰러졌는가.</summary>
        public bool BossDead
        {
            get
            {
                if (Boss == null)
                {
                    // 불러오기 후: 보스 본체는 없고 조각만 남은 경우
                    foreach (var u in Units)
                        if (!u.Dead && u.SplitRoot != null && Database.Unit(u.SplitRoot) is UnitDef rd && rd.Boss) return false;
                    return true;
                }
                if (!Boss.Dead) return false;
                if (Boss.SplitFamily == 0) return true;
                foreach (var u in Units) if (!u.Dead && u.SplitFamily == Boss.SplitFamily) return false;
                return true;
            }
        }

        /// <summary>이번 판 보스의 이름 (오크 족장 · 보스 슬라임 …).</summary>
        public string BossName => Boss != null ? Boss.Def.Name : "보스";

        /// <summary>보스 각성 게이지 중 처치가 채운 부분 / 턴이 채운 부분 (합이 1이 되면 깨어남).</summary>
        public float BossKillPart => GenTuning.BossWakeKills > 0 ? Kills / (float)GenTuning.BossWakeKills : 0f;
        public float BossTurnPart => GenTuning.BossWakeTurn > 0 ? Mathf.Max(0, Turn - 1) / (float)GenTuning.BossWakeTurn : 0f;
        /// <summary>[타임 어택 전용] 실제 시간이 채우는 몫 (BossWakeMinutes분이면 시간만으로 가득). 기본은 0.</summary>
        public float BossTimePart => TimeLimitOn ? PlayTime / (GenTuning.BossWakeMinutes * 60f) : 0f;
        public float BossProgress => Mathf.Clamp01(BossKillPart + Mathf.Max(BossTurnPart, BossTimePart));
        public bool BossBattle => BossState == BossPhase.Awake && !BossDead;

        void InitBoss()
        {
            Boss = null;
            foreach (var u in Units) if (u.Def.Boss) { Boss = u; break; }
            BossState = BossPhase.Dormant;
            Kills = 0;
            bossWokeTurn = 0; bossWokeTime = 0f; playerLosses = 0;
            BossAlert = null;
            BossAlertTime = -100f;
        }

        void WakeBoss(string reason)
        {
            if (BossState == BossPhase.Awake || Boss == null || Boss.Dead || IsOver) return;
            BossState = BossPhase.Awake;
            Boss.Aggro = true;
            BigAlert($"{BossName}이(가) 깨어났다!", $"{reason} — 본진으로 진군합니다!");
            bossWokeTurn = Turn; bossWokeTime = PlayTime;
            Shake(0.4f);
            AudioManager.Sfx(Sounds.WallBreak, 0.6f);
            AddLog($"<color=#ff8a5a>{reason} — {BossName}이(가) 깨어나 소환 제단으로 진군합니다!</color>");
            StartCoroutine(BossCinematic());   // 보스와 주변을 잠깐 보여 주는 카메라 연출
        }

        void BigAlert(string title, string sub)
        {
            BossAlertTitle = title;
            BossAlert = sub;
            BossAlertTime = Time.time;
        }

        /// <summary>보스 각성 조건 검사 (유닛 이동/처치/턴 시작 때 호출).</summary>
        void CheckBossWake(Unit mover = null)
        {
            if (BossState != BossPhase.Dormant || Boss == null || Boss.Dead) return;
            if (GenTuning.BossWakeRoom && mover != null && mover.IsPlayer && Map.BossRoom.Contains(mover.Pos))
                WakeBoss($"{mover.Def.Name}이(가) 보스룸에 들어섰습니다. 보스 전투 시작");
            else if (BossProgress >= 1f)
                WakeBoss(BossTimePart > BossTurnPart ? $"던전에 머문 시간이 길어지자 ({GameManager.FormatTime(PlayTime)})" : $"부하 {Kills}마리가 쓰러지고 {Turn}턴이 흐르자");
        }

        /// <summary>보스 각성 조건 문구 (꺼진 조건은 뺌).</summary>
        public List<string> BossWakeParts()
        {
            var l = new List<string>();
            if (GenTuning.BossWakeRoom) l.Add("보스룸 진입");
            if (GenTuning.BossWakeHit) l.Add("공격");
            if (GenTuning.BossWakeKills > 0) l.Add($"처치 {Kills}/{GenTuning.BossWakeKills}");
            if (GenTuning.BossWakeTurn > 0) l.Add($"턴 {Mathf.Max(0, Turn - 1)}/{GenTuning.BossWakeTurn}");
            if (TimeLimitOn) l.Add($"{GenTuning.BossWakeMinutes}분");
            return l;
        }

        /// <summary>보스(분열 보스는 마지막 조각까지) 처치: 업적 · 자원 · 안내.</summary>
        void OnBossSlain(Unit at)
        {
            Achievements.Unlock("boss");
            GainRes(at, 0, 5, 8);
            if (!TreasureTaken) AddLog($"{BossName}을(를) 쓰러뜨렸습니다! 보물상자를 획득하세요.");
        }

        void OnEnemyKilled(Unit u)
        {
            if (u.Def.Boss) return;
            Kills++;
            CheckBossWake();
        }
    }
}
