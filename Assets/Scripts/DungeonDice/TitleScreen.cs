using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DungeonDice
{
    /// <summary>
    /// 시작 씬: 회사 로고(Company_Main_01) → 타이틀 메뉴(BG_LobbyScene_001 배경).
    /// 레이아웃은 Assets/Archive/image (14).png 시안을 따른다. 세로 900 가상 해상도 기준.
    /// </summary>
    public class TitleScreen : MonoBehaviour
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
        int dragSlider = -1;

        struct Ember { public Vector2 Pos; public Vector2 Vel; public float Life, Age, Size; }
        readonly List<Ember> embers = new List<Ember>();
        float emberAcc;

        void Start()
        {
            logo = Resources.Load<Texture2D>("Art/UI/BackGround/Company_Main_01");
            bg = Resources.Load<Texture2D>("Art/UI/BackGround/BG_LobbyScene_001");
            stageStart = Time.unscaledTime;
            if (logo == null) GoMenu();
            AudioManager.PlayBgm(Sounds.TitleBgm);
        }

        void GoMenu()
        {
            stage = Stage.Menu;
            stageStart = Time.unscaledTime;
        }

        float StageTime => Time.unscaledTime - stageStart;

        void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            bool anyPress = (kb != null && kb.anyKey.wasPressedThisFrame) || (mouse != null && mouse.leftButton.wasPressedThisFrame);

            if (stage == Stage.Logo)
            {
                // 클릭/아무 키로 건너뛰기
                if (anyPress && StageTime > 0.2f) GoMenu();
                else if (StageTime > LogoFadeIn + LogoHold + LogoFadeOut) GoMenu();
                return;
            }

            if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) && StageTime > 0.3f)
                StartGame();
            UpdateEmbers(Time.unscaledDeltaTime);
        }

        void StartGame()
        {
            if (SceneLoader.IsLoading) return;
            AudioManager.Sfx(Sounds.Click);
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
            DrawCornerBar(new Rect(vw - 20f * k - barW, 15f * k, barW, 80f * k), "VER 0.1");

            // 가운데 패널
            var panel = new Rect(vw / 2f - panelW / 2f, 12f * k, panelW, 833f * k);
            UiTex.Fill(new Rect(panel.x - 3, panel.y - 3, panel.width + 6, panel.height + 6), new Color(0.45f, 0.45f, 0.45f));
            UiTex.Fill(panel, PanelGray);
            UiTex.Fill(new Rect(panel.x, panel.y, panel.width, 68f * k), PanelWhite);
            GUI.Label(new Rect(panel.x, panel.y + 30f * k, panel.width, 80f * k), "PROJECT X", titleStyle);

            float cx = panel.center.x;
            float bw = 325f * k, bh = 52f * k, sbw = 300f * k;
            if (MenuButton(new Rect(cx - bw / 2f, 160f * k, bw, bh), "CONTINUE", true)) StartGame();
            MenuButton(new Rect(cx - bw / 2f, 237f * k, bw, bh), "SAVE", false);
            if (MenuButton(new Rect(cx - bw / 2f, 313f * k, bw, bh), "SAVE SLOT SELECT", true)) Toast("세이브 슬롯은 준비 중입니다.");

            float sx = cx - bw / 2f + 2f * k, sw = 268f * k;
            Slider(0, new Rect(sx, 405f * k, sw, 36f * k), "MASTER", AudioManager.MasterVolume, v => AudioManager.MasterVolume = v);
            Slider(1, new Rect(sx, 452f * k, sw, 36f * k), "BGM", AudioManager.BgmVolume, v => AudioManager.BgmVolume = v);
            Slider(2, new Rect(sx, 499f * k, sw, 36f * k), "SFX", AudioManager.SfxVolume, v => AudioManager.SfxVolume = v);

            if (MenuButton(new Rect(cx - sbw / 2f, 533f * k, sbw, bh), "SETTING", true)) Toast("설정 화면은 준비 중입니다.");
            if (MenuButton(new Rect(cx - sbw / 2f, 610f * k, sbw, bh), "GAME CHALLENGES", true)) Toast("도전 과제는 준비 중입니다.");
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
