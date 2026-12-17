using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace DungeonDice.EditorTools
{
    /// <summary>
    /// 안드로이드 APK 빌드.
    /// - DungeonDice > Release > Build Android APK (Clean Saves): 새 초기화 토큰을 넣어 빌드한다.
    ///   이 APK를 처음 실행하면 기기에 남아 있던 저장(세이브 · 캠프 · 계정 · 업적 · 설정)을 한 번 모두 지운다.
    ///   (처음 설치하는 기기는 원래 저장이 없다. 이전 버전 위에 덮어 설치한 기기도 깨끗하게 시작.)
    /// - DungeonDice > Release > Build Android APK: 저장을 유지하는 일반 빌드.
    /// 결과: Builds/Android/&lt;버전&gt;/&lt;제품명&gt;_&lt;버전&gt;.apk (디버그 키 서명 — 직접 설치/테스트 배포용).
    /// 설정: IL2CPP · ARM64 · 가로 화면 · 패키지 이름이 기본값이면 com.dungeondice.game. 테스트 씬은 뺀다.
    /// </summary>
    public static class AndroidBuild
    {
        const string BuildInfoPath = "Assets/Resources/DungeonDice/BuildInfo.asset";
        const string DefaultPackage = "com.dungeondice.game";

        /// <summary>에디터를 연 PC를 개발자 PC로 기록 (빌드에서도 이 PC에서만 개발자 모드).</summary>
        [InitializeOnLoadMethod]
        static void RecordDevPc()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                string me = SystemInfo.deviceUniqueIdentifier;
                if (string.IsNullOrEmpty(me) || me == SystemInfo.unsupportedIdentifier) return;
                var info = LoadOrCreateInfo();
                var list = new List<string>(info.devDevices ?? new string[0]);
                if (list.Contains(me)) return;
                list.Add(me);
                info.devDevices = list.ToArray();
                EditorUtility.SetDirty(info);
                AssetDatabase.SaveAssets();
                Debug.Log("[DungeonDice] 이 PC를 개발자 PC로 기록했습니다 (빌드에서도 이 PC에서만 F1 개발자 모드).");
            };
        }

        static BuildInfo LoadOrCreateInfo()
        {
            var info = AssetDatabase.LoadAssetAtPath<BuildInfo>(BuildInfoPath);
            if (info != null) return info;
            if (File.Exists(BuildInfoPath)) throw new InvalidOperationException("BuildInfo를 읽지 못했습니다 (덮어쓰지 않음): " + BuildInfoPath);
            if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
            if (!AssetDatabase.IsValidFolder("Assets/Resources/DungeonDice")) AssetDatabase.CreateFolder("Assets/Resources", "DungeonDice");
            info = ScriptableObject.CreateInstance<BuildInfo>();
            AssetDatabase.CreateAsset(info, BuildInfoPath);
            return info;
        }

        [MenuItem("DungeonDice/Release/Build Android APK (Clean Saves)")]
        static void BuildClean() => Build(true);

        [MenuItem("DungeonDice/Release/Build Android APK")]
        static void BuildKeep() => Build(false);

        /// <summary>구글 플레이 업로드용 .aab. 업로드 키(Player Settings > Publishing Settings의 Custom Keystore)로 서명한다.</summary>
        [MenuItem("DungeonDice/Release/Build Android AAB (Google Play)")]
        static void BuildPlay()
        {
            if (!PlayerSettings.Android.useCustomKeystore || !File.Exists(PlayerSettings.Android.keystoreName)
                || string.IsNullOrEmpty(PlayerSettings.Android.keystorePass) || string.IsNullOrEmpty(PlayerSettings.Android.keyaliasPass))
            {
                EditorUtility.DisplayDialog("업로드 키 필요",
                    "Edit > Project Settings > Player > Android > Publishing Settings에서\n" +
                    "Custom Keystore를 켜고 키스토어를 고른 뒤(없으면 Keystore Manager로 생성) 두 비밀번호를 입력하세요.\n" +
                    "비밀번호는 에디터를 다시 열 때마다 다시 입력해야 합니다. 키스토어 파일과 비밀번호는 잃어버리지 않게 따로 보관하세요.", "확인");
                SettingsService.OpenProjectSettings("Project/Player");
                return;
            }
            Build(false, true);
        }

        [MenuItem("DungeonDice/Release/Delete Local Saves (this PC)")]
        static void DeleteLocal()
        {
            if (!EditorUtility.DisplayDialog("저장 삭제", $"이 PC의 저장을 모두 지웁니다.\n{Application.persistentDataPath}\n(세이브 슬롯 · 캠프 · 계정 · 업적 · 설정 · 개발자 수치)", "지우기", "취소")) return;
            SaveWipe.DeleteAll();
            Debug.Log("[DungeonDice] 이 PC의 저장을 모두 지웠습니다: " + Application.persistentDataPath);
        }

        public static void Build(bool cleanSaves, bool playStore = false)
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
            {
                EditorUtility.DisplayDialog("Android 빌드 불가", "Unity Hub에서 이 에디터 버전에 Android Build Support(SDK·NDK·OpenJDK 포함)를 설치하세요.", "확인");
                return;
            }

            // 1) 빌드 정보: 세이브 초기화 토큰
            var info = LoadOrCreateInfo();
            if (cleanSaves)
            {
                info.wipeToken = Guid.NewGuid().ToString("N");
                info.wipePlatform = RuntimePlatform.Android.ToString();
            }
            info.builtAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            EditorUtility.SetDirty(info);
            AssetDatabase.SaveAssets();

            // 2) 플레이어 설정
            var nbt = NamedBuildTarget.Android;
            string id = PlayerSettings.GetApplicationIdentifier(nbt);
            if (string.IsNullOrEmpty(id) || id.StartsWith("com.DefaultCompany") || id == "com.Company.ProductName")
                PlayerSettings.SetApplicationIdentifier(nbt, DefaultPackage);
            PlayerSettings.SetScriptingBackend(nbt, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.Android.bundleVersionCode = Mathf.Max(1, PlayerSettings.Android.bundleVersionCode + 1);
            EditorUserBuildSettings.buildAppBundle = playStore;   // 스토어는 .aab, 테스트 배포는 .apk

            // 3) 씬 (테스트 씬 제외)
            var scenes = new List<string>();
            foreach (var s in EditorBuildSettings.scenes)
                if (s.enabled && File.Exists(s.path) && !s.path.EndsWith("/Test.unity")) scenes.Add(s.path);
            if (scenes.Count == 0) { Debug.LogError("[DungeonDice] 빌드할 씬이 없습니다 (Build Settings)."); return; }

            // 4) 빌드
            string version = PlayerSettings.bundleVersion;
            string product = Sanitize(PlayerSettings.productName);
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "Android", version));
            Directory.CreateDirectory(dir);
            string apk = Path.Combine(dir, $"{product}_{version}{(cleanSaves ? "_clean" : "")}{(playStore ? ".aab" : ".apk")}");
            var prevTarget = EditorUserBuildSettings.activeBuildTarget;
            var prevGroup = EditorUserBuildSettings.selectedBuildTargetGroup;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes.ToArray(),
                locationPathName = apk,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None,
            });
            // 에디터를 Android 플랫폼으로 두면 VARCO 바닥 · 벽(glb)의 노멀맵이 잘못 풀려 은색 컨테이너처럼 보인다 → 원래 플랫폼으로 되돌림
            if (prevTarget != BuildTarget.Android) EditorUserBuildSettings.SwitchActiveBuildTarget(prevGroup, prevTarget);
            if (report.summary.result != BuildResult.Succeeded)
            {
                Debug.LogError($"[DungeonDice] Android 빌드 실패: {report.summary.result} (오류 {report.summary.totalErrors}). Console의 첫 오류를 확인하세요.");
                return;
            }
            Debug.Log($"[DungeonDice] {(playStore ? "AAB" : "APK")} 완료: {apk} ({report.summary.totalSize / 1048576f:0.0} MB)\n" +
                      $"패키지 {PlayerSettings.GetApplicationIdentifier(nbt)} · 버전 {version} ({PlayerSettings.Android.bundleVersionCode})" +
                      (cleanSaves ? " · 첫 실행 때 기기의 저장을 모두 지움" : " · 저장 유지"));
            EditorUtility.RevealInFinder(apk);
        }

        static string Sanitize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "Game";
            foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Replace(' ', '_');
        }
    }
}
