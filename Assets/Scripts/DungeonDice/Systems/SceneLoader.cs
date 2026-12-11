using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DungeonDice
{
    /// <summary>
    /// 씬 전환 로딩 화면. 화면을 덮은 뒤 비동기로 다음 씬을 불러오고,
    /// 새 씬의 첫 프레임(보드 생성)이 끝나면 걷어낸다. 씬 전환 사이에도 유지된다.
    /// </summary>
    public class SceneLoader : MonoBehaviour
    {
        public const string TitleScene = "Title";
        public const string DungeonScene = "Dungeon";
        public const string CampScene = "Camp";
        /// <summary>false면 캠프를 막는다: 캠프로 가려 하면 타이틀로, 새 게임은 바로 던전으로.</summary>
        public const bool CampEnabled = true;

        const float FadeIn = 0.35f, FadeOut = 0.5f, MinShow = 1.6f;
        const float RefHeight = 900f;

        static readonly string[] Tips =
        {
            "삼각 주사위 2개를 굴려 나온 눈의 합만큼 AP를 얻습니다.",
            "손패가 가득 찬 상태에서 카드를 얻으면 가장 왼쪽(가장 오래된) 카드가 파괴됩니다.",
            "Z / C 키로 카메라를 던전 중심으로 90도씩 회전할 수 있습니다.",
            "본진 제단이 파괴되면 패배합니다. 건물로 본진을 지키세요.",
            "적을 처치하거나 카드 상자를 열면 보너스 카드를 얻습니다. (턴당 최대 2장)",
            "어두운 던전에서는 횃불 근처가 가장 잘 보입니다.",
            "몬스터 웨이브는 도착 몇 턴 전에 붉은 길과 실루엣으로 예고됩니다. 길목을 지키세요.",
            "던전에서 모은 목재·석재·마정석으로 캠프 건물을 짓고 강화할 수 있습니다.",
            "유닛 카드에는 등급이 있습니다. 영웅 등급은 특수 스킬, 전설 등급은 모든 스킬의 AP가 1 줄어듭니다.",
            "떠돌이 상인이 도적단에게 쫓기면, 도적단을 모두 쓰러뜨려 상인을 구하세요. 할인을 받을 수 있습니다.",
        };

        public static bool IsLoading { get; private set; }

        float alpha;          // 로딩 화면 전체 불투명도
        float progress;       // 표시용 진행도 (부드럽게)
        float shownAt;
        string tip;
        Texture2D bg;
        GUIStyle titleStyle, tipStyle, pctStyle;

        public static void Load(string scene)
        {
            if (IsLoading) return;
            if (scene == CampScene && !CampEnabled) scene = TitleScene;
            var go = new GameObject("SceneLoader");
            DontDestroyOnLoad(go);
            var loader = go.AddComponent<SceneLoader>();
            loader.StartCoroutine(loader.Run(scene));
        }

        IEnumerator Run(string scene)
        {
            IsLoading = true;
            tip = Tips[Random.Range(0, Tips.Length)];
            bg = Resources.Load<Texture2D>("Art/UI/BackGround/BG_LobbyScene_001");
            AudioManager.StopBgm();

            // 1) 화면 덮기
            for (float t = 0; t < 1f;)
            {
                t = Mathf.Min(1f, t + Time.unscaledDeltaTime / FadeIn);
                alpha = t;
                yield return null;
            }
            shownAt = Time.unscaledTime;

            // 2) 비동기 로드 (최소 표시 시간 동안은 활성화 보류)
            var op = SceneManager.LoadSceneAsync(scene);
            if (op == null)
            {
                Debug.LogError($"[SceneLoader] '{scene}' 씬을 불러올 수 없습니다. Build Settings에 씬이 등록되어 있는지 확인하세요.");
                IsLoading = false;
                Destroy(gameObject);
                yield break;
            }
            op.allowSceneActivation = false;
            while (true)
            {
                float load = Mathf.Clamp01(op.progress / 0.9f);
                float time = Mathf.Clamp01((Time.unscaledTime - shownAt) / MinShow);
                float target = Mathf.Min(load, time) * 0.92f;
                progress = Mathf.MoveTowards(progress, target, Time.unscaledDeltaTime * 1.5f);
                if (load >= 1f && time >= 1f && progress >= 0.9f) break;
                yield return null;
            }
            op.allowSceneActivation = true;
            while (!op.isDone) yield return null;

            // 3) 새 씬의 Start(보드 생성)가 돌 때까지 몇 프레임 대기
            for (int i = 0; i < 3; i++)
            {
                progress = Mathf.MoveTowards(progress, 1f, 0.05f);
                yield return null;
            }
            progress = 1f;
            yield return new WaitForSecondsRealtime(0.15f);

            // 4) 걷어내기
            for (float t = 0; t < 1f;)
            {
                t = Mathf.Min(1f, t + Time.unscaledDeltaTime / FadeOut);
                alpha = 1f - t;
                yield return null;
            }
            IsLoading = false;
            Destroy(gameObject);
        }

        void OnDestroy() => IsLoading = false;

        void InitStyles()
        {
            titleStyle = new GUIStyle(GUI.skin.label)
            {
                font = UiTex.PixelFont, fontSize = 40, alignment = TextAnchor.MiddleLeft
            };
            titleStyle.normal.textColor = Color.white;
            pctStyle = new GUIStyle(titleStyle) { fontSize = 22, alignment = TextAnchor.MiddleRight };
            tipStyle = new GUIStyle(GUI.skin.label)
            {
                font = UiTex.KoreanFont, fontSize = 17, alignment = TextAnchor.MiddleCenter, wordWrap = true
            };
            tipStyle.normal.textColor = Color.white;
        }

        void OnGUI()
        {
            if (alpha <= 0.001f) return;
            GUI.depth = -1000;   // 게임 HUD보다 위
            if (titleStyle == null) InitStyles();

            float scale = Mathf.Clamp(Screen.height / RefHeight, 0.6f, 3f);
            float vw = Screen.width / scale, vh = Screen.height / scale;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            var oldColor = GUI.color;
            GUI.color = new Color(1, 1, 1, alpha);

            var full = new Rect(0, 0, vw, vh);
            UiTex.Fill(full, Color.black);
            if (bg != null)
            {
                // 천천히 확대되는 어두운 배경
                float z = 1.04f + 0.03f * Mathf.Sin(Time.unscaledTime * 0.2f);
                var r = new Rect(vw * (1 - z) / 2f, vh * (1 - z) / 2f, vw * z, vh * z);
                UiTex.Tex(r, bg, new Color(0.35f, 0.33f, 0.38f), ScaleMode.ScaleAndCrop);
            }
            UiTex.Fill(new Rect(0, vh - 190, vw, 190), new Color(0, 0, 0, 0.55f));

            // 회전하는 삼각 주사위 아이콘 (8fps로 끊어서)
            float step = Mathf.Floor(Time.unscaledTime * 8f) / 8f;
            var icon = new Rect(60, vh - 150, 56, 56);
            var m = GUI.matrix;
            GUIUtility.RotateAroundPivot(step * 120f, icon.center * scale);
            UiTex.Tex(icon, UiTex.Die(new Color(0.3f, 0.55f, 1f)), Color.white);
            GUI.matrix = m;

            int dots = (int)(Time.unscaledTime * 3f) % 4;
            UiTex.Shadow(new Rect(136, vh - 152, 400, 60), "LOADING" + new string('.', dots), titleStyle, Color.white, 3f);

            // 진행 바 (픽셀 블록)
            var bar = new Rect(60, vh - 78, vw - 120, 22);
            UiTex.Fill(new Rect(bar.x - 3, bar.y - 3, bar.width + 6, bar.height + 6), new Color(0.85f, 0.85f, 0.85f));
            UiTex.Fill(bar, new Color(0.08f, 0.07f, 0.1f));
            const float block = 14f;
            int blocks = Mathf.FloorToInt((bar.width - 4) * progress / block);
            for (int i = 0; i < blocks; i++)
                UiTex.Fill(new Rect(bar.x + 3 + i * block, bar.y + 3, block - 3, bar.height - 6), new Color(1f, 0.62f, 0.25f));
            UiTex.Shadow(new Rect(bar.xMax - 200, vh - 152, 200, 60), $"{Mathf.RoundToInt(progress * 100)}%", pctStyle, new Color(1f, 0.85f, 0.6f), 2f);

            UiTex.Shadow(new Rect(60, vh - 44, vw - 120, 34), "TIP  " + tip, tipStyle, new Color(0.85f, 0.85f, 0.85f));

            GUI.color = oldColor;
        }
    }
}
