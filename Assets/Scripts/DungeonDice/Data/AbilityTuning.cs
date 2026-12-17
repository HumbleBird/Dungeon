using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 공격 · 스킬 수치 조정 (개발자 창 → 수치 조정 → 생성 → 공격). 기본값과 다르면 PlayerPrefs에 남고, 판을 시작할 때 Database에 덮어쓴다.
    /// 몬스터 능력치 표(MonsterTable)의 스킬 사본은 판마다 여기서 고친 원본을 복사하므로 함께 바뀐다.
    /// </summary>
    public static class AbilityTuning
    {
        /// <summary>조정하는 값: AP · MP · 사거리 · 최소 사거리 · 대상 · 범위 모양 · 범위 크기 · 최대 대상 수(0 = 전부) · 추가 피해 · 속성.</summary>
        public class Values
        {
            public int Ap, Mp, Range, MinRange, Target, Area, AreaSize, MaxTargets, Dmg, Element;
            public string Pack() => string.Join(",", Ap, Mp, Range, MinRange, Target, Area, AreaSize, MaxTargets, Dmg, Element);
            public static Values Unpack(string s)
            {
                var p = s.Split(',');
                if (p.Length != 10) return null;
                var n = new int[10];
                for (int i = 0; i < 10; i++) if (!int.TryParse(p[i], out n[i])) return null;
                return new Values { Ap = n[0], Mp = n[1], Range = n[2], MinRange = n[3], Target = n[4], Area = n[5], AreaSize = n[6], MaxTargets = n[7], Dmg = n[8], Element = n[9] };
            }
        }

        static readonly Dictionary<string, Values> defaults = new Dictionary<string, Values>();

        static EffectDef DmgEffect(AbilityDef a) => System.Array.Find(a.Effects, e => e.Kind == EffectKind.Damage);

        public static Values Read(AbilityDef a) => new Values
        {
            Ap = a.ApCost, Mp = a.MpCost, Range = a.Range, MinRange = a.MinRange, Target = (int)a.Target, Area = (int)a.Area, AreaSize = a.AreaSize,
            MaxTargets = a.MaxTargets, Dmg = DmgEffect(a)?.Amount ?? 0, Element = (int)a.Element,
        };

        static void Write(AbilityDef a, Values v)
        {
            a.ApCost = Mathf.Max(0, v.Ap); a.MpCost = Mathf.Max(0, v.Mp); a.Range = Mathf.Max(0, v.Range); a.MinRange = Mathf.Max(0, v.MinRange);
            a.Target = (TargetKind)v.Target; a.Area = (AreaKind)v.Area; a.AreaSize = Mathf.Max(0, v.AreaSize); a.MaxTargets = Mathf.Max(0, v.MaxTargets);
            a.Element = (Element)v.Element;
            if (DmgEffect(a) is EffectDef d) d.Amount = v.Dmg;
        }

        static void CaptureDefaults()
        {
            if (defaults.Count > 0) return;
            foreach (var a in Database.Abilities.Values) defaults[a.Id] = Read(a);
        }

        /// <summary>판을 시작할 때: 저장된 조정값을 원본 스킬에 덮어쓴다.</summary>
        public static void Apply()
        {
            CaptureDefaults();
            foreach (var a in Database.Abilities.Values)
                if (PlayerPrefs.GetString("dd.ab." + a.Id, null) is string s && Values.Unpack(s) is Values v) Write(a, v);
        }

        /// <summary>개발자 창에서 바꾼 값: 바로 적용하고 저장 (기본값과 같으면 지운다).</summary>
        public static void Set(AbilityDef a, Values v)
        {
            CaptureDefaults();
            Write(a, v);
            if (defaults.TryGetValue(a.Id, out var d) && d.Pack() == v.Pack()) PlayerPrefs.DeleteKey("dd.ab." + a.Id);
            else PlayerPrefs.SetString("dd.ab." + a.Id, v.Pack());
        }

        public static void Reset(AbilityDef a)
        {
            CaptureDefaults();
            if (defaults.TryGetValue(a.Id, out var d)) Write(a, d);
            PlayerPrefs.DeleteKey("dd.ab." + a.Id);
        }

        public static bool Changed(AbilityDef a) => PlayerPrefs.HasKey("dd.ab." + a.Id);
    }
}
