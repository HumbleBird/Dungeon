using System;
using System.Collections;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace DungeonDice
{
    /// <summary>
    /// 계정 설정. Assets/Resources/DungeonDice/AccountConfig.asset (없으면 에디터가 빈 값으로 만든다).
    /// Google 로그인을 쓰려면 Google Cloud Console → API 및 서비스 → 사용자 인증 정보 →
    /// "OAuth 클라이언트 ID" (애플리케이션 유형: 데스크톱 앱)을 만들어 ID와 보안 비밀을 넣는다.
    /// (데스크톱 앱 클라이언트의 보안 비밀은 Google 정책상 기밀로 취급되지 않으므로 빌드에 들어가도 된다)
    /// Firebase 웹 API 키를 넣으면 로그인한 Google 계정으로 Firebase 사용자(서버 쪽 개인 계정)도 만든다.
    /// </summary>
    [CreateAssetMenu(menuName = "DungeonDice/Account Config", fileName = "AccountConfig")]
    public class AccountConfig : ScriptableObject
    {
        [Tooltip("Google OAuth 클라이언트 ID (데스크톱 앱) — 예: 1234-abc.apps.googleusercontent.com")]
        public string googleClientId = "";
        [Tooltip("Google OAuth 클라이언트 보안 비밀 (데스크톱 앱)")]
        public string googleClientSecret = "";
        [Tooltip("(선택) Firebase 프로젝트의 웹 API 키. 넣으면 Firebase Authentication에 Google 계정으로 가입/로그인한다")]
        public string firebaseApiKey = "";
        [Tooltip("게스트로 시작하기 허용")]
        public bool allowGuest = true;

        public bool GoogleReady => !string.IsNullOrWhiteSpace(googleClientId) && !string.IsNullOrWhiteSpace(googleClientSecret);

        static AccountConfig loaded;
        static bool tried;
        public static AccountConfig Current
        {
            get
            {
                if (!tried) { tried = true; loaded = Resources.Load<AccountConfig>("DungeonDice/AccountConfig"); }
                if (loaded == null) loaded = CreateInstance<AccountConfig>();
                return loaded;
            }
        }
    }

    /// <summary>개인 계정 정보 (이 PC에 저장).</summary>
    [Serializable]
    public class AccountProfile
    {
        public string provider;      // "google" / "guest"
        public string id;            // Google 계정 고유 번호(sub) 또는 게스트 무작위 Id
        public string firebaseUid;   // Firebase를 쓰면 서버 쪽 사용자 Id
        public string nickname;      // 게임 안에서 쓰는 이름
        public string email;
        public string googleName;
        public string pictureUrl;
        public string createdAt;
        public string lastLoginAt;

        public bool IsGuest => provider != "google";
        public string ProviderName => IsGuest ? "게스트" : "Google";
    }

    /// <summary>
    /// 계정: 게임을 처음 시작할 때 Google 로그인 또는 게스트로 개인 계정을 만든다.
    /// 프로필은 Application.persistentDataPath/account.json 에 저장되고, 다음 실행부터는 바로 그 계정으로 들어간다.
    ///
    /// Google 로그인 (PC): 데스크톱 앱용 OAuth 2.0 "루프백 + PKCE" 방식.
    /// 1) 127.0.0.1의 빈 포트에서 잠깐 기다림 → 2) 기본 브라우저로 Google 로그인 페이지를 연다 →
    /// 3) 로그인하면 브라우저가 127.0.0.1로 돌아오며 인가 코드를 넘겨준다 → 4) 코드를 토큰으로 바꾸고
    /// ID 토큰에서 이름/이메일을 읽는다 → 5) (선택) Firebase signInWithIdp로 서버 계정 생성/로그인.
    /// 토큰 자체(액세스/리프레시)는 저장하지 않는다 (프로필만).
    /// </summary>
    public static class Account
    {
        static string FilePath => Path.Combine(Application.persistentDataPath, "account.json");

        static AccountProfile current;
        static bool loaded;

        public static AccountProfile Current { get { Load(); return current; } }
        public static bool HasAccount => Current != null;
        public static string DisplayName => Current != null ? (string.IsNullOrEmpty(Current.nickname) ? Current.googleName ?? "모험가" : Current.nickname) : "";

        /// <summary>진행 중인 로그인 상태 문구 (UI 표시).</summary>
        public static string Status { get; private set; }
        public static bool Busy { get; private set; }
        static bool cancel;

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            try
            {
                if (File.Exists(FilePath)) current = JsonUtility.FromJson<AccountProfile>(File.ReadAllText(FilePath));
                if (current != null && string.IsNullOrEmpty(current.id)) current = null;
            }
            catch (Exception e) { Debug.LogWarning("[DungeonDice] 계정 파일을 읽지 못했습니다: " + e.Message); current = null; }
        }

        static void Save()
        {
            try
            {
                if (current == null) { if (File.Exists(FilePath)) File.Delete(FilePath); return; }
                File.WriteAllText(FilePath, JsonUtility.ToJson(current, true));
            }
            catch (Exception e) { Debug.LogWarning("[DungeonDice] 계정 파일을 저장하지 못했습니다: " + e.Message); }
        }

        public static void CreateGuest(string nickname)
        {
            string now = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            current = new AccountProfile
            {
                provider = "guest", id = "guest-" + Guid.NewGuid().ToString("N").Substring(0, 12),
                nickname = CleanName(nickname), createdAt = now, lastLoginAt = now
            };
            Save();
        }

        public static void SetNickname(string nickname)
        {
            if (current == null) return;
            current.nickname = CleanName(nickname);
            Save();
        }

        public static void Logout()
        {
            current = null;
            Save();
        }

        public static void Cancel() { if (Busy) cancel = true; }

        static string CleanName(string s)
        {
            s = (s ?? "").Trim();
            if (s.Length > 16) s = s.Substring(0, 16);
            return s.Length == 0 ? "모험가" : s;
        }

        // ── Google 로그인 (루프백 + PKCE) ─────────────────
        /// <summary>코루틴으로 실행. done(성공 여부, 오류 문구).</summary>
        public static IEnumerator GoogleSignIn(Action<bool, string> done)
        {
            var cfg = AccountConfig.Current;
            if (!cfg.GoogleReady) { done?.Invoke(false, "AccountConfig에 Google 클라이언트 ID/보안 비밀이 없습니다."); yield break; }
            if (Busy) yield break;
            Busy = true;
            cancel = false;
            Status = "브라우저에서 Google 계정으로 로그인하세요…";

            string verifier = RandomUrlSafe(64);
            string challenge = Base64Url(Sha256(Encoding.ASCII.GetBytes(verifier)));
            string state = RandomUrlSafe(24);

            TcpListener listener = null;
            int port;
            try
            {
                listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                port = ((IPEndPoint)listener.LocalEndpoint).Port;
            }
            catch (Exception e)
            {
                Busy = false; Status = null;
                done?.Invoke(false, "로그인 대기 포트를 열지 못했습니다: " + e.Message);
                yield break;
            }
            string redirect = $"http://127.0.0.1:{port}/";
            string url = "https://accounts.google.com/o/oauth2/v2/auth" +
                         "?client_id=" + Uri.EscapeDataString(cfg.googleClientId) +
                         "&redirect_uri=" + Uri.EscapeDataString(redirect) +
                         "&response_type=code&scope=" + Uri.EscapeDataString("openid email profile") +
                         "&code_challenge=" + challenge + "&code_challenge_method=S256" +
                         "&state=" + state + "&prompt=select_account";
            Application.OpenURL(url);

            // 브라우저가 돌아올 때까지 (최대 3분, 취소 가능)
            var wait = Task.Run(() => WaitForRedirect(listener));
            float deadline = Time.realtimeSinceStartup + 180f;
            while (!wait.IsCompleted && !cancel && Time.realtimeSinceStartup < deadline) yield return null;
            try { listener.Stop(); } catch { }
            if (!wait.IsCompleted || wait.IsFaulted)
            {
                Busy = false; Status = null;
                done?.Invoke(false, cancel ? "로그인을 취소했습니다." : wait.IsFaulted ? "브라우저 응답을 받지 못했습니다." : "시간이 지나 로그인을 취소했습니다.");
                yield break;
            }
            var query = wait.Result;
            string code = QueryValue(query, "code"), gotState = QueryValue(query, "state"), err = QueryValue(query, "error");
            if (!string.IsNullOrEmpty(err) || string.IsNullOrEmpty(code) || gotState != state)
            {
                Busy = false; Status = null;
                done?.Invoke(false, !string.IsNullOrEmpty(err) ? "Google 로그인 거부: " + err : "잘못된 로그인 응답입니다.");
                yield break;
            }

            // 인가 코드 → 토큰
            Status = "계정 정보를 받는 중…";
            var form = new WWWForm();
            form.AddField("code", code);
            form.AddField("client_id", cfg.googleClientId);
            form.AddField("client_secret", cfg.googleClientSecret);
            form.AddField("redirect_uri", redirect);
            form.AddField("code_verifier", verifier);
            form.AddField("grant_type", "authorization_code");
            string idToken;
            using (var req = UnityWebRequest.Post("https://oauth2.googleapis.com/token", form))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                {
                    Busy = false; Status = null;
                    done?.Invoke(false, "토큰 교환 실패: " + req.error);
                    yield break;
                }
                idToken = JsonUtility.FromJson<TokenResponse>(req.downloadHandler.text)?.id_token;
            }
            var claims = DecodeIdToken(idToken);
            if (claims == null || string.IsNullOrEmpty(claims.sub))
            {
                Busy = false; Status = null;
                done?.Invoke(false, "ID 토큰을 읽지 못했습니다.");
                yield break;
            }

            // (선택) Firebase: Google ID 토큰으로 서버 계정 가입/로그인
            string fbUid = null;
            if (!string.IsNullOrWhiteSpace(cfg.firebaseApiKey))
            {
                Status = "서버 계정에 연결하는 중…";
                string body = "{\"postBody\":\"id_token=" + idToken + "&providerId=google.com\",\"requestUri\":\"http://localhost\",\"returnIdpCredential\":true,\"returnSecureToken\":true}";
                using (var req = new UnityWebRequest("https://identitytoolkit.googleapis.com/v1/accounts:signInWithIdp?key=" + Uri.EscapeDataString(cfg.firebaseApiKey), "POST"))
                {
                    req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.SetRequestHeader("Content-Type", "application/json");
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success) fbUid = JsonUtility.FromJson<FirebaseResponse>(req.downloadHandler.text)?.localId;
                    else Debug.LogWarning("[DungeonDice] Firebase 연결 실패 (Google 계정만으로 계속): " + req.error);
                }
            }

            string now = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            bool same = current != null && current.provider == "google" && current.id == claims.sub;
            if (!same) current = new AccountProfile { provider = "google", id = claims.sub, createdAt = now, nickname = CleanName(claims.name) };
            current.email = claims.email;
            current.googleName = claims.name;
            current.pictureUrl = claims.picture;
            current.lastLoginAt = now;
            if (fbUid != null) current.firebaseUid = fbUid;
            Save();
            Busy = false; Status = null;
            done?.Invoke(true, null);
        }

        /// <summary>브라우저의 리디렉션 요청 하나를 받아 쿼리 문자열을 돌려주고, 완료 페이지를 보여 준다.</summary>
        static string WaitForRedirect(TcpListener listener)
        {
            // 브라우저가 미리 연결만 하고 아무것도 보내지 않는 경우(사전 연결)나 favicon 요청은 건너뛴다
            for (int tries = 0; tries < 12; tries++)
            {
                using (var client = listener.AcceptTcpClient())
                using (var stream = client.GetStream())
                {
                    stream.ReadTimeout = 5000;
                    var buf = new byte[8192];
                    int n;
                    try { n = stream.Read(buf, 0, buf.Length); } catch { continue; }
                    if (n <= 0) continue;
                    string req = Encoding.ASCII.GetString(buf, 0, n);
                    string line = req.Split('\n')[0];             // GET /?code=...&state=... HTTP/1.1
                    var tokens = line.Split(' ');
                    string path = tokens.Length > 1 ? tokens[1] : "";
                    int q = path.IndexOf('?');
                    string query = q >= 0 ? path.Substring(q + 1) : "";
                    bool done = query.Contains("code=") || query.Contains("error=");
                    string html = done
                        ? "<html><head><meta charset='utf-8'><title>로그인 완료</title></head>" +
                          "<body style='font-family:sans-serif;background:#111;color:#eee;text-align:center;padding-top:80px'>" +
                          "<h2>로그인이 끝났습니다</h2><p>이 창을 닫고 게임으로 돌아가세요.</p></body></html>"
                        : "";
                    var body = Encoding.UTF8.GetBytes(html);
                    var head = Encoding.ASCII.GetBytes((done ? "HTTP/1.1 200 OK" : "HTTP/1.1 404 Not Found") +
                        $"\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
                    stream.Write(head, 0, head.Length);
                    stream.Write(body, 0, body.Length);
                    stream.Flush();
                    if (done) return query;
                }
            }
            throw new Exception("redirect not received");
        }

        static string QueryValue(string query, string key)
        {
            foreach (var part in query.Split('&'))
            {
                int eq = part.IndexOf('=');
                if (eq > 0 && part.Substring(0, eq) == key) return Uri.UnescapeDataString(part.Substring(eq + 1).Replace('+', ' '));
            }
            return null;
        }

        [Serializable] class TokenResponse { public string id_token; public string access_token; }
        [Serializable] class FirebaseResponse { public string localId; }
        [Serializable] class IdClaims { public string sub; public string email; public string name; public string picture; }

        /// <summary>ID 토큰(JWT)의 본문을 읽는다. Google 토큰 엔드포인트에서 HTTPS로 직접 받은 토큰이므로 서명 검증은 생략한다.</summary>
        static IdClaims DecodeIdToken(string jwt)
        {
            if (string.IsNullOrEmpty(jwt)) return null;
            var parts = jwt.Split('.');
            if (parts.Length < 2) return null;
            try
            {
                string p = parts[1].Replace('-', '+').Replace('_', '/');
                p = p.PadRight(p.Length + (4 - p.Length % 4) % 4, '=');
                return JsonUtility.FromJson<IdClaims>(Encoding.UTF8.GetString(Convert.FromBase64String(p)));
            }
            catch { return null; }
        }

        static byte[] Sha256(byte[] data) { using (var s = SHA256.Create()) return s.ComputeHash(data); }

        static string Base64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        static string RandomUrlSafe(int bytes)
        {
            var b = new byte[bytes];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(b);
            return Base64Url(b);
        }
    }
}
