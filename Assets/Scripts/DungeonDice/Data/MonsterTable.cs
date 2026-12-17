using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>인스펙터에서 스킬 Id를 드롭다운으로 고르게 하는 표시.</summary>
    public class AbilityIdAttribute : PropertyAttribute { }

    /// <summary>
    /// 몬스터 · 아군 유닛 능력치 표. Assets/Resources/DungeonDice/MonsterTable.asset 을 인스펙터에서 편집한다.
    /// (없으면 에디터가 지금 코드의 기본값으로 만들어 준다. 메뉴: DungeonDice > Open Monster Table / Reset Monster Table)
    /// 게임 중에는 개발자 창(F1) → 몬스터 탭에서도 바꿀 수 있다 (에디터에서는 이 에셋에 그대로 저장됨).
    ///
    /// - 체력 · MP · 공격력 · 방어력 · 명중/회피/치명/기절 · 주사위(AP) · 태세 수치 · 공중/밀쳐내기 면역 등
    /// - 스킬: 몬스터가 쓰는 스킬 목록 (첫 번째가 일반 공격). 다른 스킬로 바꾸거나 넣고 뺄 수 있다.
    ///   "직접 조정"을 켜면 그 몬스터만의 사본을 만들어 AP · MP · 사거리 · 범위 · 효과(피해 등)를 따로 정한다
    ///   (같은 스킬을 쓰는 아군 유닛이나 다른 몬스터에는 영향 없음).
    /// 새 판을 시작하거나 저장을 불러올 때 적용된다. "사용"을 끄면 코드 기본값을 쓴다.
    /// </summary>
    [CreateAssetMenu(menuName = "DungeonDice/Monster Table", fileName = "MonsterTable")]
    public class MonsterTable : ScriptableObject
    {
        [System.Serializable]
        public class EffectEntry
        {
            public EffectKind kind = EffectKind.Damage;
            [Tooltip("피해: 공격력에 더하는 값 (공격력 더하기를 끄면 고정 피해) · 회복/보호막/도트: 양")]
            public int amount;
            [Tooltip("지속 턴 (도트 · 기절 · 버프 · 재생 · 은신)")]
            public int duration;
            [Tooltip("피해에 시전자 공격력을 더한다")]
            public bool addAtk = true;
            [Tooltip("범위 안에서 효과를 받는 대상 (시전자 팀 기준)")]
            public Affects affects = Affects.Enemies;
            [Tooltip("도트 이름 (독, 화상 …)")]
            public string label;
            [Tooltip("소환할 유닛")]
            [UnitId] public string summonId;
            [Min(1)] public int count = 1;
        }

        [System.Serializable]
        public class AbilityEntry
        {
            [Tooltip("쓰는 스킬")]
            [AbilityId] public string ability = "slash";
            [Tooltip("켜면 아래 값으로 이 몬스터만의 사본을 만든다. 끄면 원래 스킬 그대로 (아래 값은 참고용으로 자동 갱신)")]
            public bool custom;
            public string name;
            [Min(0)] public int apCost = 2;
            [Min(0)] public int mpCost;
            [Min(0)] public int range = 1;
            public TargetKind target = TargetKind.Enemy;
            public AreaKind area = AreaKind.Single;
            [Min(0)] public int areaSize = 1;
            public List<EffectEntry> effects = new List<EffectEntry>();
            [HideInInspector] public string filledFor;
        }

        [System.Serializable]
        public class Entry
        {
            [Tooltip("몬스터 (유닛 Id)")]
            [UnitId] public string monster = "ghoul";
            [Tooltip("끄면 코드 기본값을 쓴다")]
            public bool use = true;

            [Header("기본")]
            [Min(1)] public int maxHp = 5;
            [Min(0)] public int maxMp;
            [Min(0)] public int atk = 1;
            [Min(0)] public int defense;

            [Header("전투 확률 (%)")]
            public int accuracy = 90;
            public int evasion = 5;
            public int critChance = 5;
            [Tooltip("치명타 피해 배율 (%)")]
            public int critDamage = 150;
            public int stunChance;
            public int stunResist;

            [Header("주사위 (AP) — 개수 × 면, 상한 0 = 없음")]
            [Min(1)] public int diceCount = 2;
            [Min(1)] public int diceSides = 4;
            [Min(0)] public int maxAp;

            [Header("태세")]
            public int guardReduce = 40;
            public int guardCounter;
            public int restHp = 2;
            public int restMp = 2;
            [Tooltip("매복 기습 추가 피해 (0 = 매복 불가)")]
            public int ambushDmg;

            [Header("특수")]
            public bool flying;
            [Tooltip("밀쳐내기 / 끌어당기기 면역")]
            public bool unstoppable;
            public int stealGold;
            public int bountyGold;

            [Header("스킬 (첫 번째 = 일반 공격)")]
            public List<AbilityEntry> abilities = new List<AbilityEntry>();
            [Tooltip("무기를 바꿨을 때의 스킬 (비어 있으면 코드 기본값)")]
            public List<AbilityEntry> altAbilities = new List<AbilityEntry>();

            [HideInInspector] public string filledFor;
        }

        public List<Entry> entries = new List<Entry>();

        // ── 불러오기 ──────────────────────────────────────
        static MonsterTable loaded;
        static bool tried;

        public static MonsterTable Current
        {
            get
            {
                if (!tried)
                {
                    tried = true;
                    loaded = Resources.Load<MonsterTable>("DungeonDice/MonsterTable");
                    if (loaded == null)
                    {
                        Debug.LogWarning("[DungeonDice] MonsterTable이 없어 코드 기본 능력치를 씁니다. (메뉴: DungeonDice > Reset Monster Table)");
                        loaded = CreateInstance<MonsterTable>();
                    }
                }
                return loaded;
            }
        }

        public Entry For(string unitId)
        {
            foreach (var e in entries) if (e != null && e.monster == unitId) return e;
            return null;
        }

        /// <summary>표에 들어갈 수 있는 몬스터인가: 건물 · 방해물 · 마차 · 우호 NPC · 아군 카드 유닛이 아닌 유닛.</summary>
        public static bool IsMonster(UnitDef d)
        {
            if (d == null || d.IsBuilding || d.IsObstacle || d.IsWagon || d.IsPortal) return false;
            if (d.Npc != NpcKind.None && d.Npc != NpcKind.Bandit) return false;
            foreach (var c in Database.Cards.Values) if (c.Type == CardType.Unit && c.Ref == d.Id) return false;
            return true;
        }

        public static List<UnitDef> MonsterDefs()
        {
            var list = new List<UnitDef>();
            foreach (var d in Database.Units.Values) if (IsMonster(d)) list.Add(d);
            return list;
        }

        /// <summary>유닛 카드로 소환하는 아군 유닛 (개발자 창 → 아군 탭).</summary>
        public static List<UnitDef> AllyDefs()
        {
            var list = new List<UnitDef>();
            foreach (var c in Database.Cards.Values)
                if (c.Type == CardType.Unit && Database.Unit(c.Ref) is UnitDef d && !list.Contains(d)) list.Add(d);
            return list;
        }

        // ── 기본값 ────────────────────────────────────────
        public static Entry FromDef(UnitDef d)
        {
            var e = new Entry { monster = d.Id, filledFor = d.Id };
            ReadDef(d, e);
            return e;
        }

        static void ReadDef(UnitDef d, Entry e)
        {
            e.maxHp = d.MaxHp; e.maxMp = d.MaxMp; e.atk = d.Atk; e.defense = d.Defense;
            e.accuracy = d.Accuracy; e.evasion = d.Evasion; e.critChance = d.CritChance; e.critDamage = d.CritDamage;
            e.stunChance = d.StunChance; e.stunResist = d.StunResist;
            e.diceCount = d.DiceCount; e.diceSides = d.DiceSides; e.maxAp = d.MaxAp;
            e.guardReduce = d.GuardReduce; e.guardCounter = d.GuardCounter; e.restHp = d.RestHp; e.restMp = d.RestMp; e.ambushDmg = d.AmbushDmg;
            e.flying = d.Flying; e.unstoppable = d.Unstoppable; e.stealGold = d.StealGold; e.bountyGold = d.BountyGold;
            e.abilities = ReadAbilities(d.Abilities);
            e.altAbilities = ReadAbilities(d.AltAbilities);
        }

        static List<AbilityEntry> ReadAbilities(string[] ids)
        {
            var list = new List<AbilityEntry>();
            if (ids == null) return list;
            foreach (var id in ids)
            {
                var a = Database.Ability(id);
                if (a != null) list.Add(FromAbility(BaseAbilityOf(a)));
            }
            return list;
        }

        public static AbilityEntry FromAbility(AbilityDef a)
        {
            var e = new AbilityEntry { ability = a.Id };
            FillAbility(e, a);
            return e;
        }

        static void FillAbility(AbilityEntry e, AbilityDef a)
        {
            e.filledFor = a.Id;
            e.name = a.Name; e.apCost = a.ApCost; e.mpCost = a.MpCost; e.range = a.Range;
            e.target = a.Target; e.area = a.Area; e.areaSize = a.AreaSize;
            e.effects = new List<EffectEntry>();
            foreach (var f in a.Effects)
                e.effects.Add(new EffectEntry { kind = f.Kind, amount = f.Amount, duration = f.Duration, addAtk = f.AddAtk, affects = f.Affects, label = f.Label, summonId = f.SummonId, count = f.Count });
        }

        /// <summary>모든 몬스터를 코드 기본값으로 채운 표.</summary>
        public static MonsterTable CreateDefault()
        {
            var t = CreateInstance<MonsterTable>();
            foreach (var d in MonsterDefs()) t.entries.Add(OriginalOf(d.Id) ?? FromDef(d));   // 이미 표가 적용됐어도 코드 기본값으로
            return t;
        }

        // ── 적용 ──────────────────────────────────────────
        /// <summary>처음 적용하기 전의 코드 기본값 (표를 다시 적용하거나 "사용"을 끌 때 되돌리는 기준).</summary>
        static Dictionary<string, Entry> originals;
        const string CloneTag = "#m.";

        static void Snapshot()
        {
            if (originals != null) return;
            originals = new Dictionary<string, Entry>();
            foreach (var d in MonsterDefs()) originals[d.Id] = FromDef(d);
            foreach (var d in AllyDefs()) originals[d.Id] = FromDef(d);
        }

        /// <summary>몬스터 사본 스킬이면 원래 스킬로.</summary>
        static AbilityDef BaseAbilityOf(AbilityDef a)
        {
            if (a == null || a.Id == null) return a;
            int i = a.Id.IndexOf(CloneTag, System.StringComparison.Ordinal);
            return i < 0 ? a : Database.Ability(a.Id.Substring(0, i)) ?? a;
        }

        /// <summary>코드 기본값으로 되돌린 뒤, 표에서 "사용"이 켜진 몬스터를 적용한다. (새 판 / 불러오기 때)</summary>
        public void ApplyAll()
        {
            Snapshot();
            foreach (var kv in originals) WriteDef(kv.Value);
            foreach (var e in entries)
                if (e != null && e.use) ApplyEntry(e);
        }

        /// <summary>한 몬스터만 바로 적용 (개발자 창). "사용"이 꺼져 있으면 코드 기본값으로.</summary>
        public void ApplyOne(Entry e)
        {
            if (e == null) return;
            Snapshot();
            if (originals.TryGetValue(e.monster, out var o)) WriteDef(o);
            if (e.use) ApplyEntry(e);
        }

        /// <summary>코드 기본값 (개발자 창 "기본값" 버튼).</summary>
        public static Entry OriginalOf(string id)
        {
            Snapshot();
            return originals.TryGetValue(id, out var o) ? Copy(o) : null;
        }

        static Entry Copy(Entry e) => JsonUtility.FromJson<Entry>(JsonUtility.ToJson(e));

        static void ApplyEntry(Entry e)
        {
            var d = Database.Unit(e.monster);
            if (d == null) { Debug.LogWarning($"[DungeonDice] 몬스터 표: 알 수 없는 유닛 '{e.monster}'"); return; }
            if (e.maxHp <= 0) { Debug.LogWarning($"[DungeonDice] 몬스터 표: {e.monster}의 체력이 0 — 건너뜀"); return; }
            WriteDef(e);
        }

        static void WriteDef(Entry e)
        {
            var d = Database.Unit(e.monster);
            if (d == null) return;
            d.MaxHp = Mathf.Max(1, e.maxHp); d.MaxMp = Mathf.Max(0, e.maxMp); d.Atk = Mathf.Max(0, e.atk); d.Defense = Mathf.Max(0, e.defense);
            d.Accuracy = e.accuracy; d.Evasion = e.evasion; d.CritChance = e.critChance; d.CritDamage = Mathf.Max(100, e.critDamage);
            d.StunChance = e.stunChance; d.StunResist = e.stunResist;
            d.DiceCount = Mathf.Max(1, e.diceCount); d.DiceSides = Mathf.Max(1, e.diceSides); d.MaxAp = Mathf.Max(0, e.maxAp);
            d.GuardReduce = e.guardReduce; d.GuardCounter = e.guardCounter; d.RestHp = e.restHp; d.RestMp = e.restMp; d.AmbushDmg = e.ambushDmg;
            d.Flying = e.flying; d.Unstoppable = e.unstoppable; d.StealGold = e.stealGold; d.BountyGold = e.bountyGold;

            var ids = WriteAbilities(e.monster, e.abilities, "");
            if (ids.Length > 0) d.Abilities = ids;
            ids = WriteAbilities(e.monster, e.altAbilities, "alt");
            if (ids.Length > 0) d.AltAbilities = ids;
        }

        static string[] WriteAbilities(string unit, List<AbilityEntry> list, string slot)
        {
            var ids = new List<string>();
            for (int i = 0; i < list.Count; i++)
            {
                var ae = list[i];
                var baseAb = ae != null ? Database.Ability(ae.ability) : null;
                if (baseAb == null) continue;
                baseAb = BaseAbilityOf(baseAb);
                if (!ae.custom) { ids.Add(baseAb.Id); continue; }
                var c = baseAb.Clone();
                c.Id = $"{baseAb.Id}{CloneTag}{unit}.{slot}{i}";
                if (!string.IsNullOrEmpty(ae.name)) c.Name = ae.name;
                c.ApCost = Mathf.Max(0, ae.apCost); c.MpCost = Mathf.Max(0, ae.mpCost); c.Range = Mathf.Max(0, ae.range);
                c.Target = ae.target; c.Area = ae.area; c.AreaSize = Mathf.Max(0, ae.areaSize);
                if (ae.effects != null && ae.effects.Count > 0)
                {
                    var fx = new EffectDef[ae.effects.Count];
                    for (int k = 0; k < fx.Length; k++)
                    {
                        var f = ae.effects[k];
                        fx[k] = new EffectDef { Kind = f.kind, Amount = f.amount, Duration = f.duration, AddAtk = f.addAtk, Affects = f.affects, Label = f.label, SummonId = f.summonId, Count = Mathf.Max(1, f.count) };
                    }
                    c.Effects = fx;
                }
                c.Desc = $"{baseAb.Desc} <color=#ffd34d>[조정: 사거리 {c.Range} · AP {c.ApCost}{(c.MpCost > 0 ? $" · MP {c.MpCost}" : "")}{(c.Area != AreaKind.Single ? $" · 범위 {c.AreaSize}" : "")}]</color>";
                Database.Abilities[c.Id] = c;
                ids.Add(c.Id);
            }
            return ids.ToArray();
        }

        /// <summary>스킬 표시값 갱신: 직접 조정이 꺼진 스킬은 원래 스킬 값으로 다시 채운다 (스킬을 바꾸면 새 스킬 값으로).</summary>
        public static void RefreshAbility(AbilityEntry ae)
        {
            if (ae == null) return;
            var a = BaseAbilityOf(Database.Ability(ae.ability));
            if (a == null) return;
            if (!ae.custom || ae.filledFor != a.Id) FillAbility(ae, a);
        }

        void OnValidate()
        {
            // 몬스터를 새로 고르거나 비어 있는 줄은 그 몬스터의 기본값으로 채운다
            foreach (var e in entries)
            {
                if (e == null || string.IsNullOrEmpty(e.monster)) continue;
                if (e.filledFor != e.monster)
                {
                    var d = Database.Unit(e.monster);
                    if (d != null)
                    {
                        var o = OriginalOf(e.monster);
                        if (o != null) { bool use = e.use; JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(o), e); e.use = use; }
                        else ReadDef(d, e);
                        e.filledFor = e.monster;
                    }
                }
                if (e.abilities != null) foreach (var ae in e.abilities) RefreshAbility(ae);
                if (e.altAbilities != null) foreach (var ae in e.altAbilities) RefreshAbility(ae);
            }
        }

#if UNITY_EDITOR
        /// <summary>에디터: 게임 중 개발자 창에서 바꾼 값을 에셋에 저장.</summary>
        public void MarkDirty()
        {
            if (this != null && UnityEditor.AssetDatabase.Contains(this)) UnityEditor.EditorUtility.SetDirty(this);
        }
        public void SaveAsset()
        {
            MarkDirty();
            UnityEditor.AssetDatabase.SaveAssets();
        }
        public static bool IsAsset => Current != null && UnityEditor.AssetDatabase.Contains(Current);
#else
        public void MarkDirty() { }
        public void SaveAsset() { }
        public static bool IsAsset => false;
#endif
    }
}
