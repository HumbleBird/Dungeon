using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DungeonDice
{
    /// <summary>
    /// 시작 씬: 회사 로고(Company_Main_01) → 타이틀 메뉴(BG_LobbyScene_001 배경).
    /// 레이아웃은 Assets/Archive/image (14).png 시안을 따른다. 세로 900 가상 해상도 기준.
    /// </summary>
    public partial class TitleScreen : MonoBehaviour
    {
        const float RefHeight = 900f;
        const float LogoFadeIn = 0.9f, LogoHold = 1.6f, LogoFadeOut = 0.8f;
        const float MenuFadeIn = 0.8f;

        static readonly Color LogoBg = new Color(0.027f, 0.043f, 0.117f);
        static readonly Color Ink = new Color(0.07f, 0.07f, 0.08f);
        static readonly Color PanelGray = new Color(0.8f, 0.8f, 0.8f);
        static readonly Color PanelWhite = new Color(0.96f, 0.96f, 0.96f);

        enum Stage { Logo, Menu }

        Stage stage = Stage.Logo;
        float stageStart;
        float scale = 1f, vw, vh;

        Texture2D logo, bg;
        GUIStyle titleStyle, buttonStyle, smallStyle, toastStyle, cornerStyle;

        string toast;
        float toastAt = -10f;

        // 메뉴 하위 화면 (게임 안 메뉴와 같은 저장/설정/업적 데이터를 사용)
        enum Page { Main, Slots, Settings, Achievements, Login, Account, Update }
        Page page = Page.Main;
        Vector2 pageScroll;
        GUIStyle krStyle, krSmall, krTitle, krField;
        string nickInput = "", accountError;
        int dragSlider = -1;

        struct Ember { public Vector2 Pos; public Vector2 Vel; public float Life, Age, Size; }
        readonly List<Ember> embers = new List<Ember>();
        float emberAcc;

        void Start()
        {
            logo = Resources.Load<Texture2D>("Art/UI/BackGround/Company_Main_01");
            bg = Resources.Load<Texture2D>("Art/UI/BackGround/BG_LobbyScene_001");
            stageStart = Time.unscaledTime;
            GameManager.LoadSettingsPrefs();
            if (logo == null) GoMenu();
            AudioManager.PlayBgm(Sounds.TitleBgm);
        }

        void GoMenu()
        {
            stage = Stage.Menu;
            stageStart = Time.unscaledTime;
            // 처음 시작: 개인 계정(Google / 게스트)부터 만든다
            if (!Account.HasAccount) page = Page.Login;
            StartCoroutine(Updater.CheckOnce());   // 새 버전 확인 (UpdateConfig.manifestUrl)
        }

        /// <summary>지금 화면을 벗어날 수 없는가 (계정 만들기 / 필수 업데이트).</summary>
        bool PageLocked => page == Page.Login || (page == Page.Update && Updater.Mandatory);

        float StageTime => Time.unscaledTime - stageStart;

        void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            TouchInput.Tick();
            bool anyPress = (kb != null && kb.anyKey.wasPressedThisFrame) || (mouse != null && mouse.leftButton.wasPressedThisFrame) || TouchInput.PressedThisFrame;

            if (stage == Stage.Logo)
            {
                // 클릭/아무 키로 건너뛰기
                if (anyPress && StageTime > 0.2f) GoMenu();
                else if (StageTime > LogoFadeIn + LogoHold + LogoFadeOut) GoMenu();
                return;
            }

            if (Updater.Mandatory && page == Page.Main) page = Page.Update;   // 필수 업데이트는 먼저
            if (kb != null && kb.escapeKey.wasPressedThisFrame && page != Page.Main && !PageLocked) { page = Page.Main; AudioManager.Sfx(Sounds.Click, 0.5f); }
            if (page == Page.Main && kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) && StageTime > 0.3f)
                StartGame(SaveSystem.MostRecent() >= 0);
            UpdateEmbers(Time.unscaledDeltaTime);
        }

        /// <summary>NEW GAME(resume=false) → 캠프 / CONTINUE(가장 최근 저장) → 던전.</summary>
        void StartGame(bool resume = true)
        {
            int slot = resume ? SaveSystem.MostRecent() : -1;
            if (slot >= 0) { LoadDungeon(slot); return; }
            if (SceneLoader.IsLoading) return;
            AudioManager.Sfx(Sounds.Click);
            SceneLoader.Load(SceneLoader.CampScene);
        }

        void LoadDungeon(int slot)
        {
            if (SceneLoader.IsLoading) return;
            AudioManager.Sfx(Sounds.Click);
            SaveSystem.PendingLoadSlot = slot;
            SceneLoader.Load(SceneLoader.DungeonScene);
        }

        void Quit()
        {
            AudioManager.Sfx(Sounds.Click);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void Toast(string msg)
        {
            AudioManager.Sfx(Sounds.Click);
            toast = msg;
            toastAt = Time.unscaledTime;
        }

        // ── 스타일 ────────────────────────────────────────
        void InitStyles()
        {
            var pixel = UiTex.PixelFont;
            titleStyle = new GUIStyle(GUI.skin.label) { font = pixel, fontSize = 74, alignment = TextAnchor.MiddleCenter };
            titleStyle.normal.textColor = Ink;
            buttonStyle = new GUIStyle(titleStyle) { fontSize = 27 };
            smallStyle = new GUIStyle(titleStyle) { fontSize = 15, alignment = TextAnchor.MiddleLeft };
            cornerStyle = new GUIStyle(titleStyle) { fontSize = 20, alignment = TextAnchor.MiddleCenter };
            toastStyle = new GUIStyle(GUI.skin.label) { font = UiTex.KoreanFont, fontSize = 18, alignment = TextAnchor.MiddleCenter };
            toastStyle.normal.textColor = Color.white;
            krStyle = new GUIStyle(GUI.skin.label) { font = UiTex.KoreanFont, fontSize = 17, richText = true, alignment = TextAnchor.MiddleLeft };
            krStyle.normal.textColor = Ink;
            krSmall = new GUIStyle(krStyle) { fontSize = 13, wordWrap = true, alignment = TextAnchor.UpperLeft };
            krTitle = new GUIStyle(krStyle) { fontSize = 24, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            krField = new GUIStyle(GUI.skin.textField) { font = UiTex.KoreanFont, fontSize = 18, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(10, 10, 4, 4) };
        }

        void OnGUI()
        {
            if (titleStyle == null) InitStyles();
            scale = Mathf.Clamp(Screen.height / RefHeight, 0.6f, 3f);
            vw = Screen.width / scale;
            vh = Screen.height / scale;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

            if (stage == Stage.Logo) DrawLogo();
            else DrawMenu();
        }

        // ── 회사 로고 ─────────────────────────────────────
        void DrawLogo()
        {
            UiTex.Fill(new Rect(0, 0, vw, vh), LogoBg);
            float t = StageTime;
            float a = t < LogoFadeIn ? t / LogoFadeIn
                : t < LogoFadeIn + LogoHold ? 1f
                : 1f - (t - LogoFadeIn - LogoHold) / LogoFadeOut;
            a = Mathf.Clamp01(a);
            float size = Mathf.Min(vw, vh) * 0.9f * (0.97f + 0.03f * Mathf.SmoothStep(0, 1, t / (LogoFadeIn + LogoHold)));
            UiTex.Tex(new Rect(vw / 2f - size / 2f, vh / 2f - size / 2f, size, size), logo, new Color(1, 1, 1, a));
        }

        // ── 타이틀 메뉴 ───────────────────────────────────
        void DrawMenu()
        {
            float fade = Mathf.Clamp01(StageTime / MenuFadeIn);
            var oldColor = GUI.color;

            UiTex.Fill(new Rect(0, 0, vw, vh), Color.black);
            GUI.color = new Color(1, 1, 1, fade);
            var bgRect = BackgroundRect();
            float flicker = 0.97f + 0.03f * Mathf.PerlinNoise(Time.unscaledTime * 3f, 0f);
            UiTex.Tex(bgRect, bg, new Color(0.62f * flicker, 0.6f * flicker, 0.62f * flicker));
            DrawEmbers(bgRect);

            // 위쪽 좌/우 바
            float k = vh / 868f;   // 시안(1577x868) → 가상 해상도
            float panelW = 495f * k;
            float barW = Mathf.Max(120f, (vw - panelW) / 2f - 40f * k);
            DrawCornerBar(new Rect(20f * k, 15f * k, barW, 80f * k), "BUBBLE STUDIO");
            var verBar = new Rect(vw - 20f * k - barW, 15f * k, barW, 80f * k);
            DrawCornerBar(verBar, "VER " + Application.version + (Updater.Current == Updater.State.Available || Updater.Current == Updater.State.Ready ? "  NEW!" : ""));
            DrawAccountAndUpdate(verBar, k);

            // 가운데 패널
            var panel = new Rect(vw / 2f - panelW / 2f, 12f * k, panelW, 833f * k);
            UiTex.Fill(new Rect(panel.x - 3, panel.y - 3, panel.width + 6, panel.height + 6), new Color(0.45f, 0.45f, 0.45f));
            UiTex.Fill(panel, PanelGray);
            UiTex.Fill(new Rect(panel.x, panel.y, panel.width, 68f * k), PanelWhite);
            GUI.Label(new Rect(panel.x, panel.y + 30f * k, panel.width, 80f * k), "PROJECT X", titleStyle);

            float cx = panel.center.x;
            float bw = 325f * k, bh = 52f * k, sbw = 300f * k;
            if (page != Page.Main)
            {
                DrawPage(new Rect(panel.x + 16f * k, 110f * k, panel.width - 32f * k, 720f * k), k);
                DrawToast();
                GUI.color = oldColor;
                if (fade < 1f) UiTex.Fill(new Rect(0, 0, vw, vh), new Color(0, 0, 0, 1f - fade));
                return;
            }
            bool hasSave = SaveSystem.MostRecent() >= 0;
            if (MenuButton(new Rect(cx - bw / 2f, 160f * k, bw, bh), "NEW GAME", true)) StartGame(false);
            if (MenuButton(new Rect(cx - bw / 2f, 237f * k, bw, bh), "CONTINUE", hasSave)) StartGame(true);
            if (MenuButton(new Rect(cx - bw / 2f, 313f * k, bw, bh), "SAVE SLOTS", true)) { page = Page.Slots; AudioManager.Sfx(Sounds.Click); }

            float sx = cx - bw / 2f + 2f * k, sw = 268f * k;
            Slider(0, new Rect(sx, 405f * k, sw, 36f * k), "MASTER", AudioManager.MasterVolume, v => AudioManager.MasterVolume = v);
            Slider(1, new Rect(sx, 452f * k, sw, 36f * k), "BGM", AudioManager.BgmVolume, v => AudioManager.BgmVolume = v);
            Slider(2, new Rect(sx, 499f * k, sw, 36f * k), "SFX", AudioManager.SfxVolume, v => AudioManager.SfxVolume = v);

            if (MenuButton(new Rect(cx - sbw / 2f, 553f * k, sbw, bh), "SETTING", true)) { page = Page.Settings; AudioManager.Sfx(Sounds.Click); }
            if (MenuButton(new Rect(cx - sbw / 2f, 630f * k, sbw, bh), "ACHIEVEMENTS", true)) { page = Page.Achievements; pageScroll = Vector2.zero; AudioManager.Sfx(Sounds.Click); }
            if (MenuButton(new Rect(cx - sbw / 2f, 768f * k, sbw, bh), "QUIT", true)) Quit();

            DrawToast();
            GUI.color = oldColor;

            // 메뉴 페이드 인 (검은 막)
            if (fade < 1f) UiTex.Fill(new Rect(0, 0, vw, vh), new Color(0, 0, 0, 1f - fade));
        }

        /// <summary>배경 이미지를 화면에 꽉 차게(잘라서) 그릴 사각형. 아주 천천히 확대된다.</summary>
        Rect BackgroundRect()
        {
            if (bg == null) return new Rect(0, 0, vw, vh);
            float imgAspect = (float)bg.width / bg.height, scrAspect = vw / vh;
            float w = scrAspect > imgAspect ? vw : vh * imgAspect;
            float h = w / imgAspect;
            float z = 1.02f + 0.02f * Mathf.Sin(Time.unscaledTime * 0.15f);
            w *= z; h *= z;
            return new Rect((vw - w) / 2f, (vh - h) / 2f, w, h);
        }

        void DrawCornerBar(Rect r, string text)
        {
            UiTex.Fill(new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6), new Color(0.45f, 0.45f, 0.45f));
            UiTex.Fill(r, PanelGray);
            UiTex.Fill(new Rect(r.x, r.y, r.width, r.height * 0.45f), PanelWhite);
            var old = cornerStyle.normal.textColor;
            cornerStyle.normal.textColor = new Color(0.35f, 0.35f, 0.38f);
            GUI.Label(r, text, cornerStyle);
            cornerStyle.normal.textColor = old;
        }

        /// <summary>시안의 흰 픽셀 버튼 (검은 테두리 + 아래쪽 회색 그림자).</summary>
        bool MenuButton(Rect r, string text, bool enabled)
        {
            var e = Event.current;
            bool hover = enabled && r.Contains(e.mousePosition);
            bool down = hover && Mouse.current != null && Mouse.current.leftButton.isPressed;
            float press = down ? 3f : 0f;

            var face = new Rect(r.x, r.y + press, r.width, r.height - press);
            var ink = enabled ? Ink : new Color(0.55f, 0.55f, 0.55f);

            // 그림자 + 테두리 (모서리 1칸 깎아서 픽셀 둥근 느낌)
            UiTex.Fill(new Rect(face.x + 4, face.yMax - 2, face.width - 4, 6 - press), new Color(0.35f, 0.35f, 0.35f, 0.8f));
            UiTex.Fill(new Rect(face.x + 3, face.y, face.width - 6, face.height), ink);
            UiTex.Fill(new Rect(face.x, face.y + 3, face.width, face.height - 6), ink);
            var inner = new Rect(face.x + 4, face.y + 4, face.width - 8, face.height - 8);
            var fill = !enabled ? new Color(0.78f, 0.78f, 0.78f) : hover ? new Color(1f, 0.95f, 0.82f) : new Color(0.97f, 0.97f, 0.97f);
            UiTex.Fill(inner, fill);
            UiTex.Fill(new Rect(inner.x, inner.yMax - inner.height * 0.28f, inner.width, inner.height * 0.28f), fill * 0.86f);
            UiTex.Fill(new Rect(inner.x + 4, inner.y + 3, inner.width - 8, 3), new Color(1, 1, 1, 0.9f));

            var old = buttonStyle.normal.textColor;
            buttonStyle.normal.textColor = ink;
            GUI.Label(new Rect(face.x, face.y + 1, face.width, face.height), text, buttonStyle);
            buttonStyle.normal.textColor = old;

            if (!enabled) return false;
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        void Slider(int id, Rect r, string label, float value, System.Action<float> set)
        {
            var e = Event.current;
            var track = new Rect(r.x + 18, r.center.y - 7, r.width - 36, 14);

            // 입력
            var hit = new Rect(r.x, r.y, r.width, r.height);
            if (e.type == EventType.MouseDown && e.button == 0 && hit.Contains(e.mousePosition))
            {
                dragSlider = id;
                set(Mathf.Clamp01((e.mousePosition.x - track.x) / track.width));
                e.Use();
            }
            else if (dragSlider == id && e.type == EventType.MouseDrag)
            {
                set(Mathf.Clamp01((e.mousePosition.x - track.x) / track.width));
                e.Use();
            }
            else if (dragSlider == id && e.type == EventType.MouseUp)
            {
                dragSlider = -1;
                AudioManager.Sfx(Sounds.Click, 0.6f);
                e.Use();
            }

            // 라벨 (패널 왼쪽 여백)
            var old = smallStyle.normal.textColor;
            smallStyle.normal.textColor = new Color(0.3f, 0.3f, 0.32f);
            GUI.Label(new Rect(r.x - 72, r.y, 70, r.height), label, smallStyle);
            smallStyle.normal.textColor = old;

            // 트랙
            UiTex.Fill(new Rect(track.x - 2, track.y - 2, track.width + 4, track.height + 4), new Color(0.3f, 0.3f, 0.3f));
            UiTex.Fill(track, new Color(0.97f, 0.97f, 0.97f));
            UiTex.Fill(new Rect(track.x, track.yMax - 4, track.width, 4), new Color(0.82f, 0.82f, 0.82f));

            // 손잡이
            float kx = track.x + track.width * value;
            float ks = 36f;
            UiTex.Tex(new Rect(kx - ks / 2f - 2, r.center.y - ks / 2f - 2, ks + 4, ks + 4), UiTex.Circle, new Color(0.3f, 0.3f, 0.3f));
            UiTex.Tex(new Rect(kx - ks / 2f, r.center.y - ks / 2f, ks, ks), UiTex.Circle, Color.white);

            // 볼륨 막대 아이콘 (값만큼 켜짐)
            float ix = r.xMax + 26, iy = r.center.y + 7;
            for (int i = 0; i < 3; i++)
            {
                float h = 5 + i * 4;
                bool on = value > i / 3f + 0.01f;
                UiTex.Fill(new Rect(ix + i * 6, iy - h, 4, h), on ? new Color(0.25f, 0.25f, 0.28f) : new Color(0.6f, 0.6f, 0.6f));
            }
        }

        // ── 하위 화면: 저장 슬롯 / 설정 / 업적 ──────────────
        void DrawPage(Rect r, float k)
        {
            UiTex.Fill(new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6), new Color(0.3f, 0.3f, 0.3f));
            UiTex.Fill(r, PanelWhite);
            string head = page == Page.Slots ? "저장 슬롯" : page == Page.Settings ? "설정" : page == Page.Login ? "계정 만들기"
                : page == Page.Account ? "내 계정" : page == Page.Update ? "업데이트" : $"업적  {Achievements.UnlockedCount}/{Achievements.All.Length}";
            GUI.Label(new Rect(r.x, r.y + 10, r.width, 36), head, krTitle);
            float x = r.x + 20, y = r.y + 60, w = r.width - 40;

            if (page == Page.Login) { DrawLoginPage(x, y, w, k); return; }
            if (page == Page.Account) DrawAccountPage(x, y, w, k);
            else if (page == Page.Update) { DrawUpdatePage(r, x, y, w, k); if (Updater.Mandatory) return; }
            else if (page == Page.Slots)
            {
                for (int i = 0; i < SaveSystem.SlotCount; i++)
                {
                    string sum = SaveSystem.Summary(i);
                    string name = i == SaveSystem.AutoSlot ? "자동 저장" : $"슬롯 {i}";
                    var row = new Rect(x, y, w, 64);
                    bool hover = sum != null && row.Contains(Event.current.mousePosition);
                    UiTex.Fill(row, hover ? new Color(1f, 0.95f, 0.82f) : new Color(0.88f, 0.88f, 0.88f));
                    UiTex.Frame(row, Ink, 2f);
                    GUI.Label(new Rect(row.x + 14, row.y + 6, w - 120, 26), $"<b>{name}</b>", krStyle);
                    GUI.Label(new Rect(row.x + 14, row.y + 32, w - 120, 24), sum ?? "<color=#888888>비어 있음</color>", krStyle);
                    if (sum != null)
                    {
                        var del = new Rect(row.xMax - 74, row.y + 18, 60, 28);
                        UiTex.Fill(del, new Color(0.75f, 0.35f, 0.3f));
                        GUI.Label(del, "<color=#ffffff>삭제</color>", new GUIStyle(krStyle) { alignment = TextAnchor.MiddleCenter, fontSize = 14 });
                        if (GUI.Button(del, GUIContent.none, GUIStyle.none)) { SaveSystem.Delete(i); Toast($"{name} 삭제"); }
                        else if (GUI.Button(row, GUIContent.none, GUIStyle.none)) LoadDungeon(i);
                    }
                    y += 74;
                }
                GUI.Label(new Rect(x, y + 4, w, 40), "슬롯을 누르면 그 저장으로 시작합니다. 게임 중 저장은 Esc 메뉴 또는 F5.", krSmall);
            }
            else if (page == Page.Settings)
            {
                bool changed = false;
                changed |= TitleToggle(new Rect(x, y, w, 34), "화면 효과 (색수차/비네트)", ref GameManager.UsePostFx); y += 44;
                changed |= TitleToggle(new Rect(x, y, w, 34), "피격 흐림 효과", ref GameManager.UseHitBlur); y += 44;
                changed |= TitleToggle(new Rect(x, y, w, 34), "화면 흔들림", ref GameManager.ScreenShake); y += 44;
                if (changed) GameManager.SaveSettingsPrefs();
                GUI.Label(new Rect(x, y + 10, w, 60), "음량은 메인 화면의 MASTER / BGM / SFX 막대로 조절합니다.\n게임 중에는 Esc 메뉴에서도 바꿀 수 있습니다.", krSmall);
            }
            else
            {
                var area = new Rect(x, y, w, r.yMax - 90 - y);
                var view = new Rect(0, 0, w - 18, Achievements.All.Length * 52);
                pageScroll = GUI.BeginScrollView(area, pageScroll, view);
                for (int i = 0; i < Achievements.All.Length; i++)
                {
                    var a = Achievements.All[i];
                    bool has = Achievements.Has(a.Id);
                    var row = new Rect(0, i * 52, view.width, 46);
                    UiTex.Fill(row, has ? new Color(1f, 0.92f, 0.65f) : new Color(0.85f, 0.85f, 0.85f));
                    if (has) UiTex.Fill(new Rect(row.x, row.y, 5, row.height), new Color(0.85f, 0.6f, 0.1f));
                    string prog = a.CounterKey != null && !has ? $"  ({Mathf.Min(Achievements.Counter(a), a.Goal)}/{a.Goal})" : "";
                    GUI.Label(new Rect(row.x + 14, row.y + 3, row.width - 20, 22), has ? $"<b>{a.Name}</b>" : $"<color=#777777><b>{a.Name}</b></color>", krStyle);
                    GUI.Label(new Rect(row.x + 14, row.y + 24, row.width - 20, 20), $"<color={(has ? "#333333" : "#888888")}>{a.Desc}{prog}</color>", krSmall);
                }
                GUI.EndScrollView();
            }

            float bw = 220f * k, bh = 48f * k;
            if (MenuButton(new Rect(r.center.x - bw / 2f, r.yMax - bh - 18, bw, bh), "BACK", true)) { page = Page.Main; AudioManager.Sfx(Sounds.Click, 0.5f); }
        }

        bool TitleToggle(Rect r, string name, ref bool v)
        {
            var box = new Rect(r.x, r.y + 5, 24, 24);
            UiTex.Fill(box, Ink);
            UiTex.Fill(new Rect(box.x + 3, box.y + 3, 18, 18), Color.white);
            if (v) UiTex.Fill(new Rect(box.x + 6, box.y + 6, 12, 12), Ink);
            GUI.Label(new Rect(r.x + 36, r.y, r.width - 36, r.height), name, krStyle);
            if (GUI.Button(r, GUIContent.none, GUIStyle.none)) { v = !v; AudioManager.Sfx(Sounds.Click, 0.5f); return true; }
            return false;
        }

        void DrawToast()
        {
            float age = Time.unscaledTime - toastAt;
            if (string.IsNullOrEmpty(toast) || age > 2f) return;
            float a = Mathf.Clamp01(2f - age) * Mathf.Clamp01(age * 6f);
            var r = new Rect(vw / 2f - 180, vh - 70, 360, 40);
            UiTex.Fill(r, new Color(0, 0, 0, 0.75f * a));
            UiTex.Shadow(r, toast, toastStyle, new Color(1, 1, 1, a));
        }

        // ── 모닥불 불씨 ───────────────────────────────────
        /// <summary>배경 이미지 속 모닥불 위치 (이미지 비율 좌표).</summary>
        static readonly Vector2 FireUv = new Vector2(0.445f, 0.79f);

        void UpdateEmbers(float dt)
        {
            emberAcc += dt * 9f;
            while (emberAcc > 1f)
            {
                emberAcc -= 1f;
                embers.Add(new Ember
                {
                    Pos = new Vector2(Random.Range(-0.012f, 0.012f), 0f),
                    Vel = new Vector2(Random.Range(-0.01f, 0.01f), -Random.Range(0.05f, 0.11f)),
                    Life = Random.Range(1.2f, 2.6f),
                    Size = Random.Range(2f, 4f),
                });
            }
            for (int i = embers.Count - 1; i >= 0; i--)
            {
                var em = embers[i];
                em.Age += dt;
                em.Vel.x += Mathf.Sin((em.Age + i) * 3f) * 0.01f * dt;
                em.Pos += em.Vel * dt;
                embers[i] = em;
                if (em.Age > em.Life) embers.RemoveAt(i);
            }
        }

        void DrawEmbers(Rect bgRect)
        {
            foreach (var em in embers)
            {
                float a = 1f - em.Age / em.Life;
                var p = new Vector2(bgRect.x + bgRect.width * (FireUv.x + em.Pos.x), bgRect.y + bgRect.height * (FireUv.y + em.Pos.y));
                // 픽셀 격자에 맞춤
                p.x = Mathf.Round(p.x / 3f) * 3f;
                p.y = Mathf.Round(p.y / 3f) * 3f;
                UiTex.Fill(new Rect(p.x, p.y, em.Size, em.Size), new Color(1f, 0.55f + 0.3f * a, 0.15f, a));
            }
        }
    }
}
