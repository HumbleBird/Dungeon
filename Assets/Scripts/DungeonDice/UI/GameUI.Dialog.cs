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
            dlgText.normal.textColor = Color.white;
            dlgName = new GUIStyle(labelC) { fontSize = 17, fontStyle = FontStyle.Bold };
            dlgChoice = new GUIStyle(label) { fontSize = 18, alignment = TextAnchor.MiddleCenter, richText = true };
        }

        void DrawNpcDialog()
        {
            var n = GM.WorldSystem.ActiveNpc;
            var talker = GM.WorldSystem.NpcTalker;
            if (n == null) return;
            InitDialogStyles();
            var e = Event.current;
            var line = GM.DialogSystem.CurrentLine;
            bool choosing = GM.DialogSystem.DialogChoosing;

            // 다키스트 던전식: 검은 화면 + 흰 글씨. 초상화·상자 없이 가운데 정렬 대사만
            var scr = new Rect(0, 38, vw, vh - 38);
            Fill(scr, Color.black);
            Block(scr);

            var opts = choosing ? GM.WorldSystem.NpcOptions() : null;
            int nOpt = opts != null ? opts.Count : 0;
            const float rowH = 34f;
            float bw = Mathf.Min(vw - 120f, 820f), bx = (vw - bw) / 2f;
            float blockH = 120f + nOpt * rowH;
            float by = Mathf.Max(60f, (vh - blockH) / 2f - 20f);

            if (line != null)
            {
                string name = (line.Player ? talker : n)?.Def.Name ?? "";
                LocGUI.Label(new Rect(bx, by - 34f, bw, 24f), $"<color=#8a8294>{name}</color>", smallC);
                int shown = Mathf.FloorToInt((Time.unscaledTime - GM.DialogSystem.DialogLineAt) * DialogSystem.DialogCharsPerSec);
                string txt = DialogSystem.TypeOut(line.Text, Mathf.Max(0, shown));
                bool narration = line.Text.StartsWith("(");
                dlgText.fontStyle = narration ? FontStyle.Italic : FontStyle.Normal;
                LocGUI.Label(new Rect(bx, by, bw, 120f), txt, dlgText);
                dlgText.fontStyle = FontStyle.Normal;
            }

            LocGUI.Label(new Rect(20f, vh - 30f, 360f, 20f), $"<color=#ffd34d>골드 {GM.Gold}</color>" + (GM.TacticsSystem.GemsOn ? $"   <color=#d9b3ff>다운잼 {GM.TacticsSystem.Gems}</color>" : ""), small);
            LocGUI.Label(new Rect(vw - 420f, vh - 30f, 400f, 20f),
                choosing ? "<color=#6a6470>번호 키 / 클릭: 선택 · Esc / 우클릭: 닫기</color>" : "<color=#6a6470>Esc / 우클릭: 닫기</color>", smallR);

            if (!choosing)
            {
                if (GM.DialogSystem.LineShown && Mathf.Repeat(Time.unscaledTime, 0.9f) < 0.6f)
                    LocGUI.Label(new Rect(bx, by + 130f, bw, 20f), "<color=#a8a29e>▼ 계속 (Space)</color>", smallC);
                var skip = new Rect(vw - 130f, 50f, 110f, 26f);
                if (SpecButton(skip, GM.DialogSystem.DialogEnding ? "닫기 ✕" : "건너뛰기 ▶▶", false)) { GM.DialogSystem.SkipDialog(); return; }
                if (LocGUI.Button(scr, GUIContent.none, GUIStyle.none)) { GM.DialogSystem.AdvanceDialog(); return; }
                if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Space || e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
                {
                    GM.DialogSystem.AdvanceDialog();
                    e.Use();
                }
                return;
            }

            // 선택지: 대사 아래 가운데 줄. 마우스를 올린 것만 밝게 + ▶
            float cy = by + 130f;
            for (int i = 0; i < nOpt; i++)
            {
                var o = opts[i];
                var rr = new Rect(bx, cy + i * rowH, bw, rowH);
                bool hover = rr.Contains(e.mousePosition) && o.Enabled;
                var oc = dlgChoice.normal.textColor;
                dlgChoice.normal.textColor = !o.Enabled ? new Color(0.35f, 0.34f, 0.36f) : hover ? Color.white : new Color(0.62f, 0.6f, 0.62f);
                LocGUI.Label(rr, $"{(hover ? "▶ " : "")}{i + 1}. {o.Label}", dlgChoice);
                dlgChoice.normal.textColor = oc;
                if (LocGUI.Button(rr, GUIContent.none, GUIStyle.none) && o.Enabled) { GM.WorldSystem.ChooseNpcOption(o.Id); return; }
            }
            if (e.type == EventType.KeyDown && e.keyCode >= KeyCode.Alpha1 && e.keyCode <= KeyCode.Alpha9)
            {
                int k = e.keyCode - KeyCode.Alpha1;
                if (k < nOpt && opts[k].Enabled) { GM.WorldSystem.ChooseNpcOption(opts[k].Id); e.Use(); }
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
