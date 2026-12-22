using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

namespace DungeonDice
{
    /// <summary>
    /// 진행 상황 클라우드 백업 (Google 계정 + Firebase Realtime Database, REST만 사용).
    /// 백업 대상: 세이브 슬롯 · 캠프(dungeondice_*.json) · 업적(PlayerPrefs). 계정 파일(토큰)과 설정은 올리지 않는다.
    /// 위치: {firebaseDatabaseUrl}/saves/{Firebase uid}.json — 보안 규칙으로 본인 uid만 읽고 쓰게 한다.
    /// - 로그인 직후와 타이틀에 올 때: 한쪽만 바뀌었으면 그쪽으로 맞추고, 양쪽이 다르면 어느 쪽을 쓸지 묻는다 (Pending).
    ///   어느 쪽을 고르든 버려지는 쪽은 backup 폴더에 남긴다.
    /// - 게임 중: 30초마다 저장 파일이 바뀌었으면 올린다. 그 사이 다른 기기가 올렸으면 덮어쓰지 않고 멈춘다.
    /// - 앱이 내려가거나(모바일) 종료될 때도 올린다. 실패하면 다음에 타이틀에서 다시 맞춘다.
    /// </summary>
    public class CloudSave : MonoBehaviour
    {
        [Serializable] class FileEntry { public string name; public string data; }
        [Serializable] class PrefEntry { public string key; public int value; }
        [Serializable] class Bundle { public string stamp; public long savedAt; public List<FileEntry> files; public List<PrefEntry> prefs; }
        [Serializable] class TokenResponse { public string id_token; public string refresh_token; public string expires_in; }

        const string Pattern = "dungeondice_*.json";
        static string Dir => Application.persistentDataPath;

        static string idToken;
        static float idTokenUntil;
        static bool uploading, syncing;
        static bool verified;   // 이번 실행에서 클라우드와 맞는 것을 확인했다
        static bool blocked;    // 다른 기기가 올린 진행이 있어 자동 백업을 멈췄다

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

        // 마지막으로 맞춘 클라우드 백업의 표식과 그때 이 기기의 지문. 다음 실행에서도 어느 쪽이 바뀌었는지 알 수 있게 남긴다.
        // 표식은 올릴 때마다 새로 만든다. TryKey = 올렸지만 응답을 못 받은 표식 (서버에는 들어갔을 수 있다)
        const string StampKey = "dd.cloudStamp", PrintKey = "dd.cloudPrint", TryKey = "dd.cloudTry";

        const string NoCloud = "null";   // 클라우드에 아직 아무것도 없음 (Firebase가 없는 값에 돌려주는 글자)

        static bool IsOurs(string stamp) => !string.IsNullOrEmpty(stamp) && (stamp == PlayerPrefs.GetString(StampKey, "") || stamp == PlayerPrefs.GetString(TryKey, ""));
        static bool Dirty => Fingerprint() != PlayerPrefs.GetString(PrintKey, "");

        static void MarkSynced(string stamp, string print)
        {
            PlayerPrefs.SetString(StampKey, stamp ?? "");
            PlayerPrefs.SetString(PrintKey, print);
            PlayerPrefs.DeleteKey(TryKey);
            PlayerPrefs.Save();
            verified = true;
            blocked = false;
        }

        // ── 양쪽 진행이 다를 때 묻기 ─────────────────────
        public enum Choice { None, Cloud, Local, Later }
        public class Conflict { public string Cloud, Local; internal Choice Answer; }
        /// <summary>어느 진행을 쓸지 기다리는 중 (타이틀이 물어본다). 없으면 null.</summary>
        public static Conflict Pending { get; private set; }
        public static void Resolve(Choice c) { if (Pending != null) Pending.Answer = c; }

        /// <summary>저장을 바꿔도 되는 때: 타이틀에 있고 다른 씬으로 넘어가는 중이 아님.</summary>
        static bool AtTitle => !SceneLoader.IsLoading && SceneManager.GetActiveScene().name == SceneLoader.TitleScene;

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
            var wait = new WaitForSecondsRealtime(30f);
            while (true)
            {
                yield return wait;
                if (Ready && Owned && !uploading && !syncing && !blocked && Dirty) yield return Upload(false);
            }
        }

        void OnApplicationPause(bool paused) { if (paused) Flush(); }
        void OnApplicationQuit() => Flush();

        /// <summary>바뀐 것이 있으면 기다려서라도 지금 올린다 (종료 · 백그라운드 직전).</summary>
        void Flush()
        {
            // 클라우드와 맞는 것을 확인했고 앞선 업로드의 응답도 받은 때만 (아니면 다음에 타이틀에서 맞춘다)
            if (!Ready || !Owned || uploading || syncing || blocked || !verified || PlayerPrefs.HasKey(TryKey) || !Dirty) return;
            var it = Upload(true);
            while (it.MoveNext()) { }
        }

        // ── 맞추기 (로그인 직후 · 타이틀) ─────────────────
        public static IEnumerator SyncAfterLogin()
        {
            idToken = null;   // 다른 계정으로 바꿔 로그인했을 수 있다
            verified = blocked = false;
            if (inst != null) yield return inst.StartCoroutine(Sync());
        }

        /// <summary>타이틀에 올 때마다: 이미 맞춰 둔 계정이면 다른 기기의 진행이 있는지 확인한다.</summary>
        public static void SyncAtTitle() { if (inst != null && Ready && Owned && !syncing) inst.StartCoroutine(Sync()); }

        static IEnumerator Sync()
        {
            while (syncing || uploading || SceneLoader.IsLoading) yield return null;
            syncing = true;
            try
            {
                LastMessage = null;
                if (!Ready || !AtTitle) yield break;
                const string offline = "클라우드에 연결하지 못했습니다. 다시 로그인하면 백업이 켜집니다.";
                string who = Account.Current.id, token = null;
                yield return GetToken(false, t => token = t);
                if (token == null) { LastMessage = offline; yield break; }

                Bundle cloud = null;
                bool ok = false;
                using (var req = UnityWebRequest.Get(Url(token)))
                {
                    req.timeout = 30;
                    yield return req.SendWebRequest();
                    ok = req.result == UnityWebRequest.Result.Success;
                    if (ok && req.downloadHandler.text.Trim() != "null")
                    {
                        try { cloud = JsonUtility.FromJson<Bundle>(req.downloadHandler.text); }
                        catch (Exception e) { ok = false; Debug.LogWarning("[DungeonDice] 클라우드 백업을 읽지 못했습니다: " + e.Message); }
                    }
                    if (req.result != UnityWebRequest.Result.Success) Debug.LogWarning("[DungeonDice] 클라우드 백업 확인 실패: " + req.error + " " + req.downloadHandler.text);
                }
                if (Account.Current?.id != who) yield break;
                if (!ok) { LastMessage = offline; yield break; }

                bool hasCloud = cloud != null && cloud.files != null && cloud.files.Count > 0, hasLocal = LocalNewest() != 0;
                Choice use;
                if (!hasCloud) use = Choice.Local;
                else if (!hasLocal) use = Choice.Cloud;
                else if (Owned && IsOurs(cloud.stamp)) use = Choice.Local;   // 클라우드는 그대로: 이 기기가 최신
                else if (Owned && !Dirty) use = Choice.Cloud;                // 이 기기는 그대로: 다른 기기가 최신
                else
                {
                    var ask = Pending = new Conflict { Cloud = Describe(cloud), Local = DescribeLocal() };
                    while (ask.Answer == Choice.None && AtTitle && Account.Current?.id == who) yield return null;
                    Pending = null;
                    use = ask.Answer;
                    if (Account.Current?.id != who) yield break;
                }
                if (!AtTitle && use == Choice.Cloud) use = Choice.None;   // 그 사이 게임을 시작했다: 하고 있는 저장을 바꾸지 않는다

                if (use == Choice.Cloud)
                {
                    if (!Restore(cloud)) { blocked = true; LastMessage = "클라우드 백업을 복원하지 못했습니다."; yield break; }
                    SetOwner();
                    MarkSynced(cloud.stamp, Fingerprint());
                    LastMessage = "클라우드에서 진행 상황을 불러왔습니다.";
                    if (string.IsNullOrEmpty(cloud.stamp)) yield return Upload(false, true);   // 표식이 없는 예전 백업: 표식을 붙여 둔다
                }
                else if (use == Choice.Local)
                {
                    bool ours = hasCloud && Owned && IsOurs(cloud.stamp);
                    if (hasCloud && !ours && !BackupCloud(cloud)) { blocked = true; LastMessage = "클라우드 진행을 백업하지 못해 그대로 두었습니다."; yield break; }
                    SetOwner();
                    if (ours && !Dirty) MarkSynced(cloud.stamp, Fingerprint());
                    else if (hasLocal) yield return Upload(false, true);
                    else MarkSynced(string.IsNullOrEmpty(cloud?.stamp) ? NoCloud : cloud.stamp, Fingerprint());   // 양쪽 다 비어 있음
                }
                else
                {
                    blocked = true;
                    LastMessage = "클라우드 백업을 멈췄습니다. 다시 로그인하면 고를 수 있습니다.";
                }
            }
            finally { syncing = false; Pending = null; }
        }

        static string Describe(Bundle b)
        {
            var names = new List<string>();
            foreach (var f in b.files) if (f != null && SafeName(f.name)) names.Add(f.name);
            return Describe(names, b.savedAt);
        }

        static string DescribeLocal() => Describe(LocalFiles().ConvertAll(Path.GetFileName), LocalNewest());

        static string Describe(List<string> names, long utcTicks)
        {
            int n = 0;
            for (int i = SaveSystem.FirstSlot; i <= SaveSystem.LastSlot; i++) if (names.Exists(x => x.EndsWith($"_{i}.json"))) n++;
            string at = utcTicks > 0 && utcTicks < DateTime.MaxValue.Ticks ? new DateTime(utcTicks, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm") : "-";
            return $"슬롯 {n}개 · 마지막 저장 {at}";
        }

        static bool BackupCloud(Bundle b)
        {
            try
            {
                string dir = SaveBackup.NewFolder("cloud");
                foreach (var f in b.files) if (f != null && SafeName(f.name)) File.WriteAllBytes(Path.Combine(dir, f.name), Convert.FromBase64String(f.data ?? ""));
                return true;
            }
            catch (Exception e) { Debug.LogWarning("[DungeonDice] 클라우드 진행을 백업하지 못했습니다: " + e.Message); return false; }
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
            while (uploading || syncing) yield return null;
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
                    foreach (var f in LocalFiles()) SafeFile.Delete(f);
                    SaveBackup.DeleteAll();
                    File.Delete(Path.Combine(Dir, "runlog.jsonl"));
                }
                catch (Exception e) { err = "계정은 지웠지만 이 기기의 일부 저장 파일을 지우지 못했습니다: " + e.Message; }
                foreach (var k in PrefKeys()) PlayerPrefs.DeleteKey(k);
                foreach (var k in new[] { OwnerKey, StampKey, PrintKey, TryKey }) PlayerPrefs.DeleteKey(k);
                PlayerPrefs.Save();
                Meta.Load();
                done(err == null, err);
            }
            finally { uploading = false; Deleting = false; }
        }

        /// <summary>이름이 저장 파일 이름인가 (저장 폴더 밖이나 다른 파일을 건드리지 않게).</summary>
        static bool SafeName(string n) => !string.IsNullOrEmpty(n) && n == Path.GetFileName(n) && n.StartsWith("dungeondice_") && n.EndsWith(".json");

        static void SetOwner() { PlayerPrefs.SetString(OwnerKey, Account.Current.id); PlayerPrefs.Save(); }

        // ── 올리기 ──────────────────────────────────────
        /// <summary>force = 클라우드의 것을 덮기로 정했다 (확인하지 않고 올린다).</summary>
        static IEnumerator Upload(bool blocking, bool force = false)
        {
            uploading = true;
            try
            {
                string token = null;
                var t = GetToken(blocking, x => token = x);
                if (blocking) { while (t.MoveNext()) { } } else yield return t;
                if (token == null) yield break;
                string who = Account.Current?.id;

                if (!blocking && !force)
                {
                    // 그 사이 다른 기기가 올렸는지 확인 (stamp만 받는다)
                    using (var req = UnityWebRequest.Get(Url(token, "/stamp")))
                    {
                        req.timeout = 30;
                        yield return req.SendWebRequest();
                        if (req.result != UnityWebRequest.Result.Success) { Debug.LogWarning("[DungeonDice] 클라우드 백업 확인 실패: " + req.error); yield break; }
                        string remote = req.downloadHandler.text.Trim().Trim('"');
                        if (Account.Current?.id != who) yield break;
                        if (!IsOurs(remote))
                        {
                            blocked = true;
                            Debug.LogWarning("[DungeonDice] 다른 기기에서 올린 진행이 있어 자동 백업을 멈춥니다. 타이틀로 돌아가면 어느 쪽을 쓸지 묻습니다.");
                            yield break;
                        }
                        PlayerPrefs.SetString(StampKey, remote);
                    }
                }

                string print = Fingerprint();
                var pack = Pack();
                PlayerPrefs.SetString(TryKey, pack.stamp);
                PlayerPrefs.Save();
                var body = Encoding.UTF8.GetBytes(JsonUtility.ToJson(pack));
                using (var req = new UnityWebRequest(Url(token), "PUT"))
                {
                    req.uploadHandler = new UploadHandlerRaw(body);
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.SetRequestHeader("Content-Type", "application/json");
                    req.timeout = blocking ? 2 : 30;   // 멈춰 기다리는 시간은 토큰까지 합쳐 4초 안쪽 (안드로이드 "응답 없음" 방지)
                    var op = req.SendWebRequest();
                    if (blocking) { while (!op.isDone) System.Threading.Thread.Sleep(10); } else yield return op;
                    if (req.result == UnityWebRequest.Result.Success) { if (Account.Current?.id == who) MarkSynced(pack.stamp, print); }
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
                req.timeout = blocking ? 2 : 30;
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

        static string Url(string token, string child = "") =>
            AccountConfig.Current.firebaseDatabaseUrl.TrimEnd('/') + "/saves/" + Account.Current.firebaseUid + child + ".json?auth=" + Uri.EscapeDataString(token);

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
            var b = new Bundle { stamp = Guid.NewGuid().ToString("N"), savedAt = DateTime.UtcNow.Ticks, files = new List<FileEntry>(), prefs = new List<PrefEntry>() };
            foreach (var f in LocalFiles())
                b.files.Add(new FileEntry { name = Path.GetFileName(f), data = Convert.ToBase64String(File.ReadAllBytes(f)) });
            foreach (var k in PrefKeys())
                if (PlayerPrefs.HasKey(k)) b.prefs.Add(new PrefEntry { key = k, value = PlayerPrefs.GetInt(k) });
            return b;
        }

        /// <summary>클라우드 백업으로 이 기기의 저장을 바꾼다. 먼저 전부 풀어 보고 지금 저장을 백업한 뒤에 바꾸며, 도중에 실패하면 되돌린다.</summary>
        static bool Restore(Bundle b)
        {
            var data = new Dictionary<string, byte[]>();
            string old = null;
            try
            {
                foreach (var e in b.files)
                    if (e != null && SafeName(e.name)) data[e.name] = Convert.FromBase64String(e.data ?? "");
                if (data.Count == 0) return false;
                old = SaveBackup.NewFolder("local");
                foreach (var f in LocalFiles()) File.Copy(f, Path.Combine(old, Path.GetFileName(f)));
            }
            catch (Exception ex) { Debug.LogWarning("[DungeonDice] 클라우드 백업을 복원할 준비를 하지 못했습니다: " + ex.Message); return false; }

            try
            {
                foreach (var f in LocalFiles()) SafeFile.Delete(f);   // 클라우드에 없는 슬롯과 사본(.bak)도 지워서 똑같이 맞춘다
                foreach (var kv in data)
                {
                    string path = Path.Combine(Dir, kv.Key);
                    File.WriteAllBytes(path, kv.Value);
                    File.SetLastWriteTimeUtc(path, new DateTime(b.savedAt, DateTimeKind.Utc));   // 받은 시각이 아니라 실제 저장 시각으로 보이게
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[DungeonDice] 백업 복원 실패, 원래 저장으로 되돌립니다: " + ex.Message);
                try
                {
                    foreach (var f in LocalFiles()) SafeFile.Delete(f);
                    foreach (var f in Directory.GetFiles(old)) File.Copy(f, Path.Combine(Dir, Path.GetFileName(f)), true);
                }
                catch (Exception ex2) { Debug.LogError("[DungeonDice] 원래 저장으로 되돌리지 못했습니다. 백업 폴더: " + old + " — " + ex2.Message); }
                return false;
            }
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
