using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 망가진 건물과 방해물.
    /// - 아군 건물(본진 제외)은 체력이 0이 되면 '망가짐' 상태가 된다: 효과가 모두 꺼진 중립 방해물로 남는다.
    ///   골드를 내고 재건(비쌈)하거나 철거(쌈)할 수 있고, 다시 공격해서 내구도를 깎으면 완전히 부서진다.
    /// - 임시 벽/임시 상자: 중립 방해물. 길을 막고, 누구든 공격해서 부술 수 있다.
    /// </summary>
    public class ObstacleSystem
    {
        readonly GameManager gm;
        public ObstacleSystem(GameManager gm) { this.gm = gm; }

        /// <summary>아군 건물이 체력 0이 됨 → 망가짐.</summary>
        internal void BreakBuilding(Unit u)
        {
            u.Hp = Database.BrokenHp(u.Def);
            u.Shield = 0;
            u.Statuses.Clear();
            u.SetTeam(Team.Neutral);
            u.SetBroken(true);
            if (gm.Selected == u) gm.InputController.ClearModes();
            Art.Vfx("vfx_dust", u.transform.position, 0.6f, 2f, gm.root);
            gm.StartCoroutine(gm.BoardBuilder.Debris(u.transform.position));
            AudioManager.Sfx(Sounds.BuildingBreak, 0.8f);
            gm.FeelSystem.FeelBreak();
            gm.AddPopup(u, "망가짐!", new Color(1f, 0.6f, 0.35f));
            gm.AddLog($"<color=#ff9a6a>{u.Def.Name}이(가) 망가졌습니다!</color> 효과가 꺼지고 방해물이 됩니다. " +
                   $"(선택해서 재건 {Database.RebuildCost(u.Def)}골드 / 철거 {Database.DemolishCost}골드)");
            gm.CombatSystem.RefreshSynergies();
        }

        public bool CanRebuild(Unit u, out string why)
        {
            why = null;
            if (u == null || u.Dead || !u.Broken) { why = "망가진 건물이 아님"; return false; }
            if (!gm.CanControl) { why = "지금은 할 수 없음"; return false; }
            int cost = Database.RebuildCost(u.Def);
            if (gm.Gold < cost) { why = $"골드 부족 ({cost} 필요)"; return false; }
            return true;
        }

        public bool CanDemolish(Unit u, out string why)
        {
            why = null;
            if (u == null || u.Dead || !u.Broken) { why = "망가진 건물이 아님"; return false; }
            if (!gm.CanControl) { why = "지금은 할 수 없음"; return false; }
            if (gm.Gold < Database.DemolishCost) { why = $"골드 부족 ({Database.DemolishCost} 필요)"; return false; }
            return true;
        }

        /// <summary>재건: 골드를 내고 체력을 가득 채운 아군 건물로 되돌린다.</summary>
        public void RebuildBuilding(Unit u)
        {
            if (!CanRebuild(u, out var why)) { gm.AddLog($"재건 불가: {why}"); return; }
            int cost = Database.RebuildCost(u.Def);
            gm.Gold -= cost;
            u.SetTeam(Team.Player);
            u.SetBroken(false);
            u.Hp = u.MaxHp;
            u.Shield = 0;
            u.SetHidden(false);
            Art.Vfx("vfx_buff", u.transform.position + Vector3.up * 0.2f, 0.45f, 2f, gm.root);
            AudioManager.Sfx(Sounds.CardUse, 0.8f);
            u.Flash(new Color(1f, 0.85f, 0.4f));
            gm.StartCoroutine(gm.AbilitySystem.PopIn(u));
            gm.AddPopup(u, "재건!", new Color(1f, 0.85f, 0.4f));
            gm.AddLog($"{u.Def.Name} 재건 (-{cost} 골드)");
        }

        /// <summary>철거: 적은 골드로 망가진 건물을 완전히 치운다.</summary>
        public void DemolishBuilding(Unit u)
        {
            if (!CanDemolish(u, out var why)) { gm.AddLog($"철거 불가: {why}"); return; }
            gm.Gold -= Database.DemolishCost;
            gm.AddLog($"{u.Def.Name} 철거 (-{Database.DemolishCost} 골드)");
            if (gm.Selected == u) gm.Selected = null;
            u.Hp = 0;
            gm.Kill(u);
        }

        /// <summary>방해물/망가진 건물이 완전히 부서짐: 잔해 + (상자) 골드.</summary>
        internal void OnObstacleDestroyed(Unit u)
        {
            gm.StartCoroutine(gm.BoardBuilder.Debris(u.transform.position));
            AudioManager.Sfx(Sounds.WoodBreak, 0.8f);
            if (!u.Hidden) gm.FeelSystem.FeelBreak();
            gm.AddLog($"{u.Def.Name}{(u.Broken ? "(망가짐)" : "")} 완전히 부서짐");
            var killer = gm.ActionSystem.lastAttacker;
            if (killer != null && killer.IsPlayer && (u.Def.IsObstacle || u.Broken)) gm.RunEventSystem.GainRes(u, 1, 0, 0);   // 부순 나무 → 목재
            if (killer != null && killer.IsPlayer && Random.value * 100f < Relics.ObjectDropPct) gm.RunEventSystem.GainRelic(u, "부순 오브젝트");
            if (killer != null && killer.IsPlayer && u.Def.IsObstacle) gm.ActionSystem.GainXp(killer, Leveling.ObstacleXp, "부순 오브젝트");
            if (u.Def.DropGoldMax > 0 && killer != null && killer.IsPlayer)
            {
                int g = Random.Range(0, u.Def.DropGoldMax + 1);
                if (g > 0)
                {
                    gm.Gold += g;
                    gm.AddPopup(u, $"+{g} 골드", new Color(1f, 0.85f, 0.3f));
                }
            }
        }

        /// <summary>
        /// 길이 막힌 적: 사거리 안의 방해물 중 가장 가까운 상대 쪽에 있는 것을 고른다.
        /// 그 방해물을 치우면 상대에게 더 가까워질 때만.
        /// </summary>
        internal Unit BlockingObstacle(Unit e, AbilityDef basic)
        {
            if (basic == null) return null;
            int here = gm.EnemyAI.NearestHostileDistance(e.Pos, e.Team);
            if (here == int.MaxValue || here > 14) return null;   // 상대가 너무 멀면 굳이 부수지 않음
            Unit best = null;
            int bestD = here;
            foreach (var o in gm.Units)
            {
                if (!o.IsNeutral || !o.IsObstacle || o.Dead || GameManager.Manhattan(e.Pos, o.Pos) > basic.Range) continue;
                int d = gm.EnemyAI.NearestHostileDistance(o.Pos, e.Team);
                if (d < bestD) { bestD = d; best = o; }
            }
            return best;
        }
    }
}
