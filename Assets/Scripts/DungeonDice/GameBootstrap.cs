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
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            // 도메인 리로드를 끈 경우 중복 등록 방지
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == SceneLoader.DungeonScene)
            {
                if (Object.FindAnyObjectByType<GameManager>() == null)
                    new GameObject("DungeonDice").AddComponent<GameManager>();
            }
            else if (scene.name == SceneLoader.TitleScene)
            {
                if (Object.FindAnyObjectByType<TitleScreen>() == null)
                    new GameObject("TitleScreen").AddComponent<TitleScreen>();
            }
        }
    }
}
