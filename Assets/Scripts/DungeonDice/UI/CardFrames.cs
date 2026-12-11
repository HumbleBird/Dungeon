using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 카드 틀 이미지 (Resources/Art/UI/Card/Frame) 와 틀 안의 칸 위치.
    /// 칸 위치는 이미지 크기에 대한 비율 (x, y, 너비, 높이) 이라 카드 크기가 달라도 그대로 맞는다.
    /// 이미지가 없으면 Tex가 null → 호출하는 쪽이 예전처럼 색 상자로 그린다.
    /// </summary>
    public static class CardFrames
    {
        public class Layout
        {
            public string File;
            public Rect Coin, Name, Art, Ribbon, Desc, Footer;   // Footer.width == 0 이면 없음
            Texture2D tex;
            bool tried;

            public Texture2D Tex
            {
                get
                {
                    if (!tried) { tried = true; tex = Resources.Load<Texture2D>("Art/UI/Card/Frame/" + File); }
                    return tex;
                }
            }

            /// <summary>카드 사각형 r 안에서 비율 f에 해당하는 칸.</summary>
            public static Rect In(Rect r, Rect f) =>
                new Rect(r.x + r.width * f.x, r.y + r.height * f.y, r.width * f.width, r.height * f.height);
        }

        static Rect R(float x, float y, float w, float h) => new Rect(x, y, w, h);

        public static readonly Layout Unit = new Layout
        {
            File = "unit",
            Coin = R(0.055f, 0.055f, 0.165f, 0.11f), Name = R(0.25f, 0.065f, 0.63f, 0.06f),
            Art = R(0.135f, 0.18f, 0.74f, 0.305f), Ribbon = R(0.30f, 0.505f, 0.40f, 0.045f),
            Desc = R(0.13f, 0.585f, 0.75f, 0.29f), Footer = R(0.12f, 0.905f, 0.77f, 0.05f),
        };

        public static readonly Layout Skill = new Layout
        {
            File = "skill",
            Coin = R(0.035f, 0.02f, 0.18f, 0.115f), Name = R(0.28f, 0.035f, 0.60f, 0.06f),
            Art = R(0.14f, 0.17f, 0.73f, 0.325f), Ribbon = R(0.34f, 0.50f, 0.32f, 0.045f),
            Desc = R(0.13f, 0.58f, 0.74f, 0.31f), Footer = R(0.12f, 0.92f, 0.76f, 0.045f),
        };

        public static readonly Layout Building = new Layout
        {
            File = "building",
            Coin = R(0.035f, 0.045f, 0.18f, 0.115f), Name = R(0.26f, 0.08f, 0.63f, 0.045f),
            Art = R(0.165f, 0.165f, 0.70f, 0.30f), Ribbon = R(0.34f, 0.475f, 0.33f, 0.04f),
            Desc = R(0.16f, 0.58f, 0.69f, 0.27f), Footer = R(0.16f, 0.89f, 0.69f, 0.04f),
        };

        public static readonly Layout Item = new Layout
        {
            File = "item",
            Coin = R(0.04f, 0.035f, 0.165f, 0.115f), Name = R(0.22f, 0.075f, 0.66f, 0.05f),
            Art = R(0.175f, 0.155f, 0.62f, 0.425f), Ribbon = R(0.34f, 0.595f, 0.31f, 0.04f),
            Desc = R(0.13f, 0.69f, 0.74f, 0.205f),
        };

        public static Layout For(CardType t) => t == CardType.Unit ? Unit : t == CardType.Building ? Building : Skill;
    }
}
