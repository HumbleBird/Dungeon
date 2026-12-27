using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 전투 판정 (명중/회피, 치명타, 기절/기절 저항)과 카드 시너지.
    /// - 맞힐 확률 = 공격자 명중 - 대상 회피 (최소 Database.MinHitChance). 카드/도트/건물·방해물 대상은 항상 맞는다.
    /// - 치명타: 피해 × CritDamage%.
    /// - 기절: 스킬/카드의 기절 효과와 공격의 기절 확률 모두 대상의 기절 저항으로 막을 수 있다.
    /// - 시너지: 같은 태그를 가진 아군 유닛들이 서로 SynergyRadius칸 이내로 모여 '무리'를 이루면,
    ///   그 무리 안의 서로 다른 유닛 종류 수로 단계가 정해진다 (무리에 속한 유닛만 보너스).
    /// </summary>
    public class CombatSystem
    {
        readonly GameManager gm;
        public CombatSystem(GameManager gm) { this.gm = gm; }

        /// <summary>a와 b가 서로 적대하는가 (중립은 누구와도 적대하지 않음 — 공격 대상은 될 수 있음).</summary>
        public static bool Hostile(Team a, Team b) => a != b && a != Team.Neutral && b != Team.Neutral;

        // ── 능력치 ────────────────────────────────────────
        public int Accuracy(Unit u) => u == null ? 100 : u.Def.Accuracy + SynergyOf(u).Accuracy + Grades.Accuracy[GradeOf(u)];
        public int Evasion(Unit u) => u == null || u.IsBuilding ? 0 : Mathf.Max(0, u.Def.Evasion + u.BonusEvasion + SynergyOf(u).Evasion + Grades.Evasion[GradeOf(u)]);
        public int CritChance(Unit u) => u == null ? 0 : Mathf.Clamp(u.Def.CritChance + SynergyOf(u).Crit + Grades.Crit[GradeOf(u)] + gm.ItemSystem.ItemCrit(u), 0, 100);

        internal static int GradeOf(Unit u) => u == null ? 0 : Mathf.Clamp(u.Grade, 0, Grades.Count - 1);

        /// <summary>
        /// 이 유닛이 스킬을 쓸 때의 AP 소모. 등급이 높으면 줄어든다 (영웅: 특수 스킬 -1, 전설: 모든 스킬 -1, 최소 1).
        /// </summary>
        public int ApCostOf(AbilityDef ab, Unit u)
        {
            if (ab == null) return 0;
            if (ab.ApCost == 0 && ab.FromItem != null) return 0;   // 특수 화살: 은신 중이어도 AP가 들지 않는다 (횟수 제한)
            // 두 손 무기 유닛이 한 손 무기로 찌르기를 쓰면 턴당 1번 (AP 1짜리를 반복하는 편법 방지). shortcut: AP를 99로 올려 막음, 전용 사유 메시지가 필요하면 CanUse를 따로 둘 것
            if (u != null && u.UsingAlt && u.Def.NativeWeapon != null && AbilityDef.BaseId(ab.Id) == "stab" && u.ActionsThisTurn.Contains(ab.Name)) return 99;
            int stealth = u != null && u.Stealthed && AbilityDef.BaseId(ab.Id) != "vanish" ? 1 : 0;   // 은신: 스킬 AP +1
            int cost = ab.ApCost + (u != null && u.TwoHandItem != null && Unit.IsWeaponAttack(ab.Id) ? Database.TwoHandGearAp : 0);   // 양손 장비로 하는 일반 공격은 무겁다
            if (u == null || u.Grade <= 0 || cost <= 1) return cost + stealth;
            bool basic = u.Abilities.Length > 0 && u.Abilities[0] == ab.Id;
            return Mathf.Max(1, cost - Grades.ApCut(u.Grade, basic)) + stealth;
        }
        public int StunChance(Unit u) => u == null ? 0 : Mathf.Clamp(u.Def.StunChance + SynergyOf(u).StunChance + gm.ItemSystem.ItemStun(u), 0, 100);
        public int StunResist(Unit u) => u == null ? 0 : u.IsBuilding ? 100 : Mathf.Clamp(u.Def.StunResist + SynergyOf(u).StunResist, 0, 100);

        /// <summary>caster가 target을 맞힐 확률 (%).</summary>
        public int HitChance(Unit caster, Unit target)
        {
            if (caster == null || target == null) return 100;
            if (target.IsBuilding || target.IsStunned) return 100;              // 건물/방해물/기절한 대상은 피하지 못함
            if (target.Def.Boss && gm.BossSystem.BossState == BossPhase.Dormant) return 100;  // 잠든 보스
            return Mathf.Clamp(Accuracy(caster) - Evasion(target), Database.MinHitChance, 100);
        }

        internal HitRoll RollHit(Unit caster, Unit target)
        {
            if (caster == null) return new HitRoll { Hit = true };
            bool hit = Random.Range(0, 100) < HitChance(caster, target);
            bool crit = hit && !target.IsBuilding && Random.Range(0, 100) < CritChance(caster);
            return new HitRoll { Hit = hit, Crit = crit };
        }

        /// <summary>회피 연출: 옆으로 피하는 동작 + "회피!"</summary>
        internal void ShowMiss(Unit target, Unit caster)
        {
            var from = caster != null ? caster.transform.position : target.transform.position - gm.Cam.transform.forward;
            target.PlayDodge(from);
            gm.AddPopup(target, "회피!", new Color(0.75f, 0.9f, 1f));
            gm.AddLog($"{(caster != null ? caster.Def.Name : "공격")} → {target.Def.Name} <color=#9fd0ff>빗나감 (회피)</color>");
            if (!target.Hidden)
            {
                AudioManager.Sfx(Sounds.Evade, 0.75f);
                gm.FeelSystem.FeelDodge();
            }
        }

        /// <summary>기절 시도. 기절 저항 판정에 성공하면 막는다.</summary>
        internal void TryStun(Unit u, int turns, string why = null)
        {
            if (u == null || u.Dead || u.IsBuilding) return;
            int res = StunResist(u);
            if (res > 0 && Random.Range(0, 100) < res)
            {
                gm.AddPopup(u, "기절 저항!", new Color(0.85f, 0.85f, 0.95f));
                gm.AddLog($"{u.Def.Name}: 기절 저항 ({res}%)");
                return;
            }
            gm.InteractSystem.MarkActed(u);
            u.Statuses.RemoveAll(s => s.Kind == StatusKind.Stun);
            u.Statuses.Add(new Status { Kind = StatusKind.Stun, Turns = turns });
            u.PlayStunned();
            gm.AddPopup(u, why != null ? $"{why} 기절!" : "기절!", new Color(0.6f, 0.75f, 1f));
            gm.AddLog($"{u.Def.Name} 기절 ({turns}턴)");
            if (!u.Hidden) gm.FeelSystem.FeelStun();
        }

        // ── 시너지 ────────────────────────────────────────
        /// <summary>태그별 현재 단계 (-1 = 꺼짐)와 종류 수. RefreshSynergies()가 갱신.</summary>
        public readonly Dictionary<string, int> SynergyTiers = new Dictionary<string, int>();
        public readonly Dictionary<string, int> SynergyCounts = new Dictionary<string, int>();
        internal readonly HashSet<string> synSeen = new HashSet<string>();
        internal string synSignature = "";
        internal readonly Dictionary<Unit, SynergyTier> synCache = new Dictionary<Unit, SynergyTier>();
        internal static readonly SynergyTier NoBonus = new SynergyTier();
        /// <summary>(유닛, 시너지 Id) → 그 유닛이 속한 무리의 단계.</summary>
        internal readonly Dictionary<(Unit, string), int> synUnitTier = new Dictionary<(Unit, string), int>();
        /// <summary>시너지별 가장 강한 무리의 유닛들 (패널/하이라이트용).</summary>
        public readonly Dictionary<string, List<Unit>> SynergyGroups = new Dictionary<string, List<Unit>>();
        internal bool synDirty;

        /// <summary>
        /// 시너지 다시 계산: 태그별로 SynergyRadius 이내로 이어진 무리를 찾고, 무리마다 서로 다른 종류 수로 단계를 정한다.
        /// 바뀌면 로그를 남긴다.
        /// </summary>
        internal void RefreshSynergies(bool announce = true)
        {
            SynergyTiers.Clear();
            SynergyCounts.Clear();
            synCache.Clear();
            synUnitTier.Clear();
            SynergyGroups.Clear();
            var tagged = new List<Unit>();
            foreach (var s in Database.Synergies)
            {
                tagged.Clear();
                foreach (var u in gm.Units)
                    if (u.Controllable && !u.Dead && System.Array.IndexOf(u.Def.Tags, s.Id) >= 0) tagged.Add(u);

                int bestN = 0, bestTier = -1;
                List<Unit> bestGroup = null;
                var done = new HashSet<Unit>();
                foreach (var start in tagged)
                {
                    if (done.Contains(start)) continue;
                    // 무리 찾기 (체비셰프 거리 SynergyRadius 이내로 연결)
                    var group = new List<Unit> { start };
                    done.Add(start);
                    for (int gi = 0; gi < group.Count; gi++)
                        foreach (var o in tagged)
                            if (!done.Contains(o) && GameManager.Chebyshev(o.Pos, group[gi].Pos) <= Database.SynergyRadius) { done.Add(o); group.Add(o); }
                    synSeen.Clear();
                    foreach (var g in group) synSeen.Add(g.Def.Id);
                    int n = synSeen.Count, tier = -1;
                    for (int i = 0; i < s.Need.Length; i++) if (n >= s.Need[i]) tier = i;
                    foreach (var g in group) synUnitTier[(g, s.Id)] = tier;
                    if (n > bestN || (n == bestN && tier > bestTier)) { bestN = n; bestTier = tier; bestGroup = group; }
                }
                SynergyCounts[s.Id] = bestN;
                SynergyTiers[s.Id] = bestTier;
                if (bestGroup != null) SynergyGroups[s.Id] = bestGroup;
            }

            var sig = new System.Text.StringBuilder();
            foreach (var s in Database.Synergies) sig.Append(SynergyTiers[s.Id]).Append(',');
            var now = sig.ToString();
            if (now == synSignature) return;
            var before = synSignature;
            synSignature = now;
            if (!announce || before.Length == 0) return;

            var old = before.Split(',');
            int k = 0;
            foreach (var s in Database.Synergies)
            {
                int prev = k < old.Length && int.TryParse(old[k], out var p) ? p : -1;
                int cur = SynergyTiers[s.Id];
                k++;
                if (cur == prev) continue;
                string hex = ColorUtility.ToHtmlStringRGB(s.Color);
                if (cur > prev) gm.AddLog($"<color=#{hex}>시너지 발동 — {s.Name} {s.Need[cur]}: {s.Tiers[cur].Desc}</color>");
                else if (cur >= 0) gm.AddLog($"<color=#888888>시너지 약화 — {s.Name} {s.Need[cur]}: {s.Tiers[cur].Desc}</color>");
                else gm.AddLog($"<color=#888888>시너지 해제 — {s.Name}</color>");
            }
        }

        /// <summary>유닛이 받는 시너지 보너스 합 (아군 유닛만).</summary>
        internal SynergyTier SynergyOf(Unit u)
        {
            if (u == null || !u.IsPlayer || u.IsBuilding || u.Def.Tags.Length == 0) return NoBonus;
            if (synCache.TryGetValue(u, out var cached)) return cached;
            var sum = new SynergyTier();
            foreach (var tag in u.Def.Tags)
            {
                if (!synUnitTier.TryGetValue((u, tag), out int tier) || tier < 0) continue;
                var s = Database.Synergy(tag);
                if (s == null) continue;
                var t = s.Tiers[tier];
                sum.Atk += t.Atk; sum.Accuracy += t.Accuracy; sum.Evasion += t.Evasion; sum.Crit += t.Crit;
                sum.StunChance += t.StunChance; sum.StunResist += t.StunResist; sum.MpRegen += t.MpRegen;
            }
            synCache[u] = sum;
            return sum;
        }

        /// <summary>플레이어 턴 시작: 회복 시너지(신성) 적용 — 발동한 무리의 유닛만.</summary>
        internal void ApplyTurnSynergies()
        {
            bool any = false;
            foreach (var u in gm.Units.ToArray())
            {
                if (!u.Controllable || u.Dead || u.Hp >= u.MaxHp) continue;
                int heal = 0;
                foreach (var tag in u.Def.Tags)
                {
                    if (!synUnitTier.TryGetValue((u, tag), out int tier) || tier < 0) continue;
                    var s = Database.Synergy(tag);
                    if (s != null) heal += s.Tiers[tier].HealAll;
                }
                if (heal <= 0) continue;
                gm.AbilitySystem.HealUnit(u, heal);
                any = true;
            }
            if (any) gm.AddLog("<color=#ffe680>시너지: 신성 무리 체력 회복</color>");
        }

        /// <summary>유닛 패널/툴팁용 전투 능력치 한 줄.</summary>
        public string CombatStatText(Unit u)
        {
            if (u.IsBuilding) return gm.TacticsSystem.Defense(u) > 0 ? $"방어 {gm.TacticsSystem.Defense(u)}" : "";
            string crit = $"치명 {CritChance(u)}% (x{u.Def.CritDamage / 100f:0.##})";
            string stun = StunChance(u) > 0 ? $" · 기절 {StunChance(u)}%" : "";
            return $"방어 {gm.TacticsSystem.Defense(u)} · 명중 {Accuracy(u)} · 회피 {Evasion(u)} · {crit}{stun} · 저항 {StunResist(u)}%";
        }
    }

    /// <summary>한 번의 시전에서 대상 하나에 대한 판정 결과.</summary>
    internal struct HitRoll
    {
        public bool Hit;
        public bool Crit;
    }
}
