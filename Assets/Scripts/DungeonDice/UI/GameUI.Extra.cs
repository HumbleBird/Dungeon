using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// HUD 추가 요소: 원형 행동 메뉴, 보스 각성 게이지, 메뉴(설정/오디오/저장/불러오기/업적), NPC 대화창,
    /// 개발자 창, 퀘스트 목록, 업적 알림, 드래그 선택 상자.
    /// </summary>
    public partial class GameUI
    {
        bool menuOpen;
        /// <summary>메뉴(Esc). 열 때마다 첫 화면부터 (설정/오디오 등 하위 화면에 머물러 있지 않게).</summary>
        public bool MenuOpen
        {
            get => menuOpen;
            set { if (value && !menuOpen) menuPage = MenuPage.Main; menuOpen = value; }
        }
        public bool DevOpen;
        /// <summary>메뉴가 열려 있으면 카메라 키(WASD 등)를 막는다.</summary>
        public bool UiBlocksKeys => MenuOpen || TypingText;
        /// <summary>입력칸(개발자 창 수치)에 글자를 치는 중.</summary>
        public bool TypingText => GUIUtility.keyboardControl != 0;

        int confirmPage;
        string radialSig;
        float radialOpenAt;
        string uiTip;   // HUD 요소에 마우스를 올렸을 때의 설명 (툴팁)
        GUIStyle bannerStyle;

        GUIStyle BannerStyle()
        {
            if (bannerStyle == null) bannerStyle = new GUIStyle(label) { wordWrap = true, alignment = TextAnchor.MiddleCenter };
            return bannerStyle;
        }

        /// <summary>유닛 패널에 추가로 붙는 한 줄 (잠금/예약/소환됨/이동 완료).</summary>
        string UnitExtraLine(Unit u)
        {
            if (!u.Controllable) return null;
            var parts = new List<string>();
            if (u.Locked) parts.Add("<color=#c0c8f0>잠김</color>" + (u.LockedStance != Stance.None ? $" ({ActionSystem.StanceName(u.LockedStance)} 유지)" : ""));
            if (u.Order != null)
                parts.Add(u.Order.Kind == OrderKind.Move ? "<color=#c9a0ff>이동 예약됨</color>"
                    : $"<color=#ff9a8a>공격 예약됨 → {(u.Order.Target != null ? u.Order.Target.Def.Name : "?")}</color>");
            if (u.Rolled && u.MoveSpent) parts.Add("<color=#999999>교전함: 이번 턴 이동 불가</color>");
            parts.Add($"<color=#ffd890>함정 해제 {GM.OrderSystem.DisarmChanceOf(u)}%</color>");
            return string.Join(" · ", parts);
        }

        Vector2? ScreenOf(Vector3 world)
        {
            if (GM.Cam == null) return null;
            var sp = GM.Cam.WorldToScreenPoint(world);
            if (sp.z <= 0f) return null;
            return new Vector2(sp.x / scale, (Screen.height - sp.y) / scale);
        }

        // ── 원형 행동 메뉴 (선택 유닛 오른쪽 반원) ─────────
        void DrawRadial()
        {
            rollRect = default;
            var u = GM.Selected;
            if (u == null || u.Dead || !GM.CanControl || GM.WorldSystem.ActiveNpc != null) return;
            var acts = GM.OrderSystem.RadialActions();
            if (acts.Count == 0) return;
            string page = GM.OrderSystem.RadialPage == "combat" ? "전투" : GM.OrderSystem.RadialPage == "attack" ? "전투 ▶ 공격" : GM.OrderSystem.RadialPage == "weapon" ? "전투 ▶ 무기 전환" : GM.OrderSystem.RadialPage == "special" ? "특수" : null;
            var c = ScreenOf(u.transform.position + Vector3.up * (u.VisualHeight * 0.5f));
            if (!c.HasValue) return;
            var center = c.Value;
            const float D = 32f;                       // 버튼 지름
            // 배치: 전투 · 경계 · 특수 등은 오른쪽 위(12시 → 3시, 시계 방향),
            //       잠금 · 넘김 · 취소 · 뒤로는 왼쪽 아래(9시 → 6시, 시계 반대 방향). (화면 좌표: 0 = 오른쪽, -π/2 = 위, π/2 = 아래)
            var angs = new float[acts.Count];
            var order = new float[acts.Count];   // 0..1 등장 순서
            var groupA = new List<int>(); var groupB = new List<int>();
            for (int i = 0; i < acts.Count; i++)
            {
                string id = acts[i].Id;
                if (id == "lock" || id == "skip" || id == "cancel" || id == "back" || id == "backc") groupB.Add(i); else groupA.Add(i);
            }
            // 묶음 가운데 = 1시 30분(오른쪽 위 45°) / 7시 30분(왼쪽 아래 45°). 버튼 간격만큼 양옆으로 펼친다.
            const float CenterA = -Mathf.PI / 4f, CenterB = Mathf.PI * 0.75f;
            int most = Mathf.Max(groupA.Count, groupB.Count);
            float radius = Mathf.Max(78f, most * (D + 6f) / (Mathf.PI * 0.6f));   // 머리 위 체력바 · 이름표와 겹치지 않을 만큼   // 한 묶음이 너무 넓게 벌어지지 않게
            float step = (D + 6f) / radius;
            float startA = CenterA - step * (groupA.Count - 1) / 2f;       // 시계 방향 (각도 증가)
            float startB = CenterB + step * (groupB.Count - 1) / 2f;       // 시계 반대 방향 (각도 감소)
            for (int j = 0; j < groupA.Count; j++) { angs[groupA[j]] = startA + step * j; order[groupA[j]] = (j + 0.5f) / groupA.Count; }
            for (int j = 0; j < groupB.Count; j++) { angs[groupB[j]] = startB - step * j; order[groupB[j]] = (j + 0.5f) / groupB.Count; }
            float spanA = step * Mathf.Max(0, groupA.Count - 1) + 0.3f, spanB = step * Mathf.Max(0, groupB.Count - 1) + 0.3f;
            string tip = null;

            // 메뉴가 새로 열리면 원호를 따라 선이 그어지고, 선이 지나가는 순서대로 버튼이 튀어나온다
            string sig = u.Uid + "/" + u.Def.Id + "/" + GM.OrderSystem.RadialPage + "/" + acts.Count;
            if (sig != radialSig) { radialSig = sig; radialOpenAt = Time.unscaledTime; }
            float since = Time.unscaledTime - radialOpenAt;
            float sweepT = 0.12f + 0.055f * most;
            float head = Mathf.Clamp01(since / sweepT);
            float headEase = 1f - (1f - head) * (1f - head);
            float alpha = head < 1f ? 0.9f : 0.32f;
            if (groupA.Count > 0) DrawArcLine(center, radius, startA - 0.15f, startA - 0.15f + spanA * headEase, alpha);
            if (groupB.Count > 0) DrawArcLine(center, radius, startB + 0.15f - spanB * headEase, startB + 0.15f, alpha);
            // 같은 묶음의 이웃한 원끼리 푸른 선으로 잇는다 (원 가장자리 → 가장자리)
            void Chain(List<int> g)
            {
                for (int j = 0; j + 1 < g.Count; j++)
                {
                    float o1 = order[g[j]], o2 = order[g[j + 1]];
                    float shown = Mathf.Clamp01((since - sweepT * (1f - Mathf.Sqrt(Mathf.Max(0f, 1f - o2)))) / 0.14f);
                    if (shown <= 0f) continue;
                    var p1 = center + new Vector2(Mathf.Cos(angs[g[j]]), Mathf.Sin(angs[g[j]])) * radius;
                    var p2 = center + new Vector2(Mathf.Cos(angs[g[j + 1]]), Mathf.Sin(angs[g[j + 1]])) * radius;
                    var dir = (p2 - p1).normalized;
                    var a0 = p1 + dir * (D * 0.5f); var b0 = p2 - dir * (D * 0.5f);
                    int n = Mathf.Max(2, Mathf.CeilToInt((b0 - a0).magnitude / 2f));
                    for (int s2 = 0; s2 <= n * shown; s2++)
                    {
                        var q = Vector2.Lerp(a0, b0, s2 / (float)n);
                        UiTex.Tex(new Rect(q.x - 2.5f, q.y - 2.5f, 5f, 5f), UiTex.Circle, new Color(0.2f, 0.5f, 1f, 0.35f));
                        UiTex.Tex(new Rect(q.x - 1.2f, q.y - 1.2f, 2.4f, 2.4f), UiTex.Circle, new Color(0.55f, 0.8f, 1f, 0.95f));
                    }
                }
            }
            Chain(groupA); Chain(groupB);
            for (int i = 0; i < acts.Count; i++)
            {
                float ang = angs[i];
                float appearAt = sweepT * (1f - Mathf.Sqrt(Mathf.Max(0f, 1f - order[i])));
                float k = Mathf.Clamp01((since - appearAt) / 0.14f);
                if (k <= 0f) continue;
                float pop = k >= 1f ? 1f : 1f + 2.4f * Mathf.Pow(k - 1f, 3f) + 1.4f * Mathf.Pow(k - 1f, 2f);   // 살짝 튕기며 커짐
                var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                var p = center + dir * radius;
                float d = D * Mathf.Lerp(0.3f, 1f, pop);
                var r = k < 1f ? new Rect(p.x - d / 2f, p.y - d / 2f, d, d) : new Rect(p.x - D / 2f, p.y - D / 2f, D, D);
                var a = acts[i];
                if (a.Id == "roll") rollRect = r;
                if (k < 1f) UiTex.Tex(new Rect(p.x - D * 0.75f, p.y - D * 0.75f, D * 1.5f, D * 1.5f), UiTex.Circle, new Color(0.8f, 0.92f, 1f, 0.35f * (1f - k)));
                bool hover = r.Contains(Event.current.mousePosition);
                // 명세서 01: 팔각 픽셀 버튼. 켜진 행동 = 호박색 바탕 + 노란 테두리, 위쪽 줄은 행동 색
                bool cancel = a.Id == "cancel" || a.Id == "back" || a.Id == "backc";
                var face = a.Active ? UiTex.Amber : hover && a.Enabled ? UiTex.Chip : new Color(0.086f, 0.075f, 0.067f, 0.96f);
                var edge = !a.Enabled ? UiTex.Divider : a.Active ? UiTex.Yellow : hover ? (cancel ? UiTex.Crimson : UiTex.Amber) : UiTex.Line;
                UiTex.Notch(r, face, edge);
                if (!a.Active && a.Enabled && r.width > 12f) Fill(new Rect(r.x + 5, r.y + 3, r.width - 10, 2), a.Color);
                if (a.Active)
                {
                    var oc = tinyC.normal.textColor;
                    tinyC.normal.textColor = UiTex.Ink;
                    LocGUI.Label(r, $"<b>{a.Label}</b>", tinyC);
                    tinyC.normal.textColor = oc;
                }
                else Shadow(r, a.Label, tinyC, a.Enabled ? UiTex.TextCol : UiTex.Muted);
                string akey = KeyBinds.Rename(a.Key);   // 바꾼 조작키로 표시
                if (!string.IsNullOrEmpty(akey))
                {
                    // 원 오른쪽에 단축키 (Q, N, G ...)
                    var kr = new Rect(r.xMax + 3, r.center.y - 8, Mathf.Max(44f, tiny.CalcSize(new GUIContent(akey)).x + 8), 16);   // 공격 ▶ 에서는 기술 이름까지
                    Fill(new Rect(kr.x - 1, kr.y, tiny.CalcSize(new GUIContent(akey)).x + 6, 16), new Color(0, 0, 0, 0.6f));
                    Shadow(new Rect(kr.x + 2, kr.y, kr.width, 16), akey, tiny, a.Enabled ? Gold : new Color(0.6f, 0.6f, 0.6f));
                }
                Block(r);
                if (hover) tip = a.Tip;
                if (LocGUI.Button(r, GUIContent.none, GUIStyle.none) && a.Enabled) GM.OrderSystem.DoRadial(a.Id);
            }
            if (page != null) Shadow(new Rect(center.x - 30, center.y - radius - D * 0.5f - 18, 120, 16), $"<b>{page}</b>", tinyC, Gold);
            if (tip != null)
            {
                var size = small.CalcSize(new GUIContent(tip));
                float w = Mathf.Min(size.x + 16, 380f);
                float h = wrap.CalcHeight(new GUIContent(tip), w - 16) + 8;
                var tr = new Rect(center.x + radius + D * 0.7f + 40f, center.y - h / 2f, w, h);
                if (tr.xMax > vw) tr.x = center.x - radius - w - D;
                UiTex.SpecPanel(tr, UiTex.Line);
                LocGUI.Label(new Rect(tr.x + 8, tr.y + 4, w - 16, h - 8), tip, wrap);
            }
        }

        /// <summary>원호 선 (작은 점을 촘촘히 찍어서 그림).</summary>
        void DrawArcLine(Vector2 center, float radius, float from, float to, float alpha)
        {
            if (to <= from) return;
            int steps = Mathf.Max(2, Mathf.CeilToInt((to - from) * radius / 2.5f));
            for (int i = 0; i <= steps; i++)
            {
                float a = Mathf.Lerp(from, to, i / (float)steps);
                var q = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
                float tail = i / (float)steps;   // 머리 쪽이 더 밝다
                Fill(new Rect(q.x - 1.5f, q.y - 1.5f, 3f, 3f), new Color(UiTex.Amber.r, UiTex.Amber.g, UiTex.Amber.b, alpha * Mathf.Lerp(0.45f, 1f, tail)));
            }
        }

        /// <summary>예약된 행동의 도착지에 작은 표시 (화살표는 바닥 메시로 그려짐).</summary>
        void DrawPathMarkers()
        {
            if (!GM.CanControl) return;
            foreach (var u in GM.Units)
            {
                if (!u.Controllable || u.Dead || u.Order == null) continue;
                if (u.Order.Kind == OrderKind.Attack && (u.Order.Target == null || u.Order.Target.Dead)) continue;
                var at = u.Order.Kind == OrderKind.Move ? GameManager.GridToWorld(u.Order.Dest) : u.Order.Target.transform.position;
                var s = ScreenOf(at + Vector3.up * 0.15f);
                if (!s.HasValue) continue;
                var col = u.Order.Kind == OrderKind.Move ? new Color(0.8f, 0.6f, 1f) : new Color(1f, 0.5f, 0.45f);
                Shadow(new Rect(s.Value.x - 60, s.Value.y - 4, 120, 14), u.Order.Kind == OrderKind.Move ? $"{u.Def.Name} 도착" : $"{u.Def.Name} 공격", tinyC, col);
            }
        }

        // ── 보스 각성 게이지 (처치 + 턴) ──────────────────
        void DrawWakeGauge()
        {
            // 전투 HUD 시안: [해골 · 보스 각성] [게이지] [nn%] 한 줄 패널
            float w = Mathf.Clamp(vw - 900f, 180f, 300f);
            float prog = GM.BossSystem.BossProgress;
            var panel = new Rect((vw - (w + 160f)) / 2f, 42, w + 160f, 26);
            Panel(panel);
            DrawSkull(new Rect(panel.x + 6, panel.y + 4, 18, 18), prog);
            LocGUI.Label(new Rect(panel.x + 28, panel.y + 5, 70, 16), "<b><color=#ffd34d>보스 각성</color></b>", tiny);
            var frame = new Rect(panel.x + 92, panel.y + 6, w, 14);
            Fill(frame, UiTex.Line);
            var r = new Rect(frame.x + 2, frame.y + 2, frame.width - 4, frame.height - 4);
            Fill(r, new Color32(0x10, 0x0d, 0x14, 0xff));
            float kill = Mathf.Clamp01(GM.BossSystem.BossKillPart), turn = Mathf.Clamp01(GM.BossSystem.BossTurnPart);
            float killW = r.width * Mathf.Min(kill, 1f);
            float turnW = r.width * Mathf.Min(turn, 1f - Mathf.Min(kill, 1f));
            Fill(new Rect(r.x, r.y, killW, r.height), UiTex.Crimson);
            Fill(new Rect(r.x + killW, r.y, turnW, r.height), new Color(0.6f, 0.35f, 0.75f));
            for (int i = 1; i < 10; i++) Fill(new Rect(r.x + r.width * i / 10f, r.y, 1, r.height), new Color(0, 0, 0, 0.35f));
            LocGUI.Label(new Rect(frame.xMax + 6, panel.y + 5, 50, 16), $"<b><color=#e0503c>{Mathf.RoundToInt(prog * 100f)}%</color></b>", tiny);
            var sub = new Rect(panel.x - 80, panel.yMax + 3, panel.width + 160, 15);
            Shadow(sub, $"<color=#ff8a6a>처치 {GM.BossSystem.Kills}</color> + <color=#c9a0ff>턴 {GM.Turn}</color> — 가득 차거나 보스룸에 들어가면 {GM.BossSystem.BossName}이(가) 깨어남", tinyC,
                new Color(0.9f, 0.85f, 0.8f));
            if (panel.Contains(Event.current.mousePosition))
                uiTip = $"보스 각성 게이지\n처치: {GM.BossSystem.Kills}/{(GenTuning.BossWakeKills > 0 ? GenTuning.BossWakeKills.ToString() : "-")} (빨강)\n턴: {Mathf.Max(0, GM.Turn - 1)}/{(GenTuning.BossWakeTurn > 0 ? GenTuning.BossWakeTurn.ToString() : "-")} (보라)\n두 몫의 합이 100%가 되면 보스 전투가 시작됩니다.";
        }

        /// <summary>픽셀 해골 (게이지가 찰수록 눈이 빨갛게 빛남).</summary>
        void DrawSkull(Rect r, float glow)
        {
            string[] px =
            {
                "..XXXXX..",
                ".XXXXXXX.",
                "XXXXXXXXX",
                "XX..X..XX",
                "XX..X..XX",
                "XXXXXXXXX",
                ".XXX.XXX.",
                "..XXXXX..",
                "..X.X.X..",
            };
            float s = Mathf.Floor(Mathf.Min(r.width, r.height) / 9f);
            float ox = r.x + (r.width - s * 9) / 2f, oy = r.y + (r.height - s * 9) / 2f;
            bool full = glow >= 0.999f;
            float pulse = full ? 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 8f) : glow;
            var bone = Color.Lerp(new Color(0.75f, 0.72f, 0.65f), new Color(1f, 0.9f, 0.8f), glow);
            var eye = Color.Lerp(new Color(0.1f, 0.05f, 0.05f), new Color(1f, 0.15f, 0.05f), pulse);
            for (int y = 0; y < 9; y++)
            for (int x = 0; x < 9; x++)
            {
                char ch = px[y][x];
                bool isEye = (y == 3 || y == 4) && (x == 2 || x == 3 || x == 5 || x == 6);
                if (ch == 'X') Fill(new Rect(ox + x * s, oy + y * s, s, s), bone);
                else if (isEye) Fill(new Rect(ox + x * s, oy + y * s, s, s), eye);
            }
        }

        // ── 화면 중앙 알림 (추적자 등) ────────────────────
        void DrawWorldAlert()
        {
            float t = Time.time - GM.WorldSystem.AlertTime;
            if (t < 0f || t > 3.5f || string.IsNullOrEmpty(GM.WorldSystem.AlertTitle)) return;
            float a = t < 0.2f ? t / 0.2f : t > 2.9f ? (3.5f - t) / 0.6f : 1f;
            var old = GUI.color;
            GUI.color = new Color(1, 1, 1, a);
            var r = new Rect(0, vh * 0.28f, vw, 96);
            Fill(r, new Color(0.15f, 0.03f, 0.22f, 0.78f));
            Fill(new Rect(0, r.y, vw, 3), new Color(0.75f, 0.4f, 1f));
            Fill(new Rect(0, r.yMax - 3, vw, 3), new Color(0.75f, 0.4f, 1f));
            Shadow(new Rect(0, r.y + 10, vw, 46), GM.WorldSystem.AlertTitle, bigC, new Color(0.85f, 0.6f, 1f));
            Shadow(new Rect(40, r.y + 58, vw - 80, 26), GM.WorldSystem.AlertText, labelC, new Color(0.95f, 0.88f, 1f));
            GUI.color = old;
        }

        // ── 손 장비: 어느 손을 바꿀지 ─────────────────────
        void DrawSwapChoice()
        {
            if (GM.ItemSystem.PendingSwap == null) return;
            var (u, it) = GM.ItemSystem.PendingSwap.Value;
            var r = new Rect(vw / 2f - 190, vh * 0.36f, 380, 128);
            Panel(r);
            Block(r);
            Shadow(new Rect(r.x, r.y + 8, r.width, 24), $"<b>{u.Def.Name}</b>: <color=#ffd34d>{it.Name}</color>을(를) 어느 손에 들까요?", labelC, Color.white);
            for (int i = 0; i < 2; i++)
            {
                var cur = ItemDb.Get(i == 0 ? u.Hand1 : u.Hand2);
                if (Button(new Rect(r.x + 14 + i * 180, r.y + 42, 172, 40), $"{(i == 0 ? "왼손" : "오른손")}\n<size=11><color=#cccccc>{cur?.Name} → 카드</color></size>", new Color(0.25f, 0.4f, 0.28f), true, labelC))
                    GM.ItemSystem.ResolveSwap(i);
            }
            if (Button(new Rect(r.x + r.width / 2f - 50, r.y + 90, 100, 28), "취소", new Color(0.4f, 0.25f, 0.22f), true, labelC))
                GM.ItemSystem.ResolveSwap(-1);
        }

        // ── 퀘스트 목록 (시너지 패널 아래 / 미니맵 왼쪽) ──
        void DrawQuestTracker()
        {
            rightY = MinimapBottom + 8;
            var list = TrackerRows();
            if (list.Count == 0) return;
            float w = 260f;
            float h = 34 + list.Count * 38;
            var r = new Rect(vw - 10 - w, MinimapBottom + 8, w, h);
            Panel(r);
            rightY = r.yMax + 8;
            float y = PanelHeader(r, "<b><color=#ffd34d>목표</color></b>", $"<size=10><color=#c8ccd8>{list.Count}</color></size>");
            foreach (var (text, at) in list)
            {
                var row = new Rect(r.x + 8, y, w - 16, 34);
                bool hover = row.Contains(Event.current.mousePosition);
                Fill(row, hover ? UiTex.Amber : UiTex.Line);
                Fill(new Rect(row.x + 1, row.y + 1, row.width - 2, row.height - 2), new Color(0.125f, 0.11f, 0.15f, 0.85f));
                Fill(new Rect(row.x + 6, row.center.y - 2, 4, 4), UiTex.Amber);
                LocGUI.Label(new Rect(row.x + 14, row.y, row.width - 18, 34), text, tinyWrap);
                if (LocGUI.Button(row, GUIContent.none, GUIStyle.none) && at.HasValue) GM.FogSystem.LookAtTile(at.Value);
                y += 38;
            }
        }

        // ── 드래그 범위 선택 ──────────────────────────────
        void DrawDragBox()
        {
            var d = GM.InputController.DragScreenRect;
            if (!d.HasValue) return;
            var s = d.Value;
            var r = new Rect(s.xMin / scale, (Screen.height - s.yMax) / scale, s.width / scale, s.height / scale);
            Fill(r, new Color(0.4f, 0.8f, 1f, 0.12f));
            Frame(r, new Color(0.5f, 0.85f, 1f, 0.9f), 1f);
        }

        // ── NPC 대화 ──────────────────────────────────────
        // ── 개발자 창 (F1) ────────────────────────────────
        Vector2 devScroll;
        int devTab;
        Team devSpawnTeam = Team.Enemy;
        int devSpawnCat;   // 소환 탭 분류: 0 몬스터 · 1 아군 유닛 · 2 건물 · 3 NPC

        Vector2 devEvtScroll;
        float devEvtViewH = 700f;

        /// <summary>개발자 창 → 진행: 턴 · 보스 / 이벤트 지금 / 거대 웜 / 이번 판 일정 / 이벤트 수치 (다음 판에도 유지).</summary>
        int devCardCat, devItemCat;

        void DrawDevEvents(Rect area)
        {
            var col = new Color(0.22f, 0.32f, 0.3f);
            var now = new Color(0.5f, 0.3f, 0.15f);
            float w = area.width - 18;
            devEvtScroll = GUI.BeginScrollView(area, devEvtScroll, new Rect(0, 0, w, devEvtViewH));
            float x = 0, y = 0, hw = (w - 4) / 2f, tw = (w - 8) / 3f;

            DevHeader(x, ref y, w, "턴 · 보스", $"지금 {GM.Turn}턴");
            if (Button(new Rect(x, y, hw, 26), "턴 종료", col, GM.CanControl, tinyC)) GM.EndTurn();
            if (Button(new Rect(x + hw + 4, y, hw, 26), "보물 획득", col, GM.CanControl && !GM.TreasureTaken, tinyC)) GM.DevTools.DevTakeTreasure();
            y += 30;
            if (Button(new Rect(x, y, hw, 26), "보스 깨우기", now, GM.CanControl, tinyC)) GM.DevTools.DevWakeBoss();
            if (Button(new Rect(x + hw + 4, y, hw, 26), "추적자 소환", now, GM.CanControl, tinyC)) GM.DevTools.DevSpawnStalker();
            y += 38;

            DevHeader(x, ref y, w, "이벤트 지금", null);
            if (Button(new Rect(x, y, tw, 26), "웨이브 지금", now, GM.CanControl, tinyC)) GM.DevTools.DevWaveNow();
            if (Button(new Rect(x + tw + 4, y, tw, 26), "상인 지금", now, GM.CanControl, tinyC)) GM.DevTools.DevMerchantNow();
            if (Button(new Rect(x + (tw + 4) * 2, y, tw, 26), "벽 기습 지금", now, GM.CanControl, tinyC)) GM.DevTools.DevWallBurstNow();
            y += 38;

            bool multi = GM.Map != null && GM.Map.MultiFloor;
            DevHeader(x, ref y, w, "거대 웜", multi ? $"{GM.WormSystem.WormCount}/{GenTuning.WormMax}번 · 다음 {(GM.WormSystem.WormTurnsLeft > 0 ? $"{GM.WormSystem.WormTurnsLeft}턴 뒤 (예고 중)" : $"{GM.WormSystem.WormNextTurn}턴")}" : "다층 던전에서만");
            if (Button(new Rect(x, y, hw, 26), $"웜 예고 ({GenTuning.WormWarn}턴 뒤)", now, GM.CanControl && multi, tinyC)) GM.WormSystem.DevWormWarn();
            if (Button(new Rect(x + hw + 4, y, hw, 26), "웜 지금 지나가기", now, GM.CanControl && multi, tinyC)) GM.WormSystem.DevWormNow();
            y += 38;

            DevHeader(x, ref y, w, "이번 판 일정", null);
            Stepper(x, y, w, $"다음 웨이브: {GM.DevTools.DevNextWaveTurn}턴" + (GM.DevTools.DevWavePlanned ? " (예고됨)" : ""), GM.DevTools.DevShiftWave); y += 28;
            Stepper(x, y, w, $"상인 이벤트: {GM.DevTools.DevMerchantTurn}턴 ({GM.DevTools.DevMerchantState})", GM.DevTools.DevShiftMerchant); y += 36;

            LocGUI.Label(new Rect(x, y, w, 20), "<color=#888888>이벤트 수치는 수치 조정 → 생성 → 이벤트로 옮겼습니다.</color>", tiny);
            y += 26;
            devEvtViewH = y;
            GUI.EndScrollView();
        }

        void Stepper(float x, float y, float w, string label, System.Action<int> shift)
        {
            LocGUI.Label(new Rect(x, y + 3, w - 110, 20), label, tiny);
            var c = new Color(0.25f, 0.25f, 0.32f);
            if (Button(new Rect(x + w - 106, y, 24, 22), "-5", c, GM.CanControl, tinyC)) shift(-5);
            if (Button(new Rect(x + w - 80, y, 24, 22), "-1", c, GM.CanControl, tinyC)) shift(-1);
            if (Button(new Rect(x + w - 54, y, 24, 22), "+1", c, GM.CanControl, tinyC)) shift(1);
            if (Button(new Rect(x + w - 28, y, 24, 22), "+5", c, GM.CanControl, tinyC)) shift(5);
        }

        // 수치 입력칸: - / + 버튼과 함께 키보드(키패드)로 숫자를 바로 입력
        int intStepIdx;
        readonly Dictionary<string, string> intStepBuf = new Dictionary<string, string>();
        GUIStyle devField;

        bool IntStep(float x, float y, float w, string label, ref int v, int step)
        {
            LocGUI.Label(new Rect(x, y + 2, w - 108, 20), label, tiny);
            var c = new Color(0.25f, 0.25f, 0.32f);
            int old = v;
            if (Button(new Rect(x + w - 100, y, 24, 22), "-", c, true, tinyC)) { v -= step; GUIUtility.keyboardControl = 0; }
            devField ??= new GUIStyle(GUI.skin.textField) { font = tinyC.font, fontSize = tinyC.fontSize, alignment = TextAnchor.MiddleCenter };
            string key = "dv" + (intStepIdx++);
            GUI.SetNextControlName(key);
            bool focused = GUI.GetNameOfFocusedControl() == key;
            string shown = focused && intStepBuf.TryGetValue(key, out var buf) ? buf : v.ToString();
            string typed = GUI.TextField(new Rect(x + w - 74, y + 1, 46, 20), shown, 6, devField);
            if (focused || typed != shown)
            {
                // 숫자(와 맨 앞 -)만 받는다
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < typed.Length; i++) if (char.IsDigit(typed[i]) || (i == 0 && typed[i] == '-')) sb.Append(typed[i]);
                typed = sb.ToString();
                intStepBuf[key] = typed;
                if (int.TryParse(typed, out int n)) v = n;
                var e = Event.current;
                if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.keyCode == KeyCode.Escape)) { GUIUtility.keyboardControl = 0; e.Use(); }
            }
            if (Button(new Rect(x + w - 26, y, 24, 22), "+", c, true, tinyC)) { v += step; GUIUtility.keyboardControl = 0; }
            return v != old;
        }

        bool OnOff(Rect r, string label, ref bool v)
        {
            if (!Button(r, $"{label}: {(v ? "켬" : "끔")}", v ? new Color(0.25f, 0.5f, 0.3f) : new Color(0.4f, 0.22f, 0.22f), true, tinyC)) return false;
            v = !v;
            return true;
        }

        void DrawDevPanel()
        {
            if (!DevOpen) return;
            var r = new Rect(300, 46, 320, Mathf.Min(730, vh - CardH - 60));
            Panel(r);
            Fill(new Rect(r.x, r.y, r.width, 3), new Color(0.3f, 1f, 0.5f));
            LocGUI.Label(new Rect(r.x + 10, r.y + 6, r.width - 20, 20), "<b>개발자 모드</b>  <color=#888888>(F1 닫기)</color>", small);
            float x = r.x + 10, y = r.y + 30, w = r.width - 20;
            float bw = (w - 6) / 3f;
            intStepIdx = 0;
            if (!DevAccess.Allowed) { DevOpen = false; return; }
            // 최상위: 바로 실행(일반 · 카드 · 처치 · 소환 · 진행) / 수치 조정(생성 · 몬스터 · 아군)
            var tabs = new[] { "일반", "카드", "처치", "소환", "진행", "생성", "몬스터", "아군" };
            int group = devTab >= 5 ? 1 : 0;
            float gw = (w - 4) / 2f;
            if (Button(new Rect(x, y, gw, 26), "<b>바로 실행</b>", group == 0 ? new Color(0.3f, 0.45f, 0.65f) : new Color(0.2f, 0.2f, 0.26f), true, smallC)) { if (group != 0) { devTab = 0; GUIUtility.keyboardControl = 0; } }
            if (Button(new Rect(x + gw + 4, y, gw, 26), "<b>수치 조정</b>", group == 1 ? new Color(0.55f, 0.4f, 0.2f) : new Color(0.2f, 0.2f, 0.26f), true, smallC)) { if (group != 1) { devTab = 5; GUIUtility.keyboardControl = 0; } }
            y += 30;
            int t0 = group == 0 ? 0 : 5, t1 = group == 0 ? 5 : 8;
            bw = (w - 3 * (t1 - t0 - 1)) / (t1 - t0);
            for (int i = t0; i < t1; i++)
                if (Button(new Rect(x + (bw + 3) * (i - t0), y, bw, 22), tabs[i], devTab == i ? new Color(0.25f, 0.5f, 0.3f) : new Color(0.22f, 0.22f, 0.28f), true, tinyC)) { if (devTab != i) devMonster = null; devTab = i; GUIUtility.keyboardControl = 0; }
            y += 28;
            var col = new Color(0.22f, 0.32f, 0.3f);
            var area = new Rect(x, y, w, r.yMax - y - 8);
            if (devTab == 0) { DrawDevGeneral(x, y, w, col); return; }
            if (devTab == 2) { DrawDevKill(x, y, w, r.yMax - 8); return; }
            if (devTab == 4) { DrawDevEvents(area); return; }
            if (devTab == 5) { DrawDevGen(area); return; }
            if (devTab >= 6) { DrawDevMonsters(area, devTab == 7); return; }
            if (devTab == 1)
            {
                // 카드: 유닛 · 건물 · 스킬 · 아이템 탭
                var cardTabs = new[] { "유닛", "건물", "스킬", "아이템" };
                float cw = (w - 9) / 4f;
                for (int i = 0; i < 4; i++)
                    if (Button(new Rect(x + (cw + 3) * i, area.y, cw, 22), cardTabs[i], devCardCat == i ? new Color(0.25f, 0.5f, 0.3f) : new Color(0.22f, 0.22f, 0.28f), true, tinyC) && devCardCat != i)
                    { devCardCat = i; devScroll = Vector2.zero; }
                var list = new Rect(area.x, area.y + 26, area.width, area.height - 26);
                if (devCardCat == 3)
                {
                    // 아이템: 소모품(포션 · 무기) / 무기(한손 · 양손)
                    var itemTabs = new[] { "소모품 · 포션", "소모품 · 무기", "무기 · 한손", "무기 · 양손" };
                    for (int i = 0; i < 4; i++)
                        if (Button(new Rect(x + (cw + 3) * i, list.y, cw, 22), itemTabs[i], devItemCat == i ? new Color(0.45f, 0.35f, 0.2f) : new Color(0.22f, 0.22f, 0.28f), true, tinyC) && devItemCat != i)
                        { devItemCat = i; devScroll = Vector2.zero; }
                    list = new Rect(list.x, list.y + 26, list.width, list.height - 26);
                    var items = new List<ItemDef>(ItemDb.All.Values).FindAll(d => devItemCat switch
                    {
                        0 => d.Kind == ItemKind.Consumable && d.Grants == null,
                        1 => d.Kind == ItemKind.Consumable && d.Grants != null,
                        2 => d.Kind == ItemKind.OneHand,
                        _ => d.Kind == ItemKind.TwoHand,
                    });
                    var iv = new Rect(0, 0, w - 18, items.Count * 28);
                    devScroll = GUI.BeginScrollView(list, devScroll, iv);
                    for (int i = 0; i < items.Count; i++)
                        if (Button(new Rect(0, i * 28, iv.width, 25), $"{items[i].Name}  <color=#aaaaaa>{ItemDb.KindName(items[i].Kind)}</color>", items[i].Color * 0.5f, GM.CanControl, smallC))
                            GM.ItemSystem.GiveItemCard(items[i], "개발자");
                    GUI.EndScrollView();
                    return;
                }
                var want = devCardCat == 0 ? CardType.Unit : devCardCat == 1 ? CardType.Building : CardType.Skill;
                var cards = new List<CardDef>(Database.Cards.Values).FindAll(c => c.Type == want);
                var view = new Rect(0, 0, w - 18, cards.Count * 28);
                devScroll = GUI.BeginScrollView(list, devScroll, view);
                for (int i = 0; i < cards.Count; i++)
                {
                    var c = cards[i];
                    if (Button(new Rect(0, i * 28, view.width, 25), $"{c.Name}  <color=#aaaaaa>{CardTypeName(c.Type)}</color>", CardColor(c.Type) * 0.6f, true, smallC))
                        GM.DevTools.DevGiveCard(c.Id);
                }
                GUI.EndScrollView();
                return;
            }

            // 소환
            {
                var on = new Color(0.45f, 0.3f, 0.6f);
                var off = new Color(0.3f, 0.26f, 0.22f);

                // 설치: 함정 2종 + 방해물(임시 벽 · 임시 상자). 켠 뒤 칸을 계속 클릭
                DevHeader(x, ref y, w, "설치", "켠 뒤 칸을 계속 클릭 · 우클릭 취소");
                float qw = (w - 12) / 4f;
                for (int i = 1; i < DevTools.DevPlaceNames.Length; i++)
                {
                    var kind = (DevPlaceKind)i;
                    if (Button(new Rect(x + (qw + 4) * (i - 1), y, qw, 24), DevTools.DevPlaceNames[i], GM.DevTools.DevPlace == kind ? on : off, GM.CanControl, tinyC))
                        GM.DevTools.DevBeginPlace(kind);
                }
                var obstacles = new[] { "barricade", "crate" };
                for (int i = 0; i < obstacles.Length; i++)
                {
                    var d = Database.Unit(obstacles[i]);
                    if (d != null && Button(new Rect(x + (qw + 4) * (2 + i), y, qw, 24), d.Name, GM.InteractSystem.DevSpawnDef == d ? on : off, GM.CanControl, tinyC))
                        GM.InteractSystem.DevBeginSpawn(d, Team.Neutral);
                }
                y += 34;

                // 유닛 소환: 분류 → (편) → 목록
                DevHeader(x, ref y, w, "유닛 소환", "칸 클릭 · R 회전");
                var cats = new[] { "몬스터", "아군 유닛", "건물", "NPC" };
                var catTeam = new[] { Team.Enemy, Team.Player, Team.Player, Team.Neutral };
                for (int i = 0; i < cats.Length; i++)
                    if (Button(new Rect(x + (qw + 4) * i, y, qw, 22), cats[i], devSpawnCat == i ? new Color(0.25f, 0.5f, 0.3f) : new Color(0.22f, 0.22f, 0.28f), true, tinyC))
                    {
                        devSpawnCat = i;
                        devSpawnTeam = catTeam[i];   // 분류에 맞는 편으로 (아래에서 바꿀 수 있음)
                        devScroll = Vector2.zero;
                    }
                y += 26;
                float tw = (w - 8) / 3f;
                var teams = new[] { Team.Enemy, Team.Player, Team.Neutral };
                var tn = new[] { "적 편", "아군 편", "중립" };
                for (int i = 0; i < 3; i++)
                    if (Button(new Rect(x + (tw + 4) * i, y, tw, 20), tn[i], devSpawnTeam == teams[i] ? new Color(0.25f, 0.42f, 0.5f) : new Color(0.2f, 0.2f, 0.25f), true, tinyC))
                        devSpawnTeam = teams[i];
                y += 26;

                var cardRefs = new HashSet<string>();
                foreach (var c in Database.Cards.Values) if (c.Type != CardType.Skill) cardRefs.Add(c.Ref);
                var defs = new List<UnitDef>();
                foreach (var d in Database.Units.Values)
                {
                    if (d.IsPortal || d.IsObstacle) continue;
                    int cat = d.Npc != NpcKind.None ? 3 : d.IsBuilding ? 2 : cardRefs.Contains(d.Id) ? 1 : 0;
                    if (cat == devSpawnCat) defs.Add(d);
                }
                defs.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
                area = new Rect(x, y, w, r.yMax - y - 8);
                var vs = new Rect(0, 0, w - 18, Mathf.Max(1, defs.Count) * 28);
                devScroll = GUI.BeginScrollView(area, devScroll, vs);
                for (int i = 0; i < defs.Count; i++)
                {
                    var d = defs[i];
                    if (Button(new Rect(0, i * 28, vs.width, 25), $"{d.Name}  <color=#aaaaaa>{d.Id}</color>", GM.InteractSystem.DevSpawnDef == d ? on : new Color(0.22f, 0.3f, 0.4f), GM.CanControl, smallC))
                        GM.InteractSystem.DevBeginSpawn(d, devSpawnTeam);
                }
                GUI.EndScrollView();
            }
        }

        /// <summary>바로 실행 → 일반: 보기 · 치트 / 자원 / 유닛.</summary>
        void DrawDevGeneral(float x, float y, float w, Color col)
        {
            float hw = (w - 4) / 2f, tw = (w - 8) / 3f;
            var on = new Color(0.25f, 0.55f, 0.3f);
            DevHeader(x, ref y, w, "보기 · 치트", null);
            if (Button(new Rect(x, y, hw, 26), GM.DevTools.DevReveal ? "맵 전체 보기: 켬" : "맵 전체 보기: 끔", GM.DevTools.DevReveal ? on : col, true, tinyC)) GM.DevTools.DevToggleReveal();
            if (Button(new Rect(x + hw + 4, y, hw, 26), DevTools.DevInvincible ? "아군 무적: 켬" : "아군 무적: 끔", DevTools.DevInvincible ? on : col, true, tinyC)) GM.DevTools.DevToggleInvincible();
            y += 38;

            DevHeader(x, ref y, w, "자원", null);
            var gold = new Color(0.45f, 0.36f, 0.15f);
            if (Button(new Rect(x, y, hw, 26), "골드 +10", gold, true, smallC)) GM.DevTools.DevAddGold(10);
            if (Button(new Rect(x + hw + 4, y, hw, 26), "골드 +100", gold, true, smallC)) GM.DevTools.DevAddGold(100);
            y += 30;
            var gcol = new Color(0.36f, 0.24f, 0.48f);
            if (Button(new Rect(x, y, hw, 26), "다운잼 +10", gcol, true, smallC)) GM.DevTools.DevAddGems(10);
            if (Button(new Rect(x + hw + 4, y, hw, 26), "다운잼 +100", gcol, true, smallC)) GM.DevTools.DevAddGems(100);
            y += 30;
            var rcol = new Color(0.3f, 0.28f, 0.22f);
            if (Button(new Rect(x, y, tw, 26), "목재 +10", rcol, true, tinyC)) GM.DevTools.DevAddRes(10, 0, 0);
            if (Button(new Rect(x + tw + 4, y, tw, 26), "석재 +10", rcol, true, tinyC)) GM.DevTools.DevAddRes(0, 10, 0);
            if (Button(new Rect(x + (tw + 4) * 2, y, tw, 26), "마정석 +10", rcol, true, tinyC)) GM.DevTools.DevAddRes(0, 0, 10);
            y += 38;

            DevHeader(x, ref y, w, "유닛", null);
            if (Button(new Rect(x, y, hw, 26), "선택 유닛 AP +5", col, GM.CanControl, tinyC)) GM.DevTools.DevGiveAp(5);
            if (Button(new Rect(x + hw + 4, y, hw, 26), "아군 전원 회복", col, true, tinyC)) GM.DevTools.DevHealAll();
            y += 30;
            if (Button(new Rect(x, y, w, 26), GM.DevTools.DevTeleportMode ? "순간이동: 칸 클릭" : "유닛 순간이동", GM.DevTools.DevTeleportMode ? new Color(0.45f, 0.3f, 0.6f) : col, GM.CanControl, tinyC)) GM.DevTools.DevStartTeleport();
        }

        /// <summary>바로 실행 → 처치: 한 번에 처치하는 버튼 + 남은 적 종류별 처치.</summary>
        void DrawDevKill(float x, float y, float w, float yMax)
        {
            float hw = (w - 4) / 2f;
            var kc = new Color(0.5f, 0.22f, 0.2f);
            DevHeader(x, ref y, w, "바로 처치", null);
            if (Button(new Rect(x, y, hw, 26), "클릭한 유닛 처치", kc, GM.CanControl, tinyC)) GM.DevTools.DevStartKillMode();
            if (Button(new Rect(x + hw + 4, y, hw, 26), "맵의 모든 적", kc, GM.CanControl, tinyC)) GM.InteractSystem.DevKillAllEnemies(false);
            y += 30;
            if (Button(new Rect(x, y, hw, 26), "화면 안 적 (안개 포함)", kc, GM.CanControl, tinyC)) GM.InteractSystem.DevKillOnScreen(false);
            if (Button(new Rect(x + hw + 4, y, hw, 26), "화면에 보이는 적만", kc, GM.CanControl, tinyC)) GM.InteractSystem.DevKillOnScreen(true);
            y += 38;

            DevHeader(x, ref y, w, "종류별 처치", "남은 적");
            var types = GM.DevTools.DevEnemyTypes();
            var area = new Rect(x, y, w, yMax - y);
            var v = new Rect(0, 0, w - 18, Mathf.Max(1, types.Count) * 28);
            devScroll = GUI.BeginScrollView(area, devScroll, v);
            if (types.Count == 0) LocGUI.Label(new Rect(0, 0, v.width, 24), "남은 적이 없습니다.", small);
            for (int i = 0; i < types.Count; i++)
            {
                var def = Database.Unit(types[i].Key);
                if (Button(new Rect(0, i * 28, v.width, 25), $"{def?.Name ?? types[i].Key} ×{types[i].Value} — 모두 처치", new Color(0.45f, 0.2f, 0.18f), GM.CanControl, smallC))
                    GM.DevTools.DevKillType(types[i].Key);
            }
            GUI.EndScrollView();
        }
        // ── 메뉴 (Esc) ────────────────────────────────────
        enum MenuPage { Main, Save, Load, Settings, Keys, Achievements, ConfirmTitle, ConfirmQuit, ConfirmNew, ConfirmCamp }
        MenuPage menuPage;
        int deleteAsk;   // 삭제 확인을 기다리는 슬롯
        Vector2 achScroll;

        GUIStyle menuL;

        /// <summary>메뉴 판 머리: 제목 + 오른쪽 작은 칩 + 구분선. 본문 시작 y를 돌려준다.</summary>
        float MenuHead(Rect r, string head, string chip, bool warn = false)
        {
            LocGUI.Label(new Rect(r.x + 20, r.y + 14, r.width - 40, 28), (warn ? "<color=#d9852a>!</color>  " : "") + $"<b>{head}</b>", title);
            if (chip != null)
            {
                float cw = tiny.CalcSize(new GUIContent(chip)).x + 16;
                var c = new Rect(r.xMax - 20 - cw, r.y + 18, cw, 22);
                UiTex.SpecPanel(c, UiTex.Line, new Color32(0x16, 0x13, 0x11, 0xff));
                LocGUI.Label(c, $"<color=#bdb6c4>{chip}</color>", tinyC);
            }
            Fill(new Rect(r.x + 2, r.y + 54, r.width - 4, 2), UiTex.Line);
            return r.y + 70;
        }

        /// <summary>메뉴 항목: 왼쪽 글자 + 오른쪽 기호. primary = 호박색, danger = 빨간 글자.</summary>
        bool MenuItem(Rect r, string text, string glyph, bool primary = false, bool enabled = true, bool danger = false)
        {
            if (menuL == null) menuL = new GUIStyle(labelC) { alignment = TextAnchor.MiddleLeft };
            bool hover = enabled && r.Contains(Event.current.mousePosition);
            Fill(r, primary ? UiTex.Yellow : hover ? UiTex.Amber : UiTex.Line);
            Fill(new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4), primary ? (hover ? UiTex.AmberHi : UiTex.Amber) : hover ? new Color32(0x2d, 0x28, 0x36, 0xff) : UiTex.Chip);
            Color tc = !enabled ? UiTex.Muted : primary ? (Color)UiTex.Ink : danger ? UiTex.Crimson : hover ? UiTex.TextHi : UiTex.TextCol;
            var old = menuL.normal.textColor;
            menuL.normal.textColor = tc;
            LocGUI.Label(new Rect(r.x + 16, r.y, r.width - 50, r.height), text, menuL);
            menuL.normal.textColor = primary ? (Color)UiTex.Ink : danger ? tc : UiTex.Muted;
            if (glyph != null) LocGUI.Label(new Rect(r.xMax - 34, r.y, 24, r.height), glyph, menuL);
            menuL.normal.textColor = old;
            Block(r);
            return LocGUI.Button(r, GUIContent.none, GUIStyle.none) && enabled;
        }

        readonly KeyBindScreen keyScreen = new KeyBindScreen();

        /// <summary>조작키 화면의 키 입력 (열려 있으면 true: 게임은 이번 프레임의 키를 무시).</summary>
        public bool TickKeyScreen()
        {
            if (!MenuOpen || menuPage != MenuPage.Keys) return false;
            if (keyScreen.Tick()) menuPage = MenuPage.Settings;
            return true;
        }

        void DrawMenu()
        {
            if (!MenuOpen) { menuPage = MenuPage.Main; return; }
            Fill(new Rect(0, 0, vw, vh), new Color(0, 0, 0, 0.65f));
            Block(new Rect(0, 0, vw, vh));
            if (menuPage == MenuPage.Keys) { if (keyScreen.Draw(vw, vh)) menuPage = MenuPage.Settings; return; }
            float w = menuPage == MenuPage.Achievements ? 520f : 400f;
            float h = menuPage switch
            {
                MenuPage.Main => 70f + 9 * 48f + 164f,
                MenuPage.Save or MenuPage.Load => 130f + SaveSystem.SlotCount * 74f,
                MenuPage.Settings => 646f,
                MenuPage.Achievements => Mathf.Min(560f, vh - 80f),
                _ => 190f,
            };
            var r = new Rect(vw / 2f - w / 2f, vh / 2f - h / 2f, w, h);
            UiTex.SpecPanel(r, UiTex.Line, new Color32(0x1c, 0x18, 0x16, 0xff));
            Block(r);
            float x = r.x + 18, y, bw = w - 36;

            switch (menuPage)
            {
                case MenuPage.Main:
                {
                    y = MenuHead(r, "메뉴", "ESC");
                    if (MenuItem(new Rect(x, y, bw, 40), "<b>계속하기</b>", "▶", true)) MenuOpen = false;
                    y += 48;
                    if (MenuItem(new Rect(x, y, bw, 40), "저장", "▤", false, GM.RunSaveSystem.CanSave)) menuPage = MenuPage.Save;
                    y += 48;
                    if (MenuItem(new Rect(x, y, bw, 40), "불러오기", "▥")) menuPage = MenuPage.Load;
                    y += 48;
                    if (MenuItem(new Rect(x, y, bw, 40), "설정", "≡")) menuPage = MenuPage.Settings;
                    y += 48;
                    if (MenuItem(new Rect(x, y, bw, 40), $"업적  <color=#ffd34d>{Achievements.UnlockedCount}/{Achievements.All.Length}</color>", "★")) menuPage = MenuPage.Achievements;
                    y += 48;
                    if (MenuItem(new Rect(x, y, bw, 40), "새 던전", "+")) menuPage = MenuPage.ConfirmNew;
                    y += 48;
                    if (SceneLoader.CampEnabled && MenuItem(new Rect(x, y, bw, 40), "캠프로 귀환", "◎")) menuPage = MenuPage.ConfirmCamp;
                    y += 48;
                    if (MenuItem(new Rect(x, y, bw, 40), "타이틀로", "←")) menuPage = MenuPage.ConfirmTitle;
                    y += 48;
                    if (MenuItem(new Rect(x, y, bw, 40), "게임 종료", "×", false, true, true)) menuPage = MenuPage.ConfirmQuit;
                    y += 48;
                    // AUDIO
                    Fill(new Rect(r.x + 2, y, r.width - 4, 2), UiTex.Line);
                    Fill(new Rect(r.x + 2, y + 2, r.width - 4, r.yMax - y - 4), new Color32(0x16, 0x13, 0x11, 0xff));
                    LocGUI.Label(new Rect(x, y + 10, bw, 20), "<color=#8a8294><b>AUDIO</b></color>", tiny);
                    y += 34;
                    AudioManager.MasterVolume = Slider(new Rect(x, y, bw, 36), "MASTER", AudioManager.MasterVolume); y += 40;
                    AudioManager.BgmVolume = Slider(new Rect(x, y, bw, 36), "BGM", AudioManager.BgmVolume); y += 40;
                    AudioManager.SfxVolume = Slider(new Rect(x, y, bw, 36), "SFX", AudioManager.SfxVolume);
                    break;
                }

                case MenuPage.Save:
                case MenuPage.Load:
                {
                    bool save = menuPage == MenuPage.Save;
                    y = MenuHead(r, save ? "저장" : "불러오기", $"{SaveSystem.SlotCount} SLOTS");
                    for (int i = SaveSystem.FirstSlot; i <= SaveSystem.LastSlot; i++)
                    {
                        string sum = SaveSystem.Summary(i);
                        bool mine = i == SaveSystem.CurrentSlot;
                        bool en = save ? GM.RunSaveSystem.CanSave && (mine || sum == null) : SaveSystem.HasRun(i);   // 다른 게임이 든 슬롯은 지워야 저장할 수 있다
                        var row = new Rect(x, y, bw, 64);
                        bool hover = en && row.Contains(Event.current.mousePosition);
                        Fill(row, hover ? UiTex.Amber : sum != null ? UiTex.Line : UiTex.Divider);
                        Fill(new Rect(row.x + 2, row.y + 2, row.width - 4, row.height - 4), sum != null ? new Color32(0x16, 0x13, 0x11, 0xff) : new Color32(0x14, 0x12, 0x10, 0xff));
                        string cur = mine ? "  <color=#8fd8ff>지금 판 · 자동 저장</color>" : "";
                        LocGUI.Label(new Rect(row.x + 14, row.y + 9, row.width - 28, 18), $"<color={(sum != null ? "#d9852a" : "#5c5566")}><b>SLOT {i:00}</b></color>{cur}", tiny);
                        LocGUI.Label(new Rect(row.x + 14, row.y + 30, row.width - 100, 24), sum != null ? $"<b>{sum}</b>" : "<color=#5c5566>빈 슬롯</color>", small);
                        Block(row);
                        if (sum != null && save && !mine)
                        {
                            var del = new Rect(row.xMax - 62, row.y + 17, 48, 30);
                            bool dh = del.Contains(Event.current.mousePosition);
                            Fill(del, dh ? new Color(1f, 0.55f, 0.5f) : new Color(1f, 0.4f, 0.35f));
                            Fill(new Rect(del.x + 2, del.y + 2, del.width - 4, del.height - 4), dh ? new Color(0.95f, 0.25f, 0.22f) : new Color(0.85f, 0.15f, 0.15f));
                            LocGUI.Label(del, deleteAsk == i ? "<b>확인?</b>" : "<b>삭제</b>", smallC);
                            if (LocGUI.Button(del, GUIContent.none, GUIStyle.none)) 
                            {
                                if (deleteAsk == i) { SaveSystem.Delete(i); deleteAsk = 0; } else deleteAsk = i;   // 두 번 눌러야 지워진다
                                AudioManager.Sfx(Sounds.Click, 0.5f); y += 74; continue;
                            }
                        }
                        else if (sum == null) LocGUI.Label(new Rect(row.xMax - 40, row.y, 24, row.height), "<color=#5c5566>+</color>", labelC);
                        if (LocGUI.Button(row, GUIContent.none, GUIStyle.none) && en)
                        {
                            if (save) { GM.RunSaveSystem.SaveGame(i); }
                            else if (GM.RunSaveSystem.LoadGame(i)) MenuOpen = false;
                        }
                        y += 74;
                    }
                    if (SpecButton(new Rect(x, r.yMax - 52, bw, 36), "뒤로", false)) menuPage = MenuPage.Main;
                    break;
                }

                case MenuPage.Settings:
                {
                    y = MenuHead(r, "설정", "ESC");
                    AudioManager.MasterVolume = Slider(new Rect(x, y, bw, 36), "MASTER", AudioManager.MasterVolume); y += 38;
                    AudioManager.BgmVolume = Slider(new Rect(x, y, bw, 36), "BGM", AudioManager.BgmVolume); y += 38;
                    AudioManager.SfxVolume = Slider(new Rect(x, y, bw, 36), "SFX", AudioManager.SfxVolume); y += 44;
                    bool changed = false;
                    changed |= Toggle(new Rect(x, y, bw, 28), "화면 효과 (색수차/비네트)", ref FeelSystem.UsePostFx); y += 32;
                    changed |= Toggle(new Rect(x, y, bw, 28), "피격 흐림 효과", ref FeelSystem.UseHitBlur); y += 32;
                    changed |= Toggle(new Rect(x, y, bw, 28), "화면 흔들림", ref FeelSystem.ScreenShake); y += 32;
                    changed |= Toggle(new Rect(x, y, bw, 28), "적 클릭 = 마지막 공격 반복", ref CommandSystem.RepeatLastAttack); y += 32;
                    changed |= Toggle(new Rect(x, y, bw, 28), "  AP 부족 시 일반 공격으로 대체", ref CommandSystem.RepeatFallbackBasic); y += 32;
                    changed |= Toggle(new Rect(x, y, bw, 28), "턴 종료 확인: AP가 남은 유닛도 표시", ref ActionSystem.ConfirmLeftoverAp); y += 32;
                    bool touchUi = TouchInput.ForceButtons;
                    if (Toggle(new Rect(x, y, bw, 28), "터치 화면 버튼 항상 표시", ref touchUi)) TouchInput.ForceButtons = touchUi;
                    y += 36;
                    {
                        // 픽셀 단계 1~5: 화면 픽셀 크기 (발사체 굵기도 같이 맞춰진다)
                        int lv = GenTuning.PixelLevel, nlv = lv;
                        LocGUI.Label(new Rect(x, y + 4, bw - 120, 20), "픽셀 단계 <color=#8a8294>(1 = 굵게)</color>", small);
                        if (SpecButton(new Rect(x + bw - 116, y, 32, 28), "◀", false, lv > 0)) nlv--;
                        LocGUI.Label(new Rect(x + bw - 84, y, 52, 28), $"<b><color=#ffd34d>{lv + 1}</color></b> / {GenTuning.PixelLevels.Length}", labelC);
                        if (SpecButton(new Rect(x + bw - 32, y, 32, 28), "▶", false, lv < GenTuning.PixelLevels.Length - 1)) nlv++;
                        if (nlv != lv) { GenTuning.PixelRes = GenTuning.PixelLevels[nlv]; GenTuning.Save(); GM.SetupPixelizer(); }
                        y += 34;
                    }
                    if (changed) GM.FeelSystem.SaveSettings();
                    if (MenuItem(new Rect(x, r.yMax - 98, bw, 38), "조작키 설정", "▶")) { menuPage = MenuPage.Keys; keyScreen.Open(); }
                    float hb = (bw - 20) / 3f;
                    if (SpecButton(new Rect(x, r.yMax - 52, hb, 36), "Language: " + Loc.Names[Loc.Lang], false)) Loc.Cycle();
                    if (SpecButton(new Rect(x + hb + 10, r.yMax - 52, hb, 36), "첫 판 안내", false)) ResetTutorial();
                    if (SpecButton(new Rect(x + 2 * (hb + 10), r.yMax - 52, hb, 36), "뒤로", false)) { PlayerPrefs.Save(); menuPage = MenuPage.Main; }
                    break;
                }

                case MenuPage.Achievements:
                {
                    y = MenuHead(r, "업적", $"{Achievements.UnlockedCount}/{Achievements.All.Length}");
                    var area = new Rect(x, y, bw, r.yMax - 64 - y);
                    var view = new Rect(0, 0, bw - 18, Achievements.All.Length * 50);
                    achScroll = GUI.BeginScrollView(area, achScroll, view);
                    for (int i = 0; i < Achievements.All.Length; i++)
                    {
                        var a = Achievements.All[i];
                        bool has = Achievements.Has(a.Id);
                        var row = new Rect(0, i * 50, view.width, 44);
                        Fill(row, has ? UiTex.Yellow : UiTex.Divider);
                        Fill(new Rect(row.x + 2, row.y + 2, row.width - 4, row.height - 4), has ? UiTex.Chip : new Color32(0x16, 0x13, 0x11, 0xff));
                        string prog = a.CounterKey != null && !has ? $"  <color=#888888>({Mathf.Min(Achievements.Counter(a), a.Goal)}/{a.Goal})</color>" : "";
                        LocGUI.Label(new Rect(row.x + 12, row.y + 4, row.width - 20, 20), has ? $"<color=#ffd34d><b>★ {a.Name}</b></color>" : $"<color=#777777><b>{a.Name}</b></color>", small);
                        LocGUI.Label(new Rect(row.x + 12, row.y + 23, row.width - 20, 18), $"<color={(has ? "#dddddd" : "#666666")}>{a.Desc}</color>{prog}", tiny);
                    }
                    GUI.EndScrollView();
                    if (SpecButton(new Rect(x, r.yMax - 52, bw, 36), "뒤로", false)) menuPage = MenuPage.Main;
                    break;
                }

                default:
                {
                    string head = menuPage == MenuPage.ConfirmQuit ? "게임 종료" : menuPage == MenuPage.ConfirmTitle ? "타이틀로"
                        : menuPage == MenuPage.ConfirmCamp ? "캠프로 귀환" : "새 던전";
                    string q = menuPage == MenuPage.ConfirmQuit ? "게임을 종료할까요?" : menuPage == MenuPage.ConfirmTitle ? "타이틀 화면으로 돌아갈까요?"
                        : menuPage == MenuPage.ConfirmCamp ? (Meta.ResourcesEnabled ? "캠프로 돌아갈까요? 이 던전은 끝나고 자원은 <color=#d9852a>50%</color>만 가져갑니다." : "던전을 포기하고 캠프로 돌아갈까요?") : "새 던전을 시작할까요?";
                    y = MenuHead(r, head, null, true);
                    LocGUI.Label(new Rect(x + 2, y - 4, bw, 22), q, small);
                    string note = menuPage == MenuPage.ConfirmNew && SaveSystem.CurrentSlot > 0 && !TestSceneSetup.TestMode
                        ? $"<color=#ffb070>슬롯 {SaveSystem.CurrentSlot}의 지금 판은 새 던전으로 덮어쓰고, 모은 자원도 사라집니다.</color>"
                        : "<color=#8a8294>저장하지 않은 진행은 사라집니다.</color>";
                    LocGUI.Label(new Rect(x + 2, y + 20, bw, 20), note, tiny);
                    float hb = (bw - 12) / 2f;
                    // 종료 · 타이틀: 저장할지 묻는다 (저장하고 나가기 / 저장 안 함 / 취소)
                    bool askSave = (menuPage == MenuPage.ConfirmQuit || menuPage == MenuPage.ConfirmTitle) && GM.RunSaveSystem.CanSave && SaveSystem.CurrentSlot > 0;
                    if (askSave)
                    {
                        float tb = (bw - 16) / 3f;
                        var page = menuPage;
                        int pick = SpecButton(new Rect(x, r.yMax - 58, tb, 40), "<b>저장 후 나가기</b>", true) ? 1
                                 : SpecButton(new Rect(x + tb + 8, r.yMax - 58, tb, 40), "저장 안 함", false) ? 2
                                 : SpecButton(new Rect(x + (tb + 8) * 2, r.yMax - 58, tb, 40), "취소", false) ? 3 : 0;
                        if (pick == 3) menuPage = MenuPage.Main;
                        else if (pick > 0)
                        {
                            if (pick == 1 && !GM.RunSaveSystem.SaveGame(SaveSystem.CurrentSlot)) break;   // 저장 실패면 나가지 않는다
                            MenuOpen = false;
                            menuPage = MenuPage.Main;
                            if (page == MenuPage.ConfirmQuit) QuitGame();
                            else { Time.timeScale = 1f; SceneLoader.Load(SceneLoader.TitleScene); }
                        }
                        break;
                    }
                    if (SpecButton(new Rect(x, r.yMax - 58, hb, 40), "<b>확인</b>", true))
                    {
                        var page = menuPage;
                        MenuOpen = false;
                        menuPage = MenuPage.Main;
                        if (page == MenuPage.ConfirmQuit) QuitGame();
                        else if (page == MenuPage.ConfirmTitle) { Time.timeScale = 1f; SceneLoader.Load(SceneLoader.TitleScene); }
                        else if (page == MenuPage.ConfirmCamp) GM.RunEventSystem.ReturnToCamp();
                        else GM.NewGame();
                    }
                    if (SpecButton(new Rect(x + hb + 12, r.yMax - 58, hb, 40), "취소", false)) menuPage = MenuPage.Main;
                    break;
                }
            }
        }

        static void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        /// <summary>명세서 슬라이더: 위에 이름 · 호박색 %, 아래 2px 테두리 트랙 + 호박색 손잡이.</summary>
        float Slider(Rect r, string name, float v)
        {
            LocGUI.Label(new Rect(r.x, r.y, r.width, 18), $"<color=#bdb6c4>{name}</color>", tiny);
            LocGUI.Label(new Rect(r.xMax - 60, r.y, 60, 18), $"<color=#d9852a>{Mathf.RoundToInt(v * 100)}%</color>", tinyR);
            var bar = new Rect(r.x, r.y + 20, r.width, 12);
            Fill(bar, UiTex.Line);
            Fill(new Rect(bar.x + 2, bar.y + 2, bar.width - 4, bar.height - 4), new Color32(0x16, 0x13, 0x11, 0xff));
            float hx = bar.x + 2 + (bar.width - 4) * v;
            Fill(new Rect(hx - 7, bar.y - 4, 14, 20), UiTex.Yellow);
            Fill(new Rect(hx - 5, bar.y - 2, 10, 16), UiTex.Amber);
            var e = Event.current;
            var hit = new Rect(bar.x - 6, r.y, bar.width + 12, r.height);
            if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && e.button == 0 && hit.Contains(e.mousePosition))
            {
                v = Mathf.Clamp01((e.mousePosition.x - bar.x) / bar.width);
                e.Use();
            }
            return v;
        }

        bool Toggle(Rect r, string name, ref bool v)
        {
            LocGUI.Label(new Rect(r.x, r.y + 4, r.width - 50, 20), name, small);
            bool hit = PixelSwitch(new Rect(r.xMax - 40, r.y + 4, 40, 20), v);
            if (!hit && LocGUI.Button(new Rect(r.x, r.y, r.width - 48, r.height), GUIContent.none, GUIStyle.none)) hit = true;
            if (hit) { v = !v; AudioManager.Sfx(Sounds.Click, 0.5f); return true; }
            return false;
        }

        // ── 업적 알림 ─────────────────────────────────────
        void DrawAchievementToast()
        {
            var a = Achievements.Recent;
            if (a == null) return;
            float t = Time.unscaledTime - Achievements.RecentTime;
            if (t < 0f || t > 4f) return;
            float alpha = t < 0.25f ? t / 0.25f : t > 3.4f ? (4f - t) / 0.6f : 1f;
            var old = GUI.color;
            GUI.color = new Color(1, 1, 1, alpha);
            var r = new Rect(vw - 10 - 300, 104, 300, 56);
            UiTex.SpecPanel(r, UiTex.Yellow, new Color32(0x16, 0x13, 0x11, 0xff));
            LocGUI.Label(new Rect(r.x + 12, r.y, 30, r.height), "<color=#ffd34d><size=22>★</size></color>", labelC);
            LocGUI.Label(new Rect(r.x + 46, r.y + 8, r.width - 56, 18), "<color=#ffd34d><b>ACHIEVEMENT UNLOCKED</b></color>", tiny);
            LocGUI.Label(new Rect(r.x + 46, r.y + 26, r.width - 56, 22), $"<b>업적 달성 — {a.Name}</b>", small);
            GUI.color = old;
        }
    
        // ── 다운잼 (유지비) ───────────────────────────────
        /// <summary>선택한 아군 유닛/건물 아래 붙는 유지비 줄: 유지비 · 굶주림 · [자동 지급] [우선].</summary>
        float DrawUpkeepStrip(float top)
        {
            var u = GM.Selected;
            if (u == null || u.Dead || !u.IsPlayer) return top;
            int cost = GM.TacticsSystem.UpkeepOf(u);
            if (cost <= 0 && u.Starve <= 0 && u.Hunger <= 0) return top;
            bool hungry = u.Starve > 0 || u.Hunger > 0;
            var r = new Rect(10, top + 4, 280, hungry ? 50 : 30);
            Panel(r);
            Fill(new Rect(r.x, r.y, 4, r.height), TacticsSystem.GemColor);
            string st = u.Starve > 0 ? $"  <color=#ff8ab0>굶주림 {u.Starve}/{Database.StarveMax} (-{u.Starve * 10}%)</color>"
                : u.Hunger > 0 ? $"  <color=#d0b0ff>배고픔 {u.Hunger}/{Database.StarveGrace}</color>" : "";
            LocGUI.Label(new Rect(r.x + 10, r.y + 6, 160, 20), $"<color=#d9b3ff>유지비 {cost}</color><size=11><color=#9a8ab0>/턴</color></size>{st}", small);
            var auto = new Rect(r.xMax - 112, r.y + 4, 62, 22);
            if (Button(auto, u.AutoFeed ? "자동 지급" : "<color=#ff9a9a>지급 안 함</color>", u.AutoFeed ? new Color(0.3f, 0.22f, 0.42f) : new Color(0.35f, 0.15f, 0.18f), true, tinyC))
                GM.TacticsSystem.ToggleAutoFeed(u);
            if (auto.Contains(Event.current.mousePosition)) uiTip = "매 턴 시작에 이 유닛에게 다운잼을 자동으로 줄지 정합니다. 끄면 굶주립니다 (아껴 쓰고 싶은 유닛만 먹이기).";
            var first = new Rect(r.xMax - 46, r.y + 4, 40, 22);
            if (Button(first, u.FeedFirst ? "<b>우선</b>" : "우선", u.FeedFirst ? new Color(0.55f, 0.42f, 0.15f) : new Color(0.22f, 0.22f, 0.28f), true, tinyC))
                GM.TacticsSystem.ToggleFeedFirst(u);
            if (first.Contains(Event.current.mousePosition)) uiTip = "다운잼이 모자랄 때 이 유닛이 먼저 받습니다.";
            if (hungry)
            {
                LocGUI.Label(new Rect(r.x + 10, r.y + 28, 170, 18), u.Starve > 0
                    ? $"<color=#aaaaaa>회복 {u.StarveRecover}/{Database.StarveRecoverTurns}턴 먹으면 1단계</color>"
                    : $"<color=#aaaaaa>{Database.StarveGrace - u.Hunger + 1}턴 더 못 먹으면 굶주림</color>", tiny);
                int c = Mathf.Max(1, cost);
                if (Button(new Rect(r.xMax - 112, r.y + 27, 106, 20), $"지금 먹이기 ({c})", new Color(0.3f, 0.22f, 0.42f), GM.TacticsSystem.Gems >= c && GM.CanControl, tinyC))
                    GM.TacticsSystem.FeedNow(u);
            }
            return r.yMax;
        }

        Vector2 upkeepScroll;

        /// <summary>U: 모든 아군의 유지비 / 굶주림 / 자동 지급 설정.</summary>
        void DrawUpkeepPanel()
        {
            if (!GM.TacticsSystem.UpkeepOpen) return;
            var list = GM.Units.FindAll(x => !x.Dead && x.IsPlayer && (GM.TacticsSystem.UpkeepOf(x) > 0 || x.Starve > 0 || x.Hunger > 0));
            list.Sort((a, b) => b.FeedFirst != a.FeedFirst ? b.FeedFirst.CompareTo(a.FeedFirst) : GM.TacticsSystem.UpkeepOf(b).CompareTo(GM.TacticsSystem.UpkeepOf(a)));
            // 명세서 07: 다운잼 분배 — 행마다 색 점 · 이름 · -유지비 · 자동 지급 스위치, 아래에 턴당 총 소모
            float rowH = 30f;
            float h = Mathf.Min(vh - 220, 128 + list.Count * rowH);
            var r = new Rect(vw / 2f - 230, 70, 460, h);
            UiTex.SpecPanel(r, UiTex.Line);
            Block(r);
            int total = GM.TacticsSystem.TotalUpkeep;
            Shadow(new Rect(r.x + 14, r.y + 9, 300, 24), $"<color=#d9b3ff>◆</color> <b>다운잼 분배</b>  <size=12><color=#8a8294>보유</color> <color=#d9b3ff>{GM.TacticsSystem.Gems}</color></size>", label, UiTex.TextHi);
            LocGUI.Label(new Rect(r.x, r.y + 12, r.width - 96, 20), "<color=#8a8294>유지비</color>", smallR);
            if (SpecButton(new Rect(r.xMax - 84, r.y + 9, 72, 24), "닫기 [U]", false)) GM.TacticsSystem.UpkeepOpen = false;
            Fill(new Rect(r.x + 10, r.y + 38, r.width - 20, 2), UiTex.Divider);
            LocGUI.Label(new Rect(r.x + 14, r.y + 42, r.width - 28, 34),
                $"<color=#aaaaaa>매 턴 시작에 본진 샘 +{Database.GemIncome}, 그다음 '우선' → 비싼 순으로 나눠 줍니다. 못 받아도 {Database.StarveGrace}턴은 배고픔만, 그 뒤로 굶주림(-10%/단계), {Database.StarveMax}단계면 소멸. 다시 먹어도 {Database.StarveRecoverTurns}턴에 1단계씩 회복.</color>", tinyWrap);
            var area = new Rect(r.x + 8, r.y + 80, r.width - 16, r.height - 122);
            var view = new Rect(0, 0, area.width - 16, list.Count * rowH);
            upkeepScroll = GUI.BeginScrollView(area, upkeepScroll, view);
            for (int i = 0; i < list.Count; i++)
            {
                var u = list[i];
                var row = new Rect(0, i * rowH, view.width, rowH - 4);
                Fill(row, UiTex.Line);
                Fill(new Rect(row.x + 1, row.y + 1, row.width - 2, row.height - 2), UiTex.Chip);
                Fill(new Rect(row.x + 8, row.center.y - 3, 7, 7), u.Grade > 0 ? Grades.Color(u.Grade) : TacticsSystem.GemColor);
                string name = u.Grade > 0 ? $"{u.Def.Name} <size=10>{Grades.Tag(u.Grade)}</size>" : u.Def.Name;
                LocGUI.Label(new Rect(row.x + 22, row.y + 4, 140, 20), $"<b>{name}</b>", small);
                LocGUI.Label(new Rect(row.x + 160, row.y + 4, 40, 20), $"<b><color=#ff8a7a>-{GM.TacticsSystem.UpkeepOf(u)}</color></b>", small);
                LocGUI.Label(new Rect(row.x + 196, row.y + 4, 100, 20), u.Starve > 0 ? $"<color=#ff8ab0>굶주림 {u.Starve}</color>"
                    : u.Hunger > 0 ? $"<color=#d0b0ff>배고픔 {u.Hunger}/{Database.StarveGrace}</color>" : "<color=#7a9a7a>건강</color>", small);
                var sw = new Rect(row.xMax - 140, row.y + 4, 38, row.height - 8);
                if (PixelSwitch(sw, u.AutoFeed)) GM.TacticsSystem.ToggleAutoFeed(u);
                if (sw.Contains(Event.current.mousePosition)) uiTip = u.AutoFeed ? "자동 지급 켜짐 — 끄면 이 유닛은 굶주립니다." : "자동 지급 꺼짐 — 매 턴 다운잼을 주지 않습니다.";
                if (SpecButton(new Rect(row.xMax - 96, row.y + 3, 42, row.height - 6), u.FeedFirst ? "<b>우선</b>" : "우선", u.FeedFirst))
                    GM.TacticsSystem.ToggleFeedFirst(u);
                if (SpecButton(new Rect(row.xMax - 50, row.y + 3, 46, row.height - 6), "보기", false))
                {
                    GM.InputController.Select(u);
                    GM.FogSystem.PanCameraTo(u.Pos);
                }
            }
            GUI.EndScrollView();
            Fill(new Rect(r.x + 10, r.yMax - 38, r.width - 20, 2), UiTex.Divider);
            LocGUI.Label(new Rect(r.x + 14, r.yMax - 32, 200, 22), "<b><color=#c8ccd8>턴당 총 소모</color></b>", small);
            LocGUI.Label(new Rect(r.x, r.yMax - 33, r.width - 14, 24), $"<size=15><b><color={(GM.TacticsSystem.Gems >= total ? "#ffd34d" : "#ff7a7a")}>-{total}/턴</color></b></size>", smallR);
        }
    }
}
