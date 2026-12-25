using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// NPC 대화창 (연애 시뮬레이션식).
    /// - 아래쪽에 넓은 대사 상자, 왼쪽에 아군(말을 건 유닛), 오른쪽에 NPC의 초상화.
    /// - 말하는 쪽: 밝게, 위로 살짝 떠오름 / 듣는 쪽: 회색, 아래로 살짝 가라앉음.
    /// - 대사는 타자기처럼 한 글자씩. 클릭/Space로 넘기고, 마지막 줄 뒤에 선택지가 나온다.
    /// - 초상화: Stitch로 그린 픽셀 초상화(Resources/Art/Portraits), 없으면 게임 모델을 찍은 그림.
    /// </summary>
    public partial class GameUI
    {
        GUIStyle dlgText, dlgName, dlgChoice;
        float dlgLeftLift, dlgRightLift, dlgLeftLit = 1f, dlgRightLit = 1f;
        Unit dlgFor;

        static readonly Color Parchment = new Color(0.93f, 0.87f, 0.74f);

        void InitDialogStyles()
        {
            if (dlgText != null) return;
            dlgText = new GUIStyle(label) { fontSize = 24, wordWrap = true, richText = true, alignment = TextAnchor.UpperCenter };
            dlgText.normal.textColor = UiTex.TextHi;
            dlgName = UiTex.Carved(new GUIStyle(labelC) { fontSize = 27 });
            dlgChoice = new GUIStyle(label) { fontSize = 18, alignment = TextAnchor.MiddleCenter, richText = true };
        }

        GUIStyle dlgRowL, dlgRowR;
        int dlgSel;
        Vector2 dlgLastMouse;

        /// <summary>다크 소울 3식 대화: 화면은 그대로 두고, 아래에 자막 / 오른쪽에 메뉴 목록 + 왼쪽에 설명 칸.</summary>
        void DrawNpcDialog()
        {
            var n = GM.WorldSystem.ActiveNpc;
            var talker = GM.WorldSystem.NpcTalker;
            if (n == null) return;
            InitDialogStyles();
            if (dlgRowL == null)
            {
                dlgRowL = new GUIStyle(label) { fontSize = 18, alignment = TextAnchor.MiddleLeft, richText = true, clipping = TextClipping.Clip };
                dlgRowR = new GUIStyle(dlgRowL) { alignment = TextAnchor.MiddleRight };
            }
            var e = Event.current;
            var line = GM.DialogSystem.CurrentLine;
            bool choosing = GM.DialogSystem.DialogChoosing;

            // 화면은 가리지 않고 클릭만 막는다. 아래쪽에만 어두운 띠 (자막이 읽히게)
            var scr = new Rect(0, 38, vw, vh - 38);
            Block(scr);
            float bandH = 190f;
            var ink = new Color(0.02f, 0.016f, 0.014f, 0.72f);
            Fill(new Rect(0, vh - bandH, vw, bandH), ink);
            UiSkin.FadeV(new Rect(0, vh - bandH - 130f, vw, 130f), ink);

            float bw = Mathf.Min(vw - 120f, 860f), bx = (vw - bw) / 2f;
            float by = vh - 150f;
            if (line != null)
            {
                string name = (line.Player ? talker : n)?.Def.Name ?? "";
                Shadow(new Rect(bx, by - 52f, bw, 38f), name, dlgName, UiTex.Yellow);
                float lw = Mathf.Min(420f, bw * 0.5f);
                UiSkin.Rule(vw / 2f - lw / 2f, by - 11f, lw, new Color(0.72f, 0.58f, 0.34f, 0.8f), true);
                int shown = Mathf.FloorToInt((Time.unscaledTime - GM.DialogSystem.DialogLineAt) * DialogSystem.DialogCharsPerSec);
                string txt = DialogSystem.TypeOut(Loc.Josa(line.Text), Mathf.Max(0, shown));
                bool narration = line.Text.StartsWith("(");
                dlgText.fontStyle = narration ? FontStyle.Italic : FontStyle.Normal;
                dlgText.fontSize = 22;
                LocGUI.Label(new Rect(bx, by, bw, 100f), txt, dlgText);
                dlgText.fontStyle = FontStyle.Normal;
            }

            // 소지금 (다크 소울의 '소울' 자리)
            LocGUI.Label(new Rect(20f, vh - 30f, 360f, 20f), $"<color=#ffb855>골드 {GM.Gold}</color>" + (GM.TacticsSystem.GemsOn ? $"   <color=#d9b3ff>다운잼 {GM.TacticsSystem.Gems}</color>" : ""), small);
            LocGUI.Label(new Rect(vw - 460f, vh - 30f, 440f, 20f),
                choosing ? "<color=#857a6f>↑↓ / 마우스: 선택 · Enter / 클릭: 결정 · Esc: 닫기</color>" : "<color=#857a6f>Space / 클릭: 계속 · Esc: 닫기</color>", smallR);

            if (!choosing)
            {
                if (GM.DialogSystem.LineShown && Mathf.Repeat(Time.unscaledTime, 0.9f) < 0.6f)
                    LocGUI.Label(new Rect(bx, vh - 40f, bw, 20f), "<color=#a8a29e>▼</color>", smallC);
                var skip = new Rect(vw - 164f, 50f, 140f, 36f);
                if (SpecButton(skip, GM.DialogSystem.DialogEnding ? "닫기 ✕" : "건너뛰기 ▶▶", false)) { GM.DialogSystem.SkipDialog(); return; }
                if (LocGUI.Button(scr, GUIContent.none, GUIStyle.none)) { GM.DialogSystem.AdvanceDialog(); return; }
                if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Space || e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
                {
                    GM.DialogSystem.AdvanceDialog();
                    e.Use();
                }
                return;
            }

            // 선택지: 오른쪽 메뉴 목록. 고른 줄은 밝은 띠 + ▶, 값은 오른쪽 정렬
            var opts = GM.WorldSystem.NpcOptions();
            int nOpt = opts.Count;
            if (nOpt == 0) return;
            const float rowH = 42f;
            float pw = Mathf.Min(560f, vw * 0.5f), ph = nOpt * rowH + 36f;
            var panel = new Rect(vw - pw - 40f, Mathf.Max(60f, (vh - bandH - ph) / 2f), pw, ph);
            UiTex.PanelFace(panel);

            dlgSel = Mathf.Clamp(dlgSel, 0, nOpt - 1);
            bool moved = e.mousePosition != dlgLastMouse;
            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.UpArrow || e.keyCode == KeyCode.DownArrow))
            {
                int d = e.keyCode == KeyCode.UpArrow ? -1 : 1;
                for (int k = 1; k <= nOpt; k++) { int j = (dlgSel + d * k + nOpt * k) % nOpt; if (opts[j].Enabled) { dlgSel = j; break; } }
                e.Use();
            }
            for (int i = 0; i < nOpt; i++)
            {
                var o = opts[i];
                var rr = new Rect(panel.x + 16f, panel.y + 18f + i * rowH, panel.width - 32f, rowH - 4f);
                if (moved && rr.Contains(e.mousePosition) && o.Enabled) dlgSel = i;
                bool sel = dlgSel == i;
                if (sel) UiTex.ButtonFace(rr, true, false);
                string left = o.Label, right = null;
                int cut = left.IndexOf(" — ");
                if (cut > 0) { right = left.Substring(cut + 3); left = left.Substring(0, cut); }
                var col = !o.Enabled ? UiTex.Line : sel ? UiSkin.OnAmber : UiTex.TextCol;
                dlgRowL.normal.textColor = dlgRowR.normal.textColor = col;
                // 오른쪽 값 칸은 글자 길이만큼 (최대 절반 남짓)
                float rw = right != null ? Mathf.Clamp(dlgRowR.CalcSize(new GUIContent(Loc.T(right))).x + 4f, 60f, rr.width * 0.58f) : 0f;
                LocGUI.Fit(new Rect(rr.x + 16f, rr.y, rr.width - 36f - rw, rr.height), Loc.T(left), dlgRowL, 10);
                if (right != null) LocGUI.Fit(new Rect(rr.xMax - 16f - rw, rr.y, rw, rr.height), right, dlgRowR, 10);
                if (LocGUI.Button(rr, GUIContent.none, GUIStyle.none) && o.Enabled) { GM.WorldSystem.ChooseNpcOption(o.Id); return; }
            }
            dlgLastMouse = e.mousePosition;

            // 설명 칸 (고른 항목): 목록 왼쪽
            var cur = opts[dlgSel];
            if (!string.IsNullOrEmpty(cur.Desc))
            {
                var dp = new Rect(panel.x - 340f, panel.y, 326f, 176f);
                UiTex.PanelFace(dp);
                int c2 = cur.Label.IndexOf(" — ");
                LocGUI.Label(new Rect(dp.x + 22f, dp.y + 14f, dp.width - 44f, 30f), c2 > 0 ? cur.Label.Substring(0, c2) : cur.Label, dlgRowL);
                LocGUI.Label(new Rect(dp.x + 22f, dp.y + 50f, dp.width - 44f, dp.height - 64f), "<color=#b8b2a8>" + cur.Desc + "</color>", dlgText2());
            }

            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.keyCode == KeyCode.Space) && cur.Enabled)
            { GM.WorldSystem.ChooseNpcOption(cur.Id); e.Use(); return; }
            if (e.type == EventType.KeyDown && e.keyCode >= KeyCode.Alpha1 && e.keyCode <= KeyCode.Alpha9)
            {
                int k = e.keyCode - KeyCode.Alpha1;
                if (k < nOpt && opts[k].Enabled) { GM.WorldSystem.ChooseNpcOption(opts[k].Id); e.Use(); }
            }
        }

        GUIStyle dlgDescStyle;
        GUIStyle dlgText2() => dlgDescStyle ??= new GUIStyle(dlgText) { fontSize = 16, alignment = TextAnchor.UpperLeft };

        // ── 초상화 ────────────────────────────────────────
        // 그린 초상화(Resources/Art/Portraits/<유닛 id>)가 있으면 그것을, 없으면 게임 모델을 찍은 그림을 쓴다.
        // 그린 초상화는 아군이 오른쪽, NPC가 왼쪽을 보도록 그려져 있다.
        static readonly System.Collections.Generic.Dictionary<string, Texture2D> paintedPortraits = new System.Collections.Generic.Dictionary<string, Texture2D>();

        static Texture2D PaintedPortrait(Unit u)
        {
            if (u == null) return null;
            if (!paintedPortraits.TryGetValue(u.Def.Id, out var t))
                paintedPortraits[u.Def.Id] = t = Resources.Load<Texture2D>("Art/Portraits/" + u.Def.Id);
            return t;
        }

        static float PortraitWidth(Unit u, float h)
        {
            var t = PaintedPortrait(u);
            return t != null ? h * t.width / t.height : h * CardPortraits.PortraitW / CardPortraits.PortraitH;
        }

        /// <summary>시안의 초상화 칸: 2px 테두리(말하는 쪽 호박색). lit = 0(어둡게, 듣는 쪽) ~ 1(밝게).
        /// npcSide = 오른쪽 칸: 모델 그림은 왼쪽을 보게 뒤집는다.</summary>
        void DrawPortrait(Rect r, Unit u, bool npcSide, float lit)
        {
            if (u == null) return;
            var oldCol = GUI.color;
            Fill(r, Color.Lerp(UiTex.Line, UiTex.Amber, lit));
            var inner = new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4);
            Fill(inner, new Color32(0x20, 0x19, 0x12, 0xff));
            var painted = PaintedPortrait(u);
            var tex = painted != null ? painted : CardPortraits.Portrait(u);
            if (tex != null)
            {
                float g = Mathf.Lerp(0.55f, 1f, lit);
                GUI.color = Color.Lerp(new Color(0.6f, 0.6f, 0.62f, 0.8f), Color.white, lit) * new Color(g, g, g, 1f);
                bool flip = painted == null && !npcSide;   // 모델 그림은 기본이 왼쪽을 봄 → 아군 칸에서 뒤집기
                if (flip) GUI.DrawTextureWithTexCoords(inner, tex, new Rect(1f, 0f, -1f, 1f));
                else GUI.DrawTexture(inner, tex, ScaleMode.ScaleAndCrop, false);
                GUI.color = oldCol;
            }
            else Shadow(inner, "…", labelC, UiTex.Muted);
            Frame(inner, new Color(1f, 1f, 1f, 0.1f * lit), 1f);
            // 등급 보석 (아군 등급 유닛)
            if (u.Grade > 0)
            {
                var gcol = Grades.Color(u.Grade);
                Fill(new Rect(r.center.x - 6, r.y - 6, 12, 12), UiTex.Ink);
                Fill(new Rect(r.center.x - 4, r.y - 4, 8, 8), gcol);
            }
        }
    }
}
