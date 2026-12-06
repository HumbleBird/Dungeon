using System;
using System.Collections;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace DungeonDice
{
    /// <summary>
    /// 업데이트 설정. Assets/Resources/DungeonDice/UpdateConfig.asset (없으면 에디터가 만든다).
    /// manifestUrl에 올려 둔 manifest.json을 게임 시작 때 읽어 새 버전을 알린다.
    /// manifest.json과 업데이트 zip은 메뉴 DungeonDice > Release > Build Windows + Update Package 가 만든다.
    /// 아무 정적 호스팅(GitHub Releases, S3, 사내 웹서버 등)에 두 파일을 올리면 된다.
    /// </summary>
    [CreateAssetMenu(menuName = "DungeonDice/Update Config", fileName = "UpdateConfig")]
    public class UpdateConfig : ScriptableObject
    {
        [Tooltip("최신 버전 정보(manifest.json)의 주소. 비우면 업데이트 확인을 하지 않는다")]
        public string manifestUrl = "";
        [Tooltip("타이틀 화면에서 자동으로 확인")]
        public bool checkOnStart = true;
        [Tooltip("릴리스 빌드 때 manifest의 업데이트 zip 주소 앞부분 (예: https://example.com/dungeon/). 비우면 manifest와 같은 폴더")]
        public string downloadBaseUrl = "";
        [Tooltip("이번 릴리스에서 바뀐 점 (한 줄에 하나). 릴리스 빌드가 manifest에 넣는다")]
        [TextArea(3, 10)] public string releaseNotes = "";
        [Tooltip("이 버전보다 낮으면 업데이트해야만 플레이 가능 (비우면 강제 없음)")]
        public string minimumVersion = "";

        static UpdateConfig loaded;
        static bool tried;
        public static UpdateConfig Current
        {
            get
            {
                if (!tried) { tried = true; loaded = Resources.Load<UpdateConfig>("DungeonDice/UpdateConfig"); }
                if (loaded == null) loaded = CreateInstance<UpdateConfig>();
                return loaded;
            }
        }
    }

    /// <summary>manifest.json 형식.</summary>
    [Serializable]
    public class UpdateManifest
    {
        public string version;        // 최신 버전 (예: 0.2.0)
        public string minVersion;     // 이보다 낮으면 강제 업데이트
        public string url;            // 업데이트 zip (빌드 폴더 전체)
        public string sha256;         // zip 무결성 확인
        public long size;
        public string date;
        public string[] notes;        // 바뀐 점
    }

    /// <summary>
    /// 인게임 업데이트: 확인 → 다운로드(진행률) → 무결성(SHA-256) 확인 → 적용(재시작).
    /// 적용은 Windows 빌드에서만: 게임이 꺼지기를 기다렸다가 zip을 설치 폴더에 풀고 다시 실행하는 작은 스크립트를 띄운 뒤 종료한다.
    /// 에디터에서는 확인/다운로드까지만 (적용은 건너뜀).
    /// </summary>
    public static class Updater
    {
        public enum State { Idle, Checking, UpToDate, Available, Downloading, Ready, Failed, Disabled }

        public static State Current { get; private set; } = State.Idle;
        public static UpdateManifest Latest { get; private set; }
        public static float Progress { get; private set; }
        public static string Error { get; private set; }
        public static string DownloadedFile { get; private set; }
        /// <summary>지금 버전이 최소 버전보다 낮아 업데이트해야만 플레이 가능.</summary>
        public static bool Mandatory { get; private set; }

        public static string CurrentVersion => Application.version;
        static UnityWebRequest active;
        static bool checkedOnce;

        /// <summary>타이틀 화면이 처음 열릴 때 한 번 확인.</summary>
        public static IEnumerator CheckOnce()
        {
            if (checkedOnce) yield break;
            checkedOnce = true;
            if (!UpdateConfig.Current.checkOnStart) yield break;
            yield return Check();
        }

        public static IEnumerator Check()
        {
            var cfg = UpdateConfig.Current;
            if (string.IsNullOrWhiteSpace(cfg.manifestUrl)) { Current = State.Disabled; yield break; }
            if (Current == State.Checking || Current == State.Downloading) yield break;
            Current = State.Checking;
            Error = null;
            // 캐시를 피하려고 시각을 붙인다
            string url = cfg.manifestUrl + (cfg.manifestUrl.Contains("?") ? "&" : "?") + "t=" + DateTime.UtcNow.Ticks;
            using (var req = UnityWebRequest.Get(url))
            {
                req.timeout = 10;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { Fail("업데이트 확인 실패: " + req.error); yield break; }
                UpdateManifest m = null;
                try { m = JsonUtility.FromJson<UpdateManifest>(req.downloadHandler.text); } catch { }
                if (m == null || string.IsNullOrEmpty(m.version)) { Fail("업데이트 정보 형식이 잘못되었습니다."); yield break; }
                Latest = m;
            }
            bool newer = Compare(Latest.version, CurrentVersion) > 0;
            Mandatory = newer && !string.IsNullOrEmpty(Latest.minVersion) && Compare(CurrentVersion, Latest.minVersion) < 0;
            Current = newer ? State.Available : State.UpToDate;
            if (newer) Debug.Log($"[DungeonDice] 새 버전 {Latest.version} (지금 {CurrentVersion}){(Mandatory ? " — 필수" : "")}");
        }

        public static IEnumerator Download()
        {
            if (Latest == null || string.IsNullOrEmpty(Latest.url)) { Fail("다운로드 주소가 없습니다."); yield break; }
            if (Current == State.Downloading) yield break;
            Current = State.Downloading;
            Progress = 0f;
            string dir = Path.Combine(Application.persistentDataPath, "Updates");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, $"update_{Sanitize(Latest.version)}.zip");
            if (File.Exists(file)) File.Delete(file);
            using (var req = new UnityWebRequest(Latest.url, UnityWebRequest.kHttpVerbGET))
            {
                req.downloadHandler = new DownloadHandlerFile(file) { removeFileOnAbort = true };
                active = req;
                var op = req.SendWebRequest();
                while (!op.isDone) { Progress = req.downloadProgress; yield return null; }
                active = null;
                if (req.result != UnityWebRequest.Result.Success) { Fail("다운로드 실패: " + req.error); yield break; }
            }
            Progress = 1f;
            if (!string.IsNullOrEmpty(Latest.sha256))
            {
                string hash = FileSha256(file);
                if (!string.Equals(hash, Latest.sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(file); } catch { }
                    Fail("받은 파일이 손상되었습니다 (SHA-256 불일치). 다시 시도하세요.");
                    yield break;
                }
            }
            DownloadedFile = file;
            Current = State.Ready;
        }

        public static void CancelDownload()
        {
            if (active != null) { active.Abort(); active = null; }
            if (Current == State.Downloading) Current = State.Available;
        }

        /// <summary>받은 업데이트를 적용하고 게임을 다시 시작한다. 실패하면 이유를 돌려준다.</summary>
        public static string ApplyAndRestart()
        {
            if (Current != State.Ready || DownloadedFile == null || !File.Exists(DownloadedFile)) return "받은 업데이트가 없습니다.";
#if UNITY_EDITOR
            return "에디터에서는 업데이트를 적용하지 않습니다. (빌드한 게임에서 동작)";
#elif UNITY_STANDALONE_WIN
            try
            {
                string exe = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
                string installDir = Path.GetDirectoryName(exe);
                int pid = System.Diagnostics.Process.GetCurrentProcess().Id;
                string script = Path.Combine(Path.GetTempPath(), "dungeon_update.cmd");
                var sb = new StringBuilder();
                sb.AppendLine("@echo off");
                sb.AppendLine("chcp 65001 >nul");
                sb.AppendLine(":wait");
                sb.AppendLine($"tasklist /FI \"PID eq {pid}\" | find \"{pid}\" >nul && (timeout /t 1 /nobreak >nul & goto wait)");
                sb.AppendLine($"powershell -NoProfile -ExecutionPolicy Bypass -Command \"Expand-Archive -LiteralPath '{DownloadedFile.Replace("'", "''")}' -DestinationPath '{installDir.Replace("'", "''")}' -Force\"");
                sb.AppendLine($"start \"\" \"{exe}\"");
                sb.AppendLine("del \"%~f0\"");
                File.WriteAllText(script, sb.ToString(), new UTF8Encoding(false));
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c \"{script}\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden
                });
                Application.Quit();
                return null;
            }
            catch (Exception e) { return "업데이트 적용 실패: " + e.Message; }
#else
            return "이 플랫폼에서는 자동 적용을 지원하지 않습니다. 새 버전을 직접 설치하세요.";
#endif
        }

        static void Fail(string msg)
        {
            Error = msg;
            Current = State.Failed;
            Debug.LogWarning("[DungeonDice] " + msg);
        }

        static string Sanitize(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s) sb.Append(char.IsLetterOrDigit(c) || c == '.' || c == '-' ? c : '_');
            return sb.ToString();
        }

        public static string FileSha256(string path)
        {
            using (var s = SHA256.Create())
            using (var f = File.OpenRead(path))
            {
                var b = s.ComputeHash(f);
                var sb = new StringBuilder(b.Length * 2);
                foreach (var x in b) sb.Append(x.ToString("x2"));
                return sb.ToString();
            }
        }

        /// <summary>버전 비교 ("0.10.2" &gt; "0.9.9"). 숫자가 아닌 부분은 무시.</summary>
        public static int Compare(string a, string b)
        {
            var pa = (a ?? "0").Split('.');
            var pb = (b ?? "0").Split('.');
            int n = Mathf.Max(pa.Length, pb.Length);
            for (int i = 0; i < n; i++)
            {
                int x = i < pa.Length ? Num(pa[i]) : 0, y = i < pb.Length ? Num(pb[i]) : 0;
                if (x != y) return x.CompareTo(y);
            }
            return 0;
        }

        static int Num(string s)
        {
            int v = 0;
            foreach (char c in s) { if (c < '0' || c > '9') break; v = v * 10 + (c - '0'); }
            return v;
        }
    }
}
