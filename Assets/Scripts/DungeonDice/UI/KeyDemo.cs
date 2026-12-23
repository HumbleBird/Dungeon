using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 조작키 화면의 움직이는 시범: 작은 던전 바닥에서 그 키를 누르면 무슨 일이 일어나는지 2.6초짜리로 되풀이한다.
    /// 영상 파일 없이 사각형과 원으로 그려서, 키를 바꾸면 시범의 키 이름도 같이 바뀐다.
    /// </summary>
    public static class KeyDemo
    {
        const float Loop = 2.6f, Hit = 0.6f;   // 한 바퀴 · 키가 눌리는 때
        const float T = 34f;                    // 바닥 한 칸

        static readonly Color Blue = new Color32(0x4f, 0x8f, 0xe0, 0xff), Red = new Color32(0xd0, 0x4a, 0x3a, 0xff), Green = new Color32(0x74, 0xd0, 0x7c, 0xff);
        static readonly Color Floor = new Color32(0x3a, 0x34, 0x40, 0xff), Bg = new Color32(0x0e, 0x0c, 0x0f, 0xff), Dark = new Color32(0x10, 0x0e, 0x0c, 0xff);

        static float w, h, cx, cy;
        static GUIStyle style;

        public static void Draw(Rect r, KeyInfo i, string key, float time, GUIStyle textStyle)
        {
            UiTex.Fill(r, UiTex.Divider);
            var inner = new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4);
            UiTex.Fill(inner, Bg);
            GUI.BeginClip(inner);
            w = inner.width; h = inner.height; cx = w / 2f; cy = h / 2f - 8f;
            style = textStyle;
            float t = Mathf.Repeat(time, Loop);
            Scene(i.Id, t, Ease((t - Hit) / 0.6f));
            if (key != null) KeyPress(key, t);
            GUI.EndClip();
        }

        // ── 그림 조각 ─────────────────────────────────────
        static float Ease(float k) { k = Mathf.Clamp01(k); return k * k * (3f - 2f * k); }
        static void Box(float x, float y, float bw, float bh, Color c) => UiTex.Fill(new Rect(x - bw / 2f, y - bh / 2f, bw, bh), c);
        static Color Fade(Color c, float a) { c.a *= a; return c; }

        static void Say(float x, float y, string s, Color c, float a = 1f)
        {
            var old = style.normal.textColor;
            style.normal.textColor = Fade(c, a);
            LocGUI.Label(new Rect(x - 90, y - 10, 180, 20), s, style);
            style.normal.textColor = old;
        }

        /// <summary>바닥 7 x 3칸. 가운데 칸의 중심이 (cx + ox, cy + oy).</summary>
        static void Ground(float ox = 0f, float oy = 0f, float z = 1f, int rx = 3, int ry = 1)
        {
            for (int y = -ry; y <= ry; y++)
                for (int x = -rx; x <= rx; x++)
                    Box(cx + ox + x * T * z, cy + oy + y * T * z, T * z - 2f, T * z - 2f, (x + y & 1) == 0 ? Floor : Floor * 0.86f + new Color(0, 0, 0, 0.14f));
        }

        static void Tile(float tx, float ty, Color c) => Box(cx + tx * T, cy + ty * T, T - 2f, T - 2f, c);

        /// <summary>병정 (칸 좌표). 머리 + 몸통 + 다리.</summary>
        static void Man(float tx, float ty, Color c, float a = 1f, float z = 1f, float ox = 0f, float oy = 0f)
        {
            float x = cx + ox + tx * T * z, y = cy + oy + ty * T * z;
            Box(x, y + 11 * z, 18 * z, 4 * z, new Color(0, 0, 0, 0.45f * a));
            Box(x, y + 2 * z, 14 * z, 14 * z, Fade(c, a));
            Box(x, y - 9 * z, 10 * z, 9 * z, new Color(0.93f, 0.8f, 0.66f, a));
            Box(x, y - 13 * z, 12 * z, 3 * z, Fade(c * 0.7f + new Color(0, 0, 0, 0.3f), a));
        }

        static void Ring(float tx, float ty, Color c) => UiTex.Frame(new Rect(cx + tx * T - T / 2f + 1, cy + ty * T - T / 2f + 1, T - 2, T - 2), c, 2f);

        static void Pop(float tx, float ty, string s, Color c, float t)
        {
            if (t <= 0f || t > 1.3f) return;
            Say(cx + tx * T, cy + ty * T - 24f - 10f * Ease(t / 0.5f), s, c, 1f - Mathf.Clamp01((t - 0.9f) / 0.4f));
        }

        static void KeyPress(string key, float t)
        {
            bool down = t > Hit - 0.12f && t < Hit + 0.25f;
            float kw = Mathf.Max(30f, style.CalcSize(new GUIContent(key)).x + 18f);
            var r = new Rect(w - kw - 8f, h - 32f + (down ? 2f : 0f), kw, 24f);
            UiTex.Bevel(r, down ? UiTex.Amber : UiTex.Chip, down ? UiTex.Yellow : UiTex.Muted, down);
            var old = style.normal.textColor;
            style.normal.textColor = down ? (Color)Dark : UiTex.TextHi;
            LocGUI.Label(r, new GUIContent(key), style);
            style.normal.textColor = old;
        }

        /// <summary>마우스 포인터. button: 0 = 없음, 1 = 왼쪽, 2 = 오른쪽이 눌린 표시.</summary>
        static void Pointer(float x, float y, int button)
        {
            for (int k = 0; k < 7; k++) UiTex.Fill(new Rect(x, y + k * 2f, 2f + k * 1.6f, 2f), Color.white);
            UiTex.Fill(new Rect(x + 4, y + 12, 3, 6), Color.white);
            var m = new Rect(w - 34, h - 40, 24, 32);
            UiTex.Notch(m, UiTex.Chip, UiTex.Muted);
            UiTex.Fill(new Rect(m.x + 3, m.y + 3, 8, 11), button == 1 ? UiTex.Yellow : UiTex.Line);
            UiTex.Fill(new Rect(m.xMax - 11, m.y + 3, 8, 11), button == 2 ? UiTex.Yellow : UiTex.Line);
        }

        /// <summary>오른쪽 아래 마우스의 휠이 구르는 모습. dir: 1 = 위로, -1 = 아래로.</summary>
        static void WheelMouse(float dir)
        {
            var m = new Rect(w - 44, h - 54, 34, 46);
            UiTex.Notch(m, UiTex.Chip, UiTex.Muted);
            var g = new Rect(m.center.x - 4, m.y + 6, 8, 18);
            UiTex.Fill(g, Dark);
            UiTex.Fill(new Rect(g.x + 1, g.y + 7 - dir * 5f, 6, 4), UiTex.Yellow);
            for (int i = 0; i < 4; i++) Box(m.x - 12, m.center.y + (dir > 0 ? i - 5 : 5 - i) * 2f, 2 + i * 3, 2, UiTex.Yellow);
        }

        static void Card(float x, float y, Color c, float z = 1f)
        {
            Box(x, y, 34 * z, 48 * z, c);
            Box(x, y, 30 * z, 44 * z, Dark);
            Box(x, y - 7 * z, 22 * z, 20 * z, c * 0.75f + new Color(0, 0, 0, 0.25f));
            Box(x, y + 13 * z, 22 * z, 3 * z, UiTex.Muted);
        }

        static void Banner(string s, Color c, float slide)
        {
            UiTex.Fill(new Rect(0, cy - 16, w * slide, 32), Fade(c, 0.85f));
            if (slide > 0.6f) Say(cx, cy, s, Color.white);
        }

        static void Pips(float tx, float ty, int n)
        {
            for (int i = 0; i < 4; i++) Box(cx + tx * T - 12 + i * 8, cy + ty * T - 24, 6, 6, i < n ? UiTex.Yellow : UiTex.Divider);
        }

        // ── 장면 ─────────────────────────────────────────
        static void Scene(string id, float t, float k)
        {
            float after = t - Hit;
            bool on = after > 0f;
            switch (id)
            {
                case "CamUp": Pan(0, 1, k); break;
                case "CamDown": Pan(0, -1, k); break;
                case "CamLeft": Pan(1, 0, k); break;
                case "CamRight": Pan(-1, 0, k); break;
                case "arrows": Pan(Mathf.Cos(t / Loop * Mathf.PI * 2f), Mathf.Sin(t / Loop * Mathf.PI * 2f), 1f); break;
                case "RotateLeft": Turn(90f * k); break;
                case "RotateRight": Turn(-90f * k); break;

                case "Roll":
                {
                    Ground(); Man(-1.5f, 0, Blue); Ring(-1.5f, 0, UiTex.Yellow);
                    float hop = on ? Mathf.Abs(Mathf.Sin(Mathf.Min(after, 0.9f) / 0.9f * Mathf.PI * 2f)) * 26f * (1f - Mathf.Clamp01(after / 0.9f)) : 0f;
                    var d = new Rect(cx + 14, cy - 24 - hop, 48, 48);
                    UiTex.Tex(d, UiTex.Die(UiTex.Amber, 6), Color.white);
                    int n = !on ? 1 : after < 0.9f ? 1 + (int)(after * 14f) % 6 : 5;
                    Say(d.center.x, d.center.y, $"<b>{n}</b>", Dark);
                    Pop(-1.5f, 0, "<b>AP +5</b>", UiTex.Yellow, after - 0.9f);
                    break;
                }
                case "Skill1": Strike(k, after, 1); break;
                case "Skill2": Strike(k, after, 2); break;
                case "Skill3": Strike(k, after, 3); break;
                case "Skill4": Strike(k, after, 4); break;
                case "NextUnit":
                    Ground(); Man(-2, 0, Blue); Man(0, 0, Blue); Man(2, 0, Blue);
                    Ring(Mathf.Lerp(-2, 0, k) + 2 * Ease((after - 1f) / 0.3f), 0, UiTex.Yellow);
                    break;
                case "CancelOrder":
                    Ground(); Man(-2, 0, Blue);
                    for (int i = 0; i < 8; i++) Box(cx - 1.4f * T + i * 14, cy, 8, 4, Fade(new Color(0.78f, 0.55f, 1f), 1f - k));
                    Tile(2, 0, Fade(new Color(0.78f, 0.55f, 1f), 0.6f * (1f - k)));
                    break;
                case "EndTurn":
                    Ground(); Man(-2, 0, Blue); Man(2 - (after > 1.1f ? Ease((after - 1.1f) / 0.6f) : 0f), 0, Red);
                    if (on && after < 1.1f) Banner("적의 턴", new Color(0.5f, 0.12f, 0.1f), k);
                    break;

                case "Guard":
                {
                    Ground(); Man(-0.5f, 0, Blue);
                    if (on) { Box(cx - 0.5f * T + 14, cy, 6, 26 * k, UiTex.Cyan); Ring(-0.5f, 0, Fade(UiTex.Cyan, k)); }
                    float a = Bump(after - 0.9f);
                    Man(1.5f - a, 0, Red); Pop(-0.5f, 0, "<b>-1</b>", UiTex.Cyan, after - 1.15f);
                    break;
                }
                case "Rest":
                    Ground(); Man(0, on ? 0.12f : 0, Blue); Bar(0, Mathf.Lerp(0.4f, 0.8f, Ease((after - 0.5f) / 0.8f)));
                    if (on) { Pop(-0.6f, -0.2f, "<b>+</b>", Green, after - 0.3f); Pop(0.7f, -0.3f, "<b>+</b>", Green, after - 0.7f); }
                    break;
                case "Ambush":
                {
                    Ground(); Tile(-1, 0, Fade(Dark, 0.7f * k));
                    float foe = 3f - 2.6f * Ease((after - 0.4f) / 0.8f), a = Bump(after - 1.2f);
                    Man(-1 + a, 0, Blue, Mathf.Lerp(1f, 0.35f, a > 0f ? 0f : k)); Man(foe, 0, Red);
                    Pop(-1, 0, "<b>!</b>", UiTex.Yellow, after - 1.1f); Pop(foe, 0, "<b>-4</b>", UiTex.Crimson, after - 1.35f);
                    break;
                }
                case "Normal":
                    Ground(); Man(0, 0, Blue);
                    Box(cx + 14, cy, 6, 26 * (1f - k), UiTex.Cyan); Ring(0, 0, Fade(UiTex.Cyan, 1f - k));
                    break;
                case "Vigil":
                {
                    Ground(); float a = Bump(after - 0.5f), b = Bump(after - 1.2f);
                    if (on) Ring(-0.5f, 0, Fade(UiTex.Yellow, k));
                    Man(-0.5f + b, 0, Blue); Man(1.3f - a, 0, Red);
                    Pop(-0.5f, 0, "<b>-2</b>", UiTex.TextCol, after - 0.75f); Pop(1.3f, 0, "<b>-4</b>", UiTex.Crimson, after - 1.45f);
                    break;
                }
                case "Lock":
                    Ground(); Man(0, 0, Blue, Mathf.Lerp(1f, 0.55f, k));
                    if (on)
                    {
                        float y = cy - 2 - 14 * (1f - k);
                        UiTex.Frame(new Rect(cx - 7, y - 13, 14, 14), UiTex.Muted, 3f);
                        Box(cx, y + 6, 22, 16, UiTex.Yellow); Box(cx, y + 6, 4, 7, Dark);
                    }
                    break;
                case "Skip":
                    Ground(); Man(0, 0, Blue, Mathf.Lerp(1f, 0.5f, k)); Pips(0, 0, on ? Mathf.Max(0, 3 - (int)(after * 8f)) : 3);
                    Pop(0, 0.1f, "행동 완료", UiTex.TextCol, after - 0.6f);
                    break;
                case "Disarm":
                    Ground(); Man(-0.5f, 0, Blue); Tile(0.5f, 0, Color.Lerp(new Color(0.5f, 0.16f, 0.12f), Floor, k));
                    for (int i = 0; i < 3; i++) Box(cx + 0.5f * T - 9 + i * 9, cy + 6 - 7 * (1f - k), 4, 16 * (1f - k) + 1, UiTex.TextCol);
                    Pop(0.5f, 0, "해제", Green, after - 0.6f);
                    break;
                case "Push":
                {
                    Ground(); float b = k; Man(-1 + 0.5f * b, 0, Blue);
                    float x = cx + b * T;
                    Box(x, cy, 26, 26, new Color(0.55f, 0.36f, 0.18f)); Box(x, cy, 20, 20, new Color(0.68f, 0.46f, 0.24f)); Box(x, cy, 26, 4, new Color(0.4f, 0.26f, 0.13f));
                    break;
                }

                case "Items":
                    for (int i = 0; i < 4; i++)
                    {
                        float f = Mathf.Clamp01((after - i * 0.1f) / 0.4f), sq = Mathf.Abs(1f - 2f * f);
                        var c = f < 0.5f ? Blue : new Color(0.82f, 0.66f, 0.3f);
                        float x = cx - 66 + i * 44;
                        Box(x, cy, 34 * sq, 52, c); Box(x, cy, 28 * sq, 46, Dark);
                        if (f < 0.5f) { Box(x, cy - 6, 14 * sq, 16, c); }
                        else { Box(x, cy - 2, 14 * sq, 18, new Color(0.8f, 0.3f, 0.35f)); Box(x, cy - 14, 6 * sq, 6, UiTex.TextCol); }
                    }
                    break;
                case "Upkeep":
                    Ground(); Man(-1.5f, 0, Blue); Man(1.5f, 0, Blue);
                    for (int i = 0; i < 2; i++)
                    {
                        float g = Ease((after - i * 0.3f) / 0.7f), s = i == 0 ? -1 : 1;
                        if (g < 1f) Gem(cx + s * 1.5f * T * g, cy - 40 + 40 * g);
                        else Pop(s * 1.5f, 0, "<b>OK</b>", Green, after - 0.7f - i * 0.3f);
                    }
                    break;
                case "Speed":
                {
                    Ground(); int sp = on ? 3 : 1;
                    float run = on ? Mathf.Repeat(after * 3f, 6f) : t; Man(-3 + run, 0, Blue);
                    for (int i = 0; i < sp; i++) Arrow(cx - 18 + i * 16, h - 18, UiTex.Yellow);
                    Say(cx + 44, h - 18, $"<b>x{sp}</b>", UiTex.Yellow);
                    break;
                }
                case "AutoPass":
                {
                    Ground(); Man(-2, 0, Blue); Man(2, 0, Red);
                    if (!on) break;
                    bool mine = (int)(after / 0.65f) % 2 == 1;
                    float s = Ease(Mathf.Repeat(after, 0.65f) / 0.2f);
                    if (mine) Banner("내 턴", new Color(0.15f, 0.3f, 0.55f), s); else Banner("적의 턴", new Color(0.5f, 0.12f, 0.1f), s);
                    break;
                }
                case "QuickSave": Disk(true, k, after); break;
                case "QuickLoad": Disk(false, k, after); break;

                case "esc":
                    Ground(); KeyPress("Esc", t);
                    if (k < 1f)
                    {
                        float z = 1f - k;
                        Box(cx, cy, 130 * z, 80 * z, UiTex.Line); Box(cx, cy, 126 * z, 76 * z, UiTex.Chip); Box(cx, cy - 26 * z, 126 * z, 3, UiTex.Amber);
                    }
                    break;
                case "cards":
                    for (int i = 0; i < 4; i++) { bool pick = i == 1 && on; Card(cx - 66 + i * 44, cy + 6 - (pick ? 14 * k : 0), pick ? UiTex.Yellow : Blue, pick ? 1.1f : 1f); Say(cx - 66 + i * 44, h - 16, (i + 1).ToString(), pick ? UiTex.Yellow : UiTex.Muted); }
                    break;
                case "ctrl":
                    Ground(); Man(-1, 0, Blue); Man(1, 0, Blue); Ring(-1, 0, UiTex.Yellow); Ring(1, 0, UiTex.Yellow); KeyPress("Ctrl + 1", t);
                    if (on) { Pop(-1, 0, "<b>1</b>", UiTex.Yellow, Mathf.Min(after, 0.8f)); Pop(1, 0, "<b>1</b>", UiTex.Yellow, Mathf.Min(after, 0.8f)); }
                    break;
                case "alt":
                {
                    float o = 130f * (1f - k); Ground(o); KeyPress("Alt + 1", t);
                    Man(-1, 0, Blue, 1, 1, o); Man(1, 0, Blue, 1, 1, o);
                    if (k >= 1f) { Ring(-1, 0, UiTex.Yellow); Ring(1, 0, UiTex.Yellow); }
                    break;
                }
                case "shift":
                {
                    Ground(); Man(-1, 0, Blue); Man(1, 0, Blue); Ring(-1, 0, UiTex.Yellow); if (after > 0.6f) Ring(1, 0, UiTex.Yellow);
                    KeyPressAt("Shift", 8f, on);
                    Pointer(cx + Mathf.Lerp(-1, 1, k) * T, cy + 4, after > 0.55f && after < 0.85f ? 1 : 0);
                    break;
                }
                case "click":
                {
                    Ground(); float go = Ease((after - 1f) / 0.6f);
                    Man(-2 + 3 * go, 0, Blue); if (on) Ring(-2 + 3 * go, 0, UiTex.Yellow);
                    if (after > 0.3f && go < 1f) for (int x = -1; x <= 1; x++) Tile(x, 0, new Color(1, 1, 1, 0.18f));
                    float p = Ease((after - 0.3f) / 0.5f);
                    Pointer(cx + Mathf.Lerp(-2, 1, p) * T, cy + 4, (on && after < 0.25f) || (after > 0.85f && after < 1.1f) ? 1 : 0);
                    break;
                }
                case "cancel":
                    Ground(); Man(-1, 0, Blue);
                    if (!on) { for (int x = 0; x <= 2; x++) Tile(x, 0, new Color(1f, 0.6f, 0.2f, 0.45f)); Ring(-1, 0, UiTex.Yellow); }
                    Pointer(cx + T, cy + 4, on && after < 0.3f ? 2 : 0);
                    break;
                case "wheel":
                {
                    float z = 1f + 0.45f * Mathf.Sin(t / Loop * Mathf.PI * 2f);
                    Ground(0, 0, z); Man(-1, 0, Blue, 1, z); Man(1, 0, Red, 1, z);
                    WheelMouse(Mathf.Cos(t / Loop * Mathf.PI * 2f) >= 0f ? 1f : -1f);
                    break;
                }
                case "drag":
                {
                    Ground(); Man(-1, 0, Blue); Man(0, 0, Blue); Man(1, 0, Blue);
                    var a = new Vector2(cx - 1.8f * T, cy - 40); var b = Vector2.Lerp(a, new Vector2(cx + 1.7f * T, cy + 36), k);
                    if (on && k < 1f) { var r = Rect.MinMaxRect(a.x, a.y, b.x, b.y); UiTex.Fill(r, new Color(0.5f, 1f, 0.6f, 0.15f)); UiTex.Frame(r, Green, 2f); }
                    if (k >= 1f) for (int x = -1; x <= 1; x++) Ring(x, 0, UiTex.Yellow);
                    Pointer(b.x, b.y, on && k < 1f ? 1 : 0);
                    break;
                }
                default: Ground(); Man(0, 0, Blue); break;
            }
        }

        static void KeyPressAt(string key, float x, bool down)
        {
            var r = new Rect(x, h - 32f, style.CalcSize(new GUIContent(key)).x + 18f, 24f);
            UiTex.Bevel(r, down ? UiTex.Amber : UiTex.Chip, down ? UiTex.Yellow : UiTex.Muted, down);
            LocGUI.Label(r, new GUIContent(key), style);
        }

        /// <summary>앞으로 나갔다 돌아오는 움직임 (0 → 0.8 → 0).</summary>
        static float Bump(float t) => t <= 0f || t >= 0.5f ? 0f : Mathf.Sin(t / 0.5f * Mathf.PI) * 0.8f;

        static void Pan(float dx, float dy, float k)
        {
            float ox = dx * k * T * 1.2f, oy = dy * k * T * 0.9f;
            Ground(ox, oy, 1f, 5, 3);
            Man(0, 0, Blue, 1, 1, ox, oy); Man(3, -1, Red, 1, 1, ox, oy); Man(-3, 1, Red, 1, 1, ox, oy);
        }

        static void Turn(float deg)
        {
            float a = (deg + 45f) * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
            Vector2 P(float x, float y) => new Vector2(cx + (x * c - y * s) * 27f, cy + (x * s + y * c) * 17f);
            for (int y = -2; y <= 2; y++) for (int x = -2; x <= 2; x++) { var p = P(x, y); Box(p.x, p.y, 20, 13, (x + y & 1) == 0 ? Floor : Floor * 0.8f + new Color(0, 0, 0, 0.2f)); }
            for (int x = -2; x <= 2; x++) { var p = P(x, -2.8f); Box(p.x, p.y - 7, 20, 20, UiTex.Outline); }   // 벽: 도는 방향이 보이게
            var m = P(1, 1); Man((m.x - cx) / T, (m.y - cy - 8) / T, Blue);
            var f = P(-1, 0); Man((f.x - cx) / T, (f.y - cy - 8) / T, Red);
        }

        static void Strike(float k, float after, int kind)
        {
            Ground();
            var aim = new Color(1f, 0.35f, 0.2f, 0.5f);
            if (after > 0f && after < 1.3f)
            {
                Tile(1, 0, Fade(aim, k));
                if (kind >= 2) Tile(2, 0, Fade(aim, k));
                if (kind >= 3) { Tile(1, -1, Fade(aim, k)); Tile(1, 1, Fade(aim, k)); }
                if (kind >= 4) { Tile(2, -1, Fade(aim, k)); Tile(2, 1, Fade(aim, k)); }
            }
            float b = Bump(after - 0.8f);
            Man(-0.5f + b, 0, Blue); Man(1, 0, Red); if (kind >= 2) Man(2, 0, Red);
            if (after > 0.95f && after < 1.2f)
                for (int i = 0; i < 6; i++) Box(cx + T + 14 - i * 5, cy - 16 + i * 6, 7, 5, Color.white);
            Pop(1, 0, kind == 1 ? "<b>-3</b>" : "<b>-5</b>", UiTex.Crimson, after - 1f);
            if (kind >= 2) Pop(2, 0, "<b>-5</b>", UiTex.Crimson, after - 1.1f);
            for (int i = 1; i <= 4; i++) Box(20 + i * 18, h - 18, 14, 14, i == kind && after > 0f ? UiTex.Yellow : UiTex.Line);
        }

        static void Bar(float tx, float v)
        {
            Box(cx + tx * T, cy - 24, 40, 7, Dark);
            UiTex.Fill(new Rect(cx + tx * T - 19, cy - 26, 38 * v, 5), Green);
        }

        static void Gem(float x, float y) { Box(x, y, 8, 14, new Color(0.7f, 0.45f, 1f)); Box(x, y, 14, 8, new Color(0.7f, 0.45f, 1f)); Box(x - 1, y - 2, 4, 4, Color.white); }

        static void Arrow(float x, float y, Color c) { for (int i = 0; i < 6; i++) Box(x + i * 2, y, 2, 14 - i * 2.4f, c); }

        static void Disk(bool save, float k, float after)
        {
            Box(cx, cy + 10, 52, 52, new Color(0.3f, 0.42f, 0.62f)); Box(cx, cy - 6, 30, 16, UiTex.TextCol); Box(cx + 8, cy - 6, 6, 12, Dark); Box(cx, cy + 24, 36, 18, Dark);
            if (after <= 0f) return;
            float y = save ? Mathf.Lerp(cy - 60, cy - 28, k) : Mathf.Lerp(cy - 28, cy - 60, k);
            for (int i = 0; i < 6; i++) Box(cx, y + (save ? i : -i) * 3f, 24 - i * 4, 3, UiTex.Yellow);
            Box(cx, y + (save ? -9 : 9), 8, 14, UiTex.Yellow);
            Pop(2.4f, 0.8f, save ? "저장 완료" : "불러오기", Green, after - 0.5f);
        }
    }
}
