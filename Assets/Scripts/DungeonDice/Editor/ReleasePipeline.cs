using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace DungeonDice.EditorTools
{
    /// <summary>
    /// 업데이트 파이프라인 (에디터).
    /// 1) DungeonDice > Release > Bump Version (패치/마이너) — PlayerSettings의 버전을 올린다.
    /// 2) DungeonDice > Release > Build Windows + Update Package —
    ///    Windows 64비트로 빌드 → 빌드 폴더를 zip으로 묶음 → SHA-256 계산 → manifest.json 작성.
    ///    결과: Builds/Release/&lt;버전&gt;/ 아래에 Dungeon_&lt;버전&gt;_win64.zip 과 manifest.json
    /// 3) 두 파일을 호스팅에 올린다. manifest.json은 UpdateConfig.manifestUrl 주소에 (덮어쓰기),
    ///    zip은 downloadBaseUrl(비우면 manifest와 같은 폴더) 아래에.
    /// 게임은 타이틀 화면에서 manifest를 읽고, 새 버전이면 받아서 SHA-256을 확인한 뒤 설치 폴더에 풀고 다시 실행한다.
    /// 테스트 씬(Test.unity)은 릴리스 빌드에서 뺀다.
    /// </summary>
    public static class ReleasePipeline
    {
        const string ResFolder = "Assets/Resources/DungeonDice";
        const string UpdateConfigPath = ResFolder + "/UpdateConfig.asset";
        const string AccountConfigPath = ResFolder + "/AccountConfig.asset";

        [InitializeOnLoadMethod]
        static void EnsureConfigs()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                EnsureFolder();
                // 로드 실패(null)가 아니라 파일 유무로 판단: 못 읽었을 때 만들면 넣어 둔 키·주소를 빈 값으로 덮어쓴다
                if (!File.Exists(UpdateConfigPath))
                {
                    AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<UpdateConfig>(), UpdateConfigPath);
                    Debug.Log($"[DungeonDice] 업데이트 설정 생성: {UpdateConfigPath} (manifestUrl을 넣으면 업데이트 확인이 켜집니다)");
                }
                if (!File.Exists(AccountConfigPath))
                {
                    AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<AccountConfig>(), AccountConfigPath);
                    Debug.Log($"[DungeonDice] 계정 설정 생성: {AccountConfigPath} (Google OAuth 클라이언트 ID/보안 비밀을 넣으면 Google 로그인이 켜집니다)");
                }
                AssetDatabase.SaveAssets();
            };
        }

        static void EnsureFolder()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
            if (!AssetDatabase.IsValidFolder(ResFolder)) AssetDatabase.CreateFolder("Assets/Resources", "DungeonDice");
        }

        [MenuItem("DungeonDice/Release/Open Update Config")]
        static void OpenUpdateConfig() => Ping(UpdateConfigPath);

        [MenuItem("DungeonDice/Release/Open Account Config")]
        static void OpenAccountConfig() => Ping(AccountConfigPath);

        static void Ping(string path)
        {
            var o = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
            if (o == null) { Debug.LogWarning("[DungeonDice] 아직 없음: " + path); return; }
            Selection.activeObject = o;
            EditorGUIUtility.PingObject(o);
        }

        [MenuItem("DungeonDice/Release/Bump Version (patch 0.0.+1)")]
        static void BumpPatch() => Bump(2);

        [MenuItem("DungeonDice/Release/Bump Version (minor 0.+1.0)")]
        static void BumpMinor() => Bump(1);

        static void Bump(int part)
        {
            var p = (PlayerSettings.bundleVersion ?? "0.1.0").Split('.');
            var v = new int[3];
            for (int i = 0; i < 3 && i < p.Length; i++) int.TryParse(p[i], out v[i]);
            v[part]++;
            for (int i = part + 1; i < 3; i++) v[i] = 0;
            string old = PlayerSettings.bundleVersion;
            PlayerSettings.bundleVersion = $"{v[0]}.{v[1]}.{v[2]}";
            AssetDatabase.SaveAssets();
            Debug.Log($"[DungeonDice] 버전 {old} → {PlayerSettings.bundleVersion}");
        }

        /// <summary>Windows(설치/업데이트 zip + manifest)와 Android APK를 차례로 만든다. 저장은 지우지 않는다.</summary>
        [MenuItem("DungeonDice/Release/Build All (Windows + Android)")]
        static void BuildAll()
        {
            BuildRelease();
            AndroidBuild.Build(false);
        }

        [MenuItem("DungeonDice/Release/Build Windows + Update Package")]
        public static void BuildRelease()
        {
            string version = PlayerSettings.bundleVersion;
            string product = Sanitize(PlayerSettings.productName);
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "Release", version));
            string playerDir = Path.Combine(root, "player");
            if (Directory.Exists(playerDir)) Directory.Delete(playerDir, true);
            Directory.CreateDirectory(playerDir);

            var scenes = new List<string>();
            foreach (var s in EditorBuildSettings.scenes)
                if (s.enabled && File.Exists(s.path) && !s.path.EndsWith("/Test.unity")) scenes.Add(s.path);
            if (scenes.Count == 0) { Debug.LogError("[DungeonDice] 빌드할 씬이 없습니다 (Build Settings)."); return; }

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes.ToArray(),
                locationPathName = Path.Combine(playerDir, product + ".exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            });
            if (report.summary.result != BuildResult.Succeeded)
            {
                Debug.LogError($"[DungeonDice] 빌드 실패: {report.summary.result} (오류 {report.summary.totalErrors})");
                return;
            }

            // 디버그 심볼 폴더는 업데이트에서 뺀다
            foreach (var d in Directory.GetDirectories(playerDir, "*_BurstDebugInformation_DoNotShip")) Directory.Delete(d, true);
            foreach (var d in Directory.GetDirectories(playerDir, "*_BackUpThisFolder_ButDontShipItWithYourGame")) Directory.Delete(d, true);

            string zipName = $"{product}_{version}_win64.zip";
            string zipPath = Path.Combine(root, zipName);
            if (File.Exists(zipPath)) File.Delete(zipPath);
            ZipFile.CreateFromDirectory(playerDir, zipPath, System.IO.Compression.CompressionLevel.Optimal, false);

            var cfg = AssetDatabase.LoadAssetAtPath<UpdateConfig>(UpdateConfigPath) ?? ScriptableObject.CreateInstance<UpdateConfig>();
            string baseUrl = cfg.downloadBaseUrl;
            if (string.IsNullOrWhiteSpace(baseUrl) && !string.IsNullOrWhiteSpace(cfg.manifestUrl))
            {
                int slash = cfg.manifestUrl.LastIndexOf('/');
                baseUrl = slash >= 0 ? cfg.manifestUrl.Substring(0, slash + 1) : "";
            }
            if (!string.IsNullOrEmpty(baseUrl) && !baseUrl.EndsWith("/")) baseUrl += "/";

            var notes = new List<string>();
            foreach (var line in (cfg.releaseNotes ?? "").Split('\n'))
                if (line.Trim().Length > 0) notes.Add(line.Trim());
            var m = new UpdateManifest
            {
                version = version,
                minVersion = cfg.minimumVersion ?? "",
                url = baseUrl + zipName,
                sha256 = Updater.FileSha256(zipPath),
                size = new FileInfo(zipPath).Length,
                date = DateTime.Now.ToString("yyyy-MM-dd"),
                notes = notes.ToArray(),
            };
            string manifestPath = Path.Combine(root, "manifest.json");
            File.WriteAllText(manifestPath, JsonUtility.ToJson(m, true));

            Debug.Log($"[DungeonDice] 릴리스 {version} 준비 완료\n- {zipPath} ({m.size / 1048576f:0.0} MB)\n- {manifestPath}\n" +
                      (string.IsNullOrEmpty(baseUrl) ? "※ UpdateConfig의 manifestUrl/downloadBaseUrl이 비어 있어 zip 주소가 파일 이름뿐입니다. 올린 뒤 manifest.json의 url을 고치세요.\n" : $"zip 주소: {m.url}\n") +
                      "두 파일을 호스팅에 올리면 이전 버전 게임이 타이틀에서 업데이트를 알립니다.");
            EditorUtility.RevealInFinder(manifestPath);
        }

        static string Sanitize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "Game";
            foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Replace(' ', '_');
        }
    }
}
