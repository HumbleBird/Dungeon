using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 화면 스타일. 지금은 "잿더미 요새"(그을린 철판 · 불씨).
    /// 스타일을 바꾸려면: Resources/DungeonDice/UI/&lt;Folder&gt; 에 같은 이름의 그림을 넣고 Folder와 아래 색만 바꾼다.
    /// 그림 한 픽셀 = 가상 화면 약 2칸(Px, 실제 화면에서는 정수 픽셀). 그림이 없으면 Has가 false → 예전처럼 색 상자로 그린다.
    /// </summary>
    public static class UiSkin
    {
        public const string Folder = "Ash";

        /// <summary>그림 한 픽셀의 크기. 실제 화면에서 정수 픽셀이 되게 맞춘다 (1080p 배율 1.2에서도 픽셀이 고르게).</summary>
        public static float Px
        {
            get { float k = Mathf.Max(0.01f, GUI.matrix.m00); return Mathf.Max(1f, Mathf.Round(2f * k)) / k; }
        }

        // ── 색 ────────────────────────────────────────────
        public static readonly Color Ink = new Color32(0x12, 0x0f, 0x11, 0xf0);        // 판 바탕
        public static readonly Color Amber = new Color32(0xe8, 0x72, 0x2c, 0xff);      // 불씨: 강조 · 켜짐
        public static readonly Color AmberHi = new Color32(0xff, 0x95, 0x45, 0xff);
        public static readonly Color Crimson = new Color32(0xd8, 0x40, 0x2e, 0xff);    // 보스 · 위험
        public static readonly Color Line = new Color32(0x51, 0x47, 0x41, 0xff);       // 테두리
        public static readonly Color Divider = new Color32(0x2e, 0x28, 0x28, 0xff);    // 구분선 · 꺼진 스위치
        public static readonly Color Chip = new Color32(0x25, 0x20, 0x23, 0xff);       // 칩 · 행 바탕
        public static readonly Color ChipHover = new Color32(0x3a, 0x2d, 0x27, 0xff);
        public static readonly Color Inset = new Color32(0x10, 0x0e, 0x10, 0xff);      // 움푹한 칸
        public static readonly Color Yellow = new Color32(0xff, 0xb8, 0x55, 0xff);     // 강조 테두리 · 숫자
        public static readonly Color TextCol = new Color32(0xdb, 0xcf, 0xb8, 0xff);
        public static readonly Color TextHi = new Color32(0xf4, 0xe9, 0xd2, 0xff);
        public static readonly Color Muted = new Color32(0x94, 0x88, 0x7c, 0xff);
        public static readonly Color OnAmber = new Color32(0xff, 0xe9, 0xc4, 0xff);    // 불씨 버튼 위 글자
        public static readonly Color OnAmberEdge = new Color32(0x1a, 0x08, 0x05, 0xff);
        public static readonly Color Ally = new Color32(0xa2, 0xb0, 0x52, 0xff);       // 아군 체력
        public static readonly Color Foe = new Color32(0xcf, 0x3a, 0x2a, 0xff);        // 적 체력

        // ── 그림 ──────────────────────────────────────────
        public enum Plate { Panel, PanelBolt, Row, RowOn, Button, ButtonHover, ButtonOff, Ember, EmberHover, Slot, SlotOn }
        static readonly string[] Files = { "panel", "panel_bolt", "row", "row_on", "btn", "btn_hover", "btn_off", "ember", "ember_hover", "slot", "slot_on" };
        static readonly int[] Borders = { 8, 8, 4, 4, 4, 4, 4, 4, 4, 4, 4 };
        static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();

        public static Texture2D Tex(string name)
        {
            if (cache.TryGetValue(name, out var t)) return t;
            t = Resources.Load<Texture2D>("DungeonDice/UI/" + Folder + "/" + name);
            if (t != null) t.filterMode = FilterMode.Point;
            return cache[name] = t;
        }

        public static bool Has => Tex("panel") != null;

        /// <summary>철판을 그린다. 모서리와 가장자리는 그대로, 가운데 무늬는 이어 붙인다 (늘리지 않아 픽셀 크기가 같다).</summary>
        public static bool Draw(Rect r, Plate kind) => Draw(r, kind, Color.white);

        public static bool Draw(Rect r, Plate kind, Color tint)
        {
            var t = Tex(Files[(int)kind]);
            if (t == null) return false;
            if (Event.current.type != EventType.Repaint || r.width <= 0f || r.height <= 0f) return true;
            var old = GUI.color;
            GUI.color = old * tint;
            Nine(r, t, Borders[(int)kind]);
            GUI.color = old;
            return true;
        }

        static void Nine(Rect r, Texture2D t, int border)
        {
            float px = Px;
            // 아주 작은 칸: 테두리가 칸의 절반을 넘지 않게 얇게
            float b = Mathf.Min(border, Mathf.Floor(Mathf.Min(r.width, r.height) / (2f * px)));
            if (b < 1f) { px = Mathf.Min(r.width, r.height) / 4f; b = 1f; }
            int n = t.width, tile = n - 2 * border;
            float bw = b * px;
            // 가장자리를 실제 화면 픽셀에 맞춘다: 걸치면 이음선이 보인다
            var m = GUI.matrix;
            float x0 = Snap(r.x, m.m00, m.m03), x1 = Snap(r.xMax, m.m00, m.m03), y0 = Snap(r.y, m.m11, m.m13), y1 = Snap(r.yMax, m.m11, m.m13);
            Tiles(x0, bw, x1 - x0, b, border, n, tile, px, xs);
            Tiles(y0, bw, y1 - y0, b, border, n, tile, px, ys);
            const float i = 0.05f;   // 옆 칸의 텍셀을 집지 않게 살짝 안쪽을 읽는다
            foreach (var y in ys)
            foreach (var x in xs)
                GUI.DrawTextureWithTexCoords(new Rect(x.x, y.x, x.y, y.y), t,
                    new Rect((x.z + i) / n, 1f - (y.z + y.w - i) / n, (x.w - 2f * i) / n, (y.w - 2f * i) / n), true);
        }

        static float Snap(float v, float k, float off) => k > 0.01f ? (Mathf.Round(v * k + off) - off) / k : v;

        static readonly List<Vector4> xs = new List<Vector4>(), ys = new List<Vector4>();   // (화면 위치, 화면 길이, 그림 위치, 그림 길이)

        static void Tiles(float at, float bw, float len, float b, int border, int n, int tile, float px, List<Vector4> o)
        {
            o.Clear();
            o.Add(new Vector4(at, bw, 0f, b));
            float end = at + len - bw;
            for (float p = at + bw; p < end - 0.01f; p += tile * px)
            {
                float l = Mathf.Min(tile * px, end - p);
                o.Add(new Vector4(p, l, border, l / px));
            }
            o.Add(new Vector4(end, bw, n - b, b));
        }

        /// <summary>색이 뚜렷할수록 1에 가깝다 (회색 바탕은 철판 그대로, 뜻이 있는 색만 덧입힌다).</summary>
        public static float Vivid(Color c)
        {
            float max = Mathf.Max(c.r, Mathf.Max(c.g, c.b)), min = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
            return max < 0.01f ? 0f : (max - min) / max * Mathf.Clamp01(max * 2.2f);
        }
    }
}
