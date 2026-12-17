using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 코드로 만드는 픽셀아트 텍스처 (삼각 주사위, 타일 테두리, 원 등). Point 필터로 픽셀 느낌 유지.
    /// </summary>
    public static class UiTex
    {
        static Texture2D triangle, tileFrame, circle;
        static readonly Dictionary<Color, Texture2D> dice = new Dictionary<Color, Texture2D>();
        static Font pixelFont, krFont;

        const int DieSize = 48;

        /// <summary>삼각형 꼭짓점 (텍스처 픽셀 좌표, y는 위에서 아래로).</summary>
        static readonly Vector2 TriTop = new Vector2(DieSize / 2f, 2f);
        static readonly Vector2 TriLeft = new Vector2(1.5f, DieSize - 6f);
        static readonly Vector2 TriRight = new Vector2(DieSize - 1.5f, DieSize - 6f);

        /// <summary>삼각 주사위 눈 숫자를 놓을 위치 (텍스처 안에서의 비율, 무게중심).</summary>
        public static Vector2 DieNumberAnchor =>
            new Vector2((TriTop.x + TriLeft.x + TriRight.x) / 3f / DieSize, (TriTop.y + TriLeft.y + TriRight.y) / 3f / DieSize);

        public static Font PixelFont
        {
            get
            {
                if (pixelFont == null) pixelFont = Resources.Load<Font>("Art/Fonts/Font1/pixelfont");
                return pixelFont;
            }
        }

        /// <summary>한글이 들어가는 텍스트용 폰트 (메이플스토리 Bold, 없으면 OS 폰트).</summary>
        static int krFontLang = -1;
        public static Font KoreanFont
        {
            get
            {
                if (krFont != null && krFontLang != Loc.Lang) krFont = null;   // 언어가 바뀌면 다시 고른다 (메이플 폰트는 한글만 있음)
                krFontLang = Loc.Lang;
                if (krFont == null && Loc.Lang == 0) krFont = Resources.Load<Font>("Art/Fonts/MapleFont/Maplestory Bold");
                if (krFont == null)
                    krFont = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "AppleGothic", "Yu Gothic", "Microsoft YaHei", "Microsoft JhengHei", "Hiragino Sans", "PingFang SC", "PingFang TC", "Noto Sans CJK KR", "Noto Sans CJK JP", "Noto Sans CJK SC", "Noto Sans CJK TC", "Noto Sans KR", "Droid Sans Fallback", "Arial" }, 16);
                return krFont;
            }
        }

        static Texture2D NewTex(int w, int h)
        {
            return new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };
        }

        static void SetPixelTopDown(Color[] px, int w, int h, int x, int y, Color c) => px[(h - 1 - y) * w + x] = c;

        /// <summary>점 p에서 선분 ab까지의 거리.</summary>
        static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>삼각형 안쪽이면 가장 가까운 변까지의 거리, 밖이면 음수.</summary>
        static float InsideDist(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float Edge(Vector2 e0, Vector2 e1)
            {
                var e = e1 - e0;
                var n = new Vector2(e.y, -e.x).normalized;   // 시계 방향 기준 안쪽 법선
                return Vector2.Dot(p - e0, n);
            }
            float d0 = Edge(a, b), d1 = Edge(b, c), d2 = Edge(c, a);
            // 방향이 반대인 경우를 대비해 부호를 맞춤
            if (d0 < 0 && d1 < 0 && d2 < 0) { d0 = -d0; d1 = -d1; d2 = -d2; }
            return Mathf.Min(d0, Mathf.Min(d1, d2));
        }

        /// <summary>흰색 단색 삼각형 (파편/아이콘용, GUI.color로 색 지정).</summary>
        public static Texture2D Triangle
        {
            get
            {
                if (triangle != null) return triangle;
                const int s = 16;
                triangle = NewTex(s, s);
                var px = new Color[s * s];
                var a = new Vector2(s / 2f, 0f);
                var b = new Vector2(0f, s);
                var c = new Vector2(s, s);
                for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                    SetPixelTopDown(px, s, s, x, y, InsideDist(new Vector2(x + 0.5f, y + 0.5f), a, b, c) >= 0 ? Color.white : Color.clear);
                triangle.SetPixels(px);
                triangle.Apply();
                return triangle;
            }
        }

        /// <summary>
        /// 위에서 본 삼각 주사위(정사면체). 테두리 색만 다르게 캐시한다.
        /// 면 3개(왼/오른/아래)의 음영과 모서리 선으로 입체감을 준다.
        /// </summary>
        public static Texture2D Die(Color border)
        {
            if (dice.TryGetValue(border, out var cached) && cached != null) return cached;

            int s = DieSize;
            var tex = NewTex(s, s);
            var px = new Color[s * s];
            var a = TriTop; var b = TriLeft; var c = TriRight;
            var g = (a + b + c) / 3f;

            var faceLight = new Color(0.98f, 0.96f, 0.9f);
            var faceMid = new Color(0.9f, 0.87f, 0.79f);
            var faceDark = new Color(0.78f, 0.74f, 0.66f);
            var edge = new Color(0.62f, 0.58f, 0.52f);
            var borderDark = border * 0.55f; borderDark.a = 1f;

            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float d = InsideDist(p, a, b, c);
                Color col;
                if (d < 0f) col = Color.clear;
                else if (d < 1.2f) col = borderDark;
                else if (d < 3.2f) col = border;
                else
                {
                    // 어느 면인지 (무게중심-꼭짓점 선으로 나뉜 세 영역)
                    if (InsideDist(p, a, b, g) >= 0) col = faceLight;        // 왼쪽 면 (빛 받는 쪽)
                    else if (InsideDist(p, a, g, c) >= 0) col = faceMid;     // 오른쪽 면
                    else col = faceDark;                                     // 아래 면
                    float e = Mathf.Min(SegDist(p, g, a), Mathf.Min(SegDist(p, g, b), SegDist(p, g, c)));
                    if (e < 0.75f) col = edge;
                }
                SetPixelTopDown(px, s, s, x, y, col);
            }
            tex.SetPixels(px);
            tex.Apply();
            dice[border] = tex;
            return tex;
        }

        static readonly Dictionary<(Color, int), Texture2D> polyDice = new Dictionary<(Color, int), Texture2D>();

        /// <summary>
        /// 면 수에 맞는 주사위 모양: d2 동전(원), d3·d4 삼각형, d6 사각형, d8 마름모, d10 연, d12 오각형, 그 이상 육각형.
        /// </summary>
        public static Texture2D Die(Color border, int sides)
        {
            if (sides == 3 || sides == 4) return Die(border);
            if (polyDice.TryGetValue((border, sides), out var cached) && cached != null) return cached;

            int s = DieSize;
            float c = s / 2f, rad = s / 2f - 2f;
            var pts = new List<Vector2>();
            void Ring(int n, float startDeg, float rx = 1f, float ry = 1f)
            {
                for (int i = 0; i < n; i++)
                {
                    float a = (startDeg + 360f * i / n) * Mathf.Deg2Rad;
                    pts.Add(new Vector2(c + Mathf.Cos(a) * rad * rx, c - Mathf.Sin(a) * rad * ry));
                }
            }
            bool coin = sides <= 2;
            if (coin) Ring(24, 0f, 0.92f, 0.92f);
            else if (sides <= 6) Ring(4, 45f, 0.88f, 0.88f);
            else if (sides <= 8) Ring(4, 90f);
            else if (sides <= 10) { pts.Add(new Vector2(c, 2f)); pts.Add(new Vector2(s - 3f, c + 4f)); pts.Add(new Vector2(c, s - 2f)); pts.Add(new Vector2(3f, c + 4f)); }
            else if (sides <= 12) Ring(5, 90f);
            else Ring(6, 90f);

            var g = Vector2.zero;
            foreach (var p in pts) g += p;
            g /= pts.Count;

            var faceLight = new Color(0.98f, 0.96f, 0.9f);
            var faceMid = new Color(0.9f, 0.87f, 0.79f);
            var faceDark = new Color(0.78f, 0.74f, 0.66f);
            var edge = new Color(0.62f, 0.58f, 0.52f);
            var borderDark = border * 0.55f; borderDark.a = 1f;
            var light = new Vector2(-0.7f, -0.7f);

            var tex = NewTex(s, s);
            var px = new Color[s * s];
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                // 볼록 다각형: 모든 변에 대해 안쪽 거리의 최소값
                float d = float.MaxValue;
                for (int i = 0; i < pts.Count; i++)
                {
                    var e0 = pts[i]; var e1 = pts[(i + 1) % pts.Count];
                    var e = e1 - e0;
                    var n = new Vector2(e.y, -e.x).normalized;
                    if (Vector2.Dot(g - e0, n) < 0) n = -n;
                    d = Mathf.Min(d, Vector2.Dot(p - e0, n));
                }
                Color col;
                if (d < 0f) col = Color.clear;
                else if (d < 1.2f) col = borderDark;
                else if (d < 3.2f) col = border;
                else if (coin) col = (p - g).magnitude < rad * 0.55f ? faceMid : faceLight;
                else
                {
                    // 중심에서 꼭짓점으로 나뉜 면마다 빛 방향으로 밝기
                    var dir = (p - g).normalized;
                    float lit = Vector2.Dot(dir, light);
                    col = lit > 0.3f ? faceLight : lit > -0.3f ? faceMid : faceDark;
                    float em = float.MaxValue;
                    foreach (var v in pts) em = Mathf.Min(em, SegDist(p, g, v));
                    if (em < 0.75f) col = edge;
                }
                SetPixelTopDown(px, s, s, x, y, col);
            }
            tex.SetPixels(px);
            tex.Apply();
            polyDice[(border, sides)] = tex;
            return tex;
        }

        /// <summary>면 수에 맞는 주사위의 숫자 위치 (텍스처 안의 비율).</summary>
        public static Vector2 DieAnchor(int sides) => sides == 3 || sides == 4 ? DieNumberAnchor : new Vector2(0.5f, sides > 8 && sides <= 10 ? 0.55f : 0.5f);

        /// <summary>타일 하이라이트 테두리: 가장자리만 흰색, 안쪽은 투명.</summary>
        public static Texture2D TileFrame
        {
            get
            {
                if (tileFrame != null) return tileFrame;
                const int s = 32, t = 3;
                tileFrame = NewTex(s, s);
                var px = new Color[s * s];
                for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    bool edge = x < t || y < t || x >= s - t || y >= s - t;
                    px[y * s + x] = edge ? Color.white : Color.clear;
                }
                tileFrame.SetPixels(px);
                tileFrame.Apply();
                return tileFrame;
            }
        }

        /// <summary>픽셀 원 (슬라이더 손잡이 등).</summary>
        public static Texture2D Circle
        {
            get
            {
                if (circle != null) return circle;
                const int s = 16;
                circle = NewTex(s, s);
                var px = new Color[s * s];
                var cen = new Vector2(s / 2f, s / 2f);
                for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), cen);
                    px[y * s + x] = d <= s / 2f - 0.3f ? Color.white : Color.clear;
                }
                circle.SetPixels(px);
                circle.Apply();
                return circle;
            }
        }

        // ── IMGUI 도우미 ──────────────────────────────────
        /// <summary>현재 GUI.color에 곱해서 채운다 (전체 알파 페이드가 먹도록).</summary>
        public static void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = old * c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        public static void Frame(Rect r, Color c, float t = 2f)
        {
            Fill(new Rect(r.x, r.y, r.width, t), c);
            Fill(new Rect(r.x, r.yMax - t, r.width, t), c);
            Fill(new Rect(r.x, r.y, t, r.height), c);
            Fill(new Rect(r.xMax - t, r.y, t, r.height), c);
        }

        // ── Stitch 시안 팔레트 (Dungeon Dice Dark Pixel) ──
        public static readonly Color Surface = new Color32(0x22, 0x1f, 0x1d, 0xff);     // 패널
        public static readonly Color SurfaceHigh = new Color32(0x2d, 0x29, 0x27, 0xff); // 버튼
        public static readonly Color SurfaceLow = new Color32(0x10, 0x0e, 0x0c, 0xff);  // 안쪽 칸, 바깥 테두리
        public static readonly Color Outline = new Color32(0x5a, 0x41, 0x37, 0xff);     // 2px 테두리
        public static readonly Color Ember = new Color32(0xff, 0x6b, 0x1a, 0xff);       // 주 버튼
        public static readonly Color GoldHi = new Color32(0xe9, 0xc3, 0x49, 0xff);      // 제목, 호버 테두리
        public static readonly Color Bone = new Color32(0xe9, 0xe1, 0xdd, 0xff);        // 글자
        public static readonly Color Ash = new Color32(0xa9, 0x8a, 0x7e, 0xff);         // 흐린 글자

        /// <summary>시안의 픽셀 판: 2px 테두리 + 안쪽 위/왼쪽 밝은 줄, 아래/오른쪽 어두운 줄 (pressed면 반대).</summary>
        public static void Bevel(Rect r, Color face, Color border, bool pressed = false)
        {
            Fill(r, border);
            var f = new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4);
            Fill(f, face);
            var hi = Color.Lerp(face, Color.white, 0.16f);
            var lo = Color.Lerp(face, Color.black, 0.5f);
            if (pressed) (hi, lo) = (lo, hi);
            Fill(new Rect(f.x, f.y, f.width, 2), hi);
            Fill(new Rect(f.x, f.y, 2, f.height), hi);
            Fill(new Rect(f.x, f.yMax - 2, f.width, 2), lo);
            Fill(new Rect(f.xMax - 2, f.y, 2, f.height), lo);
        }

        // ── Stitch '인게임 오버레이 위젯 명세서' 팔레트 ──
        public static readonly Color Ink = new Color32(0x16, 0x13, 0x11, 0xf0);       // 판 바탕 (94%)
        public static readonly Color Amber = new Color32(0xd9, 0x85, 0x2a, 0xff);     // 강조 · 주 버튼
        public static readonly Color AmberHi = new Color32(0xe6, 0x94, 0x38, 0xff);
        public static readonly Color Crimson = new Color32(0xe0, 0x50, 0x3c, 0xff);   // 보스 · 위험
        public static readonly Color Line = new Color32(0x4a, 0x45, 0x50, 0xff);      // 2px 테두리
        public static readonly Color Divider = new Color32(0x2e, 0x29, 0x33, 0xff);   // 구분선 · 꺼진 스위치
        public static readonly Color Chip = new Color32(0x20, 0x1c, 0x26, 0xff);      // 칩 · 행 바탕
        public static readonly Color Yellow = new Color32(0xff, 0xd3, 0x4d, 0xff);    // 강조 테두리 · 숫자
        public static readonly Color Sky = new Color32(0x7f, 0xb2, 0xff, 0xff);       // 모드 배너
        public static readonly Color Cyan = new Color32(0x8f, 0xd8, 0xff, 0xff);
        public static readonly Color TextCol = new Color32(0xe6, 0xe1, 0xd6, 0xff);
        public static readonly Color TextHi = new Color32(0xf4, 0xef, 0xe6, 0xff);
        public static readonly Color Muted = new Color32(0x8a, 0x82, 0x94, 0xff);

        /// <summary>명세서 픽셀 판: 바탕 + 2px 테두리 + 1px 안쪽 밝은 줄.</summary>
        public static void SpecPanel(Rect r, Color border, Color? face = null)
        {
            Frame(r, border);
            var f = new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4);
            Fill(f, face ?? Ink);
            Frame(f, new Color(1f, 1f, 1f, 0.06f), 1f);
        }

        /// <summary>모서리를 계단식으로 깎은 팔각 픽셀 판 (명세서의 pixel-notch).</summary>
        public static void Notch(Rect r, Color face, Color border)
        {
            Cross(r, 4f, border);
            Cross(new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4), 2f, face);
        }

        static void Cross(Rect r, float n, Color c)
        {
            Fill(new Rect(r.x + n, r.y, r.width - 2 * n, r.height), c);
            Fill(new Rect(r.x, r.y + n, n, r.height - 2 * n), c);
            Fill(new Rect(r.xMax - n, r.y + n, n, r.height - 2 * n), c);
        }

        /// <summary>네 모서리의 ㄱ자 괄호 (층 전환 카드).</summary>
        public static void Brackets(Rect r, Color c, float len = 12f, float inset = 6f)
        {
            float x0 = r.x + inset, x1 = r.xMax - inset, y0 = r.y + inset, y1 = r.yMax - inset;
            Fill(new Rect(x0, y0, len, 2), c); Fill(new Rect(x0, y0, 2, len), c);
            Fill(new Rect(x1 - len, y0, len, 2), c); Fill(new Rect(x1 - 2, y0, 2, len), c);
            Fill(new Rect(x0, y1 - 2, len, 2), c); Fill(new Rect(x0, y1 - len, 2, len), c);
            Fill(new Rect(x1 - len, y1 - 2, len, 2), c); Fill(new Rect(x1 - 2, y1 - len, 2, len), c);
        }

        public static void Tex(Rect r, Texture tex, Color c, ScaleMode mode = ScaleMode.StretchToFill)
        {
            if (tex == null) return;
            var old = GUI.color;
            GUI.color = old * c;
            GUI.DrawTexture(r, tex, mode);
            GUI.color = old;
        }

        /// <summary>그림자 있는 글자.</summary>
        public static void Shadow(Rect r, string text, GUIStyle style, Color color, float offset = 1.5f)
        {
            var old = style.normal.textColor;
            style.normal.textColor = new Color(0, 0, 0, color.a * 0.85f);
            LocGUI.Label(new Rect(r.x + offset, r.y + offset, r.width, r.height), text, style);
            style.normal.textColor = color;
            LocGUI.Label(r, text, style);
            style.normal.textColor = old;
        }
    }
}
