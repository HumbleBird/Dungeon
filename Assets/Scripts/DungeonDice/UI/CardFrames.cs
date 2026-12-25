using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 카드 틀 이미지 (UiSkin 폴더의 card_*.png) 와 틀 안의 칸 위치.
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
                    if (!tried) { tried = true; tex = UiSkin.Tex(File); }
                    return tex;
                }
            }

            /// <summary>카드 사각형 r 안에서 비율 f에 해당하는 칸.</summary>
            public static Rect In(Rect r, Rect f) =>
                new Rect(r.x + r.width * f.x, r.y + r.height * f.y, r.width * f.width, r.height * f.height);
        }

        // 틀 그림의 픽셀 좌표 → 비율
        static Rect P(float w, float h, float x, float y, float rw, float rh) => new Rect(x / w, y / h, rw / w, rh / h);

        static Layout Big(string file) => new Layout   // 64 x 98
        {
            File = file,
            Coin = P(64, 98, 0, 0, 15, 15), Name = P(64, 98, 13, 4, 47, 11), Art = P(64, 98, 4, 16, 56, 36),
            Ribbon = P(64, 98, 19, 50, 26, 7), Desc = P(64, 98, 5, 59, 54, 21), Footer = P(64, 98, 5, 83, 48, 9),
        };

        public static readonly Layout Unit = Big("card_unit");
        public static readonly Layout Skill = Big("card_skill");
        public static readonly Layout Building = Big("card_building");
        public static readonly Layout Item = new Layout     // 56 x 80
        {
            File = "card_item",
            Coin = P(56, 80, 0, 0, 15, 15), Name = P(56, 80, 13, 3, 39, 10), Art = P(56, 80, 6, 14, 44, 33),
            Ribbon = P(56, 80, 14, 45, 28, 7), Desc = P(56, 80, 4, 55, 48, 20),
        };

        public static Layout For(CardType t) => t == CardType.Unit ? Unit : t == CardType.Building ? Building : Skill;
    }
}
