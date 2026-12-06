using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 유닛 등급. 유닛 카드를 얻을 때 등급이 정해지고, 그 카드로 소환한 유닛에 적용된다.
    /// 등급이 높을수록 체력·공격·명중·회피·치명·MP가 오르고, 스킬 AP 소모가 줄어든다.
    /// - 영웅: 특수 스킬(첫 번째 일반 공격 제외) AP -1
    /// - 전설: 모든 스킬 AP -1 (최소 1)
    /// 등급 확률은 캠프의 훈련장 레벨(GradeLuck)로 올라간다.
    /// </summary>
    public static class Grades
    {
        public const int Count = 5;
        public static readonly string[] Names = { "일반", "고급", "희귀", "영웅", "전설" };
        public static readonly Color[] Colors =
        {
            new Color(0.78f, 0.78f, 0.78f),
            new Color(0.45f, 0.9f, 0.45f),
            new Color(0.4f, 0.65f, 1f),
            new Color(0.78f, 0.45f, 1f),
            new Color(1f, 0.62f, 0.2f),
        };

        public static readonly int[] HpPct = { 0, 15, 30, 50, 80 };
        public static readonly int[] Atk = { 0, 0, 1, 1, 2 };
        public static readonly int[] Accuracy = { 0, 3, 5, 8, 12 };
        public static readonly int[] Evasion = { 0, 2, 4, 6, 10 };
        public static readonly int[] Crit = { 0, 2, 4, 7, 12 };
        public static readonly int[] Mp = { 0, 0, 1, 2, 3 };
        public static readonly int[] Def = { 0, 0, 1, 1, 2 };
        /// <summary>등급 카드의 소환 골드 추가 (고급 +1 · 희귀 +2 · 영웅 +3 · 전설 +4).</summary>
        public static readonly int[] CostAdd = { 0, 1, 2, 3, 4 };
        /// <summary>등급 유닛의 다운잼 유지비 추가 (희귀 +1 · 영웅 +2 · 전설 +3).</summary>
        public static readonly int[] UpkeepAdd = { 0, 0, 1, 2, 3 };

        // 기본 가중치 80 · 12 · 5 · 2.4 · 0.6 은 GenTuning.CardGradeW10 (개발자 창 → 생성 탭에서 조절)
        /// <summary>훈련장 레벨 1당 확률 이동 (일반에서 빠져 위 등급으로, 위로 갈수록 적게).</summary>
        static readonly float[] LuckShift = { -7f, 3.5f, 2f, 1.1f, 0.4f };

        static int Clamp(int g) => Mathf.Clamp(g, 0, Count - 1);

        public static string Name(int g) => Names[Clamp(g)];
        public static Color Color(int g) => Colors[Clamp(g)];
        public static string Hex(int g) => ColorUtility.ToHtmlStringRGB(Colors[Clamp(g)]);
        /// <summary>"&lt;color&gt;희귀&lt;/color&gt;" 형태.</summary>
        public static string Tag(int g) => $"<color=#{Hex(g)}>{Name(g)}</color>";

        /// <summary>등급 AP 감소량. basic = 그 유닛의 첫 번째(일반) 공격.</summary>
        public static int ApCut(int g, bool basic) => g >= 4 ? 1 : g >= 3 && !basic ? 1 : 0;

        /// <summary>기본 가중치는 GenTuning(개발자 창 → 생성 탭)에서 바꿀 수 있다 (기본 80 · 12 · 5 · 2.4 · 0.6).</summary>
        public static float Weight(int g, int luck) { GenTuning.Load(); return Mathf.Max(0f, GenTuning.CardGradeBase(g) + LuckShift[Clamp(g)] * Mathf.Max(0, luck)); }

        /// <summary>등급 확률 (%) 표시용.</summary>
        public static int ChancePct(int g, int luck)
        {
            float total = 0f;
            for (int i = 0; i < Count; i++) total += Weight(i, luck);
            return Mathf.RoundToInt(Weight(g, luck) / Mathf.Max(0.01f, total) * 100f);
        }

        public static int Roll(int luck)
        {
            float total = 0f;
            for (int i = 0; i < Count; i++) total += Weight(i, luck);
            float r = Random.value * total;
            for (int i = 0; i < Count; i++)
            {
                r -= Weight(i, luck);
                if (r <= 0f) return i;
            }
            return 0;
        }

        /// <summary>등급 효과 한 줄 ("체력 +30% · 공격 +1 · ...").</summary>
        public static string Summary(int g)
        {
            g = Clamp(g);
            if (g == 0) return "기본 능력치";
            var s = $"체력 +{HpPct[g]}%";
            if (Atk[g] > 0) s += $" · 공격 +{Atk[g]}";
            if (Def[g] > 0) s += $" · 방어 +{Def[g]}";
            s += $" · 명중 +{Accuracy[g]} · 회피 +{Evasion[g]} · 치명 +{Crit[g]}%";
            if (Mp[g] > 0) s += $" · MP +{Mp[g]}";
            if (g >= 4) s += " · 모든 스킬 AP -1";
            else if (g >= 3) s += " · 특수 스킬 AP -1";
            return s;
        }
    }
}
