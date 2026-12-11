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

            // 배경: 화면 전체를 어둡게 (시안: 검정 65%)
            Fill(new Rect(0, 38, vw, vh - 38), new Color(0f, 0f, 0f, 0.65f));
            Block(new Rect(0, 38, vw, vh - 38));

            var opts = choosing ? GM.NpcOptions() : null;
            int nOpt = opts != null ? opts.Count : 0;
            const float rowH = 40f, rowGap = 8f;

            // 대사 상자: 아래쪽 넓은 판. 선택지는 상자 안 오른쪽 열
            float bw = Mathf.Min(vw - 100f, 1100f);
            float bh = Mathf.Max(200f, 56f + nOpt * (rowH + rowGap) + 34f);
            float bx = (vw - bw) / 2f, by = vh - bh - 26f;
            var box = new Rect(bx, by, bw, bh);

            // 초상화: 상자 위쪽 모서리에 걸쳐 양옆. 말하는 쪽 = 호박색 테두리 · 밝게, 듣는 쪽 = 회색 테두리 · 어둡게
            float ph = Mathf.Min(220f, vh * 0.27f);
            if (e.type == EventType.Repaint)
            {
                float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
                float k = 1f - Mathf.Exp(-dt * 12f);
                dlgLeftLift = Mathf.Lerp(dlgLeftLift, playerSpeaks ? -6f : 0f, k);
                dlgRightLift = Mathf.Lerp(dlgRightLift, !playerSpeaks ? -6f : 0f, k);
                dlgLeftLit = Mathf.Lerp(dlgLeftLit, playerSpeaks ? 1f : 0f, k);
                dlgRightLit = Mathf.Lerp(dlgRightLit, !playerSpeaks ? 1f : 0f, k);
            }
            float lpw = PortraitWidth(talker, ph), rpw = PortraitWidth(n, ph);
            var leftR = new Rect(bx + 18f, by + 2f - ph + dlgLeftLift, lpw, ph);
            var rightR = new Rect(bx + bw - rpw - 18f, by + 2f - ph + dlgRightLift, rpw, ph);
            DrawPortrait(leftR, talker, false, dlgLeftLit);
            DrawPortrait(rightR, n, true, dlgRightLit);

            // 상자: 짙은 바탕 + 2px 테두리 + 안쪽 1px 밝은 줄
            UiTex.SpecPanel(box, UiTex.Line, new Color(0.125f, 0.098f, 0.07f, 0.95f));

            // 이름표: 말하는 쪽 초상화 옆, 상자 위 모서리에 걸침
            if (line != null)
            {
                var who = line.Player ? talker : n;
                string name = who != null ? who.Def.Name : "";
                float nw = dlgName.CalcSize(new GUIContent(name)).x + 36f;
                var nr = line.Player ? new Rect(leftR.xMax + 34f, by - 18f, nw, 34f) : new Rect(rightR.x - 34f - nw, by - 18f, nw, 34f);
                Fill(nr, UiTex.Amber);
                Fill(new Rect(nr.x + 2, nr.y + 2, nr.width - 4, nr.height - 4), new Color32(0x20, 0x19, 0x12, 0xff));
                var on = dlgName.normal.textColor;
                dlgName.normal.textColor = UiTex.Amber;
                GUI.Label(nr, name, dlgName);
                dlgName.normal.textColor = on;
            }

            // 대사 (타자기) + 깜빡이는 호박색 커서
            float textW = choosing ? bw * 0.56f : bw - 72f;
            var textR = new Rect(bx + 30f, by + 28f, textW, bh - 64f);
            if (line != null)
            {
                int shown = Mathf.FloorToInt((Time.unscaledTime - GM.DialogLineAt) * GameManager.DialogCharsPerSec);
                string txt = GameManager.TypeOut(line.Text, Mathf.Max(0, shown));
                bool narration = line.Text.StartsWith("(");
                var c = narration ? new Color(0.7f, 0.66f, 0.6f) : UiTex.TextCol;
                var old = dlgText.normal.textColor;
                dlgText.normal.textColor = c;
                dlgText.fontStyle = narration ? FontStyle.Italic : FontStyle.Normal;
                string body = narration ? txt : $"“{txt}{(GM.LineShown ? "”" : "")}";
                bool blink = Mathf.Repeat(Time.unscaledTime, 1f) < 0.5f;
                GUI.Label(textR, body + (blink ? " <color=#d9852a>■</color>" : ""), dlgText);
                dlgText.normal.textColor = old;
                dlgText.fontStyle = FontStyle.Normal;
            }

            // 자원 · 안내 (아래 줄)
            string res = $"<color=#ffd34d>골드 {GM.Gold}</color>" + (GM.GemsOn ? $"   <color=#d9b3ff>다운잼 {GM.Gems}</color>" : "");
            GUI.Label(new Rect(bx + 20f, by + bh - 28f, 240f, 20f), res, small);
            GUI.Label(new Rect(bx + 260f, by + bh - 27f, 420f, 20f),
                choosing ? "<color=#8a8294>번호 키 / 클릭: 선택 · Esc / 우클릭: 닫기</color>" : "<color=#8a8294>Esc / 우클릭: 닫기</color>", tiny);

            if (!choosing)
            {
                // 계속 안내 (깜빡임)
                if (GM.LineShown && Mathf.Repeat(Time.unscaledTime, 0.9f) < 0.6f)
                    GUI.Label(new Rect(bx, by + bh - 28f, bw - 20f, 20f), "<color=#a8a29e>▼ 계속 (Space)</color>", smallR);
                // 건너뛰기
                var skip = new Rect(bx + bw - 112f, by + 12f, 98f, 24f);
                if (SpecButton(skip, GM.DialogEnding ? "닫기 ✕" : "건너뛰기 ▶▶", false)) { GM.SkipDialog(); return; }
                // 상자 클릭 = 다음
                if (GUI.Button(box, GUIContent.none, GUIStyle.none)) { GM.AdvanceDialog(); return; }
                if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Space || e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
                {
                    GM.AdvanceDialog();
                    e.Use();
                }
                return;
            }

            // 선택지: 상자 안 오른쪽 열. 마우스를 올린 것 = 호박색 테두리 · 반투명 호박 바탕 · ▶
            float cw = bw * 0.38f;
            float cx = bx + bw - cw - 26f, cy = by + 26f;
            for (int i = 0; i < nOpt; i++)
            {
                var o = opts[i];
                var rr = new Rect(cx, cy + i * (rowH + rowGap), cw, rowH);
                bool hover = rr.Contains(e.mousePosition) && o.Enabled;
                Fill(rr, hover ? UiTex.Amber : o.Id == "fight" && o.Enabled ? UiTex.Crimson : UiTex.Line);
                Fill(new Rect(rr.x + 2, rr.y + 2, rr.width - 4, rr.height - 4), hover ? new Color(0.36f, 0.22f, 0.08f, 0.95f) : new Color(0f, 0f, 0f, 0.5f));
                var oc = dlgChoice.normal.textColor;
                dlgChoice.normal.textColor = !o.Enabled ? UiTex.Muted : hover ? UiTex.Amber : new Color(0.84f, 0.83f, 0.82f);
                GUI.Label(new Rect(rr.x + 14, rr.y, rr.width - 44, rr.height), $"<size=11><color=#8a8294>{i + 1}</color></size>  {(hover ? $"<b>{o.Label}</b>" : o.Label)}", dlgChoice);
                dlgChoice.normal.textColor = oc;
                if (hover) GUI.Label(new Rect(rr.xMax - 30, rr.y, 20, rr.height), "<color=#d9852a>▶</color>", smallC);
                if (GUI.Button(rr, GUIContent.none, GUIStyle.none) && o.Enabled) { GM.ChooseNpcOption(o.Id); return; }
            }
            if (e.type == EventType.KeyDown && e.keyCode >= KeyCode.Alpha1 && e.keyCode <= KeyCode.Alpha9)
            {
                int k = e.keyCode - KeyCode.Alpha1;
                if (k < nOpt && opts[k].Enabled) { GM.ChooseNpcOption(opts[k].Id); e.Use(); }
            }
        }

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
