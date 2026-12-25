using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 사건 알림. 보스 · 웜 = 화면을 가로지르는 큰 띠, 웨이브 · 상인 · 도적단 = 그림 카드, 나머지 = 위쪽 작은 줄.
    /// 알림은 눌리지 않고 게임을 막지도 않는다.
    /// </summary>
    public partial class GameUI
    {
        const float AlertTime = 3.5f, BossTime = 3.2f;
        GUIStyle evTitle, evTitleC, evText, evTextC, evNote;

        void InitAlertStyles()
        {
            evTitle = UiTex.Carved(new GUIStyle(label) { fontSize = 64, alignment = TextAnchor.LowerLeft });
            evTitleC = new GUIStyle(evTitle) { alignment = TextAnchor.LowerCenter };
            evText = new GUIStyle(label) { fontSize = 19, wordWrap = true, alignment = TextAnchor.UpperLeft };
            evTextC = new GUIStyle(evText) { alignment = TextAnchor.UpperCenter };
            evNote = UiTex.Carved(new GUIStyle(label) { fontSize = 23, alignment = TextAnchor.MiddleLeft });
        }

        /// <summary>제목에서 옛 기호(⚠ !! ☾ ☀)를 뗀다. 번역을 먼저 하고 뗀다.</summary>
        static string Bare(string s) => (Loc.T(s) ?? "").Trim('⚠', '!', '☾', '☀', ' ') + (s != null && s.EndsWith("!") && !s.EndsWith("!!") ? "!" : "");

        void DrawAlerts()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (evTitle == null) InitAlertStyles();
            var w = GM.WorldSystem;
            float t = Time.time - w.AlertTime, b = Time.time - GM.BossSystem.BossAlertTime;
            var old = GUI.color;
            bool boss = b >= 0f && b <= BossTime && !string.IsNullOrEmpty(GM.BossSystem.BossAlertTitle);
            if (t >= 0f && t <= AlertTime && !string.IsNullOrEmpty(w.AlertTitle))
            {
                float a = t < 0.2f ? t / 0.2f : t > AlertTime - 0.6f ? (AlertTime - t) / 0.6f : 1f;
                GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
                string s = w.AlertTitle;
                if (s == "거대 웜") { if (!boss) WormBand(w.AlertText, t); }
                else if (s.Contains("몬스터 웨이브") || s.Contains("웨이브") && s.Contains("출현")) EventCard("ev_wave", 0, s, w.AlertText, UiSkin.AmberHi, t);
                else if (s == "떠돌이 상인 등장") EventCard("ev_merchant", 1, s, w.AlertText, UiSkin.Yellow, t);
                else if (s.Contains("도적단 습격")) EventCard("ev_bandit", -1, s, w.AlertText, UiSkin.Crimson, t);
                else Notice(s, w.AlertText, t);
            }
            if (boss)
            {
                float a = b < 0.18f ? b / 0.18f : b > BossTime - 0.6f ? (BossTime - b) / 0.6f : 1f;
                GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
                string s = GM.BossSystem.BossAlertTitle;
                bool worm = s.StartsWith("거대 웜");
                Band(worm ? "ev_worm" : "ev_" + GM.BossSystem.BossId, worm, s, GM.BossSystem.BossAlert, UiSkin.Crimson, b);
            }
            GUI.color = old;
        }

        /// <summary>큰 띠. textLeft = 글은 왼쪽 (그림의 주인공이 오른쪽). 글이 시작하는 자리를 돌려준다.</summary>
        Rect Band(string art, bool textLeft, string title, string text, Color col, float t)
        {
            float open = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / 0.25f), 3f);
            const float H = 465f;
            float mid = 208f + H / 2f, h = H * Mathf.Lerp(0.2f, 1f, open);
            Fill(new Rect(0, 0, vw, vh), new Color(0.015f, 0.012f, 0.012f, 0.62f));
            var r = new Rect(0, mid - h / 2f, vw, h);
            Fill(r, new Color(0.02f, 0.016f, 0.015f, 1f));
            var tex = UiSkin.Tex(art);
            // 그림은 픽셀 크기 그대로, 주인공 쪽 끝에 맞춘다. 화면이 더 넓으면 채워서
            if (tex != null) UiSkin.Cover(r, tex, textLeft ? 1f : 0f, 0.5f);
            var side = new Rect(textLeft ? 0 : vw * 0.42f, r.y, vw * 0.58f, h);
            UiSkin.FadeH(side, new Color(0.02f, 0.012f, 0.01f, 0.95f), !textLeft);
            UiSkin.FadeH(side, new Color(0.02f, 0.012f, 0.01f, 0.8f), !textLeft);
            UiSkin.FadeV(new Rect(0, r.yMax - 110, vw, 110), new Color(0, 0, 0, 0.75f));
            UiSkin.FadeV(new Rect(0, r.y, vw, 70), new Color(0, 0, 0, 0.6f), true);
            if (!UiSkin.Draw(new Rect(-34, r.y, vw + 68, h), UiSkin.Plate.Band)) { Fill(new Rect(0, r.y, vw, 3), UiTex.Line); Fill(new Rect(0, r.yMax - 3, vw, 3), UiTex.Line); }
            float x = textLeft ? Mathf.Max(60f, vw * 0.078f) : vw * 0.54f, w = Mathf.Min(620f, vw - x - 40f);
            float slide = (1f - open) * (textLeft ? -60f : 60f);
            var tr = new Rect(x + slide, 208f + 108f, w, 92f);
            Title(tr, title, evTitle, textLeft ? 62 : 58, col);
            UiSkin.Rule(tr.x, tr.yMax + 12, Mathf.Min(533f, w), col, false, 1.7f);
            var br = new Rect(tr.x, tr.yMax + 28, w, 110);
            Shadow(br, text, evText, new Color32(0xe6, 0xd8, 0xba, 0xff));
            return br;
        }

        void WormBand(string text, float t)
        {
            // 첫 줄 = 몇 턴 뒤 어디, 나머지 = 무슨 일이
            int left = GM.WormSystem.WormTurnsLeft;
            var r = Band("ev_worm", true, "거대 웜", text, new Color32(0xdc, 0x82, 0x46, 0xff), t);
            if (left <= 0) return;
            var c = new Vector2(r.x + 42, 208f + 370f);
            UiSkin.Icon(c, "big_badge");
            Shadow(new Rect(c.x - 40, c.y - 24, 80, 46), $"{left}", nameC, UiTex.TextHi);
            Shadow(new Rect(c.x + 60, c.y - 15, 420, 30), "턴 뒤", evNote, UiTex.TextHi);
        }

        /// <summary>그림 카드. side: 0 = 글이 아래 가운데, 1 = 글이 오른쪽, -1 = 글이 왼쪽.</summary>
        void EventCard(string art, int side, string title, string text, Color col, float t)
        {
            float k = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / 0.28f), 3f);
            float w = Mathf.Min(985f, vw - 80f);
            var r = new Rect((vw - w) / 2f, 100f - 26f * (1f - k), w, 287f);
            UiSkin.Glow(new Rect(r.x - 160, r.y - 100, r.width + 320, r.height + 240), new Color(0, 0, 0, 0.75f));
            var a = new Rect(r.x + 5, r.y + 5, r.width - 10, r.height - 10);
            Fill(a, new Color(0.03f, 0.024f, 0.02f, 1f));
            UiSkin.Cover(a, UiSkin.Tex(art), side == 1 ? 0f : side == -1 ? 1f : 0.5f);
            UiSkin.FadeV(new Rect(a.x, a.yMax - 170, a.width, 170), new Color(0.025f, 0.012f, 0.008f, 0.95f));
            if (side != 0)
            {
                var s = new Rect(side > 0 ? a.x + a.width * 0.34f : a.x, a.y, a.width * 0.66f, a.height);
                UiSkin.FadeH(s, new Color(0.027f, 0.02f, 0.016f, 0.98f), side > 0);
                UiSkin.FadeH(s, new Color(0.027f, 0.02f, 0.016f, 0.85f), side > 0);
            }
            else UiSkin.FadeV(new Rect(a.x, a.yMax - 120, a.width, 120), new Color(0.025f, 0.012f, 0.008f, 0.8f));

            if (side == 0) UiSkin.Glow(new Rect(r.center.x - 340, r.y + 118, 680, 130), new Color(0.025f, 0.012f, 0.008f, 0.85f));   // 밝은 그림 위에서도 제목이 읽히게
            CardRim(r);
            if (side == 0)
            {
                Title(new Rect(r.x + 30, r.y + 150, r.width - 60, 66), title, evTitleC, 45, col);
                Shadow(new Rect(r.x + 40, r.y + 226, r.width - 80, 54), text, evTextC, new Color32(0xe6, 0xd8, 0xba, 0xff));
                return;
            }
            float tw = Mathf.Min(460f, r.width * 0.5f - 40f), x = side > 0 ? r.xMax - tw - 40f : r.x + 48f;
            Title(new Rect(x, r.y + 28, tw, 66), title, evTitle, 46, col);
            UiSkin.Rule(x, r.y + 102, tw * 0.85f, col, false, 1.7f);
            Shadow(new Rect(x, r.y + 116, tw, 150), text, evText, new Color32(0xe0, 0xd2, 0xb4, 0xff));
        }

        /// <summary>그림 카드의 쇠테: 가운데가 빈 테두리만.</summary>
        void CardRim(Rect r)
        {
            if (UiSkin.Draw(r, UiSkin.Plate.Map)) return;
            Frame(r, UiTex.Line, 3f);
        }

        void Title(Rect r, string s, GUIStyle st, int size, Color c)
        {
            string x = Bare(s);
            int old = st.fontSize;
            st.fontSize = size;
            var g = new GUIContent(x);
            while (st.fontSize > 20 && st.CalcSize(g).x > r.width) st.fontSize -= 2;
            Shadow(new Rect(r.x, r.y + 2, r.width, r.height), x, st, new Color(0, 0, 0, 0.9f));
            Shadow(r, x, st, c);
            st.fontSize = old;
        }

        /// <summary>작은 알림의 그림과 색.</summary>
        static (string icon, Color col) NoticeLook(string s)
        {
            if (s.Contains("밤이")) return ("a_moon", new Color32(0x9d, 0xb4, 0xc4, 0xff));
            if (s.Contains("날이 밝")) return ("g_sun_l", UiSkin.Yellow);
            if (s.Contains("보스") || s.Contains("추적자")) return ("i_skull", UiSkin.Crimson);
            if (s.Contains("패배") || s.Contains("쓰러졌")) return ("i_skull", UiSkin.Crimson);
            if (s.Contains("흔들") || s.Contains("1분") || s.Contains("무너")) return ("i_firebomb", UiSkin.AmberHi);
            if (s.Contains("구출") || s.Contains("유물")) return ("i_charm", UiSkin.Yellow);
            if (s.Contains("격퇴")) return ("a_sword_on", new Color32(0xb4, 0xbd, 0x6c, 0xff));
            if (s.Contains("난이도") || s.Contains("목표")) return ("a_star_on", UiSkin.Yellow);
            if (s.Contains("마지막")) return ("i_shrine", UiSkin.AmberHi);
            return ("a_flag", UiSkin.TextHi);
        }

        void Notice(string title, string text, float t)
        {
            float k = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / 0.22f), 3f);
            var (icon, col) = NoticeLook(title);
            float w = Mathf.Min(560f, vw - 60f), tw = w - 104f;
            float th = Mathf.Max(22f, bodyWrap.CalcHeight(new GUIContent(Loc.T(text)), tw));
            var r = new Rect((vw - w) / 2f, 104f - 18f * (1f - k), w, th + 58f);
            UiSkin.Glow(new Rect(r.x - 90, r.y - 50, r.width + 180, r.height + 100), new Color(0, 0, 0, 0.6f));
            if (!UiSkin.Draw(r, UiSkin.Plate.PanelS)) { Fill(r, UiTex.Ink); Frame(r, UiTex.Line); }
            Fill(new Rect(r.x + 6, r.y + 12, 3.4f, r.height - 24), col);
            UiSkin.Icon(new Vector2(r.x + 47, r.center.y), icon);
            Title(new Rect(r.x + 86, r.y + 11, tw, 32), title, evNote, 24, col);
            Shadow(new Rect(r.x + 86, r.y + 44, tw, th + 4), text, bodyWrap, UiTex.TextCol);
        }
    }
}
