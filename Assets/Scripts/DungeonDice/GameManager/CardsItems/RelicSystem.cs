using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>숫자를 더하는 대신 규칙을 바꾸는 유물들. 장착하면 RunConfig.Powers에 이름이 올라가고, 여기서 때에 맞춰 발동한다.</summary>
    public class RelicSystem
    {
        readonly GameManager gm;
        public RelicSystem(GameManager gm) { this.gm = gm; }

        static readonly Color Glow = new Color(0.85f, 0.65f, 1f);
        internal int dodgeTurn = -1;     // 거울 조각을 쓴 턴
        internal bool candleUsed;        // 마지막 촛불을 썼는가 (판마다 한 번)
        readonly Dictionary<int, (int turn, int n)> refunds = new Dictionary<int, (int, int)>();

        internal void Reset() { dodgeTurn = -1; candleUsed = false; refunds.Clear(); }
        public static bool Has(string power) => RunConfig.Current.Powers.Contains(power);

        /// <summary>거울 조각: 매 턴 아군이 처음 맞을 공격 하나를 피한다.</summary>
        internal bool Dodges(Unit caster, Unit target)
        {
            if (!Has("mirror") || dodgeTurn == gm.Turn || caster == null || caster.Team != Team.Enemy || !target.Controllable) return false;
            dodgeTurn = gm.Turn;
            gm.AddPopup(target, "거울 조각!", Glow);
            return true;
        }

        /// <summary>납 박은 주사위: 주사위가 모두 가장 큰 눈이면 골드와 보호막.</summary>
        internal void OnRoll(Unit u, int raw)
        {
            if (!Has("loaded") || !u.Controllable || raw < Mathf.Clamp(u.Def.DiceCount, 1, 6) * Mathf.Max(2, u.Def.DiceSides)) return;
            gm.Gold += ContentTuning.LuckyGold;
            u.Shield += ContentTuning.LuckyShield;
            gm.AddPopup(u, $"최고 눈! 골드 +{ContentTuning.LuckyGold} · 보호막 +{ContentTuning.LuckyShield}", Glow);
            gm.AddLog($"<color=#c58cff>납 박은 주사위</color>: {u.Def.Name} — 골드 +{ContentTuning.LuckyGold}, 보호막 +{ContentTuning.LuckyShield}");
        }

        internal void OnKill(Unit dead, Unit killer)
        {
            if (dead.Team == Team.Enemy)
            {
                if (killer != null && killer.Controllable && !killer.Dead)
                {
                    int gold = gm.ItemSystem.KillGold(killer);
                    if (gold > 0) { gm.Gold += gold; gm.AddPopup(killer, $"약탈 +{gold} 골드", new Color(1f, 0.85f, 0.3f)); }
                    if (Has("hunter") && gm.Phase == GamePhase.Player)
                    {
                        var r = refunds.TryGetValue(killer.Uid, out var x) && x.turn == gm.Turn ? x : (gm.Turn, 0);
                        if (r.Item2 < ContentTuning.HunterApCap)
                        {
                            refunds[killer.Uid] = (gm.Turn, r.Item2 + 1);
                            killer.Ap++;
                            gm.AddPopup(killer, "사냥꾼의 눈! AP +1", Glow);
                        }
                    }
                }
                // 역병 종: 독이 피해가 아니라 상태로만 옮으므로 연쇄로 끝없이 터지지 않는다
                if (Has("plague") && dead.Statuses.Exists(s => s.Kind == StatusKind.Dot && s.Label.Contains("독")))
                    foreach (var u in gm.Units)
                    {
                        if (u.Dead || u == dead || u.Team != Team.Enemy || u.IsBuilding || AbilitySystem.PoisonKin(u) || GameManager.Chebyshev(u.Pos, dead.Pos) > 1 || gm.Map.FloorOf(u.Pos) != gm.Map.FloorOf(dead.Pos)) continue;
                        u.Statuses.Add(new Status { Kind = StatusKind.Dot, Amount = ContentTuning.PlagueDmg, Turns = ContentTuning.PlagueTurns, Label = "독" });
                        gm.AddPopup(u, "역병 종!", new Color(0.6f, 1f, 0.3f));
                    }
            }
            else if (dead.Controllable && Has("blood"))
            {
                foreach (var u in gm.Units)
                    if (u.Controllable && !u.Dead && u != dead) u.Statuses.Add(new Status { Kind = StatusKind.AtkBuff, Amount = ContentTuning.BloodAtk, Turns = ContentTuning.BloodTurns, Label = "피의 서약" });
                gm.AddLog($"<color=#c58cff>피의 서약</color>: 남은 아군 공격력 +{ContentTuning.BloodAtk} ({ContentTuning.BloodTurns}턴)");
            }
        }

        /// <summary>마지막 촛불: 제단이 부서질 피해를 판마다 한 번 체력 1로 버틴다.</summary>
        internal int CapDamage(Unit t, int dmg)
        {
            if (!t.Def.IsPortal || candleUsed || t.Hp - dmg > 0 || !Has("candle")) return dmg;
            candleUsed = true;
            gm.AddPopup(t, "마지막 촛불!", Glow, true);
            gm.AddLog("<color=#c58cff>마지막 촛불이 야영지 모닥불을 지켰습니다! (판마다 한 번)</color>");
            Art.Vfx("vfx_holy", t.transform.position + Vector3.up * 0.3f, 0.6f, 2f, gm.root);
            return Mathf.Max(0, t.Hp - 1);
        }

        /// <summary>메아리 뿔피리: 쓴 스킬 카드가 가끔 손으로 돌아온다.</summary>
        internal void OnSkillCard(CardDef c)
        {
            if (!Has("echo") || Random.Range(0, 100) >= ContentTuning.EchoPct) return;
            gm.CardSystem.AddToHand(c);
            gm.AddLog($"<color=#c58cff>메아리 뿔피리</color>: {c.Name} 카드가 손으로 돌아왔습니다.");
        }

        /// <summary>맞은 유닛이 되돌려 주는 피해 (가시 우상: 방어 태세 · 가시 방패).</summary>
        internal int Reflect(Unit t, bool guarded) => t.Controllable ? (guarded && Has("thorn") ? ContentTuning.ThornDmg : 0) + gm.ItemSystem.ItemReflect(t) : 0;
    }
}
