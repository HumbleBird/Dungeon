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

        [MenuItem("DungeonDice/Release/Delete Local Saves (this PC)")]
        static void DeleteLocal()
        {
            if (!EditorUtility.DisplayDialog("저장 삭제", $"이 PC의 저장을 모두 지웁니다.\n{Application.persistentDataPath}\n(세이브 슬롯 · 캠프 · 계정 · 업적 · 설정 · 개발자 수치)", "지우기", "취소")) return;
            SaveWipe.DeleteAll();
            Debug.Log("[DungeonDice] 이 PC의 저장을 모두 지웠습니다: " + Application.persistentDataPath);
        }

        public static void Build(bool cleanSaves)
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
            EditorUserBuildSettings.buildAppBundle = false;   // .aab 대신 .apk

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
            string apk = Path.Combine(dir, $"{product}_{version}{(cleanSaves ? "_clean" : "")}.apk");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes.ToArray(),
                locationPathName = apk,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None,
            });
            if (report.summary.result != BuildResult.Succeeded)
            {
                Debug.LogError($"[DungeonDice] Android 빌드 실패: {report.summary.result} (오류 {report.summary.totalErrors}). Console의 첫 오류를 확인하세요.");
                return;
            }
            Debug.Log($"[DungeonDice] APK 완료: {apk} ({report.summary.totalSize / 1048576f:0.0} MB)\n" +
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
