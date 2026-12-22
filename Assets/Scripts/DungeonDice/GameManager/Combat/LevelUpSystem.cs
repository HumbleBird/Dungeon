using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 레벨 업 선택: 레벨이 오르면 (새 기술 · 능력치) 중 하나를 고른다.
    /// 싸우는 도중이나 적의 턴에 오르기도 하므로 바로 멈추지 않고 줄을 세워 두었다가 내가 조작할 수 있을 때 창을 띄운다.
    /// 자동 턴 넘기기 중에는 첫 번째 것을 스스로 고른다. 고르지 않아도 턴은 넘길 수 있다.
    /// </summary>
    public class LevelUpSystem
    {
        readonly GameManager gm;
        public LevelUpSystem(GameManager gm) { this.gm = gm; }

        public class Pick { public Unit Unit; public int Level; public List<string> Options; }
        internal readonly List<Pick> Queue = new List<Pick>();
        /// <summary>'나중에'를 눌러 접어 둔 상태. 새로 레벨이 오르면 다시 펼친다.</summary>
        public bool Later;

        static readonly string[] Perks = { "perk:hp", "perk:atk", "perk:def", "perk:evade" };

        internal void Reset() { Queue.Clear(); Later = false; }

        internal void Add(Unit u)
        {
            Queue.Add(new Pick { Unit = u, Level = u.Level });
            Later = false;
            if (gm.TacticsSystem.AutoPass) PickAll();
            else _ = Current;   // 선택지를 지금 정해 저장에 남긴다 (다시 불러와도 바뀌지 않게)
        }

        /// <summary>지금 고를 차례 (쓰러진 유닛의 것은 버린다). 없으면 null.</summary>
        public Pick Current
        {
            get
            {
                Queue.RemoveAll(p => p.Unit == null || p.Unit.Dead);
                if (Queue.Count == 0) return null;
                var c = Queue[0];
                if (c.Options == null || c.Options.Count == 0 || c.Options.Exists(id => !IsPerk(id) && !c.Unit.SkillLocked(id))) c.Options = Roll(c.Unit);
                return c;
            }
        }

        public static bool IsPerk(string id) => id.StartsWith("perk:");

        static List<string> Roll(Unit u)
        {
            var skills = new List<string>();
            foreach (var id in u.Def.Abilities) if (u.SkillLocked(id) && Database.Ability(id) != null) skills.Add(id);
            var perks = new List<string>(Perks);
            var l = new List<string>();
            while (skills.Count > 0 && l.Count < ProgressTuning.LevelSkillChoices) Take(skills);
            while (perks.Count > 0 && l.Count < ProgressTuning.LevelChoices) Take(perks);
            return l;
            void Take(List<string> from) { int i = Random.Range(0, from.Count); l.Add(from[i]); from.RemoveAt(i); }
        }

        public static (string kind, string name, string desc) Info(string id)
        {
            switch (id)
            {
                case "perk:hp": return ("능력치", "튼튼한 몸", $"최대 체력 +{ProgressTuning.PerkHp}");
                case "perk:atk": return ("능력치", "날카로운 공격", $"공격력 +{ProgressTuning.PerkAtk}");
                case "perk:def": return ("능력치", "단단한 방어", $"방어력 +{ProgressTuning.PerkDef}");
                case "perk:evade": return ("능력치", "날랜 몸놀림", $"회피 +{ProgressTuning.PerkEvasion}");
            }
            var ab = Database.Ability(id);
            return ("새 기술", ab?.Name ?? id, ab != null ? $"{ab.Desc} (AP {ab.ApCost}{(ab.MpCost > 0 ? $" · MP {ab.MpCost}" : "")})" : "");
        }

        public void Choose(int i)
        {
            var c = Current;
            if (c == null || i < 0 || i >= c.Options.Count) return;
            Queue.RemoveAt(0);
            var u = c.Unit;
            string id = c.Options[i];
            switch (id)
            {
                case "perk:hp": u.BonusMaxHp += ProgressTuning.PerkHp; u.Hp = Mathf.Min(u.MaxHp, u.Hp + ProgressTuning.PerkHp); break;
                case "perk:atk": u.BonusAtk += ProgressTuning.PerkAtk; break;
                case "perk:def": u.BonusDef += ProgressTuning.PerkDef; break;
                case "perk:evade": u.BonusEvasion += ProgressTuning.PerkEvasion; break;
                default:
                    u.Learned.Add(id);
                    u.LastAbility = u.StickyAbility = -1;   // 기술 번호가 바뀐다
                    if (gm.Selected == u) gm.InputController.SelectedAbility = -1;
                    break;
            }
            var (kind, name, _) = Info(id);
            gm.AddPopup(u, $"{name}!", new Color(1f, 0.85f, 0.35f), true);
            gm.AddLog($"<color=#ffd34d>{u.Def.Name} Lv.{c.Level}</color> — {kind}: <b>{name}</b>");
            Art.Vfx("vfx_buff", u.transform.position, 0.3f, 1.5f, gm.root);
            AudioManager.SfxAny(Sounds.Heal, 0.6f);
            _ = Current;
        }

        /// <summary>자동 진행: 남은 것을 모두 스스로 고른다 (새 기술이 있으면 기술부터).</summary>
        internal void PickAll() { while (Current != null) Choose(0); }

        internal void Capture(GameSave s)
        {
            _ = Current;
            foreach (var p in Queue) s.levelUps.Add(new LevelUpSave { uid = p.Unit.Uid, level = p.Level, options = p.Options != null ? new List<string>(p.Options) : new List<string>() });
        }

        internal void Restore(GameSave s, Dictionary<int, Unit> byUid)
        {
            Reset();
            if (s.levelUps == null) return;
            foreach (var p in s.levelUps)
            {
                if (!byUid.TryGetValue(p.uid, out var u)) continue;
                var opts = p.options?.FindAll(id => System.Array.IndexOf(Perks, id) >= 0 || (System.Array.IndexOf(u.Def.Abilities, id) >= 0 && Database.Ability(id) != null));
                Queue.Add(new Pick { Unit = u, Level = p.level, Options = opts });
            }
        }
    }
}
