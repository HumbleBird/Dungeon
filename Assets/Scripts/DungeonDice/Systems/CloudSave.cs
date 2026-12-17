using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace DungeonDice
{
    /// <summary>
    /// 진행 상황 클라우드 백업 (Google 계정 + Firebase Realtime Database, REST만 사용).
    /// 백업 대상: 세이브 슬롯 · 캠프(dungeondice_*.json) · 업적(PlayerPrefs). 계정 파일(토큰)과 설정은 올리지 않는다.
    /// 위치: {firebaseDatabaseUrl}/saves/{Firebase uid}.json — 보안 규칙으로 본인 uid만 읽고 쓰게 한다.
    /// - 로그인 직후: 이 기기에 진행이 없거나 클라우드 쪽이 더 새로우면 받아서 덮고, 아니면 올린다.
    /// - 게임 중: 30초마다 저장 파일이 바뀌었으면 올리고, 앱이 내려가거나(모바일) 종료될 때도 올린다.
    /// </summary>
    public class CloudSave : MonoBehaviour
    {
        [Serializable] class FileEntry { public string name; public string data; }
        [Serializable] class PrefEntry { public string key; public int value; }
        [Serializable] class Bundle { public long savedAt; public List<FileEntry> files; public List<PrefEntry> prefs; }
        [Serializable] class TokenResponse { public string id_token; public string refresh_token; public string expires_in; }

        const string Pattern = "dungeondice_*.json";
        static string Dir => Application.persistentDataPath;

        static string idToken;
        static float idTokenUntil;
        static string lastUploaded;   // 마지막으로 올린 상태의 지문
        static bool uploading;

        public static string LastMessage { get; private set; }

        static bool Ready
        {
            get
            {
                var a = Account.Current;
                return a != null && !a.IsGuest && !string.IsNullOrEmpty(a.firebaseUid) && !string.IsNullOrEmpty(a.firebaseRefresh)
                       && AccountConfig.Current.CloudReady;
            }
        }

        // 이 기기의 진행이 어느 계정 것인지. 로그인 동기화가 성공했을 때만 기록하고, 기록된 계정일 때만 자동으로 올린다
        // (동기화에 실패한 채 새 진행이 클라우드의 옛 진행을 덮어쓰지 않게)
        const string OwnerKey = "dd.cloudOwner";
        static bool Owned => Account.Current != null && PlayerPrefs.GetString(OwnerKey, "") == Account.Current.id;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("CloudSave");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideInHierarchy;
            go.AddComponent<CloudSave>();
        }

        IEnumerator Start()
        {
            lastUploaded = Fingerprint();   // 시작 직후 상태는 이미 올라가 있다고 본다 (로그인 동기화가 따로 처리)
            var wait = new WaitForSecondsRealtime(30f);
            while (true)
            {
                yield return wait;
                if (Ready && Owned && !uploading && Fingerprint() != lastUploaded) yield return Upload(false);
            }
        }

        void OnApplicationPause(bool paused) { if (paused) Flush(); }
        void OnApplicationQuit() => Flush();

        /// <summary>바뀐 것이 있으면 기다려서라도 지금 올린다 (종료 · 백그라운드 직전).</summary>
        void Flush()
        {
            if (!Ready || !Owned || uploading || Fingerprint() == lastUploaded) return;
            var it = Upload(true);
            while (it.MoveNext()) { }
        }

        // ── 로그인 직후 ─────────────────────────────────
        public static IEnumerator SyncAfterLogin()
        {
            LastMessage = null;
            idToken = null;   // 다른 계정으로 바꿔 로그인했을 수 있다
            if (!Ready) yield break;
            string token = null;
            yield return GetToken(false, t => token = t);
            if (token == null) { LastMessage = "클라우드에 연결하지 못했습니다. 다시 로그인하면 백업이 켜집니다."; yield break; }

            Bundle cloud = null;
            bool ok = false;
            using (var req = UnityWebRequest.Get(Url(token)))
            {
                yield return req.SendWebRequest();
                ok = req.result == UnityWebRequest.Result.Success;
                if (ok && req.downloadHandler.text.Trim() != "null")
                {
                    try { cloud = JsonUtility.FromJson<Bundle>(req.downloadHandler.text); }
                    catch (Exception e) { ok = false; Debug.LogWarning("[DungeonDice] 클라우드 백업을 읽지 못했습니다: " + e.Message); }
                }
                if (req.result != UnityWebRequest.Result.Success) Debug.LogWarning("[DungeonDice] 클라우드 백업 확인 실패: " + req.error + " " + req.downloadHandler.text);
            }
            if (!ok) { LastMessage = "클라우드에 연결하지 못했습니다. 다시 로그인하면 백업이 켜집니다."; yield break; }

            long localAt = LocalNewest();
            if (cloud != null && cloud.files != null && cloud.files.Count > 0 && (!Owned || localAt == 0 || cloud.savedAt > localAt))
            {
                if (!Restore(cloud)) { LastMessage = "클라우드 백업을 복원하지 못했습니다."; yield break; }
                SetOwner();
                lastUploaded = Fingerprint();
                LastMessage = "클라우드에서 진행 상황을 불러왔습니다.";
            }
            else
            {
                SetOwner();
                if (localAt != 0) yield return Upload(false);
            }
        }

        // ── 계정 삭제 ───────────────────────────────────
        public static bool Deleting { get; private set; }

        /// <summary>
        /// 서버 백업 → 로그인 계정 → 이 기기의 진행 순서로 지운다.
        /// 서버에서 지우지 못하면 기기의 진행은 그대로 두고 오류를 돌려준다 (다시 시도할 수 있게).
        /// </summary>
        public static IEnumerator DeleteAccount(Action<bool, string> done)
        {
            if (Deleting) yield break;
            Deleting = true;
            while (uploading) yield return null;
            uploading = true;   // 지우는 동안 자동 백업이 다시 올리지 않게
            try
            {
                var a = Account.Current;
                var cfg = AccountConfig.Current;
                if (a != null && !a.IsGuest && !string.IsNullOrEmpty(a.firebaseUid))
                {
                    const string fail = "서버에서 계정을 지우지 못했습니다. 인터넷 연결을 확인하거나, 로그아웃한 뒤 다시 로그인해서 시도하세요.";
                    string token = null;
                    idToken = null;
                    if (!string.IsNullOrEmpty(a.firebaseRefresh)) yield return GetToken(false, t => token = t);
                    if (token == null) { done(false, fail); yield break; }
                    if (!string.IsNullOrWhiteSpace(cfg.firebaseDatabaseUrl))
                        using (var req = UnityWebRequest.Delete(Url(token)))
                        {
                            req.timeout = 30;
                            yield return req.SendWebRequest();
                            if (req.result != UnityWebRequest.Result.Success) { Debug.LogWarning("[DungeonDice] 백업 삭제 실패: " + req.error); done(false, fail); yield break; }
                        }
                    if (!string.IsNullOrWhiteSpace(cfg.firebaseDatabaseUrl))   // 플레이 통계도 지운다 (실패해도 계정 삭제는 계속)
                        using (var req = UnityWebRequest.Delete(cfg.firebaseDatabaseUrl.TrimEnd('/') + "/runlogs/" + a.firebaseUid + ".json?auth=" + Uri.EscapeDataString(token)))
                        {
                            req.timeout = 30;
                            yield return req.SendWebRequest();
                            if (req.result != UnityWebRequest.Result.Success) Debug.LogWarning("[DungeonDice] 플레이 통계 삭제 실패: " + req.error);
                        }
                    using (var req = new UnityWebRequest("https://identitytoolkit.googleapis.com/v1/accounts:delete?key=" + Uri.EscapeDataString(cfg.firebaseApiKey), "POST"))
                    {
                        req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes("{\"idToken\":\"" + token + "\"}"));
                        req.downloadHandler = new DownloadHandlerBuffer();
                        req.SetRequestHeader("Content-Type", "application/json");
                        req.timeout = 30;
                        yield return req.SendWebRequest();
                        if (req.result != UnityWebRequest.Result.Success) { Debug.LogWarning("[DungeonDice] 계정 삭제 실패: " + req.error); done(false, fail); yield break; }
                    }
                }
                idToken = null;
                Account.Logout();
                string err = null;
                try
                {
                    foreach (var f in LocalFiles()) File.Delete(f);
                    File.Delete(Path.Combine(Dir, "runlog.jsonl"));
                }
                catch (Exception e) { err = "계정은 지웠지만 이 기기의 일부 저장 파일을 지우지 못했습니다: " + e.Message; }
                foreach (var k in PrefKeys()) PlayerPrefs.DeleteKey(k);
                PlayerPrefs.DeleteKey(OwnerKey);
                PlayerPrefs.Save();
                Meta.Load();
                lastUploaded = Fingerprint();
                done(err == null, err);
            }
            finally { uploading = false; Deleting = false; }
        }

        static void SetOwner() { PlayerPrefs.SetString(OwnerKey, Account.Current.id); PlayerPrefs.Save(); }

        // ── 올리기 ──────────────────────────────────────
        static IEnumerator Upload(bool blocking)
        {
            uploading = true;
            try
            {
                string token = null;
                var t = GetToken(blocking, x => token = x);
                if (blocking) { while (t.MoveNext()) { } } else yield return t;
                if (token == null) yield break;

                string print = Fingerprint();
                var body = Encoding.UTF8.GetBytes(JsonUtility.ToJson(Pack()));
                using (var req = new UnityWebRequest(Url(token), "PUT"))
                {
                    req.uploadHandler = new UploadHandlerRaw(body);
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.SetRequestHeader("Content-Type", "application/json");
                    req.timeout = blocking ? 4 : 30;
                    var op = req.SendWebRequest();
                    if (blocking) { while (!op.isDone) System.Threading.Thread.Sleep(10); } else yield return op;
                    if (req.result == UnityWebRequest.Result.Success) lastUploaded = print;
                    else Debug.LogWarning("[DungeonDice] 클라우드 백업 실패: " + req.error + " " + req.downloadHandler.text);
                }
            }
            finally { uploading = false; }
        }

        // ── Firebase ID 토큰 (갱신 토큰으로 1시간짜리를 받는다) ──
        static IEnumerator GetToken(bool blocking, Action<string> done)
        {
            if (idToken != null && Time.realtimeSinceStartup < idTokenUntil) { done(idToken); yield break; }
            var form = new WWWForm();
            form.AddField("grant_type", "refresh_token");
            form.AddField("refresh_token", Account.Current.firebaseRefresh);
            using (var req = UnityWebRequest.Post("https://securetoken.googleapis.com/v1/token?key=" + Uri.EscapeDataString(AccountConfig.Current.firebaseApiKey), form))
            {
                req.timeout = blocking ? 4 : 30;
                var op = req.SendWebRequest();
                if (blocking) { while (!op.isDone) System.Threading.Thread.Sleep(10); } else yield return op;
                if (req.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogWarning("[DungeonDice] Firebase 토큰 갱신 실패: " + req.error);
                    done(null);
                    yield break;
                }
                var r = JsonUtility.FromJson<TokenResponse>(req.downloadHandler.text);
                idToken = r.id_token;
                idTokenUntil = Time.realtimeSinceStartup + (int.TryParse(r.expires_in, out var s) ? s : 3600) - 120f;
                Account.SaveRefreshToken(r.refresh_token);
                done(idToken);
            }
        }

        // ── 플레이 통계 (레벨 디자인용) ─────────────────────
        // 판이 끝날 때 한 줄 (runlog와 같은 내용: 승패 · 시간 · 턴 · 처치 · 손실 · 난이도 …)을 {db}/runlogs/{uid}에 추가한다.
        // 개인정보 없음 (이메일 · 이름 · 기기 정보 안 보냄). 설정에서 끌 수 있다. Google 로그인 + 클라우드 설정이 있을 때만.
        public static bool ShareStats
        {
            get => PlayerPrefs.GetInt("dd.shareStats", 1) == 1;
            set { PlayerPrefs.SetInt("dd.shareStats", value ? 1 : 0); PlayerPrefs.Save(); }
        }
        static CloudSave inst;
        void Awake() { inst = this; }

        public static void UploadRunLog(string json)
        {
            if (inst == null || !Ready || !ShareStats || string.IsNullOrEmpty(json)) return;
            inst.StartCoroutine(PostRunLog(json));
        }

        static IEnumerator PostRunLog(string json)
        {
            string token = null;
            yield return GetToken(false, x => token = x);
            if (token == null) yield break;
            string url = AccountConfig.Current.firebaseDatabaseUrl.TrimEnd('/') + "/runlogs/" + Account.Current.firebaseUid + ".json?auth=" + Uri.EscapeDataString(token);
            using (var req = new UnityWebRequest(url, "POST"))   // POST = 새 항목 추가 (자동 키)
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                req.timeout = 20;
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) Debug.LogWarning("[DungeonDice] 플레이 통계 전송 실패: " + req.error);
            }
        }

        static string Url(string token) =>
            AccountConfig.Current.firebaseDatabaseUrl.TrimEnd('/') + "/saves/" + Account.Current.firebaseUid + ".json?auth=" + Uri.EscapeDataString(token);

        // ── 묶기 / 풀기 ─────────────────────────────────
        static List<string> LocalFiles() =>
            Directory.Exists(Dir) ? new List<string>(Directory.GetFiles(Dir, Pattern)) : new List<string>();

        static long LocalNewest()
        {
            long t = 0;
            foreach (var f in LocalFiles()) t = Math.Max(t, File.GetLastWriteTimeUtc(f).Ticks);
            return t;
        }

        static IEnumerable<string> PrefKeys()
        {
            foreach (var d in Achievements.All)
            {
                yield return "ach." + d.Id;
                if (d.CounterKey != null) yield return d.CounterKey;
            }
        }

        static Bundle Pack()
        {
            var b = new Bundle { savedAt = DateTime.UtcNow.Ticks, files = new List<FileEntry>(), prefs = new List<PrefEntry>() };
            foreach (var f in LocalFiles())
                b.files.Add(new FileEntry { name = Path.GetFileName(f), data = Convert.ToBase64String(File.ReadAllBytes(f)) });
            foreach (var k in PrefKeys())
                if (PlayerPrefs.HasKey(k)) b.prefs.Add(new PrefEntry { key = k, value = PlayerPrefs.GetInt(k) });
            return b;
        }

        static bool Restore(Bundle b)
        {
            var keep = new HashSet<string>();
            foreach (var e in b.files)
            {
                // 이름 검증: 저장 폴더 밖이나 다른 파일을 건드리지 않게
                if (e == null || string.IsNullOrEmpty(e.name) || e.name != Path.GetFileName(e.name) ||
                    !e.name.StartsWith("dungeondice_") || !e.name.EndsWith(".json")) continue;
                try
                {
                    string path = Path.Combine(Dir, e.name);
                    File.WriteAllBytes(path, Convert.FromBase64String(e.data ?? ""));
                    File.SetLastWriteTimeUtc(path, new DateTime(b.savedAt, DateTimeKind.Utc));   // 받은 시각이 아니라 실제 저장 시각으로 비교
                    keep.Add(e.name);
                }
                catch (Exception ex) { Debug.LogWarning("[DungeonDice] 백업 파일 복원 실패 " + e.name + ": " + ex.Message); return false; }
            }
            if (keep.Count == 0) return false;
            foreach (var f in LocalFiles())   // 클라우드에 없는 로컬 슬롯은 지워서 똑같이 맞춘다
                if (!keep.Contains(Path.GetFileName(f))) { try { File.Delete(f); } catch { } }
            if (b.prefs != null)
                foreach (var p in b.prefs)
                    if (p != null && !string.IsNullOrEmpty(p.key)) PlayerPrefs.SetInt(p.key, Math.Max(p.value, PlayerPrefs.GetInt(p.key, 0)));
            PlayerPrefs.Save();
            SaveSystem.MigrateSharedCamp();   // 슬롯마다 캠프를 두기 전의 백업
            Meta.Load();
            return true;
        }

        /// <summary>올릴 내용이 바뀌었는지 비교하는 값 (파일 이름 · 크기 · 수정 시각 + 업적 수).</summary>
        static string Fingerprint()
        {
            var sb = new StringBuilder();
            var files = LocalFiles();
            files.Sort(StringComparer.Ordinal);
            foreach (var f in files)
            {
                var fi = new FileInfo(f);
                sb.Append(fi.Name).Append(':').Append(fi.Length).Append(':').Append(fi.LastWriteTimeUtc.Ticks).Append('|');
            }
            foreach (var k in PrefKeys()) sb.Append(PlayerPrefs.GetInt(k, 0)).Append(',');
            return sb.ToString();
        }
    }
}
