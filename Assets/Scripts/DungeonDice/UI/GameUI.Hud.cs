using System.Collections.Generic;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 전투 화면 HUD. 틀은 최소로, 글자는 화면 위에 바로 얹는다.
    /// 왼쪽 위 = 층 · 턴 · 자원, 위 가운데 = 보스 게이지, 오른쪽 위 = 지도 · 목표 · 시너지,
    /// 왼쪽 = 아군 초상, 왼쪽 아래 = 고른 유닛, 가운데 아래 = 손패, 오른쪽 아래 = 장비 칸 · 턴 종료.
    /// </summary>
    public partial class GameUI
    {
        const float Edge = 34f;                       // 화면 가장자리 여백
        const float MapW = 210f, MapH = 186f;         // 지도 틀
        const float MinimapBottom = 30f + MapH + 26f; // 지도와 층 단추 아래
        const float RightW = 273f;                    // 오른쪽 아래 묶음 폭
        float rightY = MinimapBottom;                 // 오른쪽 열에서 다음 글이 놓일 y

        // 손패 자리: 왼쪽 아래 유닛 칸과 오른쪽 아래 장비 칸 사이
        float HandLeftEdge => vw >= 1500f ? 548f : vw * 0.36f;
        float HandRightEdge => vw - Edge - RightW - 14f;
        float HandMid => (HandLeftEdge + HandRightEdge) / 2f;

        GUIStyle place, name, nameC, sub, subC, subR, body, bodyR, bodyWrap, num;

        void InitHudStyles()
        {
            place = UiTex.Carved(new GUIStyle(label) { fontSize = 29, alignment = TextAnchor.MiddleLeft });
            name = UiTex.Carved(new GUIStyle(label) { fontSize = 27, alignment = TextAnchor.MiddleLeft });
            nameC = new GUIStyle(name) { alignment = TextAnchor.MiddleCenter };
            sub = new GUIStyle(label) { fontSize = 15, alignment = TextAnchor.MiddleLeft };
            subC = new GUIStyle(sub) { alignment = TextAnchor.MiddleCenter };
            subR = new GUIStyle(sub) { alignment = TextAnchor.MiddleRight };
            body = new GUIStyle(label) { fontSize = 16, alignment = TextAnchor.MiddleLeft };
            bodyR = new GUIStyle(body) { alignment = TextAnchor.MiddleRight };
            bodyWrap = new GUIStyle(label) { fontSize = 15, wordWrap = true, alignment = TextAnchor.UpperLeft };
            num = new GUIStyle(label) { fontSize = 18, alignment = TextAnchor.MiddleCenter };
        }

        /// <summary>글자가 읽히게 네 귀퉁이와 아래를 어둡게.</summary>
        void DrawShades()
        {
            if (Event.current.type != EventType.Repaint) return;
            UiSkin.FadeV(new Rect(0, vh - 230, vw, 230), new Color(0, 0, 0, 0.8f));
            UiSkin.Glow(new Rect(-560, vh - 330, 1120, 660), new Color(0, 0, 0, 0.85f));
            UiSkin.Glow(new Rect(vw - 480, vh - 350, 960, 700), new Color(0, 0, 0, 0.85f));
            UiSkin.Glow(new Rect(vw - 480, -400, 960, 1000), new Color(0, 0, 0, 0.85f));
            UiSkin.Glow(new Rect(-460, -300, 920, 600), new Color(0, 0, 0, 0.8f));
            UiSkin.Glow(new Rect(vw / 2f - 420, -130, 840, 270), new Color(0, 0, 0, 0.6f));
        }

        // ── 왼쪽 위: 층 · 턴 · 자원 ───────────────────────
        /// <summary>층 이름: B1 → 지하 1층, 1F → 1층.</summary>
        string PlaceName(int f)
        {
            string n = GM.FloorSystem.FloorName(f);
            if (string.IsNullOrEmpty(n)) return "던전";
            return n[0] == 'B' ? $"지하 {n.Substring(1)}층" : n.EndsWith("F") ? $"{n.Substring(0, n.Length - 1)}층" : n;
        }

        float Res(float x, float y, string icon, string text, Color c)
        {
            x += UiSkin.IconAt(x, y, icon) + 7f;
            var g = new GUIContent(Loc.T(text));
            float w = body.CalcSize(g).x;
            Shadow(new Rect(x, y - 13f, w + 6f, 26f), text, body, c);
            return x + w + 20f;
        }

        void DrawTopBar()
        {
            var mp = Event.current.mousePosition;
            float x = 37f;
            Shadow(new Rect(x, 22, 420, 40), PlaceName(GM.FloorSystem.ViewFloor), place, UiTex.TextHi);
            Block(new Rect(x, 22, 230, 40));

            // 턴 · 낮밤 · 시간
            var day = GM.DayNightSystem;
            bool late = GM.RunEventSystem.TimeLimitOn && GM.RunEventSystem.PlayTime >= Database.RunWarnMinutes * 60f;
            string clock = late ? $"<color=#e0563a>남은 {RunEventSystem.FormatTime(GM.RunEventSystem.RunTimeLeft)}</color>" : RunEventSystem.FormatTime(GM.RunEventSystem.PlayTime);
            string phase = GM.Phase switch
            {
                GamePhase.Player => "",
                GamePhase.Enemy => " · <color=#e0563a>적의 턴</color>",
                GamePhase.Victory => GM.Escaped ? " · <color=#dba653>탈출!</color>" : " · <color=#dba653>클리어!</color>",
                _ => " · <color=#e0563a>패배</color>",
            };
            string head = $"{GM.Turn}턴";
            string time = day.IsNight ? $"<color=#9db4c4>밤 {day.TurnsLeftInPhase}</color>" : $"낮 {day.TurnsLeftInPhase}";
            var line = new Rect(x + 1, 62, 400, 22);
            Shadow(line, $"{head} · {time} · {clock}{phase}", sub, UiTex.Muted);
            if (new Rect(line.x, line.y, 110, line.height).Contains(mp)) uiTip = day.TimeEffectsText();
            else if (new Rect(line.x + 110, line.y, 80, line.height).Contains(mp))
                uiTip = GM.RunEventSystem.TimeLimitOn
                    ? $"타임 어택: {Database.RunWarnMinutes:0}분에 경고, {Database.RunLimitMinutes:0}분이 되면 던전이 무너져 자동 귀환 (자원 50%)\n보스는 {GenTuning.BossWakeMinutes}분이 지나면 시간만으로도 깨어납니다."
                    : $"플레이 타임 (메뉴가 열려 있는 동안은 멈춤)\n시간 제한은 없습니다. 한 판은 약 {Database.TargetRunMinutes:0}분 안에 깰 수 있는 분량입니다.";

            // 자원
            float rx = 34f, ry = 103f;
            var c = UiTex.TextCol;
            float g1 = Res(rx, ry, "g_coin_l", $"{GM.Gold}" + (GM.CardSystem.NextIncome > 0 ? $" <color=#a9b566>+{GM.CardSystem.NextIncome}</color>" : ""), c);
            if (new Rect(rx, ry - 14, g1 - rx, 28).Contains(mp)) uiTip = $"골드 {GM.Gold}" + (GM.CardSystem.NextIncome > 0 ? $"  <color=#a3e635>(+{GM.CardSystem.NextIncome})</color>" : "") + $"\n<color=#aaaaaa>보너스 {GM.BonusCardsThisTurn}/{Database.MaxBonusCardsPerTurn}</color>";
            float end = g1;
            if (Meta.ResourcesEnabled)
            {
                end = Res(end, ry, "g_wood_l", $"{GM.RunEventSystem.RunWood}", c);
                end = Res(end, ry, "g_stone_l", $"{GM.RunEventSystem.RunStone}", c);
                end = Res(end, ry, "g_gem_l", $"{GM.RunEventSystem.RunCrystal}", c);
                if (new Rect(g1, ry - 14, end - g1, 28).Contains(mp))
                    uiTip = "던전 자원 — 판이 끝나면 캠프로 가져가 건물을 짓고 강화합니다.\n승리: 100% · 패배/중도 귀환: 50%\n처치·상자·방해물·둥지·웨이브 격퇴·상인 구출로 얻습니다.";
            }
            Block(new Rect(rx, ry - 14, end - rx, 28));

            // 본진 · 적 · 웨이브
            string portal = GM.PortalUnit != null && !GM.PortalUnit.Dead ? $"{GM.PortalUnit.Hp}/{GM.PortalUnit.MaxHp}" : "<color=#ff6060>파괴</color>";
            int idle = GM.WorldSystem.TurnsWithoutFight, eta = GM.RunEventSystem.WaveEta, alive = GM.RunEventSystem.WaveUnitsAlive;
            string info = $"야영지 {portal} · 적 {GM.EnemyCount}";
            if (GM.TreasureTaken) info += " · <color=#ffb855>보물 획득</color>";
            if (eta >= 0) info += $" · <color=#ff7a5a>웨이브 {(eta == 0 ? "곧" : eta + "턴")}</color>";
            if (alive > 0) info += $" · <color=#ff7a5a>행군 {alive}</color>";
            if (GM.WorldSystem.Stalker != null) info += " · <color=#c080ff>추적자 출현!</color>";
            else if (idle >= Database.StalemateWarn) info += $" · <color=#c080ff>대치 {idle}/{Database.StalemateTurns}턴</color>";
            Shadow(new Rect(x + 1, 122, 460, 22), info, sub, UiTex.Muted);

            if (GM.TacticsSystem.GemsOn)
            {
                // 다운잼 (유지비) — 클릭하면 유지비 설정 창
                var gemRect = new Rect(x - 2, 148, 170, 28);
                int upkeep = GM.TacticsSystem.TotalUpkeep;
                bool shortGems = GM.TacticsSystem.Gems < upkeep;
                if (SpecButton(gemRect, $"<color=#d9b3ff>다운잼 {GM.TacticsSystem.Gems}</color> <color={(shortGems ? "#ff7a7a" : "#b9a0d8")}>-{upkeep}/턴</color>", GM.TacticsSystem.UpkeepOpen))
                    GM.TacticsSystem.UpkeepOpen = !GM.TacticsSystem.UpkeepOpen;
                if (gemRect.Contains(mp))
                    uiTip = $"다운잼 — 유닛/건물의 유지비. 매 턴 시작에 자동으로 나눠 줍니다 (이번 턴 +{GM.TacticsSystem.GemsGainedThisTurn}).\n" +
                            $"야영지의 다운잼 샘: 매 턴 +{Database.GemIncome}. 못 받은 유닛은 {Database.StarveGrace}턴까지 배고픔만, 그 뒤로 굶주림 1단계마다 체력·공격·방어 -10%, {Database.StarveMax}단계면 소멸. 다시 먹어도 {Database.StarveRecoverTurns}턴에 1단계씩만 회복.\n" +
                            "얻는 법: 몬스터 처치(가장 많이) · 퀘스트 · 상인 · 다운잼 주머니 카드 · 다운잼 결정/조각 채취\n클릭 / U: 누구에게 줄지 설정" +
                            (shortGems ? "\n<color=#ff7a7a>다음 턴 유지비가 모자랍니다!</color>" : "");
            }

            // 지도 왼쪽: 메뉴 · 화면 돌리기 · 기록
            float bx = vw - Edge - MapW - 52f, by = 30f;
            if (GlyphButton(new Rect(bx, by, 40, 40), "g_menu", "메뉴 (Esc)")) MenuOpen = true;
            if (GlyphButton(new Rect(bx, by + 48, 40, 40), "g_turnl", "카메라 왼쪽으로 돌리기 (Z)")) GM.BoardBuilder.RotateCamera(1);
            if (GlyphButton(new Rect(bx, by + 96, 40, 40), "g_turnr", "카메라 오른쪽으로 돌리기 (C)")) GM.BoardBuilder.RotateCamera(-1);
            if (GlyphButton(new Rect(bx, by + 144, 40, 40), "g_flag", "전투 기록", logOpen)) { logOpen = !logOpen; logScroll = 0; }
        }

        /// <summary>돌판 위 그림 단추.</summary>
        bool GlyphButton(Rect r, string glyph, string tip, bool on = false, bool enabled = true)
        {
            bool hover = enabled && r.Contains(Event.current.mousePosition);
            UiTex.ButtonFace(r, on, hover, enabled);
            UiSkin.Icon(r.center, glyph, enabled ? 1f : 0.45f);
            if (r.Contains(Event.current.mousePosition)) uiTip = tip;
            Block(r);
            return LocGUI.Button(r, GUIContent.none, GUIStyle.none) && enabled;
        }

        // ── 위 가운데: 보스 게이지 ────────────────────────
        /// <summary>보스 전투 중에는 보스 체력, 그 전에는 각성 게이지(처치 + 턴).</summary>
        void DrawBossBar()
        {
            // 분열하는 보스는 살아 있는 조각을 모두 더해 보여 준다
            var parts = GM.BossSystem.LivingBossParts();
            if (parts.Count == 0) return;
            Unit boss = parts[0];
            int hp = 0, partMax = 0, shield = 0, far = int.MaxValue;
            foreach (var u in parts)
            {
                hp += u.Hp; partMax += u.MaxHp; shield += u.Shield;
                int d = GM.PortalUnit != null && !GM.PortalUnit.Dead ? GM.Map.FloorDist(u.Pos, GM.PortalUnit.Pos) : 0;
                if (d < far) { far = d; boss = u; }
            }
            bool split = !boss.Def.Boss;
            int max = split ? Mathf.Max(partMax, Database.Unit(boss.SplitRoot).MaxHp) : boss.MaxHp;   // 조각이 줄어도 바가 도로 차오르지 않게
            float w = Mathf.Clamp(vw - 1000f, 240f, 467f);
            var r = new Rect((vw - w) / 2f, 37, w, 20);
            if (!GM.BossSystem.BossBattle) { DrawWakeGauge(r); return; }
            r.height = 24;
            float k = Mathf.Clamp01((float)hp / Mathf.Max(1, max));
            UiTex.Gauge(r, k, "fl_hp", true, UiTex.Crimson, shield > 0 ? (float)shield / Mathf.Max(1, max) : 0f);
            for (int i = 1; i <= 2; i++) Fill(new Rect(r.x + 5 + (r.width - 10) * i / 3f, r.y + 6, 1.7f, r.height - 12), new Color(0, 0, 0, 0.6f));
            UiSkin.Icon(new Vector2(r.x + 4, r.center.y), "i_skull");
            Shadow(new Rect(r.x, r.yMax + 6, w, 28), split ? $"{GM.BossSystem.BossName} (조각 {parts.Count})" : boss.Def.Name, nameC, UiTex.TextHi);
            Shadow(new Rect(r.x, r.y, w, r.height), $"{hp} / {max}", subC, UiTex.TextHi);
            string s = GM.BossSystem.BossState == BossPhase.Dormant
                ? "<color=#a0a0b0>잠들어 있음</color> — " + string.Join(" · ", GM.BossSystem.BossWakeParts())
                : GM.PortalUnit != null && !GM.PortalUnit.Dead
                    ? $"<color=#ff7050>진군 중</color> — 야영지까지 {far}칸" + (GM.Map.MultiFloor ? $" ({GM.Map.FloorName(GM.Map.FloorOf(boss.Pos))})" : "") : "";
            Shadow(new Rect(r.x - 120, r.yMax + 34, w + 240, 20), s, subC, UiTex.TextCol);
        }

        void DrawWakeGauge(Rect r)
        {
            float prog = GM.BossSystem.BossProgress;
            float kill = Mathf.Clamp01(GM.BossSystem.BossKillPart), turn = Mathf.Clamp01(GM.BossSystem.BossTurnPart);
            UiTex.Gauge(r, prog, "fl_boss", true, UiTex.Amber);
            // 처치 몫과 턴 몫의 경계
            if (kill > 0.02f && turn > 0.02f && kill < 0.98f) Fill(new Rect(r.x + 5 + (r.width - 10) * kill, r.y + 5, 1.7f, r.height - 10), new Color(0, 0, 0, 0.55f));
            float hx = r.x + 5 + (r.width - 10) * Mathf.Clamp01(prog);
            float beat = prog > 0.8f ? 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f) : 0f;
            if (beat > 0f) UiSkin.Glow(new Rect(hx - 46, r.center.y - 46, 92, 92), new Color(0.88f, 0.3f, 0.1f, 0.45f * beat));
            UiSkin.Icon(new Vector2(hx, r.center.y), "i_skull");
            Shadow(new Rect(r.x, r.yMax + 13, r.width, 22), $"보스 각성 <color=#e0563a>{Mathf.RoundToInt(prog * 100f)}%</color>", subC, UiTex.TextCol);
            if (new Rect(r.x - 10, r.y - 10, r.width + 20, 60).Contains(Event.current.mousePosition))
                uiTip = $"보스 각성 게이지\n처치: {GM.BossSystem.Kills}/{(GenTuning.BossWakeKills > 0 ? GenTuning.BossWakeKills.ToString() : "-")}\n턴: {Mathf.Max(0, GM.Turn - 1)}/{(GenTuning.BossWakeTurn > 0 ? GenTuning.BossWakeTurn.ToString() : "-")}\n두 몫의 합이 100%가 되면 보스 전투가 시작됩니다.\n가득 차거나 보스룸에 들어가면 {GM.BossSystem.BossName}이(가) 깨어남";
        }

        // ── 오른쪽 위: 지도 ───────────────────────────────
        Rect minimapRect;

        /// <summary>
        /// 양피지 지도. 클릭/드래그로 카메라 이동.
        /// 다층 던전이면 지금 보고 있는 층만 보여 주고, 아래 층 단추(B1/1F/2F)로 다른 층을 본다.
        /// </summary>
        void DrawMinimap()
        {
            DrawMapIn(new Rect(vw - Edge - MapW, 30, MapW, MapH), 13f);
        }

        /// <summary>양피지 지도를 틀 안에 그린다 (전투 화면의 작은 지도 · 장비 화면의 큰 지도).</summary>
        void DrawMapIn(Rect frame, float pad)
        {
            var tex = GM.FogSystem.Minimap;
            if (tex == null) return;
            var area = GM.FloorSystem.MinimapArea;
            float maxW = frame.width - 2f * pad, maxH = frame.height - 2f * pad;
            float s = Mathf.Min(maxW / area.width, maxH / area.height);
            float w = area.width * s, h = area.height * s;
            var r = new Rect(frame.center.x - w / 2f, frame.center.y - h / 2f, w, h);
            minimapRect = r;
            Block(frame);
            var paper = UiSkin.Tex("parch");
            var sheet = new Rect(frame.x + 5, frame.y + 5, frame.width - 10, frame.height - 10);
            if (paper != null) UiTex.Tex(sheet, paper, new Color(0.88f, 0.84f, 0.76f, 1f), ScaleMode.ScaleAndCrop);
            else Fill(sheet, new Color(0.45f, 0.39f, 0.29f));
            // 텍스처는 맵 전체 (아래가 0행): 이 층 영역만 잘라서 그린다
            float W = GM.Map.Width, H = GM.Map.Height;
            GUI.DrawTextureWithTexCoords(r, tex, new Rect(area.x / W, (H - area.yMax) / H, area.width / W, area.height / H), true);

            bool InArea(Vector2Int p) => area.Contains(p);
            Vector2 ToMini(Vector2Int p) => new Vector2(r.x + (p.x - area.x + 0.5f) * s, r.y + (p.y - area.y + 0.5f) * s);
            float dot = Mathf.Max(4f, s * 1.5f);
            var ink = new Color(0.09f, 0.05f, 0.03f, 0.95f);
            void Mark(Vector2Int at, float d, Color c)
            {
                if (!InArea(at)) return;
                var m = ToMini(at);
                Fill(new Rect(m.x - d / 2f - 1f, m.y - d / 2f - 1f, d + 2f, d + 2f), ink);
                Fill(new Rect(m.x - d / 2f, m.y - d / 2f, d, d), c);
            }

            // 웨이브 경로 (붉은 점) / 출발 지점
            foreach (var (spawn, path, spawned) in GM.RunEventSystem.WaveRoutes())
            {
                var pc = new Color(0.55f, 0.1f, 0.05f, spawned ? 0.6f : 0.95f);
                for (int i = 0; i < path.Count; i += 2)
                {
                    if (!InArea(path[i])) continue;
                    var pm = ToMini(path[i]);
                    Fill(new Rect(pm.x - 1.2f, pm.y - 1.2f, 2.4f, 2.4f), pc);
                }
                if (!spawned) Mark(spawn, dot * 1.6f, ((int)(Time.time * 3f)) % 2 == 0 ? new Color(0.75f, 0.16f, 0.08f) : UiTex.TextHi);
            }
            foreach (var u in GM.Units)
            {
                if (!InArea(u.Pos)) continue;
                bool boss = u.Def.Boss && GM.BossSystem.BossState == BossPhase.Awake;
                if (!GM.FogSystem.Seen(u) && !boss) continue;
                var c = u.IsNeutral ? new Color(0.36f, 0.28f, 0.18f) : u.IsPlayer ? (u.IsBuilding ? new Color(0.4f, 0.55f, 0.62f) : new Color(0.62f, 0.72f, 0.3f)) : new Color(0.72f, 0.15f, 0.09f);
                if (u.Def.IsObstacle) { var m = ToMini(u.Pos); Fill(new Rect(m.x - s * 0.35f, m.y - s * 0.35f, s * 0.7f, s * 0.7f), c); continue; }
                if (boss) c = ((int)(Time.time * 4f)) % 2 == 0 ? new Color(0.93f, 0.4f, 0.12f) : UiTex.TextHi;   // 보스 경보: 깜빡임
                Mark(u.Pos, boss ? dot * 1.8f : u.Def.IsPortal ? dot * 1.5f : dot, c);
            }
            if (GM.RunEventSystem.EventMerchant != null)
                Mark(GM.RunEventSystem.EventMerchant.Pos, dot * 1.6f, GM.RunEventSystem.MerchantUnderAttack && ((int)(Time.time * 3f)) % 2 == 0 ? UiTex.TextHi : UiTex.Yellow);
            // 의뢰: 현상수배 괴물 · 마차 · 정찰 지점 (호위는 목적지도)
            foreach (var q in GM.WorldSystem.ActiveQuests())
            {
                if (QuestSpot(q) is Vector2Int spot) Mark(spot, dot * 1.6f, UiTex.Yellow);
                if (q.Kind == QuestKind.Escort) Mark(q.Dest, dot * 1.6f, UiTex.Yellow);
            }
            // 보스를 쓰러뜨린 뒤: 보물 자리가 금빛으로 깜빡인다
            if (GM.BossSystem.BossDead && !GM.TreasureTaken) Mark(GM.Map.Treasure, dot * 1.9f, ((int)(Time.time * 3f)) % 2 == 0 ? UiTex.Yellow : UiTex.TextHi);

            // 카메라 위치
            if (InArea(GM.FogSystem.CameraTile))
            {
                var cm = ToMini(GM.FogSystem.CameraTile);
                float cw = GM.FogSystem.CameraOrtho * 2.4f * s, ch = GM.FogSystem.CameraOrtho * 2f * s;
                var cr = Rect.MinMaxRect(Mathf.Max(r.xMin, cm.x - cw / 2f), Mathf.Max(r.yMin, cm.y - ch / 2f), Mathf.Min(r.xMax, cm.x + cw / 2f), Mathf.Min(r.yMax, cm.y + ch / 2f));
                if (cr.width > 1f && cr.height > 1f) Frame(cr, new Color(0.12f, 0.07f, 0.04f, 0.75f), 1.25f);
            }
            if (!UiSkin.Draw(frame, UiSkin.Plate.Map)) Frame(frame, UiTex.Line);

            var e = Event.current;
            if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && e.button == 0 && r.Contains(e.mousePosition))
            {
                GM.FogSystem.LookAtTile(new Vector2Int(area.x + Mathf.FloorToInt((e.mousePosition.x - r.x) / s), area.y + Mathf.FloorToInt((e.mousePosition.y - r.y) / s)));
                e.Use();
            }
            DrawFloorTabs(frame);
        }

        /// <summary>층 단추: 아래층이 왼쪽. 아군이 있는 층은 초록 점, 웨이브/교전 층은 붉은 점.</summary>
        void DrawFloorTabs(Rect frame)
        {
            int floors = GM.FloorSystem.FloorCount;
            if (floors <= 1) return;
            float tw = Mathf.Min(48f, frame.width / floors);
            for (int f = 0; f < floors; f++)
            {
                var tr = new Rect(frame.xMax - (floors - f) * tw, frame.yMax + 4, tw, 22);
                bool on = f == GM.FloorSystem.ViewFloor, hover = tr.Contains(Event.current.mousePosition);
                Shadow(tr, GM.FloorSystem.FloorName(f), subC, on ? UiTex.Yellow : hover ? UiTex.TextHi : UiTex.Muted);
                if (on) UiSkin.Rule(tr.x + 4, tr.yMax - 1, tw - 8, UiTex.Yellow, true, 1.7f);
                Block(tr);
                if (LocGUI.Button(tr, GUIContent.none, GUIStyle.none) && !on) GM.FloorSystem.ShowFloor(f);
                bool ally = false, foe = f == GM.FloorSystem.OffscreenBattleFloor && Time.unscaledTime - GM.FloorSystem.OffscreenBattleTime < 8f;
                foreach (var u in GM.Units) if (u.Controllable && !u.Dead && GM.Map.FloorOf(u.Pos) == f) { ally = true; break; }
                if (ally) Fill(new Rect(tr.x + 4, tr.y + 4, 4, 4), UiSkin.Ally);
                if (foe) Fill(new Rect(tr.xMax - 8, tr.y + 4, 4, 4), ((int)(Time.time * 4f)) % 2 == 0 ? UiTex.Crimson : UiTex.TextHi);
                if (hover)
                    uiTip = $"{GM.FloorSystem.FloorName(f)} 보기" + (f == GM.Map.FloorOf(GM.Map.Portal) ? " (야영지)" : "") + (f == GM.Map.FloorOf(GM.Map.BossSpawn) ? $" ({GM.BossSystem.BossName})" : "") + (ally ? "\n아군이 있는 층" : "");
            }
        }

        // ── 오른쪽: 목표 · 시너지 ─────────────────────────
        const float ListW = 236f;

        void DrawQuestTracker()
        {
            rightY = MinimapBottom + 4f;
            var list = TrackerRows();
            float x = vw - Edge - ListW;
            foreach (var (text, at) in list)
            {
                float h = Mathf.Max(24f, bodyWrap.CalcHeight(new GUIContent(Loc.T(text)), ListW)) + 4f;
                var row = new Rect(x, rightY, ListW, h);
                bool hover = at.HasValue && row.Contains(Event.current.mousePosition);
                if (hover) UiSkin.FadeH(new Rect(row.x - 20, row.y, row.width + 20, row.height), new Color(0.79f, 0.48f, 0.2f, 0.25f), true);
                Shadow(new Rect(row.x, row.y + 1, row.width, h), text, bodyWrap, UiTex.TextCol);
                UiSkin.FadeH(new Rect(row.x, row.yMax, row.width, 1.25f), new Color(0.48f, 0.4f, 0.27f, 0.6f), true);
                if (at.HasValue)
                {
                    Block(row);
                    if (LocGUI.Button(row, GUIContent.none, GUIStyle.none)) GM.FogSystem.LookAtTile(at.Value);
                }
                rightY += h + 5f;
            }
            if (list.Count > 0) rightY += 8f;
        }

        void DrawSynergies()
        {
            var rows = new List<SynergyDef>();
            foreach (var s in Database.Synergies)
                if (GM.CombatSystem.SynergyCounts.TryGetValue(s.Id, out int n) && n > 0) rows.Add(s);
            if (rows.Count == 0) return;
            rows.Sort((a, b) => GM.CombatSystem.SynergyTiers[b.Id].CompareTo(GM.CombatSystem.SynergyTiers[a.Id]));
            const float rowH = 24f;
            float x = vw - Edge - ListW, bottom = vh - 250f;
            foreach (var s in rows)
            {
                if (rightY + rowH > bottom) break;
                int n = GM.CombatSystem.SynergyCounts[s.Id], tier = GM.CombatSystem.SynergyTiers[s.Id];
                bool on = tier >= 0;
                int next = tier + 1 < s.Need.Length ? s.Need[tier + 1] : -1;
                var r = new Rect(x, rightY, ListW, rowH);
                var col = UiSkin.Aged(s.Color);
                UiTex.Gem(new Rect(r.x + 1, r.center.y - 5, 10, 10), on ? col : UiTex.Divider);
                Shadow(new Rect(r.x + 18, r.y, r.width - 18, r.height), s.Name, sub, on ? UiTex.TextCol : UiTex.Muted);
                Shadow(r, next > 0 ? $"{n} / {next}" : $"{n} (최대)", subR, on ? col : UiTex.Muted);
                if (r.Contains(Event.current.mousePosition))
                {
                    var sb = new System.Text.StringBuilder($"<b>시너지: {s.Name}</b>  <color=#aaaaaa>유닛 종류 수 {n}</color>");
                    for (int i = 0; i < s.Tiers.Length; i++) sb.Append($"\n{(n >= s.Need[i] ? "<color=#ffffff>" : "<color=#888888>")}{s.Need[i]}종: {s.Tiers[i].Desc}</color>");
                    uiTip = sb.ToString();
                }
                rightY += rowH;
            }
        }

        // ── 초상화 ────────────────────────────────────────
        /// <summary>유닛 얼굴: 그린 초상화가 있으면 그것, 없으면 모델을 찍은 그림. 화면 픽셀 크기로 줄여 그린다.</summary>
        bool Face(Rect r, Unit u, float bright = 1f, bool flip = false)
        {
            Fill(r, new Color(0.045f, 0.04f, 0.036f, 1f));
            var painted = PaintedPortrait(u);
            var tint = new Color(bright, bright, bright, 1f);
            bool ok = painted != null ? UiSkin.DrawArt(r, painted, 1.22f, 0.06f, 1.08f, tint, flip)
                : UiSkin.DrawArt(r, CardPortraits.Portrait(u), 1.05f, 0f, 1.12f, tint, flip);
            if (!ok) return false;
            var v = UiSkin.Tex("vignette");
            if (v != null) UiTex.Tex(r, v, Color.white);
            return true;
        }

        void Portrait(Rect r, Unit u, UiSkin.Plate frame, float bright = 1f)
        {
            float i = frame == UiSkin.Plate.PortBig ? 7f : 4f;
            Face(new Rect(r.x + i, r.y + i, r.width - 2 * i, r.height - 2 * i), u, bright);
            if (!UiSkin.Draw(r, frame)) Frame(r, UiTex.Line);
        }

        /// <summary>아직 할 일이 남은 유닛인가 (초상 옆 불씨).</summary>
        static bool CanStillAct(Unit u) => !u.StunnedThisTurn && !u.Locked && !u.SummonSick && !u.Vigil && (!u.Rolled || u.Ap > 0) && u.Stance == Stance.None;

        static string TurnState(Unit u) => u.StunnedThisTurn ? "기절" : u.Vigil ? "경계" : u.Locked ? "잠김" : u.SummonSick ? "소환됨" : !u.Rolled ? "굴림 대기" : u.Ap > 0 ? $"AP {u.Ap}" : "행동 완료";

        /// <summary>왼쪽: 고른 유닛 말고 다른 아군. 누르면 고르고 그 자리를 비춘다.</summary>
        void DrawParty()
        {
            var list = GM.Units.FindAll(u => u.Controllable && !u.Dead && u != GM.Selected);
            if (list.Count == 0) return;
            float bottom = vh - 215f, room = bottom - 235f;
            bool big = list.Count * 100f <= room;
            float s = big ? 85f : 52.5f, step = big ? 100f : 66f;
            int per = Mathf.Max(1, Mathf.FloorToInt(room / step));
            for (int i = 0; i < list.Count; i++)
            {
                var u = list[i];
                int col = i / per, row = i % per, inCol = Mathf.Min(per, list.Count - col * per);
                var r = new Rect(Edge - 4f + col * 66f, bottom - (inCol - row) * step + (step - s) / 2f, s, s);
                bool act = CanStillAct(u);
                var hit = new Rect(r.x, r.y, big ? 190f : s, s + (big ? 0f : 8f));
                bool hover = hit.Contains(Event.current.mousePosition);
                Portrait(r, u, hover ? UiSkin.Plate.PortOn : UiSkin.Plate.Port, act || hover ? 1f : 0.55f);
                float hp = (float)u.Hp / Mathf.Max(1, u.MaxHp);
                if (big)
                {
                    Shadow(new Rect(r.xMax + 13, r.y + 12, 150, 24), u.Def.Name, body, act ? UiTex.TextCol : UiTex.Muted);
                    UiTex.Gauge(new Rect(r.xMax + 12, r.y + 41, 88, 12), hp, "fl_hp", false, UiSkin.Foe, u.Shield > 0 ? (float)u.Shield / u.MaxHp : 0f);
                    float second = u.MaxMp > 0 ? (float)u.Mp / u.MaxMp : u.Def.MaxAp > 0 && u.Rolled ? (float)u.Ap / u.Def.MaxAp : u.Rolled ? Mathf.Clamp01(u.Ap / 6f) : 1f;
                    UiTex.Gauge(new Rect(r.xMax + 12, r.y + 55, 88, 10), second, u.MaxMp > 0 ? "fl_mp" : "fl_gold", false, UiTex.Yellow);
                }
                else UiTex.Thin(new Rect(r.x + 2, r.yMax + 3, s - 4, 5), hp, UiSkin.Foe);
                if (act) UiSkin.Icon(new Vector2(r.xMax - 6, r.y + 6), "pip");
                if (hover) uiTip = $"<b>{u.Def.Name}</b>{(u.UsesLevels ? $" Lv.{u.Level}" : "")}  <color=#aaaaaa>{TurnState(u)}</color>\n체력 {u.Hp}/{u.MaxHp}" + (u.MaxMp > 0 ? $" · MP {u.Mp}/{u.MaxMp}" : "") + (u.StatusText().Length > 0 ? "\n" + u.StatusText() : "");
                Block(hit);
                DropSpot(hit, u);
                if (LocGUI.Button(hit, GUIContent.none, GUIStyle.none) && !EquipArmed(u)) { GM.InputController.Select(u); GM.FogSystem.PanCameraTo(u.Pos); }
            }
        }

        // ── 왼쪽 아래: 고른 유닛 ──────────────────────────
        void DrawUnitPanel()
        {
            var u = GM.Selected;
            if (u == null || u.Dead)
            {
                Shadow(new Rect(Edge + 4, vh - 52, 500, 26), "유닛을 클릭해서 선택하세요. (Tab: 다음 유닛 · 적을 누르면 적 정보)", sub, UiTex.Muted);
                return;
            }
            var mp = Event.current.mousePosition;
            var pr = new Rect(Edge, vh - 195, 140, 163);
            bool openable = u.Controllable;
            bool over = pr.Contains(mp);
            Portrait(pr, u, UiSkin.Plate.PortBig, over && openable ? 1.15f : 1f);
            Block(pr);
            DropSpot(pr, u);
            if (over) uiTip = UnitDetail(u) + (openable ? "\n<color=#ffb855>클릭: 장비 화면</color>" : "");
            if (LocGUI.Button(pr, GUIContent.none, GUIStyle.none) && openable && !EquipArmed(u)) OpenGear(u);
            if (u.Grade > 0) UiSkin.FadeV(new Rect(pr.x + 7, pr.yMax - 30, pr.width - 14, 23), Grades.Color(u.Grade) * new Color(1, 1, 1, 0.35f));

            float x = pr.xMax + 20f, y = vh - 200f;
            float w = HandLeftEdge - x - 12f;
            Block(new Rect(x, y, w, 200));

            // 이름 · 레벨 · 등급
            var nm = new GUIContent(Loc.T(u.Def.Name));
            float nw = Mathf.Min(name.CalcSize(nm).x, w - 90f);
            LocGUI.Fit(new Rect(x + 1.5f, y + 1.5f, nw + 4, 40), $"<color=#000000>{Loc.T(u.Def.Name)}</color>", name, 14);
            var oc = name.normal.textColor; name.normal.textColor = u.Team == Team.Enemy ? UiTex.Crimson : UiTex.TextHi;
            LocGUI.Fit(new Rect(x, y, nw + 4, 40), u.Def.Name, name, 14);
            name.normal.textColor = oc;
            string tag = u.UsesLevels ? $"<color=#dba653>Lv.{u.Level}</color>" : "";
            if (u.Grade > 0) tag += $" {Grades.Tag(u.Grade)}";
            if (u.Def.RoomBoss) tag += " <color=#ff9a6a>룸 보스</color>"; else if (u.Def.AreaBoss) tag += " <color=#ff6a4a>에어리어 보스</color>";
            Shadow(new Rect(x + nw + 12, y + 7, 200, 26), tag, sub, UiTex.TextCol);

            // 상태 (이름 위)
            var note = new List<string>();
            string st = u.StatusText();
            if (st.Length > 0) note.Add($"<color=#a9b566>{st}</color>");
            if (u.Controllable && u.Order != null)
                note.Add(u.Order.Kind == OrderKind.Move ? "<color=#c9a0ff>이동 예약됨</color>" : $"<color=#ff9a8a>공격 예약됨 → {(u.Order.Target != null ? u.Order.Target.Def.Name : "?")}</color>");
            if (u.Rolled && u.MoveSpent && u.Controllable) note.Add("<color=#999999>교전함: 이번 턴 이동 불가</color>");
            if (note.Count > 0) Shadow(new Rect(x, y - 20, 560, 22), string.Join(" · ", note), sub, UiTex.TextCol);

            // 체력 (MP가 있으면 그 아래 한 줄)
            bool mana = u.MaxMp > 0;
            var hr = new Rect(x - 1, vh - 154, w, mana ? 27 : 33);
            UiTex.Gauge(hr, (float)u.Hp / Mathf.Max(1, u.MaxHp), "fl_hp", true, UiSkin.Foe, u.Shield > 0 ? (float)u.Shield / u.MaxHp : 0f);
            Shadow(hr, u.Shield > 0 ? $"{u.Hp} / {u.MaxHp}  <color=#9db8c0>+{u.Shield}</color>" : $"{u.Hp} / {u.MaxHp}", num, UiTex.TextHi);
            if (mana)
            {
                UiTex.Gauge(new Rect(x + 1, vh - 126, w - 70, 11), (float)u.Mp / u.MaxMp, "fl_mp", false, new Color(0.2f, 0.34f, 0.45f));
                Shadow(new Rect(x, vh - 131, w - 4, 20), $"MP {u.Mp}/{u.MaxMp}", subR, new Color32(0x9d, 0xb8, 0xc0, 0xff));
            }

            if (u.Broken) { DrawBroken(u, x, w); return; }
            if (u.IsBuilding) { DrawBuildingText(u, x, w); return; }
            if (!u.IsPlayer) { DrawFoeText(u, x, w); return; }
            DrawAp(u, x, vh - 101f, w);
            DrawActionRow(u, x, w);
        }

        void DrawBroken(Unit u, float x, float w)
        {
            LocGUI.Label(new Rect(x, vh - 116, w, 22), "<color=#ff9a6a>망가짐</color> — 효과가 모두 꺼진 방해물", sub);
            int cost = Database.RebuildCost(u.Def);
            bool canRebuild = GM.ObstacleSystem.CanRebuild(u, out _), canDemolish = GM.ObstacleSystem.CanDemolish(u, out _);
            float bw = (w - 10) / 2f;
            if (SpecButton(new Rect(x, vh - 82, bw, 42), $"재건 <color=#ffb855>{cost} 골드</color>", true, canRebuild)) GM.ObstacleSystem.RebuildBuilding(u);
            if (SpecButton(new Rect(x + bw + 10, vh - 82, bw, 42), $"철거 <color=#ffb855>{Database.DemolishCost} 골드</color>", false, canDemolish)) GM.ObstacleSystem.DemolishBuilding(u);
        }

        void DrawBuildingText(Unit u, float x, float w)
        {
            string t = u.Def.Desc;
            if (u.Def.Income > 0 && u.IsPlayer) t += $"\n<color=#ffb855>남은 수입 {Mathf.Max(0, Database.MinePayouts - u.IncomePaid)}/{Database.MinePayouts}번</color>";
            if (u.Def.AtkAura > 0) t += $"\n<color=#ffb070>효과 범위: {u.Def.AuraRange}칸 이내</color>"; else if (u.Def.HealAura > 0) t += $"\n<color=#9fe89f>효과 범위: {u.Def.HealAuraRange}칸 이내</color>";
            if (u.IsNpc) t += $"\n<color=#9fe0d0>{GM.WorldSystem.NpcHint(u)}</color>";
            LocGUI.Fit(new Rect(x, vh - 116, w, 100), t, bodyWrap, 11);
        }

        void DrawFoeText(Unit u, float x, float w)
        {
            Shadow(new Rect(x, vh - 116, w, 22), $"공격력 {GM.EffectiveAtk(u)}   방어 {GM.TacticsSystem.Defense(u)}   주사위 {u.Def.DiceText}", sub, UiTex.TextCol);
            var ab = new List<string>();
            foreach (var id in u.Abilities) if (Database.Ability(id) is AbilityDef a) ab.Add($"<color=#ffb855>{a.Name}</color> {a.Desc}");
            LocGUI.Fit(new Rect(x, vh - 92, w, 84), string.Join("\n", ab), bodyWrap, 11);
        }

        /// <summary>행동력: 불씨 알 + 숫자. 아직 굴리지 않았으면 굴림 단추.</summary>
        void DrawAp(Unit u, float x, float y, float w)
        {
            string state = u.StunnedThisTurn ? "기절 — 이번 턴 행동 불가" : u.Locked ? "잠김 — 풀기 전까지 행동 완료 (L)" : u.SummonSick ? "소환됨 — 다음 턴부터 행동 (예약 가능)" : null;
            if (state != null) { Shadow(new Rect(x, y - 13, w, 26), state, sub, UiTex.Sky); return; }
            if (!u.Rolled)
            {
                var rr = new Rect(x, y - 14, Mathf.Min(w, 230f), 29);
                if (SpecButton(rr, $"주사위 굴리기  <color=#ffb855>{u.Def.DiceText}{(u.BonusAp > 0 ? $" +{u.BonusAp}" : "")}</color>  [Space]", true, GM.CanControl && u.Controllable)) GM.InputController.RollSelected();
                if (rr.Contains(Event.current.mousePosition)) uiTip = "주사위 굴리기 (Space)";
                return;
            }
            int max = Mathf.Clamp(u.Def.MaxAp > 0 ? u.Def.MaxAp : Mathf.Max(6, u.Ap), 1, 9);
            max = Mathf.Max(max, Mathf.Min(9, u.Ap));
            const float step = 26.5f;
            for (int i = 0; i < max; i++) UiSkin.Icon(new Vector2(x + 13 + i * step, y), i < u.Ap ? "pip" : "pip_off");
            Shadow(new Rect(x + 8 + max * step, y - 13, 120, 26), u.Ap > 0 ? $"행동력 {u.Ap}" : "행동 완료", sub, u.Ap > 0 ? UiTex.TextCol : UiTex.Muted);
        }

        /// <summary>기술 그림: 이름과 효과로 고른다.</summary>
        static string AbilityGlyph(AbilityDef a, int i)
        {
            string id = AbilityDef.BaseId(a.Id) ?? "";
            if (id.Contains("shield") || id.Contains("bash")) return "bash";
            foreach (var e in a.Effects) if (e.Kind == EffectKind.Heal) return "heart";
            if (a.Element == Element.Fire) return "fire";
            if (id.Contains("shoot") || id.Contains("arrow") || a.ProjectileModel != null) return "bow";
            if (id.Contains("bomb") || a.FromItem != null) return "bag";
            if (a.Target == TargetKind.Self || a.Target == TargetKind.Ally) return "star";
            if (a.Range >= 3) return "target";
            if (a.Blunt) return "hammer";
            return i == 0 ? "sword" : i == 1 ? "crit" : "skull";
        }

        /// <summary>돌판 그림 단추 (기술 · 태세). 아래에 단축키.</summary>
        bool Act(Vector2 c, string glyph, string key, string tip, bool on, bool enabled, bool peek = false)
        {
            var r = new Rect(c.x - 27.5f, c.y - 27.5f, 55f, 55f);
            bool hover = r.Contains(Event.current.mousePosition);
            float a = enabled || on ? 1f : 0.5f;
            var t = UiSkin.Tex("a_" + glyph + (on || hover && enabled ? "_on" : ""));
            if (t != null) UiSkin.Icon(c, t, new Color(a, a, a, 1f));
            else
            {
                UiSkin.Icon(c, UiSkin.Tex("a_none"), new Color(a, a, a, 1f));
                UiSkin.Icon(c, "g_" + glyph + "_l", a);
            }
            Shadow(new Rect(c.x - 34, c.y + 25, 68, 18), KeyBinds.Rename(key), tinyC, enabled || on ? UiTex.Muted : UiTex.Line);
            if (hover) uiTip = tip;
            Block(r);
            return LocGUI.Button(r, GUIContent.none, GUIStyle.none) && (enabled || peek);
        }

        void DrawActionRow(Unit u, float x, float w)
        {
            if (!u.Controllable) return;
            var ab = u.Abilities;
            int nA = Mathf.Min(ab.Length, 4);
            int n = nA + (u.Def.CanAmbush ? 3 : 2);
            float step = Mathf.Min(68f, (w - 55f) / Mathf.Max(1, n - 1)), y = vh - 56f;
            for (int i = 0; i < nA; i++)
            {
                var a = Database.Ability(ab[i]);
                if (a == null) continue;
                int cost = GM.CombatSystem.ApCostOf(a, u);
                bool ok = GM.CanControl && u.Rolled && u.Ap >= cost && u.Mp >= a.MpCost;
                string tip = $"<b>{a.Name}</b>  <color=#ffb855>AP {cost}</color>{(a.MpCost > 0 ? $" <color=#8fb0ff>MP {a.MpCost}</color>" : "")}\n{a.Desc}" + (!u.Rolled ? "\n<color=#ff8a6a>먼저 주사위를 굴리세요</color>" : "");
                // 못 쓰는 때에도 눌러서 범위를 볼 수 있다 (단축키와 같음)
                if (Act(new Vector2(x + 28 + i * step, y), AbilityGlyph(a, i), AbilityKeyNames[i], tip, GM.InputController.SelectedAbility == i, ok, GM.CanControl))
                    GM.InputController.SelectAbility(i);
            }
            int k = nA;
            void StanceAct(Stance s, string id, string glyph, string key)
            {
                bool on = u.Stance == s, can = GM.ActionSystem.CanSetStance(u, s, out var why);
                string tip = $"{ActionSystem.StanceName(s)} — {ActionSystem.StanceDesc(u.Def, s)}" + (on ? "\n<color=#ffb855>한 번 더 누르면 일반 태세로</color>" : can ? "" : $"\n<color=#ff8a6a>{ActionSystem.StanceName(s)} 불가: {why}</color>");
                if (Act(new Vector2(x + 28 + k++ * step, y), glyph, key, tip, on, GM.CanControl && (on || can))) GM.OrderSystem.DoRadial(on ? "normal" : id);
            }
            StanceAct(Stance.Guard, "guard", "shield", "G");
            StanceAct(Stance.Rest, "rest", "moon", "V");
            if (u.Def.CanAmbush) StanceAct(Stance.Ambush, "ambush", "eye", "B");
        }

        /// <summary>유닛의 모든 정보 (초상에 마우스를 올리면).</summary>
        string UnitDetail(Unit u)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append($"<b>{u.Def.Name}</b>" + (u.UsesLevels ? $"  Lv.{u.Level}" : "") + (u.Grade > 0 ? $"  {Grades.Tag(u.Grade)}" : ""));
            if (!string.IsNullOrEmpty(u.Def.Desc)) sb.Append($"\n<color=#aaaaaa>{u.Def.Desc}</color>");
            if (u.IsBuilding) return sb.ToString();
            int atk = GM.EffectiveAtk(u);
            sb.Append($"\n공격력 {atk}{(atk != u.Def.Atk ? $" <color=#ffb855>(+{atk - u.Def.Atk})</color>" : "")}  방어 {GM.TacticsSystem.Defense(u)}  주사위 {u.Def.DiceText}\n<color=#aab4c8>{GM.CombatSystem.CombatStatText(u)}</color>");
            if (u.StatusText().Length > 0) sb.Append($"\n<color=#cfff99>{u.StatusText()}</color>");
            if (u.IsPlayer)
            {
                sb.Append($"\n이번 턴: {u.TurnSummary()}");
                if (u.Stance != Stance.None) sb.Append($"\n<color=#cfe3ff>태세: {ActionSystem.StanceName(u.Stance)} — {ActionSystem.StanceDesc(u.Def, u.Stance)}</color>");
                var ex = UnitExtraLine(u);
                if (ex != null) sb.Append("\n" + ex);
            }
            else
            {
                if (u.Stance != Stance.None) sb.Append($"\n<color=#cfe3ff>태세: {ActionSystem.StanceName(u.Stance)}</color>");
                if (u.Team == Team.Enemy)
                {
                    string wake = u.Def.Boss ? (GM.BossSystem.BossState == BossPhase.Dormant ? "잠듦" : "깨어남") : u.Aggro ? "<color=#ff8a7a>추적 중</color>" : "대기";
                    sb.Append($"\n상태: {wake}{(u.PatrolPoints != null && !u.Aggro ? " · 순찰" : "")}{(u.WaveId > 0 ? " · 웨이브" : "")}{(u.Def.Flying ? " · 공중" : "")}{(u.Def.Unstoppable ? " · 밀쳐내기 면역" : "")}");
                }
            }
            int sp = GM.WorldSystem.DistStrengthPct(u);
            if (sp > 0) sb.Append($"\n<color=#ff9a6a>{(GM.Map.MultiFloor ? $"{GM.Map.FloorName(GM.Map.FloorOf(u.Pos))} · 깊은 곳" : "야영지에서 먼")} 개체: 체력 +{sp}% · 공격 +{Mathf.RoundToInt(sp * Database.DistAtkScale / Database.DistHpScale)}%</color> <color=#ffb855>(보상 +{GM.WorldSystem.DistRewardPct(u)}%)</color>");
            if (GM.DayNightSystem.IsNight && u.Team == Team.Enemy) sb.Append($"\n<color=#8fa8ff>밤: 공격력 +{Database.NightEnemyAtk}</color>");
            sb.Append("\n" + GM.ItemSystem.LightText(u.Pos, u.Team == Team.Enemy));
            if (u.Grade > 0) sb.Append($"\n{Grades.Tag(u.Grade)} 등급: {Grades.Summary(u.Grade)}");
            return sb.ToString() + LevelTip(u);
        }

        // ── 오른쪽 아래: 장비 칸 · 배속 · 턴 종료 ─────────
        void DrawEndTurn()
        {
            float x = vw - Edge - RightW;
            Block(new Rect(x, vh - 118, RightW, 118));
            var r = new Rect(x, vh - 78, RightW, 57);
            endTurnRect = r;
            if (EndTurnButton(r)) GM.ActionSystem.RequestEndTurn();
            bool slots = GM.Selected != null && !GM.Selected.Dead && GM.ItemSystem.CanHoldItems(GM.Selected);
            DrawAltarButton(new Rect(x, vh - (slots ? 240 : 152), RightW, 30));
            // 배속 / 자동 턴 넘기기
            float hw = (RightW - 14f) / 2f;
            var sr = new Rect(x, vh - 113, hw, 28);
            if (SpecButton(sr, $"빠르게 ×{GM.TacticsSystem.SpeedMult:0}", GM.TacticsSystem.SpeedIndex > 0)) GM.TacticsSystem.CycleSpeed();
            if (sr.Contains(Event.current.mousePosition)) uiTip = "배속: x1 → x2 → x3 (F2)";
            var ar = new Rect(sr.xMax + 14, sr.y, hw, 28);
            if (SpecButton(ar, "자동", GM.TacticsSystem.AutoPass)) GM.TacticsSystem.ToggleAutoPass();
            if (ar.Contains(Event.current.mousePosition))
                uiTip = "자동 턴 넘기기 (F3): 굴릴 유닛·남은 AP가 없으면 바로 턴을 넘기고(예약 행동은 자동 실행), 적의 턴은 2배 빠르게 진행합니다.";
        }

        bool EndTurnButton(Rect r)
        {
            bool on = GM.CanControl, enemy = GM.Phase == GamePhase.Enemy;
            bool hover = on && r.Contains(Event.current.mousePosition);
            bool down = hover && UnityEngine.InputSystem.Mouse.current != null && UnityEngine.InputSystem.Mouse.current.leftButton.isPressed;
            var b = down ? new Rect(r.x, r.y + 1.5f, r.width, r.height) : r;
            if (on) { float g = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 2f); UiSkin.Glow(new Rect(r.x - 40, r.y - 34, r.width + 80, r.height + 68), new Color(0.75f, 0.28f, 0.08f, 0.12f + 0.1f * g)); }
            UiTex.ButtonFace(b, on, hover, on || !enemy);
            Shadow(b, enemy ? "적 행동 중..." : "턴 종료", nameC, on ? UiSkin.OnAmber : UiTex.Muted);
            if (r.Contains(Event.current.mousePosition)) uiTip = "턴 종료 (Enter)";
            Block(r);
            return LocGUI.Button(r, GUIContent.none, GUIStyle.none) && on;
        }

        // ── 전투 기록 ─────────────────────────────────────
        bool logOpen;
        int logScroll;   // 위로 올린 줄 수 (휠)
        string logLast; int logSeen;
        readonly List<(string text, float at)> logFresh = new List<(string, float)>();

        /// <summary>새 기록은 왼쪽 위에 잠깐 떴다 사라진다. 깃발 단추로 전체 기록을 연다.</summary>
        void DrawLog()
        {
            if (Event.current.type == EventType.Repaint) WatchLog();
            if (!logOpen)
            {
                float y = GM.TacticsSystem.GemsOn ? 184f : 152f;
                foreach (var (text, at) in logFresh)
                {
                    float age = Time.unscaledTime - at, a = age < 0.15f ? age / 0.15f : Mathf.Clamp01((6f - age) / 1.2f);
                    if (a <= 0f) continue;
                    float h = wrap.CalcHeight(new GUIContent(Loc.T(text)), 420f);
                    Shadow(new Rect(Edge + 3, y, 420, h), text, wrap, new Color(UiTex.TextCol.r, UiTex.TextCol.g, UiTex.TextCol.b, a * 0.9f));
                    y += h + 1f;
                }
                return;
            }
            var r = new Rect(vw - Edge - MapW - 52f - 372f, 30, 360, Mathf.Min(460f, vh * 0.5f));
            Panel(r);
            var e = Event.current;
            if (e.type == EventType.ScrollWheel && r.Contains(e.mousePosition))
            {
                logScroll = Mathf.Clamp(logScroll + (e.delta.y < 0 ? 1 : -1), 0, Mathf.Max(0, GM.Log.Count - 1));
                e.Use();
            }
            logScroll = Mathf.Clamp(logScroll, 0, Mathf.Max(0, GM.Log.Count - 1));
            Shadow(new Rect(r.x + 24, r.y + 16, 200, 30), "전투 기록", name, UiTex.TextHi);
            if (logScroll > 0 && SpecButton(new Rect(r.xMax - 100, r.y + 18, 76, 26), "▼ 최신", false)) logScroll = 0;
            float inner = r.width - 48, gy = r.height - 76;
            var old = wrap.normal.textColor;
            GUI.BeginGroup(new Rect(r.x + 24, r.y + 54, inner, gy));
            for (int i = GM.Log.Count - 1 - logScroll, k = 0; i >= 0 && gy > 0; i--, k++)
            {
                var c = new GUIContent(UiSkin.Tone(Loc.T(GM.Log[i])));
                float h = wrap.CalcHeight(c, inner);
                if (gy - h < 0f) break;
                gy -= h;
                var tc = UiTex.TextCol; tc.a = Mathf.Lerp(1f, 0.55f, k / 12f);
                wrap.normal.textColor = tc;
                LocGUI.Label(new Rect(0, gy, inner, h), c, wrap);
                gy -= 3;
            }
            GUI.EndGroup();
            wrap.normal.textColor = old;
        }

        void WatchLog()
        {
            int n = GM.Log.Count;
            string last = n > 0 ? GM.Log[n - 1] : null;
            if (n == logSeen && ReferenceEquals(last, logLast)) { logFresh.RemoveAll(f => Time.unscaledTime - f.at > 6f); return; }
            // 지난번 마지막 줄 다음부터 새 줄
            int from = n - 1;
            while (from >= 0 && n - from <= 4 && !ReferenceEquals(GM.Log[from], logLast)) from--;
            for (int i = Mathf.Max(from + 1, n - 3); i < n; i++) logFresh.Add((GM.Log[i], Time.unscaledTime));
            while (logFresh.Count > 3) logFresh.RemoveAt(0);
            logSeen = n; logLast = last;
        }
    }
}
