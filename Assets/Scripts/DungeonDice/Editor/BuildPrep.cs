using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace DungeonDice.EditorTools
{
    /// <summary>
    /// 빌드 용량 최적화. Resources 폴더 안의 것은 쓰든 안 쓰든 전부 빌드에 들어가므로,
    /// 경로(Resources.Load)로 읽지 않는 큰 폴더를 Assets/ArtLib로 옮긴다. 실제로 쓰는 에셋은 ArtRegistry가 GUID로 참조하므로
    /// 옮겨도 그대로 빌드에 들어가고, 안 쓰는 에셋만 빠진다. (AssetDatabase.MoveAsset: GUID 유지, 다시 임포트 안 함)
    /// 배경음은 통째로 메모리에 풀지 않고 스트리밍으로 바꾼다.
    /// 컴파일 뒤 한 번 자동 실행 (옮길 것이 없으면 아무 일도 안 함). 메뉴로 다시 실행할 수 있다.
    /// </summary>
    [InitializeOnLoad]
    static class BuildPrep
    {
        const string Lib = "Assets/ArtLib";
        const string Company = "BubbleStudio", AndroidPackage = "com.bubblestudio.dungeondice";
        // (옮길 곳, 새 위치) — 코드가 경로로 읽는 것(Art/UI의 BackGround · Card · CampBackground · Art/Portraits · Art/Fonts의 두 글꼴 · Audio · DungeonDice)은 남긴다
        static readonly (string from, string to)[] Moves =
        {
            ("Assets/Resources/Art/Pack", Lib + "/Pack"),
            ("Assets/Resources/Animation", Lib + "/Animation"),
            ("Assets/Resources/Data/Animation", Lib + "/DataAnimation"),
            ("Assets/Resources/Art/Textures", Lib + "/Textures"),
            ("Assets/Resources/Art/Wagon.fbx", Lib + "/Wagon.fbx"),
            ("Assets/Resources/Art/UI/World", Lib + "/OldUI/World"),
            ("Assets/Resources/Art/UI/Pack", Lib + "/OldUI/Pack"),
            ("Assets/Resources/Art/UI/Cursors", Lib + "/OldUI/Cursors"),
            ("Assets/Resources/Art/UI/HUD", Lib + "/OldUI/HUD"),
            ("Assets/Resources/Prefabs", Lib + "/OldPrefabs"),   // 코드가 읽지 않는 옛 프리팹 (옛 마차 모델 포함)
            ("Assets/Resources/Art/Materials", Lib + "/Materials"),
            ("Assets/Resources/Art/Fonts/Font2", Lib + "/Fonts/Font2"),
            ("Assets/Resources/Art/Fonts/MapleFont/Maplestory Light SDF.asset", Lib + "/Fonts/Maplestory Light SDF.asset"),
        };

        static BuildPrep()
        {
            EditorApplication.delayCall += () => Run(false);
        }

        [MenuItem("DungeonDice/Release/Optimize Build Size (Resources 정리 · BGM 스트리밍)")]
        static void Menu() => Run(true);

        static void Run(bool verbose)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            // 회사 이름은 Windows 저장 폴더(LocalLow/회사/제품)와 PlayerPrefs 위치, 패키지 이름은 Android 앱 자체를 정한다 → 배포한 뒤에는 바꾸지 말 것
            if (PlayerSettings.companyName == "DefaultCompany") { PlayerSettings.companyName = Company; AssetDatabase.SaveAssets(); Debug.Log("[DungeonDice] 회사 이름: " + Company); }
            if (PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android).Contains("unity.template"))
            {
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, AndroidPackage);
                AssetDatabase.SaveAssets();
                Debug.Log("[DungeonDice] Android 패키지 이름: " + AndroidPackage);
            }

            int moved = 0;
            foreach (var (from, to) in Moves)
            {
                if (!Exists(from) || Exists(to)) continue;
                EnsureFolder(Path.GetDirectoryName(to).Replace('\\', '/'));
                string err = AssetDatabase.MoveAsset(from, to);
                if (string.IsNullOrEmpty(err)) { moved++; Debug.Log($"[DungeonDice] 빌드 최적화: {from} → {to}"); }
                else Debug.LogWarning($"[DungeonDice] 옮기기 실패 {from}: {err}");
            }

            int streamed = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Resources/Audio/BGM" }))
            {
                var imp = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as AudioImporter;
                if (imp == null) continue;
                var s = imp.defaultSampleSettings;
                if (s.loadType == AudioClipLoadType.Streaming) continue;
                s.loadType = AudioClipLoadType.Streaming;
                s.compressionFormat = AudioCompressionFormat.Vorbis;
                s.quality = 0.6f;
                imp.defaultSampleSettings = s;
                imp.SaveAndReimport();
                streamed++;
            }

            if (moved > 0) { AssetDatabase.SaveAssets(); ArtRegistryBuilder.Build(true); }
            if (moved > 0 || streamed > 0 || verbose)
                Debug.Log($"[DungeonDice] 빌드 최적화: 폴더 {moved}개를 Resources 밖으로, 배경음 {streamed}개를 스트리밍으로.");
        }

        static bool Exists(string path) => AssetDatabase.IsValidFolder(path) || File.Exists(path);

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
            AssetDatabase.CreateFolder(Path.GetDirectoryName(path).Replace('\\', '/'), Path.GetFileName(path));
        }
    }
}
