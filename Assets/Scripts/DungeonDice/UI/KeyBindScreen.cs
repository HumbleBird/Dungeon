using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DungeonDice
{
    /// <summary>
    /// 설정 → 조작키: 키보드 · 마우스 그림에 키마다 하는 일을 적어 보여 주고, 눌러서 바꾼다.
    /// 키나 목록에 마우스를 올리면 왼쪽 아래에 설명과 움직이는 시범(KeyDemo)이 나온다.
    /// 타이틀 · 캠프 · 던전 메뉴가 같이 쓴다. 여는 쪽은 Update에서 Tick, OnGUI에서 Draw를 부른다.
    /// </summary>
    public class KeyBindScreen
    {
        const float W = 1240f, H = 812f;
        const float U = 52f, Gap = 4f;                 // 키 한 칸
        const float KbX = 24f, KbY = 96f, NavX = KbX + 15f * U + 12f;

        struct Cap { public Rect R; public int Code; public KeyInfo Fixed; public string Text; }

        static readonly List<Cap> caps = BuildCaps();
        static readonly KeyCat[] Columns = { KeyCat.Camera, KeyCat.Unit, KeyCat.Stance, KeyCat.System };

        KeyInfo selected, hover, nextHover;
        KeyInfo capturing;
        int capturedFrame = -1;
        KeyInfo demoOf;
        float demoAt;
        bool resetAsk;
        string status;
        Color statusCol;

        GUIStyle text, textC, textR, wrapped, capName, capAct, head;
        int styleLang = -1;

        public void Open()
        {
            selected = KeyBinds.Info(KeyAct.Roll);
            hover = nextHover = capturing = demoOf = null;
            resetAsk = false;
            status = null;
        }

        static Color CatColor(KeyCat c) => c switch
        {
            KeyCat.Camera => new Color32(0x5f, 0xa8, 0xe8, 0xff),
            KeyCat.Unit => new Color32(0xe8, 0x92, 0x3a, 0xff),
            KeyCat.Stance => new Color32(0x6f, 0xc0, 0x78, 0xff),
            KeyCat.System => new Color32(0xb4, 0x8a, 0xe8, 0xff),
            _ => new Color32(0x8a, 0x82, 0x94, 0xff),
        };

        static string CatName(KeyCat c) => c switch
        {
            KeyCat.Camera => "카메라 조작", KeyCat.Unit => "유닛 행동", KeyCat.Stance => "태세와 특수 행동", KeyCat.System => "편의 기능", _ => "고정 (바꿀 수 없음)",
        };

        // ── 키보드 배열 ───────────────────────────────────
        static List<Cap> BuildCaps()
        {
            var list = new List<Cap>();
            float x = KbX, y = KbY;
            void Add(Key k, float w = 1f, KeyInfo info = null, string label = null)
            {
                list.Add(new Cap { R = new Rect(x, y, w * U - Gap, U - Gap), Code = (int)k, Fixed = info, Text = label ?? KeyBinds.Label((int)k) });
                x += w * U;
            }
            void Many(params Key[] ks) { foreach (var k in ks) Add(k); }
            void Row(int r) { x = KbX; y = KbY + 10f + r * U; }

            Add(Key.Escape, 1f, KeyBinds.Esc, "Esc"); x += U;
            Add(Key.F1, 1f, null, "F1"); Many(Key.F2, Key.F3, Key.F4); x += U / 2f;
            Many(Key.F5, Key.F6, Key.F7, Key.F8); x += U / 2f;
            Many(Key.F9, Key.F10, Key.F11, Key.F12);

            Row(1);
            Add(Key.Backquote);
            for (int n = 1; n <= 9; n++) Add(Key.Digit1 + (n - 1), 1f, KeyBinds.Cards, n.ToString());
            Add(Key.Digit0, 1f, KeyBinds.Digit0, "0");
            Many(Key.Minus, Key.Equals); Add(Key.Backspace, 2f);
            Row(2);
            Add(Key.Tab, 1.5f); Many(Key.Q, Key.W, Key.E, Key.R, Key.T, Key.Y, Key.U, Key.I, Key.O, Key.P, Key.LeftBracket, Key.RightBracket); Add(Key.Backslash, 1.5f);
            Row(3);
            Add(Key.CapsLock, 1.75f); Many(Key.A, Key.S, Key.D, Key.F, Key.G, Key.H, Key.J, Key.K, Key.L, Key.Semicolon, Key.Quote); Add(Key.Enter, 2.25f);
            Row(4);
            Add(Key.LeftShift, 2.25f, KeyBinds.Shift, "Shift"); Many(Key.Z, Key.X, Key.C, Key.V, Key.B, Key.N, Key.M, Key.Comma, Key.Period, Key.Slash); Add(Key.RightShift, 2.75f, KeyBinds.Shift, "Shift");
            Row(5);
            Add(Key.LeftCtrl, 1.25f, KeyBinds.Ctrl, "Ctrl"); Add(Key.LeftMeta, 1.25f, null, ""); Add(Key.LeftAlt, 1.25f, KeyBinds.Alt, "Alt");
            Add(Key.Space, 6.25f);
            Add(Key.RightAlt, 1.25f, KeyBinds.Alt, "Alt"); Add(Key.RightMeta, 1.25f, null, ""); Add(Key.ContextMenu, 1.25f, null, ""); Add(Key.RightCtrl, 1.25f, KeyBinds.Ctrl, "Ctrl");

            Row(1); x = NavX; Many(Key.Insert, Key.Home, Key.PageUp);
            Row(2); x = NavX; Many(Key.Delete, Key.End, Key.PageDown);
            Row(4); x = NavX + U; Add(Key.UpArrow, 1f, KeyBinds.Arrows, "↑");
            Row(5); x = NavX; Add(Key.LeftArrow, 1f, KeyBinds.Arrows, "←"); Add(Key.DownArrow, 1f, KeyBinds.Arrows, "↓"); Add(Key.RightArrow, 1f, KeyBinds.Arrows, "→");
            return list;
        }

        void InitStyles()
        {
            styleLang = Loc.Lang;
            text = new GUIStyle(GUI.skin.label) { font = UiTex.KoreanFont, fontSize = 13, richText = true, wordWrap = false, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, 0, 0) };
            text.normal.textColor = UiTex.TextCol;
            textC = new GUIStyle(text) { alignment = TextAnchor.MiddleCenter };
            textR = new GUIStyle(text) { alignment = TextAnchor.MiddleRight };
            wrapped = new GUIStyle(text) { wordWrap = true, alignment = TextAnchor.UpperLeft };
            capName = new GUIStyle(text) { fontSize = 13, alignment = TextAnchor.UpperLeft };
            capAct = new GUIStyle(text) { fontSize = 11, wordWrap = true, alignment = TextAnchor.LowerCenter };
            head = new GUIStyle(text) { fontSize = 20 };
        }

        // ── 입력 (Update) ─────────────────────────────────
        /// <summary>열려 있는 동안 매 프레임. 이 화면을 닫아야 하면 true.</summary>
        public bool Tick()
        {
            int c = KeyBinds.AnyPressed();
            if (c == 0) return false;
            if (c == (int)Key.Escape)
            {
                if (capturing == null) return true;
                StopCapture();
                return false;
            }
            if (capturing != null) Take(c);
            else
            {
                // 고르는 중이 아닐 때 누른 키: 그 키가 하는 일을 보여 준다
                var info = InfoOf(c);
                if (info != null) { selected = info; hover = nextHover = null; }
            }
            return false;
        }

        static KeyInfo InfoOf(int c)
        {
            foreach (var k in caps) if (k.Code == c && k.Fixed != null) return k.Fixed;
            return KeyBinds.OnCode(c);
        }

        void StartCapture(KeyInfo i)
        {
            selected = capturing = i;
            capturedFrame = Time.frameCount;
            resetAsk = false;
            AudioManager.Sfx(Sounds.Click, 0.5f);
        }

        void StopCapture() { capturing = null; status = null; }

        void Take(int c)
        {
            if (!KeyBinds.Allowed(c)) { Say("이 키는 쓸 수 없습니다. 다른 키를 눌러 주세요.", UiTex.Crimson); return; }
            var i = capturing;
            capturing = null;
            var other = KeyBinds.Assign(i.Act.Value, c);
            AudioManager.Sfx(Sounds.Click);
            if (other != null) Say($"서로 바꿨습니다: {i.Name} = {KeyBinds.Label(c)}, {other.Name} = {KeyBinds.Label(other.Act.Value)}", UiTex.Yellow);
            else Say($"바꿨습니다: {i.Name} = {KeyBinds.Label(c)}", UiTex.Yellow);
        }

        void Say(string s, Color c) { status = s; statusCol = c; }

        // ── 그리기 (OnGUI) ────────────────────────────────
        /// <summary>가상 화면(vw x vh) 가운데에 그린다. "뒤로"를 누르면 true.</summary>
        public bool Draw(float vw, float vh)
        {
            if (styleLang != Loc.Lang || text == null) InitStyles();
            if (selected == null) Open();
            UiTex.Fill(new Rect(0, 0, vw, vh), new Color(0, 0, 0, 0.72f));

            var oldMatrix = GUI.matrix;
            float s = Mathf.Min(1f, (vw - 16f) / W, (vh - 16f) / H);   // 좁은 화면에서는 통째로 줄인다
            GUI.matrix = oldMatrix * Matrix4x4.TRS(new Vector3((vw - W * s) / 2f, (vh - H * s) / 2f, 0f), Quaternion.identity, new Vector3(s, s, 1f));
            bool back = DrawBody();
            GUI.matrix = oldMatrix;
            return back;
        }

        bool DrawBody()
        {
            var e = Event.current;
            nextHover = null;
            var r = new Rect(0, 0, W, H);
            UiTex.SpecPanel(r, UiTex.Line, new Color32(0x1c, 0x18, 0x16, 0xff));
            LocGUI.Label(new Rect(24, 12, 400, 32), "<b>조작키 설정</b>", head);
            LocGUI.Label(new Rect(W - 524, 12, 500, 32), "<color=#8a8294>색이 있는 키를 누르면 바꿀 수 있습니다</color>", textR);
            UiTex.Fill(new Rect(2, 52, W - 4, 2), UiTex.Line);

            // 색 설명
            float x = KbX;
            foreach (KeyCat c in new[] { KeyCat.Camera, KeyCat.Unit, KeyCat.Stance, KeyCat.System, KeyCat.Fixed })
            {
                UiTex.Fill(new Rect(x, 69, 12, 12), CatColor(c));
                string n = Loc.T(CatName(c));
                LocGUI.Label(new Rect(x + 18, 64, 200, 22), new GUIContent(n), text);
                x += 18 + text.CalcSize(new GUIContent(n)).x + 26;
            }

            foreach (var k in caps) DrawCap(k);
            DrawMouse(new Rect(990, KbY, 226, 318));
            DrawDetail(new Rect(24, 430, 330, 326));
            for (int i = 0; i < Columns.Length; i++) DrawColumn(new Rect(370 + i * 213, 430, 207, 326), Columns[i]);
            bool back = DrawFooter();

            if (e.type == EventType.Repaint) hover = nextHover;
            // 빈 곳을 누르면 바꾸기 취소
            if (capturing != null && e.type == EventType.MouseDown && e.button <= 1 && Time.frameCount != capturedFrame) { StopCapture(); e.Use(); }
            return back;
        }

        KeyInfo Focus => capturing ?? hover ?? selected;

        void DrawCap(Cap k)
        {
            var e = Event.current;
            var info = k.Fixed ?? KeyBinds.OnCode(k.Code);
            bool allowed = KeyBinds.Allowed(k.Code);
            bool over = k.R.Contains(e.mousePosition);
            if (over && info != null) nextHover = info;
            bool lit = info != null && Focus == info;
            bool target = capturing != null && allowed;   // 바꾸는 중: 누를 수 있는 키

            var col = info != null ? CatColor(info.Cat) : UiTex.Line;
            var face = info == null ? new Color(0.1f, 0.09f, 0.1f) : info.Cat == KeyCat.Fixed ? Color.Lerp(UiTex.Chip, col, 0.12f) : Color.Lerp(UiTex.Chip, col, lit ? 0.55f : 0.3f);
            var edge = capturing != null && info == capturing ? Color.Lerp(col, UiTex.Yellow, Pulse()) : over && (target || info != null) ? UiTex.Yellow : lit ? UiTex.Yellow : info != null ? col : target ? UiTex.Muted : UiTex.Divider;
            bool down = over && Mouse.current != null && Mouse.current.leftButton.isPressed;
            UiTex.Bevel(k.R, face, edge, down);

            LocGUI.Label(new Rect(k.R.x + 6, k.R.y + 4, k.R.width - 8, 18), new GUIContent(k.Text), Tint(capName, info != null ? UiTex.TextHi : UiTex.Muted));
            if (info != null) FitLabel(new Rect(k.R.x + 3, k.R.y + 20, k.R.width - 6, k.R.height - 24), info.Short, capAct, info.Cat == KeyCat.Fixed ? UiTex.TextCol : UiTex.TextHi);

            if (!allowed && info == null) return;
            if (!LocGUI.Button(k.R, GUIContent.none, GUIStyle.none) || e.button != 0) return;
            if (capturing != null) Take(k.Code);
            else if (info != null && info.Act.HasValue) StartCapture(info);
            else if (info != null) { selected = info; AudioManager.Sfx(Sounds.Click, 0.4f); }
        }

        static float Pulse() => 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 8f);

        static GUIStyle Tint(GUIStyle s, Color c) { s.normal.textColor = c; return s; }

        /// <summary>칸에 맞게 글자를 줄여 그린다 (번역하면 길어지는 언어가 있다).</summary>
        static void FitLabel(Rect r, string s, GUIStyle st, Color c)
        {
            var g = new GUIContent(Loc.T(s));
            int size = st.fontSize;
            while (st.fontSize > 7)
            {
                bool fits = st.CalcHeight(g, r.width) <= r.height + 1f;
                if (fits) foreach (var w in g.text.Split(' ')) if (st.CalcSize(new GUIContent(w)).x > r.width) { fits = false; break; }
                if (fits) break;
                st.fontSize--;
            }
            LocGUI.Label(r, g, Tint(st, c));
            st.fontSize = size;
        }

        // ── 마우스 그림 ───────────────────────────────────
        void DrawMouse(Rect r)
        {
            UiTex.SpecPanel(r, UiTex.Divider, new Color32(0x16, 0x13, 0x11, 0xff));
            float cx = r.x + 88f, top = r.y + 14f;
            // 몸통
            var body = new Rect(cx - 48, top, 96, 146);
            UiTex.Notch(body, UiTex.Chip, UiTex.Line);
            Part(new Rect(body.x + 3, body.y + 3, 38, 58), KeyBinds.Left, 0);
            Part(new Rect(body.xMax - 41, body.y + 3, 38, 58), KeyBinds.Right, 0);
            Part(new Rect(cx - 6, body.y + 10, 12, 40), KeyBinds.OnCode(KeyBinds.MouseBase + 3) ?? KeyBinds.Wheel, KeyBinds.MouseBase + 3);
            Part(new Rect(body.x - 7, body.y + 88, 10, 24), KeyBinds.OnCode(KeyBinds.MouseBase + 4), KeyBinds.MouseBase + 4);
            Part(new Rect(body.x - 7, body.y + 62, 10, 24), KeyBinds.OnCode(KeyBinds.MouseBase + 5), KeyBinds.MouseBase + 5);

            // 휠 누르기 · 옆 버튼: 배정할 수 있는 버튼
            for (int b = 3; b <= 5; b++) MouseSlot(new Rect(r.x + 146, top + (b - 3) * 50f, 72, 44), b);

            float y = top + 154f;
            foreach (var i in new[] { KeyBinds.Left, KeyBinds.Right, KeyBinds.Wheel, KeyBinds.Drag })
            {
                var row = new Rect(r.x + 8, y, r.width - 16, 32);
                Row(row, i, i.Name, i.Short);
                y += 36;
            }
        }

        void Part(Rect r, KeyInfo i, int c)
        {
            bool over = r.Contains(Event.current.mousePosition);
            if (over && i != null) nextHover = i;
            bool lit = i != null && Focus == i || (Focus == KeyBinds.Drag && i == KeyBinds.Left) || (Focus == KeyBinds.Wheel && c == KeyBinds.MouseBase + 3);
            var col = i != null ? CatColor(i.Cat) : UiTex.Line;
            UiTex.Bevel(r, lit ? UiTex.Amber : Color.Lerp(UiTex.Chip, col, 0.3f), lit || over ? UiTex.Yellow : UiTex.Line);
        }

        void MouseSlot(Rect r, int b)
        {
            int c = KeyBinds.MouseBase + b;
            var info = KeyBinds.OnCode(c);
            bool over = r.Contains(Event.current.mousePosition);
            if (over && info != null) nextHover = info;
            var col = info != null ? CatColor(info.Cat) : UiTex.Divider;
            UiTex.Bevel(r, info != null ? Color.Lerp(UiTex.Chip, col, Focus == info ? 0.55f : 0.3f) : new Color(0.1f, 0.09f, 0.1f), over ? UiTex.Yellow : info == null && capturing != null ? UiTex.Muted : col);
            LocGUI.Label(new Rect(r.x + 6, r.y + 3, 60, 16), new GUIContent(KeyBinds.Label(c)), Tint(capName, info != null ? UiTex.TextHi : UiTex.Muted));
            FitLabel(new Rect(r.x + 3, r.y + 18, r.width - 6, r.height - 21), info != null ? info.Short : b == 3 ? "휠 누르기" : b == 4 ? "옆 버튼 뒤" : "옆 버튼 앞", capAct, info != null ? UiTex.TextHi : UiTex.Muted);
            if (!LocGUI.Button(r, GUIContent.none, GUIStyle.none) || Event.current.button != 0) return;
            if (capturing != null) Take(c);
            else if (info != null) StartCapture(info);
        }

        // ── 목록 ─────────────────────────────────────────
        void DrawColumn(Rect r, KeyCat cat)
        {
            UiTex.Fill(new Rect(r.x, r.y + 22, r.width, 2), CatColor(cat));
            FitLabel(new Rect(r.x, r.y, r.width, 20), CatName(cat), Bold(textC), CatColor(cat));
            float y = r.y + 30;
            foreach (var i in KeyBinds.All)
            {
                if (i.Cat != cat) continue;
                var row = new Rect(r.x, y, r.width, 29);
                if (Row(row, i, i.Name, KeyBinds.Label(i.Act.Value))) StartCapture(i);
                y += 33;
            }
        }

        GUIStyle bold;
        GUIStyle Bold(GUIStyle s) => bold == null || bold.font != s.font ? bold = new GUIStyle(s) { fontStyle = FontStyle.Bold } : bold;

        /// <summary>목록 한 줄: 이름 + 오른쪽 키. 누르면 true.</summary>
        bool Row(Rect r, KeyInfo i, string name, string key)
        {
            var e = Event.current;
            bool over = r.Contains(e.mousePosition);
            if (over) nextHover = i;
            bool cap = capturing == i, lit = Focus == i;
            UiTex.Fill(r, cap ? Color.Lerp(UiTex.Amber, UiTex.Yellow, Pulse()) : lit ? UiTex.Amber : UiTex.Divider);
            UiTex.Fill(new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4), lit ? new Color32(0x2d, 0x28, 0x36, 0xff) : UiTex.Chip);

            bool fixedKey = !i.Act.HasValue;
            string shown = cap ? "?" : key;
            var kr = new GUIContent(fixedKey ? Loc.T(shown) : shown);
            float kw = Mathf.Max(30f, textC.CalcSize(kr).x + 14f);
            var chip = new Rect(r.xMax - kw - 4, r.y + 4, kw, r.height - 8);
            bool changed = !fixedKey && !KeyBinds.IsDefault(i.Act.Value);
            if (!fixedKey) UiTex.Bevel(chip, Color.Lerp(UiTex.Chip, CatColor(i.Cat), 0.4f), changed ? UiTex.Yellow : CatColor(i.Cat));
            LocGUI.Label(chip, kr, Tint(textC, changed ? UiTex.Yellow : fixedKey ? UiTex.Muted : UiTex.TextHi));
            FitLabel(new Rect(r.x + 8, r.y + 2, r.width - kw - 16, r.height - 4), name, RowStyle, lit ? UiTex.TextHi : UiTex.TextCol);

            if (!LocGUI.Button(r, GUIContent.none, GUIStyle.none) || e.button != 0) return false;
            if (fixedKey) { if (capturing != null) StopCapture(); selected = i; return false; }
            return true;
        }

        GUIStyle rowStyle;
        GUIStyle RowStyle => rowStyle == null || rowStyle.font != text.font ? rowStyle = new GUIStyle(text) { wordWrap = true, fontSize = 12 } : rowStyle;

        // ── 설명 + 시범 ───────────────────────────────────
        void DrawDetail(Rect r)
        {
            var i = Focus;
            if (demoOf != i) { demoOf = i; demoAt = Time.unscaledTime; }
            UiTex.SpecPanel(r, CatColor(i.Cat), new Color32(0x16, 0x13, 0x11, 0xff));
            string key = i.Act.HasValue ? KeyBinds.Label(i.Act.Value) : null;
            KeyDemo.Draw(new Rect(r.x + 10, r.y + 10, r.width - 20, 150), i, key, Time.unscaledTime - demoAt, textC);

            FitLabel(new Rect(r.x + 14, r.y + 168, r.width - 28, 24), i.Name, Bold(text2 ??= new GUIStyle(text)), CatColor(i.Cat));
            LocGUI.Label(new Rect(r.x + 14, r.y + 194, r.width - 28, 78), i.Desc, Tint(wrapped, UiTex.TextCol));

            float by = r.yMax - 46f, bw = r.width - 28f;
            if (!i.Act.HasValue) { LocGUI.Label(new Rect(r.x + 14, by, bw, 34), "<color=#8a8294>바꿀 수 없는 고정 조작입니다</color>", textC); return; }
            var act = i.Act.Value;
            bool def = KeyBinds.IsDefault(act);
            // 마우스를 올린 것이 아니라 고른 것만 버튼으로 바꾼다 (버튼까지 가는 동안 대상이 바뀌지 않게)
            if (capturing != null) { LocGUI.Label(new Rect(r.x + 14, by, bw, 34), "<color=#ffd34d>새 키를 누르세요</color>", textC); return; }
            if (i != selected) { LocGUI.Label(new Rect(r.x + 14, by, bw, 34), "<color=#8a8294>누르면 바꿀 수 있습니다</color>", textC); return; }
            float half = def ? bw : (bw - 8f) / 2f;
            if (Btn(new Rect(r.x + 14, by, half, 34), "키 바꾸기", true)) StartCapture(i);
            if (!def && Btn(new Rect(r.x + 22 + half, by, half, 34), "기본 키로", false)) { capturing = i; Take(i.Default); }
        }

        GUIStyle text2;

        bool DrawFooter()
        {
            float y = H - 46f;
            if (capturing != null)
                LocGUI.Label(new Rect(24, y, W - 420, 34), status != null && statusCol == UiTex.Crimson ? $"<color=#e0503c>{status}</color>"
                    : $"<color=#ffd34d><b>{capturing.Name}</b></color>: 새로 쓸 키나 마우스 옆 버튼을 누르세요. Esc를 누르면 취소합니다.", text);
            else if (resetAsk) LocGUI.Label(new Rect(24, y, W - 420, 34), "<color=#ffd34d>모든 키를 처음 상태로 되돌립니다. 한 번 더 누르세요.</color>", text);
            else LocGUI.Label(new Rect(24, y, W - 420, 34), status ?? "<color=#8a8294>키에 마우스를 올리거나 키보드를 눌러 보면 하는 일이 나옵니다. 이미 쓰는 키를 고르면 두 조작이 서로 바뀝니다.</color>", Tint(text, status != null ? statusCol : UiTex.TextCol));
            text.normal.textColor = UiTex.TextCol;

            if (Btn(new Rect(W - 384, y, 200, 34), resetAsk ? "정말 되돌리기" : "모두 기본 키로", false, !KeyBinds.AllDefault))
            {
                capturing = null;
                if (!resetAsk) resetAsk = true;
                else { KeyBinds.ResetAll(); resetAsk = false; Say("모든 키를 처음 상태로 되돌렸습니다.", UiTex.Yellow); }
            }
            return Btn(new Rect(W - 174, y, 150, 34), "뒤로", true);
        }

        bool Btn(Rect r, string s, bool primary, bool enabled = true)
        {
            bool over = enabled && r.Contains(Event.current.mousePosition);
            UiTex.Fill(r, primary ? UiTex.Yellow : over ? UiTex.Amber : UiTex.Line);
            UiTex.Fill(new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4), primary ? (over ? UiTex.AmberHi : UiTex.Amber) : UiTex.Chip);
            LocGUI.Label(r, s, Tint(textC, !enabled ? UiTex.Muted : primary ? (Color)new Color32(0x16, 0x13, 0x11, 0xff) : UiTex.TextCol));
            bool hit = LocGUI.Button(r, GUIContent.none, GUIStyle.none) && enabled && Event.current.button == 0;
            if (hit) AudioManager.Sfx(Sounds.Click, 0.5f);
            return hit;
        }
    }
}
