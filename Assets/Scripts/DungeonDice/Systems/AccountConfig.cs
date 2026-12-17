using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 계정 설정. Assets/Resources/DungeonDice/AccountConfig.asset (없으면 에디터가 빈 값으로 만든다).
    /// Google 로그인을 쓰려면 Google Cloud Console → API 및 서비스 → 사용자 인증 정보 →
    /// "OAuth 클라이언트 ID" (애플리케이션 유형: 데스크톱 앱)을 만들어 ID와 보안 비밀을 넣는다.
    /// (데스크톱 앱 클라이언트의 보안 비밀은 Google 정책상 기밀로 취급되지 않으므로 빌드에 들어가도 된다)
    /// Firebase 웹 API 키를 넣으면 로그인한 Google 계정으로 Firebase 사용자(서버 쪽 개인 계정)도 만든다.
    /// 파일 이름 = 클래스 이름이어야 한다: 다르면 Unity가 에셋의 스크립트를 찾지 못해 값을 읽지 못한다.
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
        [Tooltip("(선택) Firebase Realtime Database 주소 — 예: https://프로젝트-default-rtdb.firebaseio.com. 웹 API 키와 함께 넣으면 진행 상황을 Google 계정에 백업한다")]
        public string firebaseDatabaseUrl = "";
        [Tooltip("게스트로 시작하기 허용")]
        public bool allowGuest = true;

        public bool GoogleReady => !string.IsNullOrWhiteSpace(googleClientId) && !string.IsNullOrWhiteSpace(googleClientSecret);
        public bool CloudReady => GoogleReady && !string.IsNullOrWhiteSpace(firebaseApiKey) && !string.IsNullOrWhiteSpace(firebaseDatabaseUrl);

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
}
