using UnityEngine;
using UnityEngine.SceneManagement;

namespace DungeonDice
{
    /// <summary>
    /// 씬이 로드될 때마다 필요한 매니저를 자동으로 생성한다 (씬에 따로 오브젝트를 배치할 필요 없음).
    /// Title → TitleScreen, Dungeon → GameManager.
    /// 첫 씬뿐 아니라 SceneLoader로 넘어간 씬에도 적용되도록 sceneLoaded 이벤트를 쓴다.
    /// </summary>
    public static class GameBootstrap
    {
        static bool firstScene;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            firstScene = true;
            // 도메인 리로드를 끈 경우 중복 등록 방지
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // 테스트 씬: 던전과 같은 GameManager를 시험 모드로 (저장/캠프 자원/업적에 남지 않음)
            bool test = scene.name == TestSceneSetup.TestSceneName;
            bool first = firstScene;
            firstScene = false;
            // 에디터에서 캠프/던전 씬을 바로 Play: 가장 최근 슬롯, 없으면 빈 슬롯
            if (scene.name != SceneLoader.TitleScene && SaveSystem.CurrentSlot <= 0)
                SaveSystem.CurrentSlot = SaveSystem.MostRecent() > 0 ? SaveSystem.MostRecent() : SaveSystem.FirstEmpty();
            if (scene.name == SceneLoader.DungeonScene || test)
            {
                // 에디터에서 던전 씬을 연 채 Play: 마지막으로 하던 판(매 턴 자동 저장되는 가장 최근 슬롯)을 이어서. 하던 던전이 없으면 새 판
                if (first && !test && SaveSystem.PendingLoadSlot < 0 && SaveSystem.HasRun(SaveSystem.CurrentSlot)) SaveSystem.PendingLoadSlot = SaveSystem.CurrentSlot;
                TestSceneSetup.TestMode = test;
                Achievements.Suppressed = test;
                if (Object.FindAnyObjectByType<GameManager>() == null)
                    new GameObject(test ? "DungeonDice (Test)" : "DungeonDice").AddComponent<GameManager>();
            }
            else if (scene.name == SceneLoader.CampScene)
            {
                TestSceneSetup.TestMode = false; Achievements.Suppressed = false;
                if (Object.FindAnyObjectByType<CampScreen>() == null)
                    new GameObject("Camp").AddComponent<CampScreen>();
            }
            else if (scene.name == SceneLoader.TitleScene)
            {
                TestSceneSetup.TestMode = false; Achievements.Suppressed = false;
                if (Object.FindAnyObjectByType<TitleScreen>() == null)
                    new GameObject("TitleScreen").AddComponent<TitleScreen>();
            }
        }
    }
}
