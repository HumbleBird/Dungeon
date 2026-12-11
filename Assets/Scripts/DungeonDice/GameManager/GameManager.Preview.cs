using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>한 대상에게 이 공격/스킬이 들어가면 바뀌는 수치 (미리보기).</summary>
    public struct EffectPreview
    {
        public int Dmg, CritDmg;      // 방어력 · 방어 태세 · 포위 한계까지 반영한 피해 (보호막 흡수 전)
        public int HitPct, CritPct;   // 명중 / 치명 확률 (카드 · 이로운 효과는 100 / 0)
        public int Heal, Atk, Shield, Ap, DotTotal;
        public bool Stun, Harmful;

        public bool Any => Dmg > 0 || Heal > 0 || Atk > 0 || Shield > 0 || Ap > 0 || DotTotal > 0 || Stun;
    }

    /// <summary>
    /// 공격 · 스킬 · 스킬 카드를 쓰기 전에 대상 체력이 얼마나 줄어드는지(그리고 버프로 얼마나 오르는지) 미리 보여 준다.
    /// 계산은 실제 시전(Cast → ApplyEffect → DealDamage)과 같은 순서: 공격력 → 치명 배율 → 방어력 → 포위 한계 → 방어 태세 → 보호막.
    /// 결과는 HpPreviews에 담겨 월드 체력바(사라질 부분이 깜빡임)와 마우스 정보에 쓰인다.
    /// </summary>
    public partial class GameManager
    {
        /// <summary>지금 마우스 아래의 행동이 각 유닛에게 줄 변화. 매 프레임 다시 계산.</summary>
        public readonly Dictionary<Unit, EffectPreview> HpPreviews = new Dictionary<Unit, EffectPreview>();

        /// <summary>마우스 아래 대상 칸에 이 스킬을 쓰면 영향받는 모든 유닛의 미리보기를 채운다.</summary>
        void BuildPreviews(AbilityDef ab, Unit caster, Vector2Int target, Unit focus)
        {
            if (ab == null) return;
            var tiles = AreaTiles(ab, caster, Team.Player, target);
            var victims = TargetsOf(ab, Team.Player, target, tiles, focus);
            foreach (var v in victims)
            {
                if (v == null || v.Dead) continue;
                var p = PreviewOn(ab, caster, v);
                if (p.Any) HpPreviews[v] = p;
            }
            // 자기 자신에게 거는 효과 (예: 공격 후 보호막)
            if (caster != null && !HpPreviews.ContainsKey(caster))
            {
                var self = PreviewOn(ab, caster, caster, true);
                if (self.Any) HpPreviews[caster] = self;
            }
        }

        /// <summary>한 대상에 대한 미리보기. selfOnly = 자기 대상 효과만.</summary>
        public EffectPreview PreviewOn(AbilityDef ab, Unit caster, Unit u, bool selfOnly = false)
        {
            var p = new EffectPreview { HitPct = 100 };
            if (ab == null || u == null) return p;
            const Team team = Team.Player;
            bool ff = FriendlyFire(ab, team);
            float mult = caster == null ? CardTimeMult(ab.Id) : 1f;   // 스킬 카드: 낮/밤 보정
            foreach (var e in ab.Effects)
            {
                if (e.Kind == EffectKind.Summon || e.Kind == EffectKind.PlaceTrap) continue;
                if (e.Affects == Affects.Self) { if (u != caster) continue; }
                else
                {
                    if (selfOnly) continue;
                    if (!HitsByFriendlyFire(e, u, caster, team, ff) && !Affected(e, u, caster, team)) continue;
                }
                int amt = e.Amount;
                if (caster == null && amt > 0 && !Mathf.Approximately(mult, 1f) &&
                    (e.Kind == EffectKind.Damage || e.Kind == EffectKind.Heal || e.Kind == EffectKind.Dot || e.Kind == EffectKind.Regen))
                    amt = Mathf.Max(1, Mathf.RoundToInt(amt * mult));
                switch (e.Kind)
                {
                    case EffectKind.Damage:
                    {
                        int raw = amt + (e.AddAtk ? EffectiveAtk(caster) : 0);
                        int rawCrit = caster != null ? Mathf.Max(raw + 1, Mathf.RoundToInt(raw * caster.Def.CritDamage / 100f)) : raw;
                        p.Dmg += PreviewHit(u, caster, raw);
                        p.CritDmg += PreviewHit(u, caster, rawCrit);
                        p.Harmful = true;
                        break;
                    }
                    case EffectKind.Heal: p.Heal += amt; break;
                    case EffectKind.Regen: p.Heal += amt * Mathf.Max(1, e.Duration); break;
                    case EffectKind.Dot: if (!u.IsBuilding) { p.DotTotal += amt * Mathf.Max(1, e.Duration); p.Harmful = true; } break;
                    case EffectKind.Stun: p.Stun = true; p.Harmful = true; break;
                    case EffectKind.AtkBuff: if (!u.IsBuilding) p.Atk += amt; break;
                    case EffectKind.Shield: p.Shield += amt; break;
                    case EffectKind.GainAp: if (!u.IsBuilding) p.Ap += amt; break;
                }
            }
            if (p.Harmful && caster != null && u != caster)
            {
                p.HitPct = HitChance(caster, u);
                p.CritPct = CritChance(caster);
            }
            else p.CritDmg = p.Dmg;
            return p;
        }

        /// <summary>실제 피해 계산과 같은 순서로 (기록은 남기지 않음).</summary>
        int PreviewHit(Unit t, Unit caster, int dmg)
        {
            dmg = ApplyDefense(t, dmg);
            dmg = GangUpPreview(t, caster, dmg);
            if (t.Stance == Stance.Guard && t.Def.GuardReduce > 0)
                dmg = Mathf.Max(1, dmg - Mathf.RoundToInt(dmg * t.Def.GuardReduce / 100f));
            return dmg;
        }

        /// <summary>보호막을 뺀 실제 체력 감소 (현재 체력을 넘지 않음).</summary>
        public static int HpLoss(Unit u, int dmg) => u == null ? 0 : Mathf.Clamp(dmg - u.Shield, 0, u.Hp);

        /// <summary>마우스 정보에 붙이는 한 줄: "HP 12 → 7 (-5, 치명 -8) · 명중 80%".</summary>
        public string PreviewLine(Unit u, EffectPreview p)
        {
            if (u == null || !p.Any) return "";
            var parts = new List<string>();
            if (p.Dmg > 0)
            {
                int loss = HpLoss(u, p.Dmg), lossC = HpLoss(u, p.CritDmg);
                string s = $"<color=#ff8a7a>HP {u.Hp} → {u.Hp - loss}</color> (-{loss}";
                if (lossC > loss) s += $", 치명 -{lossC}";
                if (u.Shield > 0) s += $", 보호막 {Mathf.Min(u.Shield, p.Dmg)} 흡수";
                s += ")";
                if (loss >= u.Hp) s += " <color=#ffd34d>처치!</color>";
                else if (lossC >= u.Hp) s += " <color=#ffd34d>치명 시 처치</color>";
                if (p.HitPct < 100) s += $" · 명중 {p.HitPct}%";
                parts.Add(s);
            }
            if (p.DotTotal > 0) parts.Add($"<color=#b8ff7a>지속 피해 총 {p.DotTotal}</color>");
            if (p.Stun) parts.Add("<color=#9fc4ff>기절</color>");
            if (p.Heal > 0)
            {
                int gain = Mathf.Min(p.Heal, u.MaxHp - u.Hp);
                parts.Add($"<color=#8affa0>HP {u.Hp} → {u.Hp + gain}</color> (+{gain})");
            }
            if (p.Atk > 0) parts.Add($"<color=#ffd34d>공격력 {EffectiveAtk(u)} → {EffectiveAtk(u) + p.Atk}</color> (+{p.Atk})");
            if (p.Shield > 0) parts.Add($"<color=#9fd8ff>보호막 {u.Shield} → {u.Shield + p.Shield}</color>");
            if (p.Ap > 0) parts.Add($"<color=#ffe08a>AP +{p.Ap}</color>");
            return "\n예상: " + string.Join(" · ", parts);
        }

        /// <summary>마우스 아래 유닛이 미리보기 대상이면 정보 창에 예상 변화를 붙인다 (범위 스킬이면 대상 수도).</summary>
        void AppendPreviewInfo()
        {
            if (HpPreviews.Count == 0 || HoverInfo == null || !hoverTile.HasValue) return;
            var hu = HoveredUnitOrAt(hoverTile.Value);
            if (hu != null && HpPreviews.TryGetValue(hu, out var pv)) HoverInfo += PreviewLine(hu, pv);
            int foes = 0, friends = 0, kills = 0;
            foreach (var kv in HpPreviews)
            {
                if (kv.Value.Dmg <= 0 && kv.Value.DotTotal <= 0) continue;
                if (kv.Key.IsPlayer) friends++; else foes++;
                if (kv.Value.Dmg > 0 && HpLoss(kv.Key, kv.Value.Dmg) >= kv.Key.Hp) kills++;
            }
            if (foes + friends > 1)
                HoverInfo += $"\n<color=#aaaaaa>범위: 적 {foes}명" + (friends > 0 ? $" · <color=#ff6a5a>아군 {friends}명</color>" : "") + (kills > 0 ? $" · 처치 예상 {kills}" : "") + "</color>";
        }

        /// <summary>매 프레임: 지금 마우스 아래 행동의 미리보기 대상들을 다시 계산.</summary>
        void ComputePreviews()
        {
            HpPreviews.Clear();
            if (!hoverTile.HasValue || !CanControl) return;
            var p = hoverTile.Value;
            var hu = HoveredUnitOrAt(p);

            // 1) 스킬 / 스킬 카드 대상 지정 중
            var tab = TargetingAbility;
            if (tab != null)
            {
                if (validTargets.Contains(p)) BuildPreviews(tab, TargetingCaster, p, hu);
                return;
            }
            // 2) 유닛 선택 + 적에게 마우스: 클릭하면 나갈 공격 (마지막 공격 반복 포함)
            var sel = Selected;
            if (sel == null || !sel.Controllable || !sel.Rolled || hu == null || hu.Dead || SelectedCard >= 0) return;
            if (!(hu.Team == Team.Enemy || (hu.IsNeutral && !IsFriendlyNpc(hu)))) return;
            var ab = CanAct(sel) ? ClickAttackFor(sel, hu, out _) : null;
            if (ab == null) return;
            if (ab == BasicOf(sel)) { ab = HitWith(sel, hu); if (ab == null) return; }   // 원거리 유닛이 바로 옆이면 단검 찌르기
            else if (!IsValidTarget(ab, sel, Team.Player, hu.Pos)) return;
            if (sel.Ap < ApCostOf(ab, sel)) return;
            BuildPreviews(ab, sel, hu.Pos, hu);
        }
    }
}
