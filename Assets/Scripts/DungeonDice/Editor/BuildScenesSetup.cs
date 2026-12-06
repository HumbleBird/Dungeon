using System.Collections.Generic;
using System.IO;
using UnityEditor;

namespace DungeonDice.EditorTools
{
    /// <summary>
    /// Build Settings 씬 목록을 Title(0) → Dungeon(1) → Camp(2) → Test(3, 테스트 씬) 순서로 맞춘다.
    /// SceneManager.LoadSceneAsync는 목록에 있는 씬만 불러올 수 있으므로 에디터 로드 시 자동 확인한다.
    /// </summary>
    [InitializeOnLoad]
    static class BuildScenesSetup
    {
        static readonly string[] Required = { "Assets/Scenes/Title.unity", "Assets/Scenes/Dungeon.unity", "Assets/Scenes/Camp.unity", "Assets/Scenes/Test.unity" };

        static BuildScenesSetup()
        {
            EditorApplication.delayCall += Ensure;
        }

        /// <summary>테스트 씬을 열고 바로 실행 (저장/캠프 자원/업적에 남지 않는 시험용 판).</summary>
        [MenuItem("DungeonDice/Play Test Scene")]
        static void PlayTestScene()
        {
            const string path = "Assets/Scenes/Test.unity";
            if (EditorApplication.isPlaying) { EditorApplication.isPlaying = false; return; }
            if (!File.Exists(path)) { UnityEngine.Debug.LogWarning("[DungeonDice] 테스트 씬이 없습니다: " + path); return; }
            if (!UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path);
            EditorApplication.isPlaying = true;
        }

        [MenuItem("DungeonDice/Setup Build Scenes")]
        static void Ensure()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            var current = EditorBuildSettings.scenes;
            var result = new List<EditorBuildSettingsScene>();
            foreach (var path in Required)
                if (File.Exists(path)) result.Add(new EditorBuildSettingsScene(path, true));
            // 그 밖의 (존재하는) 씬은 뒤에 유지
            foreach (var s in current)
            {
                if (!File.Exists(s.path)) continue;
                if (result.Exists(r => r.path == s.path)) continue;
                result.Add(s);
            }

            bool same = result.Count == current.Length;
            for (int i = 0; same && i < result.Count; i++)
                same = current[i].path == result[i].path && current[i].enabled == result[i].enabled;
            if (same) return;

            EditorBuildSettings.scenes = result.ToArray();
            UnityEngine.Debug.Log("[DungeonDice] Build Settings 씬 목록 갱신: " + string.Join(", ", result.ConvertAll(s => s.path)));
        }
    }
}
