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
            if (u.Locked) parts.Add("<color=#c0c8f0>잠김</color>" + (u.LockedStance != Stance.None ? $" ({GameManager.StanceName(u.LockedStance)} 유지)" : ""));
            if (u.Order != null)
                parts.Add(u.Order.Kind == OrderKind.Move ? "<color=#c9a0ff>이동 예약됨</color>"
                    : $"<color=#ff9a8a>공격 예약됨 → {(u.Order.Target != null ? u.Order.Target.Def.Name : "?")}</color>");
            if (u.Rolled && u.MoveSpent) parts.Add("<color=#999999>교전함: 이번 턴 이동 불가</color>");
            parts.Add($"<color=#ffd890>함정 해제 {GM.DisarmChanceOf(u)}%</color>");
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
            var u = GM.Selected;
            if (u == null || u.Dead || !GM.CanControl || GM.ActiveNpc != null) return;
            var acts = GM.RadialActions();
            if (acts.Count == 0) return;
            string page = GM.RadialPage == "combat" ? "전투" : GM.RadialPage == "special" ? "특수" : null;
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
                if (id == "lock" || id == "skip" || id == "cancel" || id == "back") groupB.Add(i); else groupA.Add(i);
            }
            // 묶음 가운데 = 1시 30분(오른쪽 위 45°) / 7시 30분(왼쪽 아래 45°). 버튼 간격만큼 양옆으로 펼친다.
            const float CenterA = -Mathf.PI / 4f, CenterB = Mathf.PI * 0.75f;
            int most = Mathf.Max(groupA.Count, groupB.Count);
            float radius = Mathf.Max(60f, most * (D + 6f) / (Mathf.PI * 0.6f));   // 한 묶음이 너무 넓게 벌어지지 않게
            float step = (D + 6f) / radius;
            float startA = CenterA - step * (groupA.Count - 1) / 2f;       // 시계 방향 (각도 증가)
            float startB = CenterB + step * (groupB.Count - 1) / 2f;       // 시계 반대 방향 (각도 감소)
            for (int j = 0; j < groupA.Count; j++) { angs[groupA[j]] = startA + step * j; order[groupA[j]] = (j + 0.5f) / groupA.Count; }
            for (int j = 0; j < groupB.Count; j++) { angs[groupB[j]] = startB - step * j; order[groupB[j]] = (j + 0.5f) / groupB.Count; }
            float spanA = step * Mathf.Max(0, groupA.Count - 1) + 0.3f, spanB = step * Mathf.Max(0, groupB.Count - 1) + 0.3f;
            string tip = null;

            // 메뉴가 새로 열리면 원호를 따라 선이 그어지고, 선이 지나가는 순서대로 버튼이 튀어나온다
            string sig = u.Uid + "/" + u.Def.Id + "/" + GM.RadialPage + "/" + acts.Count;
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
                if (k < 1f) UiTex.Tex(new Rect(p.x - D * 0.75f, p.y - D * 0.75f, D * 1.5f, D * 1.5f), UiTex.Circle, new Color(0.8f, 0.92f, 1f, 0.35f * (1f - k)));
                bool hover = r.Contains(Event.current.mousePosition);
                var col = a.Enabled ? (hover ? a.Color * 1.35f : a.Color) : new Color(0.2f, 0.2f, 0.22f);
                col.a = 0.95f;
                UiTex.Tex(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), UiTex.Circle, a.Active ? Gold : new Color(0, 0, 0, 0.85f));
                UiTex.Tex(r, UiTex.Circle, col);
                Shadow(r, a.Label, tinyC, a.Enabled ? Color.white : new Color(0.55f, 0.55f, 0.55f));
                if (!string.IsNullOrEmpty(a.Key))
                {
                    // 원 오른쪽에 단축키 (Q, N, G ...)
                    var kr = new Rect(r.xMax + 3, r.center.y - 8, 44, 16);
                    Fill(new Rect(kr.x - 1, kr.y, tiny.CalcSize(new GUIContent(a.Key)).x + 6, 16), new Color(0, 0, 0, 0.6f));
                    Shadow(new Rect(kr.x + 2, kr.y, kr.width, 16), a.Key, tiny, a.Enabled ? Gold : new Color(0.6f, 0.6f, 0.6f));
                }
                Block(r);
                if (hover) tip = a.Tip;
                if (GUI.Button(r, GUIContent.none, GUIStyle.none) && a.Enabled) GM.DoRadial(a.Id);
            }
            if (page != null) Shadow(new Rect(center.x - 30, center.y - radius - D * 0.5f - 18, 120, 16), $"<b>{page}</b>", tinyC, Gold);
            if (tip != null)
            {
                var size = small.CalcSize(new GUIContent(tip));
                float w = Mathf.Min(size.x + 16, 380f);
                float h = wrap.CalcHeight(new GUIContent(tip), w - 16) + 8;
                var tr = new Rect(center.x + radius + D * 0.7f + 40f, center.y - h / 2f, w, h);
                if (tr.xMax > vw) tr.x = center.x - radius - w - D;
                Fill(tr, new Color(0, 0, 0, 0.85f));
                GUI.Label(new Rect(tr.x + 8, tr.y + 4, w - 16, h - 8), tip, wrap);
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
                Fill(new Rect(q.x - 1.5f, q.y - 1.5f, 3f, 3f), new Color(0.7f, 0.88f, 1f, alpha * Mathf.Lerp(0.45f, 1f, tail)));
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
            float w = Mathf.Clamp(vw - 760f, 220f, 420f);
            var r = new Rect((vw - w) / 2f - 14, 46, w, 18);
            Fill(new Rect(r.x - 3, r.y - 3, r.width + 6 + 34, r.height + 6), new Color(0, 0, 0, 0.75f));
            Fill(r, new Color(0.18f, 0.08f, 0.08f));
            float kill = Mathf.Clamp01(GM.BossKillPart), turn = Mathf.Clamp01(GM.BossTurnPart);
            float killW = r.width * Mathf.Min(kill, 1f);
            float turnW = r.width * Mathf.Min(turn, 1f - Mathf.Min(kill, 1f));
            Fill(new Rect(r.x, r.y, killW, r.height), new Color(0.85f, 0.25f, 0.15f));
            Fill(new Rect(r.x + killW, r.y, turnW, r.height), new Color(0.6f, 0.35f, 0.75f));
            for (int i = 1; i < 10; i++) Fill(new Rect(r.x + r.width * i / 10f, r.y, 1, r.height), new Color(0, 0, 0, 0.35f));
            float prog = GM.BossProgress;
            Shadow(r, $"{Mathf.RoundToInt(prog * 100f)}%", tinyC, Color.white);
            DrawSkull(new Rect(r.xMax + 4, r.y - 6, 30, 30), prog);
            var sub = new Rect(r.x - 80, r.yMax + 3, r.width + 160, 15);
            Shadow(sub, $"<color=#ff8a6a>처치 {GM.Kills}</color> + <color=#c9a0ff>턴 {GM.Turn}</color> — 가득 차거나 보스룸에 들어가면 오크 족장이 깨어남", tinyC,
                new Color(0.9f, 0.85f, 0.8f));
            if (r.Contains(Event.current.mousePosition))
                uiTip = $"보스 각성 게이지\n처치: {GM.Kills}/{(GenTuning.BossWakeKills > 0 ? GenTuning.BossWakeKills.ToString() : "-")} (빨강)\n턴: {Mathf.Max(0, GM.Turn - 1)}/{(GenTuning.BossWakeTurn > 0 ? GenTuning.BossWakeTurn.ToString() : "-")} (보라)\n두 몫의 합이 100%가 되면 보스 전투가 시작됩니다.";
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
            float t = Time.time - GM.AlertTime;
            if (t < 0f || t > 3.5f || string.IsNullOrEmpty(GM.AlertTitle)) return;
            float a = t < 0.2f ? t / 0.2f : t > 2.9f ? (3.5f - t) / 0.6f : 1f;
            var old = GUI.color;
            GUI.color = new Color(1, 1, 1, a);
            var r = new Rect(0, vh * 0.28f, vw, 96);
            Fill(r, new Color(0.15f, 0.03f, 0.22f, 0.78f));
            Fill(new Rect(0, r.y, vw, 3), new Color(0.75f, 0.4f, 1f));
            Fill(new Rect(0, r.yMax - 3, vw, 3), new Color(0.75f, 0.4f, 1f));
            Shadow(new Rect(0, r.y + 10, vw, 46), GM.AlertTitle, bigC, new Color(0.85f, 0.6f, 1f));
            Shadow(new Rect(40, r.y + 58, vw - 80, 26), GM.AlertText, labelC, new Color(0.95f, 0.88f, 1f));
            GUI.color = old;
        }

        // ── 퀘스트 목록 (시너지 패널 아래 / 미니맵 왼쪽) ──
        void DrawQuestTracker()
        {
            var list = new List<Quest>(GM.ActiveQuests());
            if (list.Count == 0) return;
            float w = 300f;
            float h = 26 + list.Count * 34;
            var r = new Rect(vw - 340 - w - 10, 46, w, h);
            Panel(r);
            GUI.Label(new Rect(r.x + 10, r.y + 4, w - 20, 18), "<b>퀘스트</b>", small);
            float y = r.y + 24;
            foreach (var q in list)
            {
                var row = new Rect(r.x + 8, y, w - 16, 30);
                bool hover = row.Contains(Event.current.mousePosition);
                if (hover) Fill(row, new Color(1, 1, 1, 0.06f));
                GUI.Label(new Rect(row.x + 4, row.y, row.width - 8, 30), $"<color=#ffd34d>●</color> {GM.QuestStatus(q)}", tinyWrap);
                if (GUI.Button(row, GUIContent.none, GUIStyle.none))
                {
                    if (q.Target != null && !q.Target.Dead) GM.LookAtTile(q.Target.Pos);
                }
                y += 34;
            }
        }

        // ── 드래그 범위 선택 ──────────────────────────────
        void DrawDragBox()
        {
            var d = GM.DragScreenRect;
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

        /// <summary>개발자 창 → 이벤트: 이번 판의 웨이브/상인 시점과, 다음 판에도 유지되는 이벤트 수치.</summary>
        void DrawDevEvents(float x, float y, float w)
        {
            var col = new Color(0.22f, 0.32f, 0.3f);
            var now = new Color(0.5f, 0.3f, 0.15f);
            float hw = (w - 4) / 2f, tw = (w - 8) / 3f;
            GUI.Label(new Rect(x, y, w, 18), $"<b>이번 판</b>  <color=#aaaaaa>지금 {GM.Turn}턴</color>", small); y += 20;
            Stepper(x, y, w, $"다음 웨이브: {GM.DevNextWaveTurn}턴" + (GM.DevWavePlanned ? " (예고됨)" : ""), GM.DevShiftWave); y += 28;
            Stepper(x, y, w, $"상인 이벤트: {GM.DevMerchantTurn}턴 ({GM.DevMerchantState})", GM.DevShiftMerchant); y += 30;
            if (Button(new Rect(x, y, tw, 26), "웨이브 지금", now, GM.CanControl, tinyC)) GM.DevWaveNow();
            if (Button(new Rect(x + tw + 4, y, tw, 26), "상인 지금", now, GM.CanControl, tinyC)) GM.DevMerchantNow();
            if (Button(new Rect(x + (tw + 4) * 2, y, tw, 26), "벽 기습 지금", now, GM.CanControl, tinyC)) GM.DevWallBurstNow();
            y += 34;

            GUI.Label(new Rect(x, y, w, 18), "<b>이벤트 수치</b>  <color=#aaaaaa>(저장됨 · 다음 판부터, 간격/확률은 바로)</color>", tiny); y += 20;
            bool ch = false;
            ch |= OnOff(new Rect(x, y, tw, 22), "웨이브", ref EventTuning.WavesOn);
            ch |= OnOff(new Rect(x + tw + 4, y, tw, 22), "상인", ref EventTuning.MerchantOn);
            ch |= OnOff(new Rect(x + (tw + 4) * 2, y, tw, 22), "벽 기습", ref EventTuning.WallBurstOn);
            y += 28;
            ch |= IntStep(x, y, w, "첫 웨이브 턴", ref EventTuning.FirstWaveTurn, 1); y += 26;
            ch |= IntStep(x, y, w, "웨이브 간격(턴)", ref EventTuning.WaveInterval, 1); y += 26;
            ch |= IntStep(x, y, w, "웨이브 예고(턴 전)", ref EventTuning.WaveWarnTurns, 1); y += 26;
            ch |= IntStep(x, y, w, "웨이브 기본 수", ref EventTuning.WaveBaseSize, 1); y += 26;
            ch |= IntStep(x, y, w, "웨이브 최대 수", ref EventTuning.WaveMaxSize, 1); y += 26;
            ch |= IntStep(x, y, w, "상인 최소 턴", ref EventTuning.MerchantMin, 1); y += 26;
            ch |= IntStep(x, y, w, "상인 최대 턴", ref EventTuning.MerchantMax, 1); y += 26;
            ch |= IntStep(x, y, w, "벽 기습 확률 %", ref EventTuning.WallBurstPct, 2); y += 26;
            ch |= IntStep(x, y, w, "빈 방 기습 확률 %", ref EventTuning.RoomAmbushPct, 2); y += 28;
            if (ch) EventTuning.Save();
            if (Button(new Rect(x, y, w, 24), "기본값으로", col, true, tinyC)) EventTuning.ResetDefaults();
        }

        void Stepper(float x, float y, float w, string label, System.Action<int> shift)
        {
            GUI.Label(new Rect(x, y + 3, w - 110, 20), label, tiny);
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
            GUI.Label(new Rect(x, y + 2, w - 108, 20), label, tiny);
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
            var r = new Rect(300, 46, 320, Mathf.Min(devTab == 4 ? 550 : 730, vh - CardH - 60));
            Panel(r);
            Fill(new Rect(r.x, r.y, r.width, 3), new Color(0.3f, 1f, 0.5f));
            GUI.Label(new Rect(r.x + 10, r.y + 6, r.width - 20, 20), "<b>개발자 모드</b>  <color=#888888>(F1 닫기)</color>", small);
            float x = r.x + 10, y = r.y + 30, w = r.width - 20;
            float bw = (w - 6) / 3f;
            intStepIdx = 0;
            if (!DevAccess.Allowed) { DevOpen = false; return; }
            // 최상위: 바로 실행(일반 · 카드 · 처치 · 소환) / 수치 조정(이벤트 · 생성 · 몬스터)
            var tabs = new[] { "일반", "카드", "처치", "소환", "이벤트", "생성", "몬스터" };
            int group = devTab >= 4 ? 1 : 0;
            float gw = (w - 4) / 2f;
            if (Button(new Rect(x, y, gw, 26), "<b>바로 실행</b>", group == 0 ? new Color(0.3f, 0.45f, 0.65f) : new Color(0.2f, 0.2f, 0.26f), true, smallC)) { if (group != 0) { devTab = 0; GUIUtility.keyboardControl = 0; } }
            if (Button(new Rect(x + gw + 4, y, gw, 26), "<b>수치 조정</b>", group == 1 ? new Color(0.55f, 0.4f, 0.2f) : new Color(0.2f, 0.2f, 0.26f), true, smallC)) { if (group != 1) { devTab = 4; GUIUtility.keyboardControl = 0; } }
            y += 30;
            int t0 = group == 0 ? 0 : 4, t1 = group == 0 ? 4 : 7;
            bw = (w - 3 * (t1 - t0 - 1)) / (t1 - t0);
            for (int i = t0; i < t1; i++)
                if (Button(new Rect(x + (bw + 3) * (i - t0), y, bw, 22), tabs[i], devTab == i ? new Color(0.25f, 0.5f, 0.3f) : new Color(0.22f, 0.22f, 0.28f), true, tinyC)) { devTab = i; GUIUtility.keyboardControl = 0; }
            y += 28;
            var col = new Color(0.22f, 0.32f, 0.3f);
            if (devTab == 0)
            {
                float hw = (w - 4) / 2f;
                if (Button(new Rect(x, y, w, 26), GM.DevReveal ? "맵 전체 보기: 켬" : "맵 전체 보기: 끔", GM.DevReveal ? new Color(0.25f, 0.55f, 0.3f) : col, true, smallC)) GM.DevToggleReveal();
                y += 30;
                if (Button(new Rect(x, y, hw, 26), "골드 +10", col, true, smallC)) GM.DevAddGold(10);
                if (Button(new Rect(x + hw + 4, y, hw, 26), "골드 +100", col, true, smallC)) GM.DevAddGold(100);
                y += 30;
                var gcol = new Color(0.36f, 0.24f, 0.48f);
                if (Button(new Rect(x, y, hw, 26), "다운잼 +10", gcol, true, smallC)) GM.DevAddGems(10);
                if (Button(new Rect(x + hw + 4, y, hw, 26), "다운잼 +100", gcol, true, smallC)) GM.DevAddGems(100);
                y += 30;
                float tw = (w - 8) / 3f;
                var rcol = new Color(0.3f, 0.28f, 0.22f);
                if (Button(new Rect(x, y, tw, 26), "목재 +10", rcol, true, tinyC)) GM.DevAddRes(10, 0, 0);
                if (Button(new Rect(x + tw + 4, y, tw, 26), "석재 +10", rcol, true, tinyC)) GM.DevAddRes(0, 10, 0);
                if (Button(new Rect(x + (tw + 4) * 2, y, tw, 26), "마정석 +10", rcol, true, tinyC)) GM.DevAddRes(0, 0, 10);
                y += 30;
                if (Button(new Rect(x, y, hw, 26), "선택 유닛 AP +5", col, GM.CanControl, smallC)) GM.DevGiveAp(5);
                if (Button(new Rect(x + hw + 4, y, hw, 26), "아군 전원 회복", col, true, smallC)) GM.DevHealAll();
                y += 30;
                var kc = new Color(0.5f, 0.22f, 0.2f);
                if (Button(new Rect(x, y, hw, 26), "클릭한 유닛 처치", kc, GM.CanControl, smallC)) GM.DevStartKillMode();
                if (Button(new Rect(x + hw + 4, y, hw, 26), "맵의 모든 적 처치", kc, GM.CanControl, smallC)) GM.DevKillAllEnemies(false);
                y += 30;
                if (Button(new Rect(x, y, hw, 26), "화면 안 적 (안개 포함)", kc, GM.CanControl, tinyC)) GM.DevKillOnScreen(false);
                if (Button(new Rect(x + hw + 4, y, hw, 26), "화면에 보이는 적만", kc, GM.CanControl, tinyC)) GM.DevKillOnScreen(true);
                y += 30;
                if (Button(new Rect(x, y, hw, 26), "보스 깨우기", col, GM.CanControl, smallC)) GM.DevWakeBoss();
                if (Button(new Rect(x + hw + 4, y, hw, 26), "추적자 소환", col, GM.CanControl, smallC)) GM.DevSpawnStalker();
                y += 30;
                if (Button(new Rect(x, y, hw, 26), "보물 획득", col, GM.CanControl && !GM.TreasureTaken, smallC)) GM.DevTakeTreasure();
                if (Button(new Rect(x + hw + 4, y, hw, 26), "턴 종료", col, GM.CanControl, smallC)) GM.EndTurn();
                y += 30;
                if (Button(new Rect(x, y, hw, 26), GameManager.DevInvincible ? "아군 무적: 켬" : "아군 무적: 끔", GameManager.DevInvincible ? new Color(0.25f, 0.55f, 0.3f) : col, true, smallC)) GM.DevToggleInvincible();
                if (Button(new Rect(x + hw + 4, y, hw, 26), GM.DevTeleportMode ? "순간이동: 칸 클릭" : "유닛 순간이동", GM.DevTeleportMode ? new Color(0.45f, 0.3f, 0.6f) : col, GM.CanControl, smallC)) GM.DevStartTeleport();
                y += 30;
                var wc = new Color(0.5f, 0.3f, 0.2f);
                bool multi = GM.Map != null && GM.Map.MultiFloor;
                if (Button(new Rect(x, y, hw, 26), $"웜 예고 ({GenTuning.WormWarn}턴 뒤)", wc, GM.CanControl && multi, tinyC)) GM.DevWormWarn();
                if (Button(new Rect(x + hw + 4, y, hw, 26), "웜 지금 지나가기", wc, GM.CanControl && multi, tinyC)) GM.DevWormNow();
                y += 28;
                GUI.Label(new Rect(x, y, w, 18), multi ? $"<color=#aaaaaa>거대 웜: {GM.WormCount}/{GenTuning.WormMax}번 · 다음 {(GM.WormTurnsLeft > 0 ? $"{GM.WormTurnsLeft}턴 뒤 (예고 중)" : $"{GM.WormNextTurn}턴")}</color>" : "<color=#888888>거대 웜: 다층 던전에서만</color>", tiny);
                return;
            }

            if (devTab == 4) { DrawDevEvents(x, y, w); return; }
            var area = new Rect(x, y, w, r.yMax - y - 8);
            if (devTab == 5) { DrawDevGen(area); return; }
            if (devTab == 6) { DrawDevMonsters(area); return; }
            if (devTab == 1)
            {
                var cards = new List<CardDef>(Database.Cards.Values);
                var view = new Rect(0, 0, w - 18, cards.Count * 28);
                devScroll = GUI.BeginScrollView(area, devScroll, view);
                for (int i = 0; i < cards.Count; i++)
                {
                    var c = cards[i];
                    if (Button(new Rect(0, i * 28, view.width, 25), $"{c.Name}  <color=#aaaaaa>{CardTypeName(c.Type)} · {c.Cost}골드</color>", CardColor(c.Type) * 0.6f, true, smallC))
                        GM.DevGiveCard(c.Id);
                }
                GUI.EndScrollView();
                return;
            }

            if (devTab == 3)
            {
                float tw = (w - 8) / 3f;
                var teams = new[] { Team.Enemy, Team.Player, Team.Neutral };
                var tn = new[] { "적", "아군", "중립" };
                for (int i = 0; i < 3; i++)
                    if (Button(new Rect(x + (tw + 4) * i, y, tw, 22), tn[i], devSpawnTeam == teams[i] ? new Color(0.25f, 0.5f, 0.3f) : new Color(0.22f, 0.22f, 0.28f), true, tinyC))
                        devSpawnTeam = teams[i];
                area = new Rect(x, y + 26, w, r.yMax - y - 34);
                var defs = new List<UnitDef>(Database.Units.Values);
                defs.RemoveAll(d => d.IsPortal);
                var vs = new Rect(0, 0, w - 18, defs.Count * 28);
                devScroll = GUI.BeginScrollView(area, devScroll, vs);
                for (int i = 0; i < defs.Count; i++)
                {
                    var d = defs[i];
                    string kind = d.IsBuilding ? "건물" : d.IsObstacle ? "방해물" : d.Npc != NpcKind.None ? "NPC" : "유닛";
                    if (Button(new Rect(0, i * 28, vs.width, 25), $"{d.Name}  <color=#aaaaaa>{kind} · {d.Id}</color>", new Color(0.22f, 0.3f, 0.4f), GM.CanControl, smallC))
                        GM.DevBeginSpawn(d, devSpawnTeam);
                }
                GUI.EndScrollView();
                return;
            }

            var types = GM.DevEnemyTypes();
            var v2 = new Rect(0, 0, w - 18, Mathf.Max(1, types.Count) * 28);
            devScroll = GUI.BeginScrollView(area, devScroll, v2);
            if (types.Count == 0) GUI.Label(new Rect(0, 0, v2.width, 24), "남은 적이 없습니다.", small);
            for (int i = 0; i < types.Count; i++)
            {
                var def = Database.Unit(types[i].Key);
                if (Button(new Rect(0, i * 28, v2.width, 25), $"{def?.Name ?? types[i].Key} ×{types[i].Value} — 모두 처치", new Color(0.45f, 0.2f, 0.18f), GM.CanControl, smallC))
                    GM.DevKillType(types[i].Key);
            }
            GUI.EndScrollView();
        }

        // ── 메뉴 (Esc) ────────────────────────────────────
        enum MenuPage { Main, Save, Load, Settings, Achievements, ConfirmTitle, ConfirmQuit, ConfirmNew, ConfirmCamp }
        MenuPage menuPage;
        Vector2 achScroll;

        void DrawMenu()
        {
            if (!MenuOpen) { menuPage = MenuPage.Main; return; }
            Fill(new Rect(0, 0, vw, vh), new Color(0, 0, 0, 0.6f));
            Block(new Rect(0, 0, vw, vh));
            float w = menuPage == MenuPage.Achievements ? 520f : 400f;
            float h = menuPage switch
            {
                MenuPage.Main => 516f,
                MenuPage.Save or MenuPage.Load => 120f + SaveSystem.SlotCount * 50f,
                MenuPage.Settings => 538f,
                MenuPage.Achievements => Mathf.Min(560f, vh - 80f),
                _ => 180f,
            };
            var r = new Rect(vw / 2f - w / 2f, vh / 2f - h / 2f, w, h);
            Fill(r, new Color(0.07f, 0.06f, 0.09f, 0.98f));
            Fill(new Rect(r.x, r.y, r.width, 4), Gold);
            float x = r.x + 30, y = r.y + 18, bw = w - 60;
            var mainCol = new Color(0.25f, 0.28f, 0.38f);

            switch (menuPage)
            {
                case MenuPage.Main:
                    Shadow(new Rect(r.x, y, w, 34), "일시 정지", bigC, Gold);
                    y += 52;
                    if (Button(new Rect(x, y, bw, 36), "계속하기  [Esc]", new Color(0.25f, 0.45f, 0.8f))) MenuOpen = false;
                    y += 42;
                    if (Button(new Rect(x, y, bw, 36), "저장하기", mainCol, GM.CanSave)) menuPage = MenuPage.Save;
                    y += 42;
                    if (Button(new Rect(x, y, bw, 36), "불러오기", mainCol)) menuPage = MenuPage.Load;
                    y += 42;
                    if (Button(new Rect(x, y, bw, 36), "설정 / 오디오", mainCol)) menuPage = MenuPage.Settings;
                    y += 42;
                    if (Button(new Rect(x, y, bw, 36), $"업적  <color=#ffd34d>{Achievements.UnlockedCount}/{Achievements.All.Length}</color>", mainCol)) menuPage = MenuPage.Achievements;
                    y += 42;
                    if (Button(new Rect(x, y, bw, 36), "새 던전", new Color(0.35f, 0.28f, 0.4f))) menuPage = MenuPage.ConfirmNew;
                    y += 42;
                    if (Button(new Rect(x, y, bw, 36), "캠프로 귀환  <color=#aaaaaa>(자원 50%)</color>", new Color(0.25f, 0.38f, 0.25f))) menuPage = MenuPage.ConfirmCamp;
                    y += 42;
                    if (Button(new Rect(x, y, bw, 36), "타이틀 화면으로", new Color(0.35f, 0.28f, 0.22f))) menuPage = MenuPage.ConfirmTitle;
                    y += 42;
                    if (Button(new Rect(x, y, bw, 36), "바탕화면으로 (게임 종료)", new Color(0.5f, 0.22f, 0.2f))) menuPage = MenuPage.ConfirmQuit;
                    break;

                case MenuPage.Save:
                case MenuPage.Load:
                {
                    bool save = menuPage == MenuPage.Save;
                    Shadow(new Rect(r.x, y, w, 30), save ? "저장하기" : "불러오기", title, Gold);
                    y += 40;
                    for (int i = 0; i < SaveSystem.SlotCount; i++)
                    {
                        if (save && i == SaveSystem.AutoSlot) continue;
                        string sum = SaveSystem.Summary(i);
                        string name = i == SaveSystem.AutoSlot ? "자동 저장" : $"슬롯 {i}";
                        string txt = $"<b>{name}</b>   <color=#aaaaaa>{sum ?? "비어 있음"}</color>";
                        bool en = save ? GM.CanSave : sum != null;
                        if (Button(new Rect(x, y, bw, 42), txt, mainCol, en, smallC))
                        {
                            if (save) { GM.SaveGame(i); }
                            else if (GM.LoadGame(i)) MenuOpen = false;
                        }
                        y += 50;
                    }
                    if (Button(new Rect(x, r.yMax - 46, bw, 32), "뒤로", new Color(0.3f, 0.3f, 0.35f))) menuPage = MenuPage.Main;
                    break;
                }

                case MenuPage.Settings:
                {
                    Shadow(new Rect(r.x, y, w, 30), "설정 / 오디오", title, Gold);
                    y += 42;
                    AudioManager.MasterVolume = Slider(new Rect(x, y, bw, 28), "전체 음량", AudioManager.MasterVolume); y += 36;
                    AudioManager.BgmVolume = Slider(new Rect(x, y, bw, 28), "배경음", AudioManager.BgmVolume); y += 36;
                    AudioManager.SfxVolume = Slider(new Rect(x, y, bw, 28), "효과음", AudioManager.SfxVolume); y += 44;
                    bool changed = false;
                    changed |= Toggle(new Rect(x, y, bw, 28), "화면 효과 (색수차/비네트)", ref GameManager.UsePostFx); y += 34;
                    changed |= Toggle(new Rect(x, y, bw, 28), "피격 흐림 효과", ref GameManager.UseHitBlur); y += 34;
                    changed |= Toggle(new Rect(x, y, bw, 28), "화면 흔들림", ref GameManager.ScreenShake); y += 34;
                    changed |= Toggle(new Rect(x, y, bw, 28), "적 클릭 = 마지막 공격 반복", ref GameManager.RepeatLastAttack); y += 34;
                    changed |= Toggle(new Rect(x, y, bw, 28), "  AP 부족 시 일반 공격으로 대체", ref GameManager.RepeatFallbackBasic); y += 34;
                    changed |= Toggle(new Rect(x, y, bw, 28), "턴 종료 확인: AP가 남은 유닛도 표시", ref GameManager.ConfirmLeftoverAp); y += 34;
                    bool touchUi = TouchInput.ForceButtons;
                    if (Toggle(new Rect(x, y, bw, 28), "터치 화면 버튼 항상 표시", ref touchUi)) TouchInput.ForceButtons = touchUi;
                    y += 34;
                    if (changed) GM.SaveSettings();
                    if (Button(new Rect(x, r.yMax - 46, bw, 32), "뒤로", new Color(0.3f, 0.3f, 0.35f))) { PlayerPrefs.Save(); menuPage = MenuPage.Main; }
                    break;
                }

                case MenuPage.Achievements:
                {
                    Shadow(new Rect(r.x, y, w, 30), $"업적  {Achievements.UnlockedCount}/{Achievements.All.Length}", title, Gold);
                    y += 40;
                    var area = new Rect(x, y, bw, r.yMax - 60 - y);
                    var view = new Rect(0, 0, bw - 18, Achievements.All.Length * 46);
                    achScroll = GUI.BeginScrollView(area, achScroll, view);
                    for (int i = 0; i < Achievements.All.Length; i++)
                    {
                        var a = Achievements.All[i];
                        bool has = Achievements.Has(a.Id);
                        var row = new Rect(0, i * 46, view.width, 42);
                        Fill(row, has ? new Color(0.28f, 0.24f, 0.1f) : new Color(0.13f, 0.13f, 0.16f));
                        if (has) Fill(new Rect(row.x, row.y, 4, row.height), Gold);
                        string prog = a.CounterKey != null && !has ? $"  <color=#888888>({Mathf.Min(Achievements.Counter(a), a.Goal)}/{a.Goal})</color>" : "";
                        GUI.Label(new Rect(row.x + 12, row.y + 3, row.width - 20, 20), has ? $"<color=#ffd34d><b>{a.Name}</b></color>" : $"<color=#888888><b>{a.Name}</b></color>", small);
                        GUI.Label(new Rect(row.x + 12, row.y + 21, row.width - 20, 18), $"<color={(has ? "#dddddd" : "#777777")}>{a.Desc}</color>{prog}", tiny);
                    }
                    GUI.EndScrollView();
                    if (Button(new Rect(x, r.yMax - 46, bw, 32), "뒤로", new Color(0.3f, 0.3f, 0.35f))) menuPage = MenuPage.Main;
                    break;
                }

                default:
                {
                    string q = menuPage == MenuPage.ConfirmQuit ? "게임을 종료할까요?" : menuPage == MenuPage.ConfirmTitle ? "타이틀 화면으로 돌아갈까요?"
                        : menuPage == MenuPage.ConfirmCamp ? "던전을 포기하고 캠프로 돌아갈까요?" : "새 던전을 시작할까요?";
                    Shadow(new Rect(r.x, y + 10, w, 30), q, labelC, Color.white);
                    GUI.Label(new Rect(r.x, y + 42, w, 20), "<color=#aaaaaa>저장하지 않은 진행은 사라집니다.</color>", smallC);
                    float hb = (bw - 10) / 2f;
                    if (Button(new Rect(x, r.yMax - 56, hb, 36), "예", new Color(0.55f, 0.25f, 0.2f)))
                    {
                        var page = menuPage;
                        MenuOpen = false;
                        menuPage = MenuPage.Main;
                        if (page == MenuPage.ConfirmQuit) QuitGame();
                        else if (page == MenuPage.ConfirmTitle) { Time.timeScale = 1f; SceneLoader.Load(SceneLoader.TitleScene); }
                        else if (page == MenuPage.ConfirmCamp) GM.ReturnToCamp();
                        else GM.NewGame();
                    }
                    if (Button(new Rect(x + hb + 10, r.yMax - 56, hb, 36), "아니요", new Color(0.3f, 0.3f, 0.35f))) menuPage = MenuPage.Main;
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

        float Slider(Rect r, string name, float v)
        {
            GUI.Label(new Rect(r.x, r.y + 4, 110, 20), name, small);
            var bar = new Rect(r.x + 110, r.y + 10, r.width - 170, 8);
            Fill(bar, new Color(0.2f, 0.2f, 0.25f));
            Fill(new Rect(bar.x, bar.y, bar.width * v, bar.height), Gold);
            Fill(new Rect(bar.x + bar.width * v - 4, bar.y - 5, 8, 18), Color.white);
            GUI.Label(new Rect(r.xMax - 50, r.y + 4, 50, 20), $"{Mathf.RoundToInt(v * 100)}%", smallR);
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
            var box = new Rect(r.x, r.y + 4, 20, 20);
            Fill(box, new Color(0.2f, 0.2f, 0.25f));
            if (v) Fill(new Rect(box.x + 4, box.y + 4, 12, 12), Gold);
            GUI.Label(new Rect(r.x + 30, r.y + 4, r.width - 30, 20), name, small);
            if (GUI.Button(r, GUIContent.none, GUIStyle.none)) { v = !v; AudioManager.Sfx(Sounds.Click, 0.5f); return true; }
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
            var r = new Rect(vw / 2f - 170, 104, 340, 52);
            Fill(r, new Color(0.12f, 0.1f, 0.05f, 0.95f));
            Frame(r, Gold, 2f);
            GUI.Label(new Rect(r.x + 14, r.y + 6, r.width - 28, 20), "<color=#ffd34d><b>업적 달성!</b></color>  " + a.Name, label);
            GUI.Label(new Rect(r.x + 14, r.y + 28, r.width - 28, 18), $"<color=#cccccc>{a.Desc}</color>", tiny);
            GUI.color = old;
        }
    
        // ── 다운잼 (유지비) ───────────────────────────────
        /// <summary>선택한 아군 유닛/건물 아래 붙는 유지비 줄: 유지비 · 굶주림 · [자동 지급] [우선].</summary>
        float DrawUpkeepStrip(float top)
        {
            var u = GM.Selected;
            if (u == null || u.Dead || !u.IsPlayer) return top;
            int cost = GM.UpkeepOf(u);
            if (cost <= 0 && u.Starve <= 0 && u.Hunger <= 0) return top;
            bool hungry = u.Starve > 0 || u.Hunger > 0;
            var r = new Rect(10, top + 4, 280, hungry ? 50 : 30);
            Panel(r);
            Fill(new Rect(r.x, r.y, 4, r.height), GameManager.GemColor);
            string st = u.Starve > 0 ? $"  <color=#ff8ab0>굶주림 {u.Starve}/{Database.StarveMax} (-{u.Starve * 10}%)</color>"
                : u.Hunger > 0 ? $"  <color=#d0b0ff>배고픔 {u.Hunger}/{Database.StarveGrace}</color>" : "";
            GUI.Label(new Rect(r.x + 10, r.y + 6, 160, 20), $"<color=#d9b3ff>유지비 {cost}</color><size=11><color=#9a8ab0>/턴</color></size>{st}", small);
            var auto = new Rect(r.xMax - 112, r.y + 4, 62, 22);
            if (Button(auto, u.AutoFeed ? "자동 지급" : "<color=#ff9a9a>지급 안 함</color>", u.AutoFeed ? new Color(0.3f, 0.22f, 0.42f) : new Color(0.35f, 0.15f, 0.18f), true, tinyC))
                GM.ToggleAutoFeed(u);
            if (auto.Contains(Event.current.mousePosition)) uiTip = "매 턴 시작에 이 유닛에게 다운잼을 자동으로 줄지 정합니다. 끄면 굶주립니다 (아껴 쓰고 싶은 유닛만 먹이기).";
            var first = new Rect(r.xMax - 46, r.y + 4, 40, 22);
            if (Button(first, u.FeedFirst ? "<b>우선</b>" : "우선", u.FeedFirst ? new Color(0.55f, 0.42f, 0.15f) : new Color(0.22f, 0.22f, 0.28f), true, tinyC))
                GM.ToggleFeedFirst(u);
            if (first.Contains(Event.current.mousePosition)) uiTip = "다운잼이 모자랄 때 이 유닛이 먼저 받습니다.";
            if (hungry)
            {
                GUI.Label(new Rect(r.x + 10, r.y + 28, 170, 18), u.Starve > 0
                    ? $"<color=#aaaaaa>회복 {u.StarveRecover}/{Database.StarveRecoverTurns}턴 먹으면 1단계</color>"
                    : $"<color=#aaaaaa>{Database.StarveGrace - u.Hunger + 1}턴 더 못 먹으면 굶주림</color>", tiny);
                int c = Mathf.Max(1, cost);
                if (Button(new Rect(r.xMax - 112, r.y + 27, 106, 20), $"지금 먹이기 ({c})", new Color(0.3f, 0.22f, 0.42f), GM.Gems >= c && GM.CanControl, tinyC))
                    GM.FeedNow(u);
            }
            return r.yMax;
        }

        Vector2 upkeepScroll;

        /// <summary>U: 모든 아군의 유지비 / 굶주림 / 자동 지급 설정.</summary>
        void DrawUpkeepPanel()
        {
            if (!GM.UpkeepOpen) return;
            var list = GM.Units.FindAll(x => !x.Dead && x.IsPlayer && (GM.UpkeepOf(x) > 0 || x.Starve > 0 || x.Hunger > 0));
            list.Sort((a, b) => b.FeedFirst != a.FeedFirst ? b.FeedFirst.CompareTo(a.FeedFirst) : GM.UpkeepOf(b).CompareTo(GM.UpkeepOf(a)));
            float rowH = 26f;
            float h = Mathf.Min(vh - 220, 96 + list.Count * rowH);
            var r = new Rect(vw / 2f - 230, 70, 460, h);
            Panel(r);
            Fill(new Rect(r.x, r.y, r.width, 3), GameManager.GemColor);
            int total = GM.TotalUpkeep;
            GUI.Label(new Rect(r.x + 14, r.y + 8, 300, 24), $"<b>다운잼 유지비</b>  <color=#d9b3ff>보유 {GM.Gems}</color> · 이번 턴 필요 <color={(GM.Gems >= total ? "#b9a0d8" : "#ff7a7a")}>{total}</color>", label);
            if (Button(new Rect(r.xMax - 84, r.y + 8, 72, 24), "닫기 [U]", new Color(0.3f, 0.25f, 0.35f), true, tinyC)) GM.UpkeepOpen = false;
            GUI.Label(new Rect(r.x + 14, r.y + 34, r.width - 28, 34),
                $"<color=#aaaaaa>매 턴 시작에 본진 샘 +{Database.GemIncome}, 그다음 '우선' → 비싼 순으로 나눠 줍니다. 못 받아도 {Database.StarveGrace}턴은 배고픔만, 그 뒤로 굶주림(-10%/단계), {Database.StarveMax}단계면 소멸. 다시 먹어도 {Database.StarveRecoverTurns}턴에 1단계씩 회복.</color>", tinyWrap);
            var area = new Rect(r.x + 8, r.y + 72, r.width - 16, r.height - 80);
            var view = new Rect(0, 0, area.width - 16, list.Count * rowH);
            upkeepScroll = GUI.BeginScrollView(area, upkeepScroll, view);
            for (int i = 0; i < list.Count; i++)
            {
                var u = list[i];
                var row = new Rect(0, i * rowH, view.width, rowH - 2);
                Fill(row, i % 2 == 0 ? new Color(0.12f, 0.11f, 0.15f) : new Color(0.1f, 0.09f, 0.12f));
                if (u.Grade > 0) Fill(new Rect(row.x, row.y, 3, row.height), Grades.Color(u.Grade));
                string name = u.Grade > 0 ? $"{u.Def.Name} <size=10>{Grades.Tag(u.Grade)}</size>" : u.Def.Name;
                GUI.Label(new Rect(row.x + 8, row.y + 3, 150, 20), name, small);
                GUI.Label(new Rect(row.x + 160, row.y + 3, 50, 20), $"<color=#d9b3ff>{GM.UpkeepOf(u)}</color>", small);
                GUI.Label(new Rect(row.x + 196, row.y + 3, 100, 20), u.Starve > 0 ? $"<color=#ff8ab0>굶주림 {u.Starve}</color>"
                    : u.Hunger > 0 ? $"<color=#d0b0ff>배고픔 {u.Hunger}/{Database.StarveGrace}</color>" : "<color=#7a9a7a>건강</color>", small);
                if (Button(new Rect(row.xMax - 168, row.y + 2, 74, 20), u.AutoFeed ? "자동 지급" : "<color=#ff9a9a>지급 안 함</color>",
                        u.AutoFeed ? new Color(0.3f, 0.22f, 0.42f) : new Color(0.35f, 0.15f, 0.18f), true, tinyC))
                    GM.ToggleAutoFeed(u);
                if (Button(new Rect(row.xMax - 90, row.y + 2, 40, 20), u.FeedFirst ? "<b>우선</b>" : "우선",
                        u.FeedFirst ? new Color(0.55f, 0.42f, 0.15f) : new Color(0.22f, 0.22f, 0.28f), true, tinyC))
                    GM.ToggleFeedFirst(u);
                if (Button(new Rect(row.xMax - 46, row.y + 2, 42, 20), "보기", new Color(0.22f, 0.26f, 0.32f), true, tinyC))
                {
                    GM.Select(u);
                    GM.PanCameraTo(u.Pos);
                }
            }
            GUI.EndScrollView();
        }
    }
}
