using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DungeonDice
{
    /// <summary>
    /// 캠프 씬. 던전 사이에 들르는 거점 — 3D 월드 없이 배경 그림(Resources/Art/UI/CampBackground) 위의 UI로만 진행한다.
    /// - 건설: 건설 탭에서 바로 짓고 강화한다. 모닥불 레벨까지만 다른 건물을 강화할 수 있다.
    ///   약초원·기도소·보급소·망루 작업장은 던전에 도움이 되는 오브젝트를 놓아 준다.
    /// - 지도자: 지도자마다 고유 효과와 덱(넣을 수 있는 카드 목록)이 다르다. 지휘 막사로 새 지도자를 해금.
    /// - 덱: 카드마다 가치가 있고, 덱 전체 가치는 최소~최대 범위, 장수는 최대 장수 이하여야 출정할 수 있다.
    /// - 출정: 고른 지도자/덱과 건물 효과로 새 던전을 시작한다.
    /// </summary>
    public class CampScreen : MonoBehaviour
    {
        const float RefHeight = 900f;
        const float TopH = 42f, HintH = 28f, SideW = 400f;

        enum Tab { Build, Leader, Deck, Items, Relics }
        Tab tab = Tab.Deck;
        Vector2 deckScroll, buildScroll;
        string toast;
        float toastAt = -100f;
        string builtId;            // 방금 지은/강화한 건물 (건설 탭에서 번쩍임)
        float builtAt = -100f;
        string tip;
        Texture2D background, shadeH, shadeV;

        float scale = 1f, vw, vh;
        readonly List<Rect> blockers = new List<Rect>();
        GUIStyle label, labelC, small, smallC, smallR, smallL, tiny, tinyC, tinyR, wrap, title, big;
        Font font;

        static readonly Color GoldCol = new Color(1f, 0.82f, 0.3f);
        static readonly Color WoodCol = new Color(0.85f, 0.62f, 0.38f);
        static readonly Color StoneCol = new Color(0.78f, 0.8f, 0.86f);
        static readonly Color CrystalCol = new Color(0.55f, 0.85f, 1f);

        // ── 초기화 ────────────────────────────────────────
        void Awake()
        {
            Meta.Load();
            // UI만 그리므로 카메라는 화면을 검게 지우기만 한다
            var cam = Camera.main;
            if (cam == null) cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.cullingMask = 0;
            background = Resources.Load<Texture2D>("Art/UI/CampBackground");
            if (background != null) background.filterMode = FilterMode.Point;   // 픽셀 그림이 번지지 않게
            // 명세서의 글자 가독성용 그늘: 왼쪽 75% → 가운데 20% → 오른쪽 45%, 위 50% → 투명 → 아래 65%
            shadeH = Gradient(new[] { 0.75f, 0.2f, 0.45f }, true);
            shadeV = Gradient(new[] { 0.5f, 0f, 0.65f }, false);
        }

        static Texture2D Gradient(float[] alphas, bool horizontal)
        {
            const int n = 64;
            var t = new Texture2D(horizontal ? n : 1, horizontal ? 1 : n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int k = 0; k < n; k++)
            {
                float u = k / (n - 1f) * (alphas.Length - 1);
                int a = Mathf.Min((int)u, alphas.Length - 2);
                float alpha = Mathf.Lerp(alphas[a], alphas[a + 1], u - a);
                // 텍스처 y는 아래에서 위로: 세로 그라데이션은 뒤집어 넣는다
                if (horizontal) t.SetPixel(k, 0, new Color(0, 0, 0, alpha)); else t.SetPixel(0, n - 1 - k, new Color(0, 0, 0, alpha));
            }
            t.Apply();
            return t;
        }

        void Start()
        {
            AudioManager.PlayBgm(Sounds.CampBgm);
            CardPortraits.Ensure(gameObject);
            CardPortraits.Prewarm();
            Toast("캠프에 돌아왔습니다. 건물을 짓고, 지도자와 덱을 골라 출정하세요.");
        }

        // ── 매 프레임 ─────────────────────────────────────
        void Update()
        {
            var kb = Keyboard.current;
            TouchInput.Tick();
            if (SceneLoader.IsLoading || kb == null) return;
            if (menuOpen && menuPage == CampMenuPage.Keys) { if (keyScreen.Tick()) menuPage = CampMenuPage.Settings; return; }
            // Esc: 메뉴 열기 (열려 있으면 한 단계 뒤로/닫기)
            if (kb.escapeKey.wasPressedThisFrame || escRequested)
            {
                escRequested = false;
                if (menuOpen) { if (menuPage != CampMenuPage.Main) menuPage = CampMenuPage.Main; else menuOpen = false; }
                else { menuOpen = true; menuPage = CampMenuPage.Main; }
                AudioManager.Sfx(Sounds.Click, 0.5f);
            }
            if (menuOpen) return;
            if (kb.digit1Key.wasPressedThisFrame) tab = Tab.Build;
            if (kb.digit2Key.wasPressedThisFrame) tab = Tab.Leader;
            if (kb.digit3Key.wasPressedThisFrame) tab = Tab.Deck;
            if (kb.digit4Key.wasPressedThisFrame) tab = Tab.Items;
            if (kb.digit5Key.wasPressedThisFrame) tab = Tab.Relics;
            if (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame) Sortie();
        }

        bool escRequested;

        /// <summary>모바일: 메뉴 버튼.</summary>
        void DrawTouchButtons()
        {
            if (!TouchInput.ShowButtons || menuOpen) return;
            var r = new Rect(vw - 72f, vh - HintH - 52f, 60f, 42f);
            if (Button(r, "메뉴", default, true, labelC)) { menuOpen = true; menuPage = CampMenuPage.Main; }
        }

        /// <summary>건설: 비어 있는 부지 칸 하나를 자동으로 정해 짓는다 (칸 위치는 저장 형식 때문에만 남아 있다).</summary>
        void Build(CampBuildingDef def)
        {
            if (Meta.Building(def.Id) != null) return;
            var cost = def.Costs[0];
            if (!Meta.Pay(cost)) { Toast($"자원이 부족합니다 ({cost})"); return; }
            Vector2Int cell = default;
            for (int k = 0; k < CampDefs.GridSize * CampDefs.GridSize; k++)
            {
                var c = new Vector2Int(k % CampDefs.GridSize, k / CampDefs.GridSize);
                if (!Meta.Data.buildings.Exists(b => b.x == c.x && b.y == c.y)) { cell = c; break; }
            }
            Meta.Data.buildings.Add(new CampBuildingSave { id = def.Id, level = 1, x = cell.x, y = cell.y });
            Meta.Save();
            AudioManager.Sfx(Sounds.ChestOpen, 0.8f);
            builtId = def.Id; builtAt = Time.unscaledTime;
            Toast($"{def.Name} 건설 완료! — {def.LevelDesc[1]}");
        }

        void Upgrade(CampBuildingDef def)
        {
            var b = Meta.Building(def.Id);
            if (b == null) return;
            var cost = CampDefs.NextCost(def, b.level);
            if (!cost.HasValue || b.level >= CampDefs.LevelCap(def)) return;
            if (!Meta.Pay(cost.Value)) { Toast($"자원이 부족합니다 ({cost.Value})"); return; }
            b.level++;
            Meta.Save();
            AudioManager.Sfx(Sounds.ChestOpen, 0.9f);
            builtId = def.Id; builtAt = Time.unscaledTime;
            Toast($"{def.Name} Lv{b.level}! — {def.LevelDesc[b.level]}");
        }

        void Sortie()
        {
            var deck = Meta.DeckOf(Meta.Data.leader);
            var problem = CampDefs.DeckProblem(deck);
            if (problem != null) { Toast("출정할 수 없습니다: " + problem); tab = Tab.Deck; return; }
            Meta.Save();
            RunConfig.Current = RunConfig.FromMeta();
            SaveSystem.PendingLoadSlot = -1;
            AudioManager.Sfx(Sounds.Click);
            SceneLoader.Load(SceneLoader.DungeonScene);
        }

        void Toast(string msg)
        {
            toast = msg;
            toastAt = Time.unscaledTime;
        }

        // ── UI ────────────────────────────────────────────
        bool PointerOverUi()
        {
            var pp = TouchInput.PointerPosition();
            if (!pp.HasValue) return false;
            Vector2 p = pp.Value;
            p.y = Screen.height - p.y;
            p /= scale;
            foreach (var r in blockers) if (r.Contains(p)) return true;
            return false;
        }

        void Block(Rect r)
        {
            if (Event.current.type == EventType.Repaint) blockers.Add(r);
        }

        int styleLang;
        void InitStyles()
        {
            font = UiTex.KoreanFont;
            if (font == null) font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "AppleGothic", "Yu Gothic", "Microsoft YaHei", "Microsoft JhengHei", "Hiragino Sans", "PingFang SC", "PingFang TC", "Noto Sans CJK KR", "Noto Sans CJK JP", "Noto Sans CJK SC", "Noto Sans CJK TC", "Noto Sans KR", "Droid Sans Fallback", "Arial" }, 16);
            styleLang = Loc.Lang;
            label = new GUIStyle(GUI.skin.label) { font = font, fontSize = 15, richText = true, wordWrap = false };
            label.normal.textColor = Color.white;
            labelC = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter };
            small = new GUIStyle(label) { fontSize = 13 };
            smallC = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter };
            smallR = new GUIStyle(small) { alignment = TextAnchor.MiddleRight };
            tiny = new GUIStyle(label) { fontSize = 11 };
            tinyC = new GUIStyle(tiny) { alignment = TextAnchor.MiddleCenter };
            tinyR = new GUIStyle(tiny) { alignment = TextAnchor.UpperRight };
            smallL = new GUIStyle(small) { alignment = TextAnchor.MiddleLeft };
            wrap = new GUIStyle(small) { wordWrap = true };
            title = new GUIStyle(label) { fontSize = 19, fontStyle = FontStyle.Bold };
            big = new GUIStyle(labelC) { fontSize = 28, fontStyle = FontStyle.Bold };
        }

        static void Fill(Rect r, Color c) => UiTex.Fill(r, c);

        void Panel(Rect r)
        {
            UiTex.SpecPanel(r, UiTex.Line);
            Block(r);
        }

        /// <summary>명세서 버튼: 칩 바탕 + 2px 테두리, 호버하면 호박색 테두리. col은 예전 호출 호환용 (무시).</summary>
        bool Button(Rect r, string text, Color col, bool enabled = true, GUIStyle style = null) => SpecBtn(r, text, false, enabled, style);

        /// <summary>주 버튼 (호박색 바탕 · 노랑 테두리 · 어두운 글자).</summary>
        bool Primary(Rect r, string text, bool enabled = true, GUIStyle style = null) => SpecBtn(r, text, true, enabled, style);

        bool SpecBtn(Rect r, string text, bool primary, bool enabled, GUIStyle style)
        {
            bool hover = enabled && GUI.enabled && r.Contains(Event.current.mousePosition);
            Fill(r, !enabled ? UiTex.Divider : primary ? UiTex.Yellow : hover ? UiTex.Amber : UiTex.Line);
            var f = new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4);
            Fill(f, primary && enabled ? (hover ? UiTex.AmberHi : UiTex.Amber) : hover ? new Color32(0x2d, 0x28, 0x36, 0xff) : UiTex.Chip);
            UiTex.Frame(f, new Color(1f, 1f, 1f, primary ? 0.25f : 0.08f), 1f);
            var st = style ?? smallC;
            var old = st.normal.textColor;
            st.normal.textColor = !enabled ? UiTex.Muted : primary ? (Color)UiTex.Ink : hover ? UiTex.TextHi : UiTex.TextCol;
            LocGUI.Label(r, text, st);
            st.normal.textColor = old;
            Block(r);
            return enabled && LocGUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        /// <summary>목록 행 바탕: 칩 + 테두리 (켜짐/선택 = 호박색 테두리).</summary>
        static void Row(Rect r, bool on, bool dim = false)
        {
            Fill(r, on ? UiTex.Amber : UiTex.Line);
            Fill(new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4), dim ? (Color)UiTex.Ink : UiTex.Chip);
        }

        /// <summary>상단 바의 작은 칩 (오른쪽 끝 x에서 왼쪽으로). 왼쪽 끝 x를 돌려준다.</summary>
        float savedVolume = 0.8f;

        /// <summary>상단 바 아이콘 버튼 (테두리 없음, 호버하면 칩 바탕 + 호박색).</summary>
        bool IconBtn(Rect r, string glyph)
        {
            bool hover = GUI.enabled && r.Contains(Event.current.mousePosition);
            if (hover) Fill(r, UiTex.Chip);
            var old = labelC.normal.textColor;
            labelC.normal.textColor = hover ? (Color)UiTex.Amber : UiTex.Muted;
            LocGUI.Label(r, glyph, labelC);
            labelC.normal.textColor = old;
            Block(r);
            return LocGUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        float TopChip(float right, string text, out Rect r)
        {
            float w = small.CalcSize(new GUIContent(text)).x + 22;
            r = new Rect(right - w, 7, w, 28);
            UiTex.SpecPanel(r, UiTex.Line, UiTex.Chip);
            LocGUI.Label(r, text, smallC);
            return r.x;
        }

        void OnGUI()
        {
            if (label == null || styleLang != Loc.Lang) InitStyles();
            GUI.depth = 0;
            scale = Mathf.Clamp(Screen.height / RefHeight, 0.6f, 3f);
            vw = Screen.width / scale;
            vh = Screen.height / scale;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            if (Event.current.type == EventType.Repaint) blockers.Clear();
            tip = null;

            // 배경 그림 (화면을 덮고 오른쪽 기준으로 자름) + 가독성 그늘
            if (Event.current.type == EventType.Repaint)
            {
                var full = new Rect(0, 0, vw, vh);
                if (background != null)
                {
                    float k = Mathf.Max(vw / background.width, vh / background.height);
                    float bw = background.width * k, bh = background.height * k;
                    GUI.DrawTexture(new Rect(vw - bw, (vh - bh) / 2f, bw, bh), background);
                }
                GUI.DrawTexture(full, shadeH);
                GUI.DrawTexture(full, shadeV);
            }
            bool wasEnabled = GUI.enabled;
            GUI.enabled = !menuOpen;   // 메뉴가 열려 있으면 뒤의 버튼은 눌리지 않게
            DrawTopBar();
            DrawSidePanel();
            DrawHint();
            DrawToast();
            DrawTouchButtons();
            if (!menuOpen) DrawTip();
            GUI.enabled = wasEnabled;
            if (menuOpen) DrawMenu();
            else DrawCampGuide();
        }

        // ── Esc 메뉴 ──────────────────────────────────────
        enum CampMenuPage { Main, Settings, Keys, Achievements, ConfirmTitle, ConfirmQuit }
        bool menuOpen;
        CampMenuPage menuPage;
        readonly KeyBindScreen keyScreen = new KeyBindScreen();
        Vector2 achScroll;

        void DrawMenu()
        {
            Fill(new Rect(0, 0, vw, vh), new Color(0, 0, 0, 0.6f));
            Block(new Rect(0, 0, vw, vh));
            if (menuPage == CampMenuPage.Keys) { if (keyScreen.Draw(vw, vh)) menuPage = CampMenuPage.Settings; return; }
            float w = menuPage == CampMenuPage.Achievements ? 520f : 400f;
            float h = menuPage switch
            {
                CampMenuPage.Main => 312f,
                CampMenuPage.Settings => 370f,
                CampMenuPage.Achievements => Mathf.Min(560f, vh - 80f),
                _ => 190f,
            };
            var r = new Rect(vw / 2f - w / 2f, vh / 2f - h / 2f, w, h);
            UiTex.SpecPanel(r, UiTex.Line, new Color32(0x1c, 0x18, 0x16, 0xff));
            Block(r);
            float x = r.x + 18, y = r.y + 18, bw = w - 36;
            string head = menuPage switch { CampMenuPage.Main => "메뉴", CampMenuPage.Settings => "설정", CampMenuPage.Achievements => "업적", CampMenuPage.ConfirmQuit => "<color=#d9852a>!</color>  게임 종료", _ => "<color=#d9852a>!</color>  타이틀로" };
            LocGUI.Label(new Rect(r.x + 20, r.y + 14, w - 40, 28), $"<b>{head}</b>", title);
            var escChip = new Rect(r.xMax - 20 - 40, r.y + 18, 40, 22);
            UiTex.SpecPanel(escChip, UiTex.Line, new Color32(0x16, 0x13, 0x11, 0xff));
            LocGUI.Label(escChip, "<color=#bdb6c4>ESC</color>", tinyC);
            Fill(new Rect(r.x + 2, r.y + 54, r.width - 4, 2), UiTex.Line);
            y = r.y + 70;
            var mainCol = new Color(0.25f, 0.28f, 0.38f);
            var back = new Color(0.3f, 0.3f, 0.35f);
            switch (menuPage)
            {
                case CampMenuPage.Main:
                    if (Primary(new Rect(x, y, bw, 36), "<b>계속하기</b>  ▶", true, labelC)) menuOpen = false;
                    y += 42;
                    if (Button(new Rect(x, y, bw, 36), "설정 / 오디오", mainCol, true, labelC)) menuPage = CampMenuPage.Settings;
                    y += 42;
                    if (Button(new Rect(x, y, bw, 36), $"업적  <color=#ffd34d>{Achievements.UnlockedCount}/{Achievements.All.Length}</color>", mainCol, true, labelC)) menuPage = CampMenuPage.Achievements;
                    y += 42;
                    if (Button(new Rect(x, y, bw, 36), "타이틀 화면으로", new Color(0.35f, 0.28f, 0.22f), true, labelC)) menuPage = CampMenuPage.ConfirmTitle;
                    y += 42;
                    if (Button(new Rect(x, y, bw, 36), "<color=#e0503c>게임 종료</color>", default, true, labelC)) menuPage = CampMenuPage.ConfirmQuit;
                    break;

                case CampMenuPage.Settings:
                    AudioManager.MasterVolume = MenuSlider(new Rect(x, y, bw, 28), "전체 음량", AudioManager.MasterVolume); y += 40;
                    AudioManager.BgmVolume = MenuSlider(new Rect(x, y, bw, 28), "배경음", AudioManager.BgmVolume); y += 40;
                    AudioManager.SfxVolume = MenuSlider(new Rect(x, y, bw, 28), "효과음", AudioManager.SfxVolume); y += 40;
                    if (Button(new Rect(x, y, bw, 32), "Language: " + Loc.Names[Loc.Lang], mainCol, true, labelC)) Loc.Cycle();
                    y += 40;
                    if (Button(new Rect(x, y, bw, 32), "조작키 설정", mainCol, true, labelC)) { menuPage = CampMenuPage.Keys; keyScreen.Open(); }
                    y += 40;
                    LocGUI.Label(new Rect(x, y, bw, 20), "<color=#888888>전투 관련 설정은 던전 안의 Esc 메뉴에 있습니다.</color>", small);
                    if (Button(new Rect(x, r.yMax - 46, bw, 32), "뒤로", back)) { PlayerPrefs.Save(); menuPage = CampMenuPage.Main; }
                    break;

                case CampMenuPage.Achievements:
                {
                    var area = new Rect(x, y, bw, r.yMax - 60 - y);
                    var view = new Rect(0, 0, bw - 18, Achievements.All.Length * 46);
                    achScroll = GUI.BeginScrollView(area, achScroll, view);
                    for (int i = 0; i < Achievements.All.Length; i++)
                    {
                        var a = Achievements.All[i];
                        bool has = Achievements.Has(a.Id);
                        var row = new Rect(0, i * 46, view.width, 42);
                        Fill(row, has ? new Color(0.28f, 0.24f, 0.1f) : new Color(0.13f, 0.13f, 0.16f));
                        if (has) Fill(new Rect(row.x, row.y, 4, row.height), GoldCol);
                        LocGUI.Label(new Rect(row.x + 12, row.y + 3, row.width - 20, 20), has ? $"<color=#ffd34d><b>{a.Name}</b></color>" : $"<color=#888888><b>{a.Name}</b></color>", small);
                        LocGUI.Label(new Rect(row.x + 12, row.y + 21, row.width - 20, 18), $"<color={(has ? "#dddddd" : "#777777")}>{a.Desc}</color>", tiny);
                    }
                    GUI.EndScrollView();
                    if (Button(new Rect(x, r.yMax - 46, bw, 32), "뒤로", back)) menuPage = CampMenuPage.Main;
                    break;
                }

                default:
                {
                    bool quit = menuPage == CampMenuPage.ConfirmQuit;
                    LocGUI.Label(new Rect(x + 2, y - 4, bw, 22), quit ? "게임을 종료할까요?" : "타이틀 화면으로 돌아갈까요?", small);
                    LocGUI.Label(new Rect(x + 2, y + 20, bw, 20), "<color=#8a8294>캠프 진행은 자동으로 저장되어 있습니다.</color>", tiny);
                    float hb = (bw - 10) / 2f;
                    if (Primary(new Rect(x, r.yMax - 56, hb, 38), "<b>확인</b>", true, labelC))
                    {
                        Meta.Save();
                        PlayerPrefs.Save();
                        menuOpen = false;
                        menuPage = CampMenuPage.Main;
                        if (quit)
                        {
#if UNITY_EDITOR
                            UnityEditor.EditorApplication.isPlaying = false;
#else
                            Application.Quit();
#endif
                        }
                        else SceneLoader.Load(SceneLoader.TitleScene);
                    }
                    if (Button(new Rect(x + hb + 10, r.yMax - 56, hb, 38), "취소", back, true, labelC)) menuPage = CampMenuPage.Main;
                    break;
                }
            }
        }

        float MenuSlider(Rect r, string name, float v)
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
            var hit = new Rect(bar.x - 6, r.y, bar.width + 12, r.height + 8);
            if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && e.button == 0 && hit.Contains(e.mousePosition))
            {
                v = Mathf.Clamp01((e.mousePosition.x - bar.x) / bar.width);
                e.Use();
            }
            return v;
        }

        void DrawTopBar()
        {
            var r = new Rect(0, 0, vw, TopH);
            Fill(r, new Color32(0x16, 0x13, 0x11, 0xff));
            Fill(new Rect(0, r.yMax - 2, vw, 2), UiTex.Line);
            Block(r);
            var d = Meta.Data;
            LocGUI.Label(new Rect(14, 9, 60, 24), "<b><color=#d9852a>캠프</color></b>", title);
            LocGUI.Label(new Rect(70, 12, 220, 20), $"<color=#bdb6c4>출정</color> <b>{d.runs}</b><color=#bdb6c4>회 · 클리어</color> <b><color=#ffd34d>{d.wins}</color></b><color=#bdb6c4>회</color>", small);
            Fill(new Rect(222, 10, 2, 22), UiTex.Line);
            if (Meta.ResourcesEnabled) LocGUI.Label(new Rect(236, 12, 360, 20),
                $"<color=#{ColorUtility.ToHtmlStringRGB(WoodCol)}>목재</color> <b>{d.wood}</b>   <color=#{ColorUtility.ToHtmlStringRGB(StoneCol)}>석재</color> <b>{d.stone}</b>   <color=#{ColorUtility.ToHtmlStringRGB(CrystalCol)}>마정석</color> <b>{d.crystal}</b>", small);

            var l = CampDefs.Leader(d.leader);
            var deck = Meta.DeckOf(d.leader);
            var problem = CampDefs.DeckProblem(deck);
            // 오른쪽부터: 출정 · | · 타이틀 · 난이도 · 지도자 · 다음 던전
            var go = new Rect(vw - 10 - 112, 5, 112, 32);
            if (Primary(go, problem == null ? "<b>출정  ▶</b>" : "<b>출정 ▶</b> <size=10>(덱 확인)</size>", true, labelC)) Sortie();
            if (go.Contains(Event.current.mousePosition))
                tip = problem == null ? $"{l?.Title} {l?.Name}의 덱({deck.Count}장)으로 새 던전에 들어갑니다." : $"<color=#ff9a7a>{problem}</color>";
            Fill(new Rect(go.x - 10, 10, 2, 22), UiTex.Line);
            // 설정 · 소리 아이콘
            var snd = new Rect(go.x - 20 - 28, 7, 28, 28);
            var gear = new Rect(snd.x - 4 - 28, 7, 28, 28);
            if (IconBtn(gear, "≡")) { menuOpen = true; menuPage = CampMenuPage.Settings; }
            if (gear.Contains(Event.current.mousePosition)) tip = "설정";
            bool muted = AudioManager.MasterVolume <= 0.001f;
            if (IconBtn(snd, muted ? "<color=#5c5566>♪</color>" : "♪"))
            {
                if (muted) AudioManager.MasterVolume = savedVolume > 0.01f ? savedVolume : 0.8f;
                else { savedVolume = AudioManager.MasterVolume; AudioManager.MasterVolume = 0f; }
                PlayerPrefs.Save();
            }
            if (snd.Contains(Event.current.mousePosition)) tip = muted ? "소리 켜기" : "소리 끄기";
            Fill(new Rect(gear.x - 8, 10, 2, 22), UiTex.Line);
            var titleBtn = new Rect(gear.x - 16 - 70, 7, 70, 28);
            if (Button(titleBtn, "타이틀", default)) { Meta.Save(); SceneLoader.Load(SceneLoader.TitleScene); }
            // 난이도 (쉬움 / 보통 / 어려움: 다운잼 유지비). 누를 때마다 다음 난이도로, 잠긴 난이도는 건너뛴다
            bool hardOpen = Meta.DifficultyUnlocked(2);
            string[] diffCol = { "#9fe09a", "#ffffff", "#ff9a7a" };
            var diff = new Rect(titleBtn.x - 8 - 70, 7, 70, 28);
            if (Button(diff, $"<b><color={diffCol[d.difficulty]}>{Meta.DifficultyNames[d.difficulty]}</color></b>", default))
            {
                int next = (d.difficulty + 1) % Meta.DifficultyNames.Length;
                if (!Meta.DifficultyUnlocked(next)) { next = 0; Toast("어려움은 잠겨 있습니다 — 먼저 보통 난이도로 던전을 클리어하세요."); }
                d.difficulty = next;
                Meta.Save();
                Toast(next == 0 ? "난이도 쉬움: 적의 체력 -30%, 공격력 -1." : next == 1 ? "난이도 보통: 유지비 없이 진행합니다." : "난이도 어려움: 유닛과 건물이 매 턴 다운잼(유지비)을 먹습니다.");
            }
            if (diff.Contains(Event.current.mousePosition))
                tip = "난이도 (클릭해서 바꾸기)\n<b>쉬움</b>: 적 체력 -30% · 공격력 -1\n<b>보통</b>: 유지비 없음\n<b>어려움</b>: 다운잼 유지비 — 유닛·건물이 매 턴 다운잼을 먹고, 못 먹으면 5턴 뒤부터 굶주려 약해집니다." +
                      (hardOpen ? "" : "\n<color=#ff9a7a>[잠김] 어려움: 보통 난이도를 한 번 클리어하면 열립니다.</color>");
            float x = diff.x - 8;
            if (l != null) x = TopChip(x, $"<color=#8a8294>지도자</color>  <b><color=#ffd34d>{l.Title} {l.Name}</color></b>", out _) - 8;
            string layout = $"<color={(d.nextFloors > 1 ? "#d9b3ff" : "#cfcfcf")}>▤ 총 {Mathf.Max(1, d.nextFloors)}개 층</color>";
            TopChip(x, $"<color=#8a8294>다음 던전</color>  <b>{layout}</b>", out var nextR);
            if (nextR.Contains(Event.current.mousePosition))
                tip = d.nextFloors > 1
                    ? $"다음 던전은 <b>{d.nextFloors}층</b>짜리 던전입니다 (매 판 1~5층 무작위).\n층 하나가 작은 대신 계단으로 오르내립니다. 본진과 보스는 무작위 층(같은 층일 수도).\n본진 층에서 멀수록 적이 강하고, 뚫린 층으로 뛰어내리거나 큰 범위 스킬이 위아래 층에 닿습니다."
                    : "다음 던전은 <b>1층</b>짜리 던전입니다 (넓은 한 층).";
        }

        // ── 왼쪽 패널 (탭) ────────────────────────────────
        void DrawSidePanel()
        {
            var r = new Rect(0, TopH, SideW, vh - TopH - HintH);
            Panel(r);
            string[] names = { "건설", "지도자", "덱", "아이템", "유물" };
            Tab[] tabs = { Tab.Build, Tab.Leader, Tab.Deck, Tab.Items, Tab.Relics };
            float tw = r.width / tabs.Length;
            Fill(new Rect(r.x, r.y, r.width, 38), new Color32(0x16, 0x13, 0x11, 0xff));
            for (int i = 0; i < tabs.Length; i++)
            {
                var tr = new Rect(r.x + i * tw, r.y, tw, 36);
                bool on = tab == tabs[i];
                bool hover = tr.Contains(Event.current.mousePosition) && GUI.enabled;
                if (on) Fill(tr, UiTex.Amber);
                else if (hover) Fill(tr, UiTex.Chip);
                if (i < tabs.Length - 1) Fill(new Rect(tr.xMax - 2, tr.y, 2, tr.height), UiTex.Line);
                var old = smallC.normal.textColor;
                smallC.normal.textColor = on ? (Color)UiTex.Ink : hover ? UiTex.TextHi : UiTex.Muted;
                LocGUI.Label(tr, $"<b>{names[i]}</b>", smallC);
                smallC.normal.textColor = old;
                if (LocGUI.Button(tr, GUIContent.none, GUIStyle.none))
                {
                    tab = tabs[i];
                    AudioManager.Sfx(Sounds.Click, 0.4f);
                }
            }
            Fill(new Rect(r.x, r.y + 36, r.width, 2), UiTex.Line);
            var body = new Rect(r.x + 12, r.y + 48, r.width - 24, r.height - 58);
            if (tab == Tab.Deck) { DrawDeckTab(new Rect(r.x, r.y + 38, r.width, r.height - 38)); return; }
            switch (tab)
            {
                case Tab.Build: DrawBuildTab(body); break;
                case Tab.Leader: DrawLeaderTab(body); break;
                case Tab.Items: DrawItemTab(body); break;
                case Tab.Relics: DrawRelicTab(body); break;
                default: DrawDeckTab(body); break;
            }
        }

        string CostText(Cost c, string sep = " · ")
        {
            if (!Meta.ResourcesEnabled) return "무료";
            var parts = new List<string>();
            string Col(int have, int need, Color col, string name) =>
                $"<color=#{(have >= need ? ColorUtility.ToHtmlStringRGB(col) : "ff6a5a")}>{name} {need}</color>";
            if (c.Wood > 0) parts.Add(Col(Meta.Data.wood, c.Wood, WoodCol, "목재"));
            if (c.Stone > 0) parts.Add(Col(Meta.Data.stone, c.Stone, StoneCol, "석재"));
            if (c.Crystal > 0) parts.Add(Col(Meta.Data.crystal, c.Crystal, CrystalCol, "마정석"));
            return parts.Count > 0 ? string.Join(sep, parts) : "무료";
        }

        void DrawBuildTab(Rect r)
        {
            LocGUI.Label(new Rect(r.x, r.y, r.width, 36), "<color=#8a8294>건물을 짓고 강화하세요.\n다른 건물은 모닥불 레벨까지만 강화할 수 있습니다.</color>", wrap);
            float rowH = 84f;
            var list = CampDefs.Buildings;
            var area = new Rect(r.x, r.y + 40, r.width, r.height - 40);
            var view = new Rect(0, 0, r.width - 16, list.Count * (rowH + 6));
            buildScroll = GUI.BeginScrollView(area, buildScroll, view);
            for (int i = 0; i < list.Count; i++)
            {
                var def = list[i];
                int lv = Meta.Level(def.Id);
                var row = new Rect(0, i * (rowH + 6), view.width, rowH);
                bool hover = row.Contains(Event.current.mousePosition);
                Row(row, hover, lv == 0);
                if (def.DungeonHelper) Fill(new Rect(row.x + 2, row.y + 2, 3, row.height - 4), new Color(0.45f, 0.85f, 0.45f));
                string lvText = lv > 0 ? $"<color=#ffd34d>Lv.{lv}</color><color=#8a8294>/{def.MaxLevel}</color>" : "<color=#8a8294>미건설</color>";
                LocGUI.Label(new Rect(row.x + 12, row.y + 6, row.width - 120, 22), $"<b>{def.Name}</b>  {lvText}{(def.DungeonHelper ? "  <color=#8fe08f><size=10>던전 지원</size></color>" : "")}", small);
                string effect = lv > 0 ? def.LevelDesc[lv] : def.Desc;
                LocGUI.Label(new Rect(row.x + 12, row.y + 28, row.width - 126, 52), $"<color=#bdb6c4><size=11>{effect}</size></color>", wrap);
                // 버튼에는 동작만, 비용은 버튼 아래 어두운 바탕에 자원마다 한 줄 (주황 바탕 위 색 글자는 안 읽힌다)
                var btn = new Rect(row.xMax - 104, row.y + 8, 94, 28);
                var costR = new Rect(btn.x - 6, btn.yMax + 2, btn.width + 6, row.yMax - btn.yMax - 4);
                if (Time.unscaledTime - builtAt < 1.2f && builtId == def.Id)   // 방금 지은/강화한 건물: 금빛으로 번쩍
                    UiTex.Frame(row, new Color(UiTex.Yellow.r, UiTex.Yellow.g, UiTex.Yellow.b, 1f - (Time.unscaledTime - builtAt) / 1.2f), 3f);
                if (lv == 0)
                {
                    var cost = def.Costs[0];
                    if (Primary(btn, "<b>건설</b>", Meta.CanAfford(cost), smallC)) Build(def);
                    LocGUI.Label(costR, $"<size=10>{CostText(cost, "\n")}</size>", tinyR);
                }
                else
                {
                    var cost = CampDefs.NextCost(def, lv);
                    if (!cost.HasValue) LocGUI.Label(btn, "<color=#ffd34d><b>최대</b></color>", smallC);
                    else
                    {
                        bool capped = lv >= CampDefs.LevelCap(def);
                        if (Primary(btn, "<b>강화</b>", !capped && Meta.CanAfford(cost.Value), smallC))
                            Upgrade(def);
                        LocGUI.Label(costR, capped ? $"<size=10><color=#8a8294>모닥불 Lv{lv + 1} 필요</color></size>" : $"<size=10>{CostText(cost.Value, "\n")}</size>", tinyR);
                    }
                }
                if (hover && lv > 0 && lv < def.MaxLevel) tip = $"다음 Lv{lv + 1}: {def.LevelDesc[lv + 1]}";
            }
            GUI.EndScrollView();
        }

        void DrawLeaderTab(Rect r)
        {
            LocGUI.Label(new Rect(r.x, r.y, r.width, 36), "<color=#bbbbbb>지도자마다 고유 효과와 덱이 다릅니다. 지휘 막사를 지어 새 지도자를 맞이하세요.</color>", wrap);
            float y = r.y + 42, h = 134f;
            foreach (var l in CampDefs.Leaders)
            {
                bool unlocked = CampDefs.LeaderUnlocked(l);
                bool cur = Meta.Data.leader == l.Id;
                var row = new Rect(r.x, y, r.width, h);
                Row(row, cur, !unlocked);
                Fill(new Rect(row.x + 2, row.y + 2, 3, row.height - 4), cur ? UiTex.Yellow : l.Color * (unlocked ? 0.8f : 0.3f));
                var art = new Rect(row.x + 10, row.y + 10, 120, 80);
                Fill(art, l.Color * 0.2f);
                var tex = Database.Cards.TryGetValue(l.PortraitCard, out var pc) ? CardPortraits.Get(pc) : null;
                if (tex != null)
                {
                    var old = GUI.color;
                    if (!unlocked) GUI.color = new Color(0.25f, 0.25f, 0.25f, 1f);
                    GUI.DrawTexture(art, tex, ScaleMode.StretchToFill, false);
                    GUI.color = old;
                }
                UiTex.Frame(art, new Color(0, 0, 0, 0.8f), 1f);
                float tx = art.xMax + 10, tw = row.xMax - tx - 8;
                LocGUI.Label(new Rect(tx, row.y + 6, tw, 22), $"<b>{l.Name}</b>  <color=#{ColorUtility.ToHtmlStringRGB(l.Color)}>{l.Title}</color>", label);
                LocGUI.Label(new Rect(tx, row.y + 28, tw, 36), $"<color=#ffd890>{l.Passive}</color>", wrap);
                var deckIds = new List<string>();
                foreach (var id in l.Pool) if (Database.Cards.TryGetValue(id, out var c) && c.Type == CardType.Unit) deckIds.Add(c.Name);
                LocGUI.Label(new Rect(tx, row.y + 62, tw, 44), $"<color=#999999><size=11>유닛: {string.Join(", ", deckIds)}</size></color>", wrap);
                var btn = new Rect(tx, row.yMax - 26, tw, 22);
                if (!unlocked) LocGUI.Label(btn, $"<color=#ff9a7a>잠김 — 지휘 막사 Lv{l.UnlockLevel} 필요</color>", small);
                else if (cur) LocGUI.Label(btn, "<color=#ffd34d>● 출정할 지도자</color>", small);
                else if (Button(new Rect(btn.x, btn.y - 2, 120, 24), "이 지도자로", new Color(0.3f, 0.38f, 0.5f), true, smallC))
                {
                    Meta.Data.leader = l.Id;
                    Meta.DeckOf(l.Id);
                    Meta.Save();
                    AudioManager.Sfx(Sounds.Click, 0.6f);
                    Toast($"{l.Title} {l.Name}이(가) 출정을 준비합니다.");
                }
                y += h + 8;
            }
        }

        void DrawDeckTab(Rect r)
        {
            var l = CampDefs.Leader(Meta.Data.leader);
            if (l == null) return;
            var deck = Meta.DeckOf(l.Id);
            int value = CampDefs.DeckValue(deck);
            string problem = CampDefs.DeckProblem(deck);

            // 머리 띠: 출정 덱 편성 + 덱 n/최대
            var head = new Rect(r.x + 2, r.y, r.width - 4, 40);
            Fill(head, new Color32(0x20, 0x1c, 0x26, 0xcc));
            Fill(new Rect(r.x, head.yMax, r.width, 2), UiTex.Line);
            LocGUI.Label(new Rect(head.x + 14, head.y, 240, head.height), "<color=#d9852a>■</color>  <b>출정 덱 편성</b>", smallL);
            bool sizeOk = deck.Count >= CampDefs.MinCards && deck.Count <= CampDefs.MaxCards;
            var badge = new Rect(head.xMax - 14 - 84, head.y + 9, 84, 22);
            UiTex.SpecPanel(badge, UiTex.Line, new Color32(0x16, 0x13, 0x11, 0xff));
            LocGUI.Label(badge, $"<b><color={(sizeOk ? "#ffd34d" : "#e0503c")}>덱 {deck.Count}/{CampDefs.MaxCards}</color></b>", smallC);
            if (badge.Contains(Event.current.mousePosition))
            {
                int luck = Meta.Level("training");
                var gp = new List<string>();
                for (int g = 0; g < Grades.Count; g++) gp.Add($"{Grades.Tag(g)} {Grades.ChancePct(g, luck)}%");
                tip = $"{l.Title} {l.Name}의 덱\n카드 {CampDefs.MinCards}~{CampDefs.MaxCards}장 · 가치 {CampDefs.MinValue}~{CampDefs.MaxValue} (지금 {value})\n유닛 등급 확률: {string.Join(" · ", gp)}";
            }

            // 덱에 든 카드 썸네일 (4열, 최대 2줄)
            var kinds = new List<string>();
            foreach (var id in deck) if (!kinds.Contains(id)) kinds.Add(id);
            float gx = r.x + 12, gy = head.yMax + 12, gw = (r.width - 24 - 3 * 8) / 4f, gh = gw * 0.75f;
            int shown = Mathf.Min(kinds.Count, 8);
            int gridRows = kinds.Count == 0 ? 0 : (shown + 3) / 4;
            for (int i = 0; i < shown; i++)
            {
                if (!Database.Cards.TryGetValue(kinds[i], out var c)) continue;
                var t = new Rect(gx + (i % 4) * (gw + 8), gy + (i / 4) * (gh + 8), gw, gh);
                Fill(t, UiTex.Line);
                var inner = new Rect(t.x + 2, t.y + 2, t.width - 4, t.height - 4);
                Fill(inner, UiTex.Chip);
                var tex = CardPortraits.Get(c);
                if (tex != null) GUI.DrawTexture(inner, tex, ScaleMode.ScaleAndCrop, false);
                int n = 0;
                foreach (var id in deck) if (id == c.Id) n++;
                var cap = new Rect(inner.x, inner.yMax - 16, inner.width, 16);
                Fill(cap, new Color(0, 0, 0, 0.8f));
                LocGUI.Label(new Rect(cap.x + 3, cap.y, cap.width - 26, cap.height), c.Name, tiny);
                LocGUI.Label(new Rect(cap.x, cap.y, cap.width - 3, cap.height), $"<b><color=#ffd34d>x{n}</color></b>", tinyR);
                if (i == 7 && kinds.Count > 8) { Fill(inner, new Color(0, 0, 0, 0.6f)); LocGUI.Label(inner, $"<b>+{kinds.Count - 7}</b>", labelC); }
                if (t.Contains(Event.current.mousePosition)) tip = $"<b>{c.Name}</b> x{n}\n{Database.CardDesc(c)}";
            }
            float listTop = gy + (gridRows > 0 ? gridRows * (gh + 8) + 4 : 0);
            Fill(new Rect(r.x, listTop, r.width, 2), UiTex.Line);

            // 보유 카드 목록
            LocGUI.Label(new Rect(r.x + 12, listTop + 10, 200, 18), "<color=#8a8294><b>보유 카드 목록</b></color>", tiny);
            LocGUI.Label(new Rect(r.x + 12, listTop + 10, r.width - 24, 18), "<color=#8a8294><b>가치 / 수량</b></color>", tinyR);
            float rowH = 50f;
            var pool = l.Pool;
            float footH = 44f;
            var area = new Rect(r.x + 12, listTop + 32, r.width - 24, r.yMax - footH - listTop - 36);
            var view = new Rect(0, 0, area.width - 16, pool.Length * (rowH + 6));
            deckScroll = GUI.BeginScrollView(area, deckScroll, view);
            for (int i = 0; i < pool.Length; i++)
            {
                if (!Database.Cards.TryGetValue(pool[i], out var c)) continue;
                int count = 0;
                foreach (var id in deck) if (id == c.Id) count++;
                var row = new Rect(0, i * (rowH + 6), view.width, rowH);
                bool hover = row.Contains(Event.current.mousePosition);
                Fill(row, hover ? UiTex.Amber : UiTex.Line);
                Fill(new Rect(row.x + 2, row.y + 2, row.width - 4, row.height - 4), UiTex.Chip);
                var costBox = new Rect(row.x + 10, row.y + 14, 22, 22);
                Fill(costBox, UiTex.Line);
                Fill(new Rect(costBox.x + 1, costBox.y + 1, costBox.width - 2, costBox.height - 2), new Color32(0x16, 0x13, 0x11, 0xff));
                LocGUI.Label(costBox, $"<b><color=#8fd8ff>{c.Value}</color></b>", tinyC);
                string req = c.RequiresTag != null ? $" <color=#ffcc66><size=10>★{(c.RequiresTag == "hall" ? "전당" : "마법탑")}</size></color>" : "";
                LocGUI.Label(new Rect(costBox.xMax + 10, row.y + 7, row.width - 150, 20), $"<b>{c.Name}</b>{req}", small);
                LocGUI.Label(new Rect(costBox.xMax + 10, row.y + 27, row.width - 150, 18), $"<color=#8a8294>{TypeName(c.Type)}</color>", tiny);
                if (hover) tip = $"<b>{c.Name}</b>\n{Database.CardDesc(c)}";

                var minus = new Rect(row.xMax - 86, row.y + 13, 24, 24);
                var plus = new Rect(row.xMax - 34, row.y + 13, 24, 24);
                LocGUI.Label(new Rect(minus.xMax, row.y + 13, plus.x - minus.xMax, 24), count > 0 ? $"<b><color=#ffd34d>{count}</color></b>" : "<color=#5c5566>0</color>", labelC);
                if (Button(minus, "−", default, count > 0, labelC))
                {
                    deck.Remove(c.Id);
                    Meta.Save();
                    AudioManager.Sfx(Sounds.Click, 0.4f);
                }
                bool canAdd = count < CampDefs.MaxCopies && deck.Count < CampDefs.MaxCards && value + c.Value <= CampDefs.MaxValue;
                if (Button(plus, "+", default, canAdd, labelC))
                {
                    deck.Add(c.Id);
                    Meta.Save();
                    AudioManager.Sfx(Sounds.CardDraw, 0.5f);
                }
            }
            GUI.EndScrollView();

            // 아래 줄: 빨간 경고 (문제가 없으면 출정 가능) + 기본 덱 버튼
            var foot = new Rect(r.x, r.yMax - footH, r.width, footH);
            Fill(new Rect(foot.x, foot.y, foot.width, 2), UiTex.Line);
            Fill(new Rect(foot.x + 2, foot.y + 2, foot.width - 4, foot.height - 2), new Color32(0x16, 0x13, 0x11, 0xff));
            LocGUI.Label(new Rect(foot.x + 14, foot.y + 2, foot.width - 120, foot.height), problem == null
                ? $"<b><color=#9fe89f>출정 가능</color></b>  <color=#8a8294>가치 {value} ({CampDefs.MinValue}~{CampDefs.MaxValue})</color>"
                : $"<b><color=#e0503c>※ {problem}</color></b>", new GUIStyle(tiny) { alignment = TextAnchor.MiddleLeft, wordWrap = true });
            if (Button(new Rect(foot.xMax - 14 - 84, foot.y + 10, 84, 26), "기본 덱으로", default, true, tinyC))
            {
                Meta.ResetDeck(l.Id);
                Meta.Save();
                Toast("기본 덱으로 되돌렸습니다.");
            }
        }

        Vector2 itemScroll;

        /// <summary>아이템 탭: 아이템 카드 확률과 아이템마다 나오는 정도(가중치)를 정한다. 유닛·스킬·건물 카드와 따로 적용.</summary>
        void DrawItemTab(Rect r)
        {
            LocGUI.Label(new Rect(r.x, r.y, r.width, 40), "<color=#bbbbbb>던전에서 카드를 얻을 때(처치 · 상자 · 둥지 · 퀘스트) 아래 확률로 아이템 카드가 대신 나옵니다. 아이템마다 나오는 정도를 고르세요 (0 = 안 나옴).</color>", wrap);
            float y = r.y + 46;
            int share = Meta.ItemShare;
            LocGUI.Label(new Rect(r.x, y + 4, 200, 22), $"<b>아이템 카드 확률</b>  <color=#ffd34d>{share}%</color>", small);
            if (Button(new Rect(r.xMax - 92, y, 40, 28), "-", new Color(0.45f, 0.25f, 0.22f), share > 0, labelC)) { Meta.ItemShare = share - 2; Meta.Save(); }
            if (Button(new Rect(r.xMax - 46, y, 40, 28), "+", new Color(0.25f, 0.45f, 0.28f), share < 50, labelC)) { Meta.ItemShare = share + 2; Meta.Save(); }
            y += 38;
            float total = 0f;
            foreach (var it in ItemDb.List) total += Meta.ItemWeight(it.Id) * it.Weight;
            float rowH = 46f;
            var area = new Rect(r.x, y, r.width, r.yMax - y - 10);
            var view = new Rect(0, 0, r.width - 16, ItemDb.List.Count * (rowH + 4));
            itemScroll = GUI.BeginScrollView(area, itemScroll, view);
            for (int i = 0; i < ItemDb.List.Count; i++)
            {
                var it = ItemDb.List[i];
                int step = Meta.ItemWeightStep(it.Id);
                float pct = total > 0f ? Meta.ItemWeight(it.Id) * it.Weight / total * share : 0f;
                var row = new Rect(0, i * (rowH + 4), view.width, rowH);
                Row(row, false, step == 0);
                Fill(new Rect(row.x + 2, row.y + 2, 3, row.height - 4), it.Color);
                LocGUI.Label(new Rect(row.x + 10, row.y + 3, 220, 20), $"<b>{it.Name}</b>  <color=#aaaaaa><size=10>{ItemDb.KindName(it.Kind)}</size></color>", small);
                LocGUI.Label(new Rect(row.x + 10, row.y + 23, 230, 20), $"<color=#aaaaaa>{it.Desc}</color>", tiny);
                if (row.Contains(Event.current.mousePosition)) tip = ItemDb.FullDesc(it) + $"\n\n카드 1장당 이 아이템이 나올 확률 약 {pct:0.0}%";
                var minus = new Rect(row.xMax - 112, row.y + 9, 28, 28);
                var plus = new Rect(row.xMax - 32, row.y + 9, 28, 28);
                LocGUI.Label(new Rect(minus.xMax, row.y + 4, plus.x - minus.xMax, 20), step == 0 ? "<color=#666666>안 나옴</color>" : new string('●', step) + $"<color=#555555>{new string('●', 5 - step)}</color>", tinyC);
                LocGUI.Label(new Rect(minus.xMax, row.y + 22, plus.x - minus.xMax, 20), $"<color=#ffd34d>{pct:0.0}%</color>", tinyC);
                if (Button(minus, "-", new Color(0.45f, 0.25f, 0.22f), step > 0, labelC)) { Meta.SetItemWeight(it.Id, step - 1); Meta.Save(); }
                if (Button(plus, "+", new Color(0.25f, 0.45f, 0.28f), step < 5, labelC)) { Meta.SetItemWeight(it.Id, step + 1); Meta.Save(); }
            }
            GUI.EndScrollView();
        }

        Vector2 relicScroll;
        void DrawRelicTab(Rect r)
        {
            var d = Meta.Data;
            int slots = Relics.Slots, on = 0;
            foreach (var id in d.relicsOn) if (d.relics.Contains(id)) on++;
            string head = slots == 0 ? "<color=#ff9a7a>유물 보관소를 지어야 장착할 수 있습니다 (건설 탭).</color>"
                                     : $"<b>장착</b> <color=#ffd34d>{Mathf.Min(on, slots)}/{slots}</color>  <color=#bbbbbb>— 보관소 레벨을 올리면 칸이 늘어납니다.</color>";
            LocGUI.Label(new Rect(r.x, r.y, r.width, 40), head + "\n<color=#bbbbbb>유물: 보스 · 클리어 확정, 룸 보스 15%, 상자 · 오브젝트 1%. 클리어하면 모두, 포기 · 패배하면 50% 확률로 가져옵니다.</color>", wrap);
            float y = r.y + 48, rowH = 46f;
            var area = new Rect(r.x, y, r.width, r.yMax - y - 10);
            var view = new Rect(0, 0, r.width - 16, Relics.List.Count * (rowH + 4));
            relicScroll = GUI.BeginScrollView(area, relicScroll, view);
            for (int i = 0; i < Relics.List.Count; i++)
            {
                var rl = Relics.List[i];
                bool have = d.relics.Contains(rl.Id), equipped = have && d.relicsOn.Contains(rl.Id);
                var row = new Rect(0, i * (rowH + 4), view.width, rowH);
                Row(row, equipped, !have);
                Fill(new Rect(row.x + 2, row.y + 2, 3, row.height - 4), have ? rl.Color : new Color(0.3f, 0.3f, 0.3f));
                LocGUI.Label(new Rect(row.x + 10, row.y + 3, 240, 20), have ? $"<b>{rl.Name}</b>" : "<color=#666666><b>???</b></color>", small);
                LocGUI.Label(new Rect(row.x + 10, row.y + 23, 260, 20), have ? $"<color=#aaaaaa>{rl.Desc}</color>" : "<color=#555555>아직 찾지 못한 유물</color>", tiny);
                if (!have) continue;
                var btn = new Rect(row.xMax - 76, row.y + 9, 70, 28);
                bool can = equipped || (slots > 0 && on < slots);
                if (Button(btn, equipped ? "해제" : "장착", equipped ? new Color(0.45f, 0.25f, 0.22f) : new Color(0.25f, 0.45f, 0.28f), can, labelC))
                {
                    if (equipped) d.relicsOn.Remove(rl.Id); else d.relicsOn.Add(rl.Id);
                    Meta.Save();
                    AudioManager.Sfx(Sounds.Click, 0.4f);
                }
            }
            GUI.EndScrollView();
        }

        static Color TypeColor(CardType t) => t == CardType.Unit ? new Color(0.22f, 0.42f, 0.85f) : t == CardType.Building ? new Color(0.78f, 0.5f, 0.18f) : new Color(0.58f, 0.3f, 0.82f);
        static string TypeName(CardType t) => t == CardType.Unit ? "유닛" : t == CardType.Building ? "건물" : "스킬";

        void DrawHint()
        {
            var r = new Rect(0, vh - HintH, vw, HintH);
            Fill(r, new Color32(0x16, 0x13, 0x11, 0xff));
            Fill(new Rect(0, r.y, vw, 2), UiTex.Line);
            Block(r);
            string text = "<b><color=#e6e1d6>[1-5]</color></b> 탭 전환    <b><color=#e6e1d6>[Space/Enter]</color></b> 출정    <b><color=#e6e1d6>[Esc]</color></b> 메뉴";
            LocGUI.Label(new Rect(14, r.y + 6, vw - 200, 20), $"<color=#8a8294>{text}</color>", tiny);
            LocGUI.Label(new Rect(vw - 200, r.y + 6, 186, 20), $"<color=#5c5566>DungeonDice v{Application.version}</color>", tinyR);
        }

        // ── 새 게임 첫 캠프 안내 (던전 튜토리얼과 같은 기록 · 끄기를 쓴다: NEW GAME이면 다시 뜬다) ──
        bool CampGuideSeen()
        {
            if (PlayerPrefs.GetInt("tut_off", 0) == 1) return true;
            return System.Array.IndexOf(PlayerPrefs.GetString("tut_seen", "").Split(','), "camp") >= 0;
        }

        void DrawCampGuide()
        {
            if (CampGuideSeen()) return;
            float w = Mathf.Min(520f, vw - SideW - 40f);
            const string body =
                "출정 전에 준비하는 곳입니다.\n" +
                "<b>건설</b>: 던전에서 모은 목재 · 석재 · 마정석으로 건물을 짓습니다.\n" +
                "<b>지도자</b>: 이번 출정을 이끌 지도자를 고릅니다.\n" +
                "<b>덱</b>: 던전에 가져갈 카드를 편성합니다.\n" +
                "준비가 끝나면 오른쪽 위 <b>출정</b>(Space)을 누르세요.";
            float bh = wrap.CalcHeight(new GUIContent(body), w - 28f);
            var r = new Rect(SideW + (vw - SideW - w) / 2f, vh * 0.3f, w, bh + 96f);
            UiTex.SpecPanel(r, UiTex.Amber, new Color(0.086f, 0.075f, 0.067f, 0.97f));
            Block(r);
            LocGUI.Label(new Rect(r.x + 14, r.y + 10, w - 28, 26), "<b><color=#d9852a>캠프</color></b>", title);
            LocGUI.Label(new Rect(r.x + 14, r.y + 42, w - 28, bh), body, wrap);
            if (Primary(new Rect(r.x + 14, r.yMax - 42, 120, 30), "<b>알겠습니다</b>", true, smallC))
            {
                var seen = PlayerPrefs.GetString("tut_seen", "");
                PlayerPrefs.SetString("tut_seen", seen.Length > 0 ? seen + ",camp" : "camp");
                PlayerPrefs.Save();
                AudioManager.Sfx(Sounds.Click, 0.5f);
            }
        }

        void DrawToast()
        {
            float t = Time.unscaledTime - toastAt;
            if (string.IsNullOrEmpty(toast) || t > 5f) return;
            float a = t > 4.3f ? (5f - t) / 0.7f : 1f;
            var old = GUI.color;
            GUI.color = new Color(1, 1, 1, a);
            var size = small.CalcSize(new GUIContent(toast));
            float w = Mathf.Min(vw - 40, size.x + 44);
            var r = new Rect((vw - w) / 2f, TopH + 8, w, 30);
            UiTex.SpecPanel(r, UiTex.Line, new Color32(0x16, 0x13, 0x11, 0xff));
            Fill(new Rect(r.x + 12, r.y + 12, 6, 6), UiTex.Amber);
            LocGUI.Label(new Rect(r.x + 24, r.y, r.width - 28, r.height), toast, smallL);
            GUI.color = old;
        }

        void DrawTip()
        {
            if (string.IsNullOrEmpty(tip)) return;
            var mp = Event.current.mousePosition;
            float maxW = 320f;
            var size = small.CalcSize(new GUIContent(tip));
            float tw = Mathf.Min(maxW, size.x + 4);
            float th = size.x + 4 > maxW ? wrap.CalcHeight(new GUIContent(tip), tw) : size.y;
            var r = new Rect(mp.x + 16, mp.y + 14, tw + 18, th + 10);
            if (r.xMax > vw) r.x = vw - r.width;
            if (r.yMax > vh) r.y = vh - r.height;
            Fill(r, new Color(0, 0, 0, 0.9f));
            LocGUI.Label(new Rect(r.x + 9, r.y + 5, tw, th), tip, size.x + 4 > maxW ? wrap : small);
        }
    }
}
