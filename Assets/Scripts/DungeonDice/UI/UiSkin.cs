using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 화면 스타일 "어두운 던전": 긁힌 쇠틀 · 돌판 · 잿불.
    /// 그림은 Resources/DungeonDice/UI/&lt;Folder&gt;. 그림 한 픽셀 = 1080p에서 3픽셀 = 가상 화면 2.5칸(Px).
    /// 틀과 돌판 그림에는 바깥으로 Pad 픽셀만큼 가시 · 그림자가 있어서 칸보다 그만큼 크게 그린다.
    /// </summary>
    public static class UiSkin
    {
        public const string Folder = "Stone";
        const int Pad = 3;

        /// <summary>그림 한 픽셀의 크기. 실제 화면에서 정수 픽셀이 되게 맞춘다.</summary>
        public static float Px { get; private set; } = 2.5f;

        /// <summary>OnGUI에서 GUI.matrix를 정한 바로 뒤에 부른다 (카드가 커지는 연출 중에는 픽셀 크기를 바꾸지 않게 그때만 잰다).</summary>
        public static void Begin()
        {
            float k = Mathf.Max(0.01f, GUI.matrix.m00);
            Px = Mathf.Max(1f, Mathf.Floor(2.5f * k + 0.5f)) / k;
        }

        // ── 색 ────────────────────────────────────────────
        public static readonly Color Ink = new Color32(0x0d, 0x0b, 0x0a, 0xee);        // 판 바탕
        public static readonly Color Amber = new Color32(0xc9, 0x7a, 0x34, 0xff);      // 잿불: 강조 · 켜짐
        public static readonly Color AmberHi = new Color32(0xee, 0x8a, 0x48, 0xff);
        public static readonly Color Crimson = new Color32(0xe0, 0x56, 0x3a, 0xff);    // 보스 · 위험
        public static readonly Color Line = new Color32(0x57, 0x4e, 0x44, 0xff);       // 테두리
        public static readonly Color Divider = new Color32(0x3a, 0x33, 0x2b, 0xff);    // 구분선 · 꺼진 스위치
        public static readonly Color Chip = new Color32(0x1f, 0x1b, 0x18, 0xff);       // 칩 · 행 바탕
        public static readonly Color ChipHover = new Color32(0x35, 0x28, 0x1c, 0xff);
        public static readonly Color Inset = new Color32(0x0c, 0x0a, 0x09, 0xff);      // 움푹한 칸
        public static readonly Color Yellow = new Color32(0xdb, 0xa6, 0x53, 0xff);     // 금빛: 숫자 · 고른 것
        public static readonly Color TextCol = new Color32(0xcd, 0xbf, 0xa4, 0xff);
        public static readonly Color TextHi = new Color32(0xe8, 0xd8, 0xb4, 0xff);
        public static readonly Color Muted = new Color32(0xa2, 0x95, 0x7e, 0xff);
        public static readonly Color OnAmber = new Color32(0xf6, 0xe5, 0xbf, 0xff);    // 잿불 버튼 위 글자
        public static readonly Color OnAmberEdge = new Color32(0x1a, 0x08, 0x05, 0xff);
        public static readonly Color Ally = new Color32(0x8d, 0xa0, 0x4a, 0xff);       // 아군 체력
        public static readonly Color Foe = new Color32(0xb8, 0x36, 0x24, 0xff);        // 적 체력

        // ── 틀 ────────────────────────────────────────────
        public enum Plate { Panel, PanelBolt, Row, RowOn, Button, ButtonHover, ButtonOff, Ember, EmberHover, Slot, SlotOn, PanelS, Tip, Card, CardOn, Gauge, Bar, Map, Port, PortOn, PortBig, Band }
        static readonly string[] Files = { "panel", "panel", "cell", "cell_on", "btn", "btn_hover", "btn", "ember", "ember_hover", "slot", "slot_on", "panel_s", "tip", "card", "card_on", "gauge", "bar", "map", "port", "port_on", "port_big", "band" };
        static readonly int[] Borders = { 14, 14, 7, 7, 8, 8, 8, 8, 8, 7, 7, 10, 7, 10, 10, 7, 5, 12, 8, 8, 13, 12 };
        /// <summary>돌판(버튼) 그림: 높이별로 위에서 아래로 쌓여 있다.</summary>
        static readonly int[] SheetH = { 8, 10, 12, 14, 17, 20, 24, 29, 35, 42 };
        static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();

        public static Texture2D Tex(string name)
        {
            if (cache.TryGetValue(name, out var t)) return t;
            t = Resources.Load<Texture2D>("DungeonDice/UI/" + Folder + "/" + name);
            if (t != null) t.filterMode = FilterMode.Point;
            return cache[name] = t;
        }

        static int has = -1;
        public static bool Has { get { if (has < 0) has = Tex("panel") != null ? 1 : 0; return has == 1; } }

        /// <summary>틀이나 돌판을 그린다. 모서리와 가장자리는 그대로, 가운데 무늬는 이어 붙인다 (늘리지 않아 픽셀 크기가 같다).</summary>
        public static bool Draw(Rect r, Plate kind) => Draw(r, kind, Color.white);

        public static bool Draw(Rect r, Plate kind, Color tint)
        {
            var t = Tex(Files[(int)kind]);
            if (t == null) return false;
            if (Event.current.type != EventType.Repaint || r.width <= 0f || r.height <= 0f) return true;
            var old = GUI.color;
            if (kind == Plate.ButtonOff) tint *= new Color(0.5f, 0.5f, 0.52f, 0.85f);
            GUI.color = old * tint;
            float px = Px, o = Pad * px;
            var m = GUI.matrix;
            // 가장자리를 실제 화면 픽셀에 맞춘다: 걸치면 이음선이 보인다
            float x0 = Snap(r.x, m.m00, m.m03) - o, x1 = Snap(r.xMax, m.m00, m.m03) + o, y0 = Snap(r.y, m.m11, m.m13) - o, y1 = Snap(r.yMax, m.m11, m.m13) + o;
            int b = Borders[(int)kind];
            if (kind >= Plate.Button && kind <= Plate.EmberHover) Slab(x0, y0, x1 - x0, y1 - y0, t, b, px);
            else
            {
                Tiles(x0, x1 - x0, b, t.width, px, xs);
                Tiles(y0, y1 - y0, b, t.height, px, ys);
                Grid(t);
            }
            GUI.color = old;
            return true;
        }

        /// <summary>돌판: 높이에 맞는 줄을 골라 위 절반과 아래 절반을 붙인다.</summary>
        static void Slab(float x, float y, float w, float h, Texture2D t, int b, float px)
        {
            float need = h / px - 2 * Pad;
            int at = 0, i = 0;
            while (i < SheetH.Length - 1 && SheetH[i] < need - 0.01f) at += SheetH[i++] + 2 * Pad;
            int rows = SheetH[i] + 2 * Pad;
            Tiles(x, w, b, t.width, px, xs);
            ys.Clear();
            float total = h / px;
            if (total <= rows + 0.01f)
            {
                float top = Mathf.Floor(total / 2f), bot = total - top;
                ys.Add(new Vector4(y, top * px, at, top));
                ys.Add(new Vector4(y + top * px, bot * px, at + rows - bot, bot));
            }
            else
            {
                Tiles(y, h, b, rows, px, ys);
                for (int k = 0; k < ys.Count; k++) { var v = ys[k]; v.z += at; ys[k] = v; }
            }
            Grid(t);
        }

        static void Grid(Texture2D t)
        {
            const float i = 0.05f;   // 옆 칸의 텍셀을 집지 않게 살짝 안쪽을 읽는다
            float tw = t.width, th = t.height;
            foreach (var y in ys)
            foreach (var x in xs)
                GUI.DrawTextureWithTexCoords(new Rect(x.x, y.x, x.y, y.y), t,
                    new Rect((x.z + i) / tw, 1f - (y.z + y.w - i) / th, (x.w - 2f * i) / tw, (y.w - 2f * i) / th), true);
        }

        static float Snap(float v, float k, float off) => k > 0.01f ? (Mathf.Round(v * k + off) - off) / k : v;

        /// <summary>그림 픽셀에 맞춘 위치.</summary>
        public static Vector2 Snap(Vector2 p) { var m = GUI.matrix; return new Vector2(Snap(p.x, m.m00, m.m03), Snap(p.y, m.m11, m.m13)); }

        static readonly List<Vector4> xs = new List<Vector4>(), ys = new List<Vector4>();   // (화면 위치, 화면 길이, 그림 위치, 그림 길이)

        static void Tiles(float at, float len, int border, int n, float px, List<Vector4> o)
        {
            o.Clear();
            int tile = n - 2 * border;
            // 작은 칸: 테두리가 칸의 절반을 넘지 않게 바깥쪽만
            float b = Mathf.Min(border, len / (2f * px));
            float bw = b * px, end = at + len - bw;
            o.Add(new Vector4(at, bw, 0f, b));
            for (float p = at + bw; p < end - 0.01f; p += tile * px)
            {
                float l = Mathf.Min(tile * px, end - p);
                o.Add(new Vector4(p, l, border, l / px));
            }
            o.Add(new Vector4(end, bw, n - b, b));
        }

        // ── 낱그림 (아이콘 · 배지) ────────────────────────
        /// <summary>그림을 원래 픽셀 크기로 가운데에 그린다. scale은 정수배.</summary>
        public static bool Icon(Vector2 center, string name, float alpha = 1f, int scale = 1) => Icon(center, Tex(name), new Color(1f, 1f, 1f, alpha), scale);

        public static bool Icon(Vector2 center, Texture2D t, Color tint, int scale = 1)
        {
            if (t == null) return false;
            if (Event.current.type != EventType.Repaint) return true;
            float px = Px * scale, w = t.width * px, h = t.height * px;
            var p = Snap(new Vector2(center.x - w / 2f, center.y - h / 2f));
            UiTex.Tex(new Rect(p.x, p.y, w, h), t, tint);
            return true;
        }

        /// <summary>그림을 원래 픽셀 크기로 왼쪽 위에 맞춰 그리고 폭을 돌려준다.</summary>
        public static float IconAt(float x, float midY, string name, float alpha = 1f)
        {
            var t = Tex(name);
            if (t == null) return 0f;
            float w = t.width * Px;
            Icon(new Vector2(x + w / 2f, midY), t, new Color(1f, 1f, 1f, alpha));
            return w;
        }

        /// <summary>게이지 속 피 · 기운: 높이에 맞춰 늘리고 가로로는 이어 붙인다.</summary>
        public static bool Fluid(Rect r, string name, float dim = 1f)
        {
            var t = Tex(name);
            if (t == null) return false;
            if (Event.current.type != EventType.Repaint || r.width <= 0f) return true;
            float tw = t.width * Px;
            var old = GUI.color;
            GUI.color = old * new Color(dim, dim, dim, 1f);
            for (float x = r.x; x < r.xMax - 0.01f; x += tw)
            {
                float w = Mathf.Min(tw, r.xMax - x);
                GUI.DrawTextureWithTexCoords(new Rect(x, r.y, w, r.height), t, new Rect(0f, 0f, w / tw, 1f), true);
            }
            GUI.color = old;
            return true;
        }

        // ── 배경 그림 · 그늘 ──────────────────────────────
        /// <summary>화면을 가득 채운다 (넘치는 쪽은 잘라 낸다). ax, ay = 남길 쪽 (0 왼쪽/위 ~ 1 오른쪽/아래).</summary>
        public static bool Cover(Rect r, Texture2D t, float ax = 0.5f, float ay = 0.5f)
        {
            if (t == null) return false;
            float k = Mathf.Max(r.width / t.width, r.height / t.height);
            float uw = r.width / (t.width * k), uh = r.height / (t.height * k);
            GUI.DrawTextureWithTexCoords(r, t, new Rect((1f - uw) * ax, (1f - uh) * (1f - ay), uw, uh), true);
            return true;
        }

        static Texture2D fadeH, fadeV, corner;

        static Texture2D Smooth(int w, int h, System.Func<float, float, float> a)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var p = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) p[y * w + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(a(w > 1 ? x / (w - 1f) : 0f, h > 1 ? y / (h - 1f) : 0f)));
            t.SetPixels(p);
            t.Apply();
            return t;
        }

        /// <summary>왼쪽(flip이면 오른쪽)이 짙고 반대쪽으로 사라지는 색.</summary>
        public static void FadeH(Rect r, Color c, bool flip = false)
        {
            if (fadeH == null) fadeH = Smooth(64, 1, (x, y) => (1f - x) * (1f - x));
            var old = GUI.color; GUI.color = old * c;
            GUI.DrawTextureWithTexCoords(r, fadeH, flip ? new Rect(1f, 0f, -1f, 1f) : new Rect(0f, 0f, 1f, 1f), true);
            GUI.color = old;
        }

        /// <summary>아래(flip이면 위)가 짙고 반대쪽으로 사라지는 색.</summary>
        public static void FadeV(Rect r, Color c, bool flip = false)
        {
            if (fadeV == null) fadeV = Smooth(1, 64, (x, y) => (1f - y) * (1f - y));
            var old = GUI.color; GUI.color = old * c;
            GUI.DrawTextureWithTexCoords(r, fadeV, flip ? new Rect(0f, 1f, 1f, -1f) : new Rect(0f, 0f, 1f, 1f), true);
            GUI.color = old;
        }

        /// <summary>둥글게 퍼지는 그늘.</summary>
        public static void Glow(Rect r, Color c)
        {
            if (corner == null) corner = Smooth(64, 64, (x, y) => { float d = 1f - Mathf.Sqrt((x - 0.5f) * (x - 0.5f) + (y - 0.5f) * (y - 0.5f)) * 2f; return d <= 0f ? 0f : d * d * (3f - 2f * d); });
            var old = GUI.color; GUI.color = old * c;
            GUI.DrawTexture(r, corner);
            GUI.color = old;
        }

        /// <summary>글자 밑 줄: 왼쪽에서 오른쪽으로 옅어진다. center = 가운데가 짙음.</summary>
        public static void Rule(float x, float y, float w, Color c, bool center = false, float t = 1.25f)
        {
            if (!center) { FadeH(new Rect(x, y, w, t), c); return; }
            FadeH(new Rect(x + w / 2f, y, w / 2f, t), c);
            FadeH(new Rect(x, y, w / 2f, t), c, true);
        }

        // ── 그림을 화면 픽셀 크기로 (초상화 · 카드 그림) ──
        static readonly Dictionary<(int, int, int, int, int), Texture2D> arts = new Dictionary<(int, int, int, int, int), Texture2D>();
        static readonly float[] Bayer = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
        static int artFrame, artMade;

        /// <summary>
        /// 큰 그림에서 uv 부분을 w x h 픽셀로 줄인 픽셀 그림 (한 번 만들어 둔다). 가로세로 비율이 다르면 가운데를 남기고 자른다.
        /// zoom = 확대, top = 위쪽을 남기는 정도(0 위 ~ 1 아래), bright = 밝기.
        /// </summary>
        public static Texture2D Art(Texture src, int w, int h, float zoom = 1f, float top = 0.5f, float bright = 1f)
        {
            if (src == null || w < 2 || h < 2) return null;
            var key = (src.GetHashCode(), w, h, Mathf.RoundToInt(zoom * 100f), Mathf.RoundToInt(top * 100f) * 1000 + Mathf.RoundToInt(bright * 100f));
            if (arts.TryGetValue(key, out var t) && t != null) return t;
            if (artFrame != Time.frameCount) { artFrame = Time.frameCount; artMade = 0; }
            if (artMade >= 6) return null;   // 한 프레임에 몇 장만
            artMade++;
            if (arts.Count > 400) { foreach (var o in arts.Values) if (o != null) Object.Destroy(o); arts.Clear(); }

            float k = Mathf.Max((float)w / src.width, (float)h / src.height) * zoom;
            float uw = w / (src.width * k), uh = h / (src.height * k);
            var scale = new Vector2(uw, uh);
            var off = new Vector2((1f - uw) * 0.5f, (1f - uh) * (1f - top));
            var active = RenderTexture.active;
            bool srgb = GL.sRGBWrite;
            GL.sRGBWrite = true;   // OnGUI 안에서는 꺼져 있어 줄일 때마다 어두워진다
            var mode = src.filterMode;
            src.filterMode = FilterMode.Bilinear;
            // 절반씩 줄여야 픽셀이 튀지 않는다
            int f = 1;
            while (f < 16 && w * f * 2 <= src.width * uw && h * f * 2 <= src.height * uh) f *= 2;
            var a = RenderTexture.GetTemporary(w * f, h * f, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(src, a, scale, off);
            while (f > 1)
            {
                f /= 2;
                var b = RenderTexture.GetTemporary(w * f, h * f, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                a.filterMode = FilterMode.Bilinear;
                Graphics.Blit(a, b);
                RenderTexture.ReleaseTemporary(a);
                a = b;
            }
            src.filterMode = mode;
            RenderTexture.active = a;
            t = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            t.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            RenderTexture.active = active;
            GL.sRGBWrite = srgb;
            RenderTexture.ReleaseTemporary(a);
            Crisp(t, w, h, bright);
            return arts[key] = t;
        }

        /// <summary>또렷하게 · 색 수 줄이기 (배경 그림과 같은 처리).</summary>
        static void Crisp(Texture2D t, int w, int h, float bright)
        {
            var p = t.GetPixels();
            var q = new Color[p.Length];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                Color s = Color.clear;
                for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++) s += p[Mathf.Clamp(y + j, 0, h - 1) * w + Mathf.Clamp(x + i, 0, w - 1)];
                var c = p[y * w + x];
                float d = Bayer[(y & 3) * 4 + (x & 3)] / 16f - 0.47f;
                float Q(float v, float m) => Mathf.Pow(Mathf.Clamp01(Mathf.Round(Mathf.Pow(Mathf.Clamp01((v + (v - m / 9f) * 0.8f) * bright), 0.8f) * 26f + d * 0.5f) / 26f), 1.25f);
                q[y * w + x] = new Color(Q(c.r, s.r), Q(c.g, s.g), Q(c.b, s.b), c.a > 0.5f ? 1f : 0f);
            }
            t.SetPixels(q);
            t.Apply(false);
        }

        /// <summary>칸 크기에 맞춘 픽셀 그림을 그린다. 아직 없으면 false.</summary>
        public static bool DrawArt(Rect r, Texture src, float zoom, float top, float bright, Color tint, bool flip = false)
        {
            float px = Px;
            int w = Mathf.Max(2, Mathf.RoundToInt(r.width / px)), h = Mathf.Max(2, Mathf.RoundToInt(r.height / px));
            var t = Art(src, w, h, zoom, top, bright);
            if (t == null) return false;
            var old = GUI.color;
            GUI.color = old * tint;
            GUI.DrawTextureWithTexCoords(r, t, flip ? new Rect(1f, 0f, -1f, 1f) : new Rect(0f, 0f, 1f, 1f), true);
            GUI.color = old;
            return true;
        }

        // ── 글자 속 색 ────────────────────────────────────
        static readonly Dictionary<string, string> toned = new Dictionary<string, string>();
        static readonly Dictionary<string, string> hexes = new Dictionary<string, string>
        {
            ["ffb855"] = "dba653", ["94887c"] = "a2957e", ["c4b8a6"] = "cbbd9f", ["ff8a3a"] = "ee8a48", ["a8a29e"] = "a2957e", ["857a6f"] = "8f836e",
            ["6a5f57"] = "786c5b", ["f4e9d2"] = "e8d8b4", ["d2c6b2"] = "cdbfa4", ["aaaaaa"] = "a2957e", ["888888"] = "8f836e", ["777777"] = "857a68", ["666666"] = "786c5b",
            ["dddddd"] = "cdbfa4", ["ffffff"] = "e8d8b4", ["cccccc"] = "cdbfa4", ["bbbbbb"] = "b5a88f", ["999999"] = "988b75",
        };

        /// <summary>글자 태그의 색을 화면 분위기에 맞춘다: 형광색은 눌러서 바랜 색으로 (문구 자체는 번역 키라 바꾸지 않는다).</summary>
        public static string Tone(string s)
        {
            if (s == null || s.IndexOf("<color=#", System.StringComparison.Ordinal) < 0) return s;
            if (toned.TryGetValue(s, out var hit)) return hit;
            if (toned.Count > 6000) toned.Clear();
            var sb = new System.Text.StringBuilder(s);
            for (int i = s.IndexOf("<color=#", System.StringComparison.Ordinal); i >= 0; i = s.IndexOf("<color=#", i + 8, System.StringComparison.Ordinal))
            {
                int e = s.IndexOf('>', i);
                if (e - i - 8 != 6) continue;
                string hex = s.Substring(i + 8, 6).ToLowerInvariant();
                if (!hexes.TryGetValue(hex, out var to))
                {
                    if (!ColorUtility.TryParseHtmlString("#" + hex, out var c)) continue;
                    hexes[hex] = to = ColorUtility.ToHtmlStringRGB(Aged(c)).ToLowerInvariant();
                }
                for (int k = 0; k < 6; k++) sb[i + 8 + k] = to[k];
            }
            return toned[s] = sb.ToString();
        }

        /// <summary>바랜 색: 채도를 누르고 따뜻하게.</summary>
        public static Color Aged(Color c)
        {
            float l = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;
            var warm = new Color(l * 1.04f, l * 0.96f, l * 0.8f);
            var o = Color.Lerp(c, warm, 0.34f) * 0.93f;
            o.a = c.a;
            return o;
        }

        /// <summary>색이 뚜렷할수록 1에 가깝다 (회색 바탕은 돌판 그대로, 뜻이 있는 색만 덧입힌다).</summary>
        public static float Vivid(Color c)
        {
            float max = Mathf.Max(c.r, Mathf.Max(c.g, c.b)), min = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
            return max < 0.01f ? 0f : (max - min) / max * Mathf.Clamp01(max * 2.2f);
        }
    }
}
