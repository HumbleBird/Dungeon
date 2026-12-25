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
    public partial class CampScreen : MonoBehaviour
    {
        const float RefHeight = 900f;
        const float NavX = 62f, NavW = 325f;

        enum Tab { None, Build, Leader, Deck, Items, Relics }
        Tab tab = Tab.None;
        Vector2 deckScroll, buildScroll;
        string toast;
        float toastAt = -100f;
        string builtId;            // 방금 지은/강화한 건물 (건설 탭에서 번쩍임)
        float builtAt = -100f;
        string tip;
        Texture2D background, backgroundOpen;

        float scale = 1f, vw, vh;
        readonly List<Rect> blockers = new List<Rect>();
        GUIStyle label, labelC, small, smallC, smallR, smallL, tiny, tinyC, tinyR, wrap, title, big;
        Font font;

        static readonly Color GoldCol = UiSkin.Yellow;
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
            background = UiSkin.Tex("bg_camp");
            backgroundOpen = UiSkin.Tex("bg_camp_open");
            if (background == null) background = Resources.Load<Texture2D>("Art/UI/CampBackground");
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
                else if (tab != Tab.None) tab = Tab.None;   // 열린 판부터 닫는다
                else { menuOpen = true; menuPage = CampMenuPage.Main; }
                AudioManager.Sfx(Sounds.Click, 0.5f);
            }
            if (menuOpen) return;
            if (kb.digit1Key.wasPressedThisFrame) tab = tab == Tab.Build ? Tab.None : Tab.Build;
            if (kb.digit2Key.wasPressedThisFrame) tab = tab == Tab.Leader ? Tab.None : Tab.Leader;
            if (kb.digit3Key.wasPressedThisFrame) tab = tab == Tab.Deck ? Tab.None : Tab.Deck;
            if (kb.digit4Key.wasPressedThisFrame) tab = tab == Tab.Items ? Tab.None : Tab.Items;
            if (kb.digit5Key.wasPressedThisFrame) tab = tab == Tab.Relics ? Tab.None : Tab.Relics;
            if (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame) Sortie();
        }

        bool escRequested;

        /// <summary>모바일: 메뉴 버튼.</summary>
        void DrawTouchButtons()
        {
            if (!TouchInput.ShowButtons || menuOpen) return;
            var r = new Rect(vw - 112f, 76f, 72f, 42f);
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
            label = new GUIStyle(GUI.skin.label) { font = font, fontSize = 17, richText = true, wordWrap = false };
            label.normal.textColor = UiTex.TextCol;
            labelC = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter };
            small = new GUIStyle(label) { fontSize = 16 };
            smallC = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter };
            smallR = new GUIStyle(small) { alignment = TextAnchor.MiddleRight };
            tiny = new GUIStyle(label) { fontSize = 14 };
            tinyC = new GUIStyle(tiny) { alignment = TextAnchor.MiddleCenter };
            tinyR = new GUIStyle(tiny) { alignment = TextAnchor.UpperRight };
            smallL = new GUIStyle(small) { alignment = TextAnchor.MiddleLeft };
            wrap = new GUIStyle(small) { wordWrap = true };
            title = UiTex.Carved(new GUIStyle(label) { fontSize = 31, alignment = TextAnchor.MiddleLeft });
            big = UiTex.Carved(new GUIStyle(labelC) { fontSize = 40 });
            nav = UiTex.Carved(new GUIStyle(label) { fontSize = 25, alignment = TextAnchor.MiddleLeft });
            nameL = UiTex.Carved(new GUIStyle(label) { fontSize = 22, alignment = TextAnchor.MiddleLeft });
            btn = UiTex.Carved(new GUIStyle(labelC) { fontSize = 20 });
        }

        GUIStyle nav, nameL, btn;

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
            UiTex.ButtonFace(r, primary, hover, enabled);
            var st = style ?? btn;
            var old = st.normal.textColor;
            st.normal.textColor = UiTex.ButtonText(primary, hover, enabled);
            LocGUI.Fit(new Rect(r.x + 6, r.y, r.width - 12, r.height), text, st, 9);
            st.normal.textColor = old;
            Block(r);
            return enabled && LocGUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        /// <summary>목록 행 바탕: 칩 + 테두리 (켜짐/선택 = 호박색 테두리).</summary>
        static void Row(Rect r, bool on, bool dim = false)
        {
            UiTex.RowFace(r, on, dim);
        }


        void OnGUI()
        {
            if (label == null || styleLang != Loc.Lang) InitStyles();
            GUI.depth = 0;
            scale = Mathf.Clamp(Screen.height / RefHeight, 0.6f, 3f);
            vw = Screen.width / scale;
            vh = Screen.height / scale;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            UiSkin.Begin();
            if (Event.current.type == EventType.Repaint) blockers.Clear();
            tip = null;

            // 배경 그림: 판이 열리면 사람들이 왼쪽으로 비켜 난 그림
            Fill(new Rect(0, 0, vw, vh), Color.black);
            UiSkin.Cover(new Rect(0, 0, vw, vh), tab != Tab.None && backgroundOpen != null ? backgroundOpen : background, 0.5f, 1f);
            UiSkin.FadeH(new Rect(0, 0, 620, vh), new Color(0.02f, 0.016f, 0.014f, 0.85f));   // 메뉴 글자가 밝은 짐수레에 묻히지 않게
            bool wasEnabled = GUI.enabled;
            GUI.enabled = !menuOpen;   // 메뉴가 열려 있으면 뒤의 버튼은 눌리지 않게
            DrawNav();
            DrawResources();
            if (tab == Tab.None) { DrawLeaderCard(); DrawSortieBox(); }
            else DrawPanel();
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
            float w = menuPage == CampMenuPage.Achievements ? 640f : 460f;
            float h = menuPage switch
            {
                CampMenuPage.Main => 380f,
                CampMenuPage.Settings => 446f,
                CampMenuPage.Achievements => Mathf.Min(680f, vh - 80f),
                _ => 230f,
            };
            var r = new Rect(vw / 2f - w / 2f, vh / 2f - h / 2f, w, h);
            UiSkin.Glow(new Rect(r.x - 220, r.y - 160, r.width + 440, r.height + 320), new Color(0, 0, 0, 0.8f));
            UiTex.PanelFace(r);
            Block(r);
            float x = r.x + 30, y = r.y + 92, bw = w - 60;
            string head = menuPage switch { CampMenuPage.Main => "메뉴", CampMenuPage.Settings => "설정", CampMenuPage.Achievements => "업적", CampMenuPage.ConfirmQuit => "게임 종료", _ => "타이틀로" };
            UiTex.Shadow(new Rect(x, r.y + 20, bw, 44), head, title, UiTex.TextHi);
            LocGUI.Label(new Rect(x, r.y + 20, bw, 44), "<color=#94887c>Esc</color>", smallR);
            Fill(new Rect(r.x + 26, r.y + 72, r.width - 52, 1.25f), new Color(0.48f, 0.4f, 0.27f, 0.6f));
            var mainCol = new Color(0.25f, 0.28f, 0.38f);
            var back = new Color(0.3f, 0.3f, 0.35f);
            switch (menuPage)
            {
                case CampMenuPage.Main:
                    if (Primary(new Rect(x, y, bw, 44), "계속하기")) menuOpen = false;
                    y += 52;
                    if (Button(new Rect(x, y, bw, 44), "설정", mainCol)) menuPage = CampMenuPage.Settings;
                    y += 52;
                    if (Button(new Rect(x, y, bw, 44), $"업적  <color=#ffb855>{Achievements.UnlockedCount}/{Achievements.All.Length}</color>", mainCol)) menuPage = CampMenuPage.Achievements;
                    y += 52;
                    if (Button(new Rect(x, y, bw, 44), "타이틀 화면으로", mainCol)) menuPage = CampMenuPage.ConfirmTitle;
                    y += 52;
                    if (Button(new Rect(x, y, bw, 44), "<color=#e0503c>게임 종료</color>", mainCol)) menuPage = CampMenuPage.ConfirmQuit;
                    break;

                case CampMenuPage.Settings:
                    AudioManager.MasterVolume = MenuSlider(new Rect(x, y, bw, 34), "전체 음량", AudioManager.MasterVolume); y += 46;
                    AudioManager.BgmVolume = MenuSlider(new Rect(x, y, bw, 34), "배경음", AudioManager.BgmVolume); y += 46;
                    AudioManager.SfxVolume = MenuSlider(new Rect(x, y, bw, 34), "효과음", AudioManager.SfxVolume); y += 46;
                    if (Button(new Rect(x, y, bw, 38), "Language: " + Loc.Names[Loc.Lang], mainCol)) Loc.Cycle();
                    y += 46;
                    if (Button(new Rect(x, y, bw, 38), "조작키 설정", mainCol)) { menuPage = CampMenuPage.Keys; keyScreen.Open(); }
                    y += 46;
                    LocGUI.Label(new Rect(x, y, bw, 24), "<color=#888888>전투 관련 설정은 던전 안의 Esc 메뉴에 있습니다.</color>", small);
                    if (Button(new Rect(x, r.yMax - 66, bw, 40), "뒤로", back)) { PlayerPrefs.Save(); menuPage = CampMenuPage.Main; }
                    break;

                case CampMenuPage.Achievements:
                {
                    var area = new Rect(x, y, bw, r.yMax - 82 - y);
                    var view = new Rect(0, 0, bw - 18, Achievements.All.Length * 62);
                    achScroll = GUI.BeginScrollView(area, achScroll, view);
                    for (int i = 0; i < Achievements.All.Length; i++)
                    {
                        var a = Achievements.All[i];
                        bool has = Achievements.Has(a.Id);
                        var row = new Rect(0, i * 62, view.width, 56);
                        UiTex.RowFace(row, has, !has);
                        UiSkin.Icon(new Vector2(row.x + 30, row.center.y), "g_star_l", has ? 1f : 0.25f);
                        LocGUI.Label(new Rect(row.x + 60, row.y + 6, row.width - 70, 24), has ? $"<color=#ffb855><b>{a.Name}</b></color>" : $"<color=#888888><b>{a.Name}</b></color>", small);
                        LocGUI.Label(new Rect(row.x + 60, row.y + 30, row.width - 70, 22), $"<color={(has ? "#dddddd" : "#777777")}>{a.Desc}</color>", tiny);
                    }
                    GUI.EndScrollView();
                    if (Button(new Rect(x, r.yMax - 66, bw, 40), "뒤로", back)) menuPage = CampMenuPage.Main;
                    break;
                }

                default:
                {
                    bool quit = menuPage == CampMenuPage.ConfirmQuit;
                    LocGUI.Label(new Rect(x + 2, y - 6, bw, 26), quit ? "게임을 종료할까요?" : "타이틀 화면으로 돌아갈까요?", small);
                    LocGUI.Label(new Rect(x + 2, y + 20, bw, 20), "<color=#94887c>캠프 진행은 자동으로 저장되어 있습니다.</color>", tiny);
                    float hb = (bw - 10) / 2f;
                    if (Primary(new Rect(x, r.yMax - 72, hb, 44), "확인"))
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
                    if (Button(new Rect(x + hb + 10, r.yMax - 72, hb, 44), "취소", back)) menuPage = CampMenuPage.Main;
                    break;
                }
            }
        }

        float MenuSlider(Rect r, string name, float v)
        {
            LocGUI.Label(new Rect(r.x, r.y - 2, r.width, 20), $"<color=#c4b8a6>{name}</color>", tiny);
            LocGUI.Label(new Rect(r.xMax - 60, r.y - 2, 60, 20), $"<color=#ffb855>{Mathf.RoundToInt(v * 100)}%</color>", tinyR);
            var bar = new Rect(r.x, r.y + 20, r.width, 12);
            UiTex.Gauge(bar, v, "fl_gold", false, UiTex.Amber);
            UiSkin.Icon(new Vector2(Mathf.Clamp(bar.x + bar.width * v, bar.x + 7, bar.xMax - 7), bar.center.y), "pip");
            var e = Event.current;
            var hit = new Rect(bar.x - 6, r.y, bar.width + 12, r.height + 4);
            if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && e.button == 0 && hit.Contains(e.mousePosition))
            {
                v = Mathf.Clamp01((e.mousePosition.x - bar.x) / bar.width);
                e.Use();
            }
            return v;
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
            float w = Mathf.Min(640f, vw - NavX - NavW - 80f);
            const string body =
                "출정 전에 준비하는 곳입니다.\n" +
                "<b>건설</b>: 던전에서 모은 목재 · 석재 · 마정석으로 건물을 짓습니다.\n" +
                "<b>지도자</b>: 이번 출정을 이끌 지도자를 고릅니다.\n" +
                "<b>덱</b>: 던전에 가져갈 카드를 편성합니다.\n" +
                "준비가 끝나면 <b>출정</b>(Space)을 누르세요.";
            float bh = wrap.CalcHeight(new GUIContent(Loc.T(body)), w - 64f);
            var r = new Rect(NavX + NavW + (vw - NavX - NavW - w) / 2f, vh * 0.24f, w, bh + 160f);
            UiSkin.Glow(new Rect(r.x - 180, r.y - 130, r.width + 360, r.height + 260), new Color(0, 0, 0, 0.75f));
            UiTex.PanelFace(r);
            Block(r);
            UiTex.Shadow(new Rect(r.x + 32, r.y + 20, w - 64, 40), "캠프", title, UiTex.TextHi);
            LocGUI.Label(new Rect(r.x + 32, r.y + 72, w - 64, bh), body, wrap);
            if (Primary(new Rect(r.x + 32, r.yMax - 68, 180, 42), "알겠습니다"))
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
            var size = small.CalcSize(new GUIContent(Loc.T(toast)));
            float w = Mathf.Min(vw - 40, size.x + 60);
            var r = new Rect((vw - w) / 2f, 22, w, 40);
            UiTex.SlotFace(r);
            LocGUI.Fit(new Rect(r.x + 16, r.y, r.width - 32, r.height), toast, smallC, 11);
            GUI.color = old;
        }

        void DrawTip()
        {
            if (string.IsNullOrEmpty(tip)) return;
            var mp = Event.current.mousePosition;
            float maxW = 400f;
            var content = new GUIContent(Loc.T(tip));
            float tw = small.CalcSize(content).x + 4f, th;
            bool multi = tw > maxW;
            if (multi) { tw = maxW; th = wrap.CalcHeight(content, tw); }
            else th = small.CalcSize(content).y;
            var r = new Rect(mp.x + 16, mp.y + 14, tw + 32, th + 26);
            if (r.xMax > vw) r.x = vw - r.width;
            if (r.yMax > vh) r.y = mp.y - r.height - 8;
            Fill(new Rect(r.x + 3, r.y + 3, r.width - 6, r.height - 6), new Color(0.045f, 0.038f, 0.034f, 1f));
            UiSkin.Draw(r, UiSkin.Plate.Tip);
            LocGUI.Label(new Rect(r.x + 16, r.y + 12, tw, th + 2), tip, multi ? wrap : small);
        }
    }
}
