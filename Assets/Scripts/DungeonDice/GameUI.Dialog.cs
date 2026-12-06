using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// NPC 대화창 (연애 시뮬레이션식).
    /// - 아래쪽에 넓은 대사 상자, 왼쪽에 아군(말을 건 유닛), 오른쪽에 NPC의 초상화.
    /// - 말하는 쪽: 밝게, 위로 살짝 떠오름 / 듣는 쪽: 회색, 아래로 살짝 가라앉음.
    /// - 대사는 타자기처럼 한 글자씩. 클릭/Space로 넘기고, 마지막 줄 뒤에 선택지가 나온다.
    /// - 초상화는 게임 속 모델을 촛불 조명으로 찍은 그림에 나무+금박 액자를 씌운 중세풍.
    /// </summary>
    public partial class GameUI
    {
        GUIStyle dlgText, dlgName, dlgChoice;
        float dlgLeftLift, dlgRightLift, dlgLeftLit = 1f, dlgRightLit = 1f;
        Unit dlgFor;

        static readonly Color WoodDark = new Color(0.16f, 0.1f, 0.055f);
        static readonly Color WoodMid = new Color(0.3f, 0.19f, 0.1f);
        static readonly Color GoldLeaf = new Color(0.82f, 0.64f, 0.3f);
        static readonly Color Parchment = new Color(0.93f, 0.87f, 0.74f);

        void InitDialogStyles()
        {
            if (dlgText != null) return;
            dlgText = new GUIStyle(label) { fontSize = 19, wordWrap = true, richText = true };
            dlgText.normal.textColor = Parchment;
            dlgName = new GUIStyle(labelC) { fontSize = 17, fontStyle = FontStyle.Bold };
            dlgChoice = new GUIStyle(label) { fontSize = 15, alignment = TextAnchor.MiddleLeft, richText = true };
        }

        void DrawNpcDialog()
        {
            var n = GM.ActiveNpc;
            var talker = GM.NpcTalker;
            if (n == null) return;
            InitDialogStyles();
            var e = Event.current;
            var line = GM.CurrentLine;
            bool playerSpeaks = line != null && line.Player;
            bool choosing = GM.DialogChoosing;

            // 새 대화면 초상화 위치 초기화
            if (dlgFor != n) { dlgFor = n; dlgLeftLift = dlgRightLift = 0f; dlgLeftLit = dlgRightLit = 1f; }

            // 배경: 화면을 살짝 어둡게 + 아래쪽은 더 어둡게
            Fill(new Rect(0, 38, vw, vh - 38), new Color(0f, 0f, 0f, 0.3f));
            for (int i = 0; i < 12; i++)
            {
                float t = i / 12f;
                Fill(new Rect(0, vh * (0.45f + 0.55f * t), vw, vh * 0.55f / 12f + 1f), new Color(0.02f, 0.01f, 0.0f, 0.06f + 0.05f * i));
            }
            Block(new Rect(0, 38, vw, vh - 38));

            // 대사 상자
            float bw = Mathf.Min(vw - 100f, 1150f);
            float bh = 176f;
            float bx = (vw - bw) / 2f, by = vh - bh - 26f;
            var box = new Rect(bx, by, bw, bh);

            // 초상화
            float ph = Mathf.Min(440f, vh * 0.5f);
            float pw = ph * CardPortraits.PortraitW / CardPortraits.PortraitH;
            if (e.type == EventType.Repaint)
            {
                float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
                float k = 1f - Mathf.Exp(-dt * 12f);
                // 말하는 쪽은 위로 떠오르고 밝게, 듣는 쪽은 아래로 가라앉고 회색
                dlgLeftLift = Mathf.Lerp(dlgLeftLift, playerSpeaks ? -18f : 16f, k);
                dlgRightLift = Mathf.Lerp(dlgRightLift, !playerSpeaks ? -18f : 16f, k);
                dlgLeftLit = Mathf.Lerp(dlgLeftLit, playerSpeaks ? 1f : 0f, k);
                dlgRightLit = Mathf.Lerp(dlgRightLit, !playerSpeaks ? 1f : 0f, k);
            }
            var leftR = new Rect(bx + 18f, by + 40f - ph + dlgLeftLift, pw, ph);
            var rightR = new Rect(bx + bw - pw - 18f, by + 40f - ph + dlgRightLift, pw, ph);
            // 듣는 쪽을 먼저 (말하는 쪽이 위에 겹치게)
            if (playerSpeaks)
            {
                DrawPortrait(rightR, n, false, dlgRightLit);
                DrawPortrait(leftR, talker, true, dlgLeftLit);
            }
            else
            {
                DrawPortrait(leftR, talker, true, dlgLeftLit);
                DrawPortrait(rightR, n, false, dlgRightLit);
            }

            // 상자: 어두운 양피지 + 금박 테두리
            Fill(new Rect(box.x - 6, box.y - 6, box.width + 12, box.height + 12), new Color(0, 0, 0, 0.55f));
            Fill(box, new Color(0.085f, 0.065f, 0.05f, 0.95f));
            Fill(new Rect(box.x, box.y, box.width, 4), WoodMid);
            Frame(box, GoldLeaf, 2f);
            Frame(new Rect(box.x + 5, box.y + 5, box.width - 10, box.height - 10), new Color(0.45f, 0.33f, 0.16f, 0.8f), 1f);
            foreach (var cp in new[] { new Vector2(box.x, box.y), new Vector2(box.xMax, box.y), new Vector2(box.x, box.yMax), new Vector2(box.xMax, box.yMax) })
                Fill(new Rect(cp.x - 5, cp.y - 5, 10, 10), GoldLeaf);

            // 이름표 (말하는 쪽)
            if (line != null)
            {
                var who = line.Player ? talker : n;
                string name = who != null ? who.Def.Name : "";
                float nw = Mathf.Max(150f, dlgName.CalcSize(new GUIContent(name)).x + 44f);
                var nr = line.Player ? new Rect(bx + 34f, by - 22f, nw, 36f) : new Rect(bx + bw - nw - 34f, by - 22f, nw, 36f);
                Fill(nr, line.Player ? new Color(0.13f, 0.18f, 0.34f) : new Color(0.36f, 0.12f, 0.09f));
                Frame(nr, GoldLeaf, 2f);
                Fill(new Rect(nr.x + 4, nr.yMax - 6, nr.width - 8, 2), new Color(GoldLeaf.r, GoldLeaf.g, GoldLeaf.b, 0.5f));
                Shadow(nr, name, dlgName, line.Player ? new Color(0.8f, 0.88f, 1f) : new Color(1f, 0.86f, 0.7f));
            }

            // 대사 (타자기)
            var textR = new Rect(bx + 36f, by + 26f, bw - 72f, bh - 52f);
            if (line != null)
            {
                int shown = Mathf.FloorToInt((Time.unscaledTime - GM.DialogLineAt) * GameManager.DialogCharsPerSec);
                string txt = GameManager.TypeOut(line.Text, Mathf.Max(0, shown));
                bool narration = line.Text.StartsWith("(");
                var c = narration ? new Color(0.7f, 0.66f, 0.6f) : Parchment;
                var old = dlgText.normal.textColor;
                dlgText.normal.textColor = c;
                dlgText.fontStyle = narration ? FontStyle.Italic : FontStyle.Normal;
                GUI.Label(textR, narration ? txt : $"“{txt}{(GM.LineShown ? "”" : "")}", dlgText);
                dlgText.normal.textColor = old;
                dlgText.fontStyle = FontStyle.Normal;
            }

            // 자원 (오른쪽 위) · 안내 (왼쪽 아래)
            string res = $"<color=#ffd34d>골드 {GM.Gold}</color>" + (GM.GemsOn ? $"   <color=#d9b3ff>다운잼 {GM.Gems}</color>" : "");
            GUI.Label(new Rect(bx + bw - 260f, by + bh - 26f, 240f, 20f), res, smallR);
            GUI.Label(new Rect(bx + 20f, by + bh - 26f, 420f, 20f),
                choosing ? "<color=#9a8a70>번호 키 / 클릭: 선택 · Esc / 우클릭: 닫기</color>" : "<color=#9a8a70>클릭 / Space: 다음 · Esc / 우클릭: 닫기</color>", tiny);

            if (!choosing)
            {
                // 넘기기 표시 (깜빡임)
                if (GM.LineShown && Mathf.Repeat(Time.unscaledTime, 0.9f) < 0.6f)
                    Shadow(new Rect(bx + bw - 60f, by + bh - 52f, 30f, 24f), "▼", labelC, Gold);
                // 건너뛰기
                var skip = new Rect(bx + bw - 106f, by + 10f, 92f, 22f);
                if (Button(skip, GM.DialogEnding ? "닫기 ✕" : "건너뛰기 ▶▶", new Color(0.2f, 0.15f, 0.1f), true, tinyC)) { GM.SkipDialog(); return; }
                // 상자 클릭 = 다음
                if (GUI.Button(box, GUIContent.none, GUIStyle.none)) { GM.AdvanceDialog(); return; }
                if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Space || e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
                {
                    GM.AdvanceDialog();
                    e.Use();
                }
                return;
            }

            // 선택지: 두 초상화 사이, 대사 상자 바로 위
            var opts = GM.NpcOptions();
            float cw = Mathf.Clamp(bw - pw * 2f + 40f, 360f, 620f);
            float rowH = 38f;
            float cy = by - 34f - opts.Count * (rowH + 6f);
            float cx = (vw - cw) / 2f;
            for (int i = 0; i < opts.Count; i++)
            {
                var o = opts[i];
                var rr = new Rect(cx, cy + i * (rowH + 6f), cw, rowH);
                bool hover = rr.Contains(e.mousePosition) && o.Enabled;
                var bg = !o.Enabled ? new Color(0.1f, 0.09f, 0.09f, 0.85f)
                    : o.Id == "leave" ? new Color(0.16f, 0.15f, 0.17f, 0.94f)
                    : o.Id == "fight" ? new Color(0.36f, 0.11f, 0.09f, 0.94f) : new Color(0.13f, 0.1f, 0.07f, 0.94f);
                if (hover) bg = Color.Lerp(bg, new Color(0.45f, 0.33f, 0.14f, 0.96f), 0.6f);
                Fill(rr, bg);
                Frame(rr, hover ? Gold : new Color(GoldLeaf.r, GoldLeaf.g, GoldLeaf.b, o.Enabled ? 0.7f : 0.25f), hover ? 2f : 1f);
                Fill(new Rect(rr.x + 8, rr.center.y - 9, 18, 18), o.Enabled ? GoldLeaf : new Color(0.3f, 0.3f, 0.3f));
                Shadow(new Rect(rr.x + 8, rr.center.y - 10, 18, 20), (i + 1).ToString(), tinyC, new Color(0.15f, 0.08f, 0.02f));
                var oc = dlgChoice.normal.textColor;
                dlgChoice.normal.textColor = o.Enabled ? Parchment : new Color(0.5f, 0.48f, 0.45f);
                GUI.Label(new Rect(rr.x + 36, rr.y, rr.width - 44, rr.height), o.Label, dlgChoice);
                dlgChoice.normal.textColor = oc;
                if (GUI.Button(rr, GUIContent.none, GUIStyle.none) && o.Enabled) { GM.ChooseNpcOption(o.Id); return; }
            }
            if (e.type == EventType.KeyDown && e.keyCode >= KeyCode.Alpha1 && e.keyCode <= KeyCode.Alpha9)
            {
                int k = e.keyCode - KeyCode.Alpha1;
                if (k < opts.Count && opts[k].Enabled) { GM.ChooseNpcOption(opts[k].Id); e.Use(); }
            }
        }

        /// <summary>나무 + 금박 액자 속 초상화. lit = 0(회색, 듣는 쪽) ~ 1(밝게, 말하는 쪽).</summary>
        void DrawPortrait(Rect r, Unit u, bool mirror, float lit)
        {
            if (u == null) return;
            float shade = Mathf.Lerp(0.42f, 1f, lit);
            var oldCol = GUI.color;
            // 그림자
            Fill(new Rect(r.x + 8, r.y + 10, r.width, r.height), new Color(0, 0, 0, 0.45f));
            // 액자: 나무 → 금박 → 안쪽 어두운 선
            var outer = new Rect(r.x - 10, r.y - 10, r.width + 20, r.height + 20);
            Fill(outer, new Color(WoodDark.r * shade, WoodDark.g * shade, WoodDark.b * shade, 1f));
            Fill(new Rect(outer.x + 3, outer.y + 3, outer.width - 6, 3), new Color(WoodMid.r * shade, WoodMid.g * shade, WoodMid.b * shade));
            Frame(new Rect(r.x - 4, r.y - 4, r.width + 8, r.height + 8), new Color(GoldLeaf.r * shade, GoldLeaf.g * shade, GoldLeaf.b * shade), 2f);

            var tex = CardPortraits.Portrait(u);
            if (tex != null)
            {
                // 회색 처리: 듣는 쪽은 채도를 빼고 어둡게
                float g = shade;
                GUI.color = Color.Lerp(new Color(0.5f, 0.5f, 0.54f, 1f), Color.white, lit) * new Color(g, g, g, 1f);
                if (mirror) GUI.DrawTextureWithTexCoords(r, tex, new Rect(1f, 0f, -1f, 1f));
                else GUI.DrawTexture(r, tex, ScaleMode.StretchToFill, false);
                GUI.color = oldCol;
                if (lit < 0.99f) Fill(r, new Color(0.25f, 0.25f, 0.28f, 0.45f * (1f - lit)));   // 회색 막
            }
            else
            {
                Fill(r, new Color(0.12f * shade, 0.1f * shade, 0.09f * shade));
                Shadow(r, "…", labelC, new Color(0.6f, 0.55f, 0.45f));
            }
            // 모서리 장식 (금박 네모)
            float cs = 12f;
            var gc = new Color(GoldLeaf.r * shade, GoldLeaf.g * shade, GoldLeaf.b * shade);
            Fill(new Rect(outer.x - 2, outer.y - 2, cs, cs), gc);
            Fill(new Rect(outer.xMax - cs + 2, outer.y - 2, cs, cs), gc);
            Fill(new Rect(outer.x - 2, outer.yMax - cs + 2, cs, cs), gc);
            Fill(new Rect(outer.xMax - cs + 2, outer.yMax - cs + 2, cs, cs), gc);
            // 등급 보석 (아군 등급 유닛)
            if (u.Grade > 0)
            {
                var gcol = Grades.Color(u.Grade) * shade;
                gcol.a = 1f;
                UiTex.Tex(new Rect(r.center.x - 9, outer.y - 9, 18, 18), UiTex.Circle, gcol);
            }
        }
    }
}
