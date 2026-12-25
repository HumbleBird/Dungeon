using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DungeonDice
{
    /// <summary>
    /// 시작 씬: 회사 로고(Company_Main_01) → 타이틀 메뉴 (거대한 돌 주사위 배경).
    /// 왼쪽에 제목과 메뉴 글, 하위 화면은 오른쪽 쇠틀 판에 연다. 세로 900 가상 해상도 기준.
    /// </summary>
    public partial class TitleScreen : MonoBehaviour
    {
        const float RefHeight = 900f;
        const float LogoFadeIn = 0.9f, LogoHold = 1.6f, LogoFadeOut = 0.8f;
        const float MenuFadeIn = 0.8f;

        static readonly Color LogoBg = new Color(0.027f, 0.043f, 0.117f);
        static readonly Color Ink = UiTex.Bone;

        enum Stage { Logo, Menu }

        Stage stage = Stage.Logo;
        float stageTime;
        float scale = 1f, vw, vh;

        Texture2D logo, bg;
        GUIStyle menuStyle, menuBig, menuNote, buttonStyle, toastStyle, kicker;

        string toast;
        float toastAt = -10f;

        // 메뉴 하위 화면 (게임 안 메뉴와 같은 저장/설정/업적 데이터를 사용)
        enum Page { Main, Slots, Settings, Keys, Achievements, Login, Account, Update, Credits, Privacy }
        Page page = Page.Main;
        readonly KeyBindScreen keyScreen = new KeyBindScreen();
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
            bg = UiSkin.Tex("bg_title");
            if (bg == null) bg = Resources.Load<Texture2D>("Art/UI/BackGround/BG_LobbyScene_001");
            FeelSystem.LoadSettingsPrefs();
            if (logo == null) GoMenu();
            AudioManager.PlayBgm(Sounds.TitleBgm);
            CloudSave.SyncAtTitle();
            if (SaveSystem.ReturnReason != null) { Toast(SaveSystem.ReturnReason); SaveSystem.ReturnReason = null; }
        }

        void GoMenu()
        {
            stage = Stage.Menu;
            stageTime = 0f;
            // 처음 시작: 개인 계정(Google / 게스트)부터 만든다
            if (!Account.HasAccount) page = Page.Login;
            StartCoroutine(Updater.CheckOnce());   // 새 버전 확인 (UpdateConfig.manifestUrl)
        }

        /// <summary>지금 화면을 벗어날 수 없는가 (계정 만들기 / 필수 업데이트).</summary>
        bool PageLocked => page == Page.Login || (page == Page.Update && Updater.Mandatory) || CloudSave.Deleting || CloudSave.Pending != null || Account.Busy;

        float StageTime => stageTime;

        void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            TouchInput.Tick();
            // 첫 프레임은 로딩 때문에 몇 초씩 걸린다: 그 시간을 세면 로고가 보이기도 전에 지나가 버린다
            if (!SceneLoader.IsLoading) stageTime += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            bool anyPress = (kb != null && kb.anyKey.wasPressedThisFrame) || (mouse != null && mouse.leftButton.wasPressedThisFrame) || TouchInput.PressedThisFrame;

            if (stage == Stage.Logo)
            {
                // 클릭/아무 키로 건너뛰기
                if (anyPress && StageTime > 0.5f) GoMenu();
                else if (StageTime > LogoFadeIn + LogoHold + LogoFadeOut) GoMenu();
                return;
            }

            if (Updater.Mandatory && page == Page.Main) page = Page.Update;   // 필수 업데이트는 먼저
            if (CloudSave.Pending != null && page == Page.Main) page = Page.Account;   // 어느 진행을 쓸지 먼저 고른다
            if (page == Page.Keys) { if (keyScreen.Tick()) page = Page.Settings; UpdateEmbers(Time.unscaledDeltaTime); return; }
            if (kb != null && kb.escapeKey.wasPressedThisFrame && page != Page.Main && !PageLocked) { GoBack(); AudioManager.Sfx(Sounds.Click, 0.5f); }
            if (page == Page.Main && kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) && StageTime > 0.3f)
                if (SaveSystem.MostRecent() > 0) Continue(SaveSystem.MostRecent()); else NewGamePressed();
            UpdateEmbers(Time.unscaledDeltaTime);
        }

        void GoBack() => page = Account.HasAccount ? Page.Main : Page.Login;

        void OpenText(Page p)
        {
            page = p;
            pageScroll = Vector2.zero;
            AudioManager.Sfx(Sounds.Click);
        }

        int deleteAsk;     // 삭제 확인을 기다리는 슬롯
        int brokenAsk;     // 던전 저장이 깨져서, 캠프로 갈지 확인을 기다리는 슬롯
        bool slotsFull;    // 빈 슬롯이 없어서 새 게임을 못 시작하고 슬롯 창을 열었다

        void OpenSlots(bool full = false)
        {
            page = Page.Slots;
            slotsFull = full;
            deleteAsk = 0;
            AudioManager.Sfx(Sounds.Click);
        }

        /// <summary>NEW GAME: 빈 슬롯에서 시작. 빈 슬롯이 없으면 슬롯 창에서 하나를 비우게 한다.</summary>
        void NewGamePressed()
        {
            int e = SaveSystem.FirstEmpty();
            if (e > 0) StartNew(e); else OpenSlots(true);
        }

        /// <summary>빈 슬롯에서 캠프부터 새로 시작.</summary>
        void StartNew(int slot)
        {
            if (SceneLoader.IsLoading) return;
            UseSlot(slot);
            Meta.Save();   // 슬롯을 차지한다
            GameUI.ClearTutorialSeen();   // 새 게임은 튜토리얼부터
            SceneLoader.Load(SceneLoader.CampEnabled ? SceneLoader.CampScene : SceneLoader.DungeonScene);
        }

        /// <summary>하던 슬롯을 이어서: 던전이 있으면 던전, 없으면 캠프.</summary>
        void Continue(int slot)
        {
            if (SceneLoader.IsLoading) return;
            bool run = SaveSystem.HasRun(slot);
            if (run && SaveSystem.Read(slot) == null)
            {
                // 읽을 수 없는 던전: 깨진 것이면 한 번 더 눌러 캠프에서 계속한다 (깨진 파일은 .bad로 남는다)
                if (SaveSystem.NewerVersion || brokenAsk != slot)
                {
                    brokenAsk = slot;
                    Toast(SaveSystem.NewerVersion ? SaveSystem.LastError : "던전 저장이 손상되었습니다. 한 번 더 누르면 캠프에서 계속합니다.");
                    return;
                }
                run = false;
            }
            UseSlot(slot);
            if (run) SaveSystem.PendingLoadSlot = slot;
            SceneLoader.Load(run || !SceneLoader.CampEnabled ? SceneLoader.DungeonScene : SceneLoader.CampScene);
        }

        void UseSlot(int slot)
        {
            AudioManager.Sfx(Sounds.Click);
            SaveSystem.CurrentSlot = slot;
            SaveSystem.PendingLoadSlot = -1;
            Meta.Load();
            RunConfig.Current = RunConfig.FromMeta();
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
            styleLang = Loc.Lang;
            krStyle = new GUIStyle(GUI.skin.label) { font = UiTex.KoreanFont, fontSize = 18, richText = true, alignment = TextAnchor.MiddleLeft };
            krStyle.normal.textColor = Ink;
            krSmall = new GUIStyle(krStyle) { fontSize = 15, wordWrap = true, alignment = TextAnchor.UpperLeft };
            krTitle = UiTex.Carved(new GUIStyle(krStyle) { fontSize = 32 });
            krTitle.normal.textColor = UiTex.TextHi;
            krField = new GUIStyle(GUI.skin.textField) { font = UiTex.KoreanFont, fontSize = 18, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(14, 10, 4, 4) };
            menuStyle = UiTex.Carved(new GUIStyle(krStyle) { fontSize = 26 });
            menuBig = new GUIStyle(menuStyle) { fontSize = 34 };
            menuNote = new GUIStyle(krStyle) { fontSize = 16, alignment = TextAnchor.MiddleRight };
            buttonStyle = UiTex.Carved(new GUIStyle(krStyle) { fontSize = 21, alignment = TextAnchor.MiddleCenter });
            kicker = new GUIStyle(krStyle) { fontSize = 17 };
            kicker.normal.textColor = new Color32(0xb9, 0x8a, 0x4a, 0xff);
            toastStyle = new GUIStyle(krStyle) { alignment = TextAnchor.MiddleCenter };
        }

        int styleLang = -1;

        void OnGUI()
        {
            if (krStyle == null || styleLang != Loc.Lang) InitStyles();
            scale = Mathf.Clamp(Screen.height / RefHeight, 0.6f, 3f);
            vw = Screen.width / scale;
            vh = Screen.height / scale;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            UiSkin.Begin();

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
            var full = new Rect(0, 0, vw, vh);

            UiTex.Fill(full, Color.black);
            GUI.color = new Color(1, 1, 1, fade);
            UiSkin.Cover(full, bg, 0.5f, 1f);
            DrawEmbers(BackgroundRect());

            if (page == Page.Keys)
            {
                if (keyScreen.Draw(vw, vh)) page = Page.Settings;
                GUI.color = oldColor;
                return;
            }

            DrawLogotype();
            if (!PageLocked) DrawMainMenu();
            if (page != Page.Main)
            {
                UiSkin.FadeH(new Rect(vw * 0.25f, 0, vw * 0.75f, vh), new Color(0, 0, 0, 0.9f), true);
                float w = Mathf.Min(640f, vw - 540f);
                DrawPage(new Rect(vw - 50f - w, 70f, w, vh - 130f), 1f);
            }
            else DrawAccountAndUpdate();

            var corner = new Rect(vw - 440, vh - 72, 400, 24);
            if (page == Page.Main)
            {
                UiTex.Shadow(corner, $"버전 {Application.version}", menuNote, UiTex.Muted);
                UiTex.Shadow(new Rect(corner.x, corner.y + 24, corner.width, 24), "BUBBLE STUDIO", menuNote, UiTex.Muted);
            }
            DrawToast();
            GUI.color = oldColor;

            // 메뉴 페이드 인 (검은 막)
            if (fade < 1f) UiTex.Fill(full, new Color(0, 0, 0, 1f - fade));
        }

        /// <summary>왼쪽 위 게임 이름 (그려 둔 글자 그림).</summary>
        void DrawLogotype()
        {
            LocGUI.Label(new Rect(102, 74, 400, 26), "D U N G E O N   T A C T I C S", kicker);
            var logotype = UiSkin.Tex(Loc.Lang == 0 ? "logo" : "logo_en");
            if (logotype != null)
            {
                logotype.filterMode = FilterMode.Bilinear;   // 글자는 픽셀이 아니라 또렷하게
                float h = Loc.Lang == 0 ? 172f : 158f, w = h * logotype.width / logotype.height;
                float k = Mathf.Min(1f, (vw - 120f) / w);
                UiTex.Tex(new Rect(74, 88, w * k, h * k), logotype, Color.white);
            }
            else UiTex.Shadow(new Rect(100, 100, 600, 140), "던전 다이스", krTitle, UiTex.GoldHi);
            UiSkin.Rule(98, 265, 500, new Color32(0xb0, 0x77, 0x2f, 0xff), false, 2.5f);
        }

        string resumeNote;
        int resumeSlot = -1;
        float resumeAt = -10f;

        void DrawMainMenu()
        {
            if (Time.unscaledTime - resumeAt > 1f)   // 저장 파일을 매 프레임 읽지 않는다
            {
                resumeAt = Time.unscaledTime;
                resumeSlot = SaveSystem.MostRecent();
                resumeNote = resumeSlot > 0 ? SaveSystem.Summary(resumeSlot) : null;
            }
            int used = 0;
            for (int i = SaveSystem.FirstSlot; i <= SaveSystem.LastSlot; i++) if (SaveSystem.Exists(i)) used++;
            bool hasSave = resumeSlot >= 0;
            float y = 328f;
            // 맨 윗줄은 잿불 판: 이어할 판이 있으면 이어하기, 없으면 새 게임
            if (hasSave)
            {
                if (MenuRow(ref y, "이어하기", null, true, false, false)) Continue(resumeSlot);
                if (!string.IsNullOrEmpty(resumeNote)) LocGUI.Fit(new Rect(110, y - 12, 420, 22), $"<color=#a2957e>{resumeNote}</color>", kicker, 11);
                y += 16f;
            }
            if (MenuRow(ref y, "새 게임", null, !hasSave, false, false)) NewGamePressed();
            if (!hasSave) y += 16f;
            if (MenuRow(ref y, "저장 슬롯", $"{used} / {SaveSystem.SlotCount}", false, page == Page.Slots, false)) OpenSlots();
            if (MenuRow(ref y, "설정", null, false, page == Page.Settings, false)) { page = Page.Settings; AudioManager.Sfx(Sounds.Click); }
            if (MenuRow(ref y, "업적", $"{Achievements.UnlockedCount} / {Achievements.All.Length}", false, page == Page.Achievements, false)) { page = Page.Achievements; pageScroll = Vector2.zero; AudioManager.Sfx(Sounds.Click); }
            if (MenuRow(ref y, "크레딧", null, false, page == Page.Credits, false)) OpenText(Page.Credits);
            if (MenuRow(ref y, "게임 종료", null, false, false, true)) Quit();
        }

        /// <summary>메뉴 한 줄: 글자와 밑줄. big = 잿불 판 위의 큰 글자.</summary>
        bool MenuRow(ref float y, string text, string note, bool big, bool on, bool danger)
        {
            var r = big ? new Rect(82, y, 414, 64) : new Rect(96, y, 372, 50);
            bool hover = r.Contains(Event.current.mousePosition);
            if (big)
            {
                UiTex.ButtonFace(r, true, hover);
                UiTex.Shadow(new Rect(r.x + 26, r.y, r.width - 40, r.height), text, menuBig, UiSkin.OnAmber);
            }
            else
            {
                if (hover || on) UiSkin.FadeH(new Rect(r.x - 8, r.y + 1, r.width, r.height - 2), new Color(0.72f, 0.36f, 0.12f, on ? 0.45f : 0.28f));
                UiTex.Shadow(new Rect(r.x + 11, r.y, r.width - 20, r.height), text, menuStyle, danger ? new Color32(0xb0, 0x5a, 0x42, 0xff) : hover || on ? UiTex.TextHi : UiTex.TextCol);
                if (note != null) UiTex.Shadow(new Rect(r.x, r.y, r.width - 6, r.height), note, menuNote, UiTex.Muted);
                UiTex.Fill(new Rect(r.x + 9, r.yMax, r.width - 14, 1.25f), new Color(0.42f, 0.35f, 0.26f, 0.35f));
            }
            y = r.yMax + (big ? 10f : 1.5f);
            return LocGUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        /// <summary>배경이 놓이는 자리 (불씨 위치 계산용).</summary>
        Rect BackgroundRect()
        {
            if (bg == null) return new Rect(0, 0, vw, vh);
            float k = Mathf.Max(vw / bg.width, vh / bg.height), w = bg.width * k, h = bg.height * k;
            return new Rect((vw - w) / 2f, vh - h, w, h);
        }

        /// <summary>돌판 단추. primary = 잿불, danger = 붉은 글자.</summary>
        bool MenuButton(Rect r, string text, bool enabled, bool primary = false, bool danger = false)
        {
            bool hover = enabled && r.Contains(Event.current.mousePosition);
            UiTex.ButtonFace(r, primary, hover, enabled);
            var old = buttonStyle.normal.textColor;
            buttonStyle.normal.textColor = danger && enabled ? UiTex.Crimson : UiTex.ButtonText(primary, hover, enabled);
            LocGUI.Fit(new Rect(r.x + 12, r.y, r.width - 24, r.height), text, buttonStyle, 11);
            buttonStyle.normal.textColor = old;
            return enabled && LocGUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        void Slider(int id, Rect r, string label, float value, System.Action<float> set)
        {
            var e = Event.current;
            float labelW = 120f, pctW = 64f;
            var track = new Rect(r.x + labelW, r.center.y - 8, r.width - labelW - pctW, 16);
            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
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
                PlayerPrefs.Save();
                AudioManager.Sfx(Sounds.Click, 0.6f);
                e.Use();
            }
            LocGUI.Fit(new Rect(r.x, r.y, labelW - 10, r.height), label, krStyle, 11);
            UiTex.Gauge(track, value, "fl_gold", false, UiTex.Amber);
            UiSkin.Icon(new Vector2(Mathf.Clamp(track.x + track.width * value, track.x + 8, track.xMax - 8), track.center.y), "pip");
            LocGUI.Label(new Rect(r.xMax - pctW, r.y, pctW, r.height), $"<color=#ffb855>{Mathf.RoundToInt(value * 100)}%</color>", menuNote);
        }

        // ── 하위 화면: 저장 슬롯 / 설정 / 업적 ──────────────
        void DrawPage(Rect r, float k)
        {
            UiTex.PanelFace(r);
            string head = CloudSave.Pending != null ? "진행 상황 고르기" : page == Page.Slots ? "저장 슬롯" : page == Page.Settings ? "설정" : page == Page.Login ? "계정 만들기"
                : page == Page.Account ? "내 계정" : page == Page.Update ? "업데이트" : page == Page.Credits ? "크레딧" : page == Page.Privacy ? "개인정보처리방침" : "업적";
            LocGUI.Label(new Rect(r.x + 32, r.y + 22, r.width - 64, 44), head, krTitle);
            UiTex.Fill(new Rect(r.x + 28, r.y + 74, r.width - 56, 1.25f), new Color(0.48f, 0.4f, 0.27f, 0.6f));
            float x = r.x + 32, y = r.y + 92, w = r.width - 64;

            if (CloudSave.Pending != null) { DrawConflict(x, y, w, k); return; }
            if (page == Page.Login) { DrawLoginPage(x, y, w, k); PrivacyLink(new Rect(x, r.yMax - 48, w, 24)); return; }
            if (page == Page.Account) DrawAccountPage(x, y, w, k);
            else if (page == Page.Update) { DrawUpdatePage(r, x, y, w, k); if (Updater.Mandatory) return; }
            else if (page == Page.Credits || page == Page.Privacy) DrawTextPage(new Rect(x, y, w, r.yMax - 100 - y));
            else if (page == Page.Slots)
            {
                if (slotsFull)
                {
                    LocGUI.Label(new Rect(x, y, w, 44), SaveSystem.FirstEmpty() > 0 ? "<color=#ffb855>빈 슬롯을 눌러 새 게임을 시작하세요.</color>"
                        : "<color=#ffb4ab>빈 슬롯이 없습니다.</color> 지울 슬롯을 골라 삭제하면 그 자리에서 새 게임을 시작할 수 있습니다.", krStyle);
                    y += 52;
                }
                for (int i = SaveSystem.FirstSlot; i <= SaveSystem.LastSlot; i++)
                {
                    string sum = SaveSystem.Summary(i);
                    string name = $"슬롯 {i}";
                    var row = new Rect(x, y, w, 78);
                    bool hover = row.Contains(Event.current.mousePosition);
                    UiTex.RowFace(row, hover, sum == null);
                    LocGUI.Label(new Rect(row.x + 18, row.y + 10, w - 130, 30), name, menuStyle);
                    LocGUI.Label(new Rect(row.x + 18, row.y + 44, w - 116, 24), sum ?? "<color=#a4968a>비어 있음 — 눌러서 새 게임</color>", krSmall);
                    if (sum != null)
                    {
                        var del = new Rect(row.xMax - 92, row.y + 21, 76, 36);
                        UiTex.ButtonFace(del, deleteAsk == i, del.Contains(Event.current.mousePosition));
                        LocGUI.Label(del, deleteAsk == i ? "<color=#ffffff>확인?</color>" : "<color=#ff6a5a>삭제</color>", new GUIStyle(krStyle) { alignment = TextAnchor.MiddleCenter, fontSize = 16 });
                        if (LocGUI.Button(del, GUIContent.none, GUIStyle.none)) 
                        {
                            AudioManager.Sfx(Sounds.Click, 0.5f);
                            if (deleteAsk != i) { deleteAsk = i; Toast($"{name}의 캠프와 던전이 모두 지워집니다. 한 번 더 누르면 삭제"); }
                            else { SaveSystem.Delete(i); deleteAsk = 0; Toast($"{name} 삭제"); }
                        }
                        else if (LocGUI.Button(row, GUIContent.none, GUIStyle.none)) Continue(i);
                    }
                    else if (LocGUI.Button(row, GUIContent.none, GUIStyle.none)) StartNew(i);
                    y += 90;
                }
                LocGUI.Label(new Rect(x, y + 4, w, 40), "슬롯마다 캠프와 던전이 따로 저장됩니다. 슬롯을 누르면 이어서 시작합니다.", krSmall);
            }
            else if (page == Page.Settings)
            {
                Slider(0, new Rect(x, y, w, 36), "전체 음량", AudioManager.MasterVolume, v => AudioManager.MasterVolume = v); y += 42;
                Slider(1, new Rect(x, y, w, 36), "배경음", AudioManager.BgmVolume, v => AudioManager.BgmVolume = v); y += 42;
                Slider(2, new Rect(x, y, w, 36), "효과음", AudioManager.SfxVolume, v => AudioManager.SfxVolume = v); y += 50;
                UiTex.Fill(new Rect(x, y - 6, w, 1.25f), new Color(0.42f, 0.35f, 0.26f, 0.4f)); y += 6;
                bool changed = false;
                changed |= TitleToggle(new Rect(x, y, w, 34), "화면 효과 (색수차/비네트)", ref FeelSystem.UsePostFx); y += 44;
                changed |= TitleToggle(new Rect(x, y, w, 34), "피격 흐림 효과", ref FeelSystem.UseHitBlur); y += 44;
                changed |= TitleToggle(new Rect(x, y, w, 34), "화면 흔들림", ref FeelSystem.ScreenShake); y += 44;
                if (changed) FeelSystem.SaveSettingsPrefs();
                bool share = CloudSave.ShareStats;
                if (TitleToggle(new Rect(x, y, w, 34), "플레이 통계 보내기 (밸런스 개선용)", ref share)) CloudSave.ShareStats = share;
                y += 44;
                if (MenuButton(new Rect(x, y + 4, w, 44), "조작키 설정", true)) { page = Page.Keys; keyScreen.Open(); AudioManager.Sfx(Sounds.Click); }
                y += 58;
                if (MenuButton(new Rect(x, y, w, 44), "Language: " + Loc.Names[Loc.Lang], true)) { Loc.Cycle(); AudioManager.Sfx(Sounds.Click); }
                y += 54;
                LocGUI.Label(new Rect(x, y, w, 30), "<color=#a4968a>게임 중에는 Esc 메뉴에서도 바꿀 수 있습니다.</color>", krSmall);
            }
            else
            {
                var area = new Rect(x, y, w, r.yMax - 100 - y);
                var view = new Rect(0, 0, w - 18, Achievements.All.Length * 64);
                pageScroll = GUI.BeginScrollView(area, pageScroll, view);
                for (int i = 0; i < Achievements.All.Length; i++)
                {
                    var a = Achievements.All[i];
                    bool has = Achievements.Has(a.Id);
                    var row = new Rect(0, i * 64, view.width, 57);
                    UiTex.RowFace(row, has, !has);
                    UiSkin.Icon(new Vector2(row.x + 30, row.center.y), "g_star_l", has ? 1f : 0.25f);
                    string prog = a.CounterKey != null && !has ? $"  ({Mathf.Min(Achievements.Counter(a), a.Goal)}/{a.Goal})" : "";
                    LocGUI.Label(new Rect(row.x + 60, row.y + 7, row.width - 70, 24), has ? $"<b>{a.Name}</b>" : $"<color=#a4968a><b>{a.Name}</b></color>", krStyle);
                    LocGUI.Label(new Rect(row.x + 60, row.y + 31, row.width - 70, 22), $"<color={(has ? "#e9e1dd" : "#a4968a")}>{a.Desc}{prog}</color>", krSmall);
                }
                GUI.EndScrollView();
            }

            float bw = 220f, bh = 48f;
            if (MenuButton(new Rect(r.center.x - bw / 2f, r.yMax - bh - 28, bw, bh), "뒤로", !PageLocked)) { GoBack(); AudioManager.Sfx(Sounds.Click, 0.5f); }
        }

        /// <summary>크레딧 / 개인정보처리방침: Resources/DungeonDice의 글 파일을 그대로 보여 준다.</summary>
        void DrawTextPage(Rect area)
        {
            var file = Resources.Load<TextAsset>(page == Page.Credits ? "DungeonDice/Credits" : "DungeonDice/PrivacyPolicy");
            var text = new GUIContent(file != null ? file.text : "");
            var view = new Rect(0, 0, area.width - 18, krSmall.CalcHeight(text, area.width - 18));
            pageScroll = GUI.BeginScrollView(area, pageScroll, view);
            LocGUI.Label(view, text, krSmall);
            GUI.EndScrollView();
        }

        void PrivacyLink(Rect r)
        {
            LocGUI.Label(r, "<color=#8fd8ff>개인정보처리방침 보기</color>", new GUIStyle(krSmall) { alignment = TextAnchor.MiddleCenter });
            if (LocGUI.Button(r, GUIContent.none, GUIStyle.none)) OpenText(Page.Privacy);
        }

        bool TitleToggle(Rect r, string name, ref bool v)
        {
            var box = new Rect(r.xMax - 54, r.y + 6, 50, 22);
            UiTex.SlotFace(box, v);
            if (v) UiTex.Fill(new Rect(box.x + 4, box.y + 4, box.width - 8, box.height - 8), new Color(0.7f, 0.34f, 0.12f, 0.45f));
            UiSkin.Icon(new Vector2(v ? box.xMax - 11 : box.x + 11, box.center.y), v ? "pip" : "pip_off");
            LocGUI.Fit(new Rect(r.x, r.y, r.width - 64, r.height), name, krStyle, 11);
            if (LocGUI.Button(r, GUIContent.none, GUIStyle.none)) { v = !v; AudioManager.Sfx(Sounds.Click, 0.5f); return true; }
            return false;
        }

        void DrawToast()
        {
            float age = Time.unscaledTime - toastAt;
            if (string.IsNullOrEmpty(toast) || age > 2f) return;
            float a = Mathf.Clamp01(2f - age) * Mathf.Clamp01(age * 6f);
            float w = Mathf.Clamp(toastStyle.CalcSize(new GUIContent(Loc.T(toast))).x + 60f, 300f, vw - 40f);
            var r = new Rect(vw / 2f - w / 2f, vh - 72, w, 44);
            var gc = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, a);
            UiTex.SlotFace(r);
            GUI.color = gc;
            UiTex.Shadow(r, toast, toastStyle, new Color(1, 1, 1, a));
        }

        // ── 모닥불 불씨 ───────────────────────────────────
        /// <summary>배경 이미지 속 모닥불 위치 (이미지 비율 좌표).</summary>
        static readonly Vector2 FireUv = new Vector2(0.635f, 0.70f);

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
                    Size = 2.5f,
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
                p.x = Mathf.Round(p.x / 2.5f) * 2.5f;
                p.y = Mathf.Round(p.y / 2.5f) * 2.5f;
                UiTex.Fill(new Rect(p.x, p.y, em.Size, em.Size), new Color(1f, 0.5f + 0.25f * a, 0.2f, a));
            }
        }
    }
}
