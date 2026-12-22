using System;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>결과 창에 보여 줄 이번 판 기록. GameSave에 그대로 들어간다 (예전 저장에는 없음 → 0부터).</summary>
    [Serializable]
    public class RunStats
    {
        [Serializable] public class UnitRecord { public int uid, level, kills; public string id; }
        public int kills;
        public List<UnitRecord> units = new List<UnitRecord>();
        public List<string> bosses = new List<string>();   // 쓰러뜨린 보스 (메인 · 룸 · 에어리어)의 유닛 Id

        internal void OnKill(Unit dead, Unit killer)
        {
            if (dead.Team != Team.Enemy) return;
            kills++;
            if (killer == null || !killer.IsPlayer || killer.IsBuilding) return;
            var r = units.Find(x => x.uid == killer.Uid);
            if (r == null) units.Add(r = new UnitRecord { uid = killer.Uid, id = killer.Def.Id });
            r.kills++;
            r.level = killer.Level;
        }

        /// <summary>가장 많이 쓰러뜨린 유닛 (도중에 쓰러졌어도 남는다). 없으면 null.</summary>
        internal UnitRecord Best()
        {
            UnitRecord b = null;
            foreach (var r in units) if (b == null || r.kills > b.kills) b = r;
            return b;
        }
    }

    [Serializable] public class LevelUpSave { public int uid, level; public List<string> options = new List<string>(); }

    /// <summary>해골 지네의 예고와 재사용 대기.</summary>
    [Serializable] public class CentipedeSave { public List<Vector2Int> tiles = new List<Vector2Int>(); public bool coil; public int burrowCd = 1, coilCd, shed; }

    /// <summary>본진 제단 상점의 상태.</summary>
    [Serializable]
    public class AltarSave
    {
        public int redraws, heals, upgrades, buys, offerTurn;
        public bool rescueTold;
        public List<string> offers = new List<string>();
    }
}
