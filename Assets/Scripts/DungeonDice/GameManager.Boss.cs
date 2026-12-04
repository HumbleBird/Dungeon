using UnityEngine;

namespace DungeonDice
{
    public enum BossPhase { Dormant, Awake }

    /// <summary>
    /// 보스(오크 족장) 진행.
    /// - 처음에는 보스룸에서 잠들어 있다.
    /// - 깨어나는 조건: 플레이어 유닛이 보스룸에 들어감 / 적을 일정 수 처치 / 일정 턴 경과 / 보스가 공격받음
    /// - 깨어나면 소환 제단으로 돌진하고, 가까이 있는 유닛과는 먼저 싸운다 (GameManager.AI의 ChargeAct).
    /// </summary>
    public partial class GameManager
    {
        public Unit Boss { get; private set; }
        public BossPhase BossState { get; private set; }
        public int Kills { get; private set; }
        public string BossAlert { get; private set; }
        public float BossAlertTime { get; private set; } = -100f;
        public bool BossDead => Boss == null || Boss.Dead;

        void InitBoss()
        {
            Boss = null;
            foreach (var u in Units) if (u.Def.Boss) { Boss = u; break; }
            BossState = BossPhase.Dormant;
            Kills = 0;
            BossAlert = null;
            BossAlertTime = -100f;
        }

        void WakeBoss(string reason)
        {
            if (BossState == BossPhase.Awake || BossDead || IsOver) return;
            BossState = BossPhase.Awake;
            Boss.Aggro = true;
            BossAlert = reason;
            BossAlertTime = Time.time;
            Shake(0.4f);
            AudioManager.Sfx(Sounds.WallBreak, 0.6f);
            AddLog($"<color=#ff8a5a>{reason} — 오크 족장이 깨어나 소환 제단으로 진군합니다!</color>");
        }

        /// <summary>보스 각성 조건 검사 (유닛 이동/처치/턴 시작 때 호출).</summary>
        void CheckBossWake(Unit mover = null)
        {
            if (BossState != BossPhase.Dormant || BossDead) return;
            if (mover != null && mover.IsPlayer && Map.BossRoom.Contains(mover.Pos))
                WakeBoss($"{mover.Def.Name}이(가) 보스룸에 들어섰습니다. 보스 전투 시작");
            else if (Kills >= Database.BossWakeKills)
                WakeBoss($"부하 {Kills}마리가 쓰러지자");
            else if (Turn >= Database.BossWakeTurn)
                WakeBoss($"{Turn}턴이 지나자");
        }

        void OnEnemyKilled(Unit u)
        {
            if (u.Def.Boss) return;
            Kills++;
            CheckBossWake();
        }
    }
}
