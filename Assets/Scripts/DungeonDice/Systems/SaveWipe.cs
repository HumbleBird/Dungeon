using System.IO;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 빌드 정보. Assets/Resources/DungeonDice/BuildInfo.asset (릴리스 메뉴가 만든다).
    /// wipeToken이 바뀐 빌드를 처음 실행하면 기기의 모든 저장(세이브 슬롯 · 캠프 진행 · 계정 · 업적 · 설정)을 한 번 지운다.
    /// </summary>
    [CreateAssetMenu(menuName = "DungeonDice/Build Info", fileName = "BuildInfo")]
    public class BuildInfo : ScriptableObject
    {
        [Tooltip("비어 있지 않고 기기에 기록된 값과 다르면, 첫 실행 때 저장을 모두 지운다 (\"세이브 초기화\" 빌드가 새로 만든다)")]
        public string wipeToken = "";
        [Tooltip("초기화가 적용되는 플랫폼 (RuntimePlatform 이름, 예: Android). 다른 플랫폼 빌드는 지우지 않는다")]
        public string wipePlatform = "";
        [Tooltip("개발자 모드(F1)를 쓸 수 있는 PC (SystemInfo.deviceUniqueIdentifier). 에디터를 연 PC가 자동으로 들어간다")]
        public string[] devDevices = new string[0];
        [Tooltip("마지막으로 만든 빌드 (정보용)")]
        public string builtAt = "";
    }

    /// <summary>
    /// "세이브 초기화" 빌드: 이전 버전 위에 덮어 설치해도 깨끗한 상태로 시작하도록, 첫 실행 때 한 번 저장을 모두 지운다.
    /// 에디터에서는 동작하지 않는다 (작업 중인 저장은 그대로).
    /// </summary>
    public static class SaveWipe
    {
        const string Key = "dd.wipeToken";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Run()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            FreshInstallCheck();
#endif
#if !UNITY_EDITOR
            var info = Resources.Load<BuildInfo>("DungeonDice/BuildInfo");
            if (info == null || string.IsNullOrEmpty(info.wipeToken)) return;
            if (!string.IsNullOrEmpty(info.wipePlatform) && info.wipePlatform != Application.platform.ToString()) return;
            if (PlayerPrefs.GetString(Key, "") == info.wipeToken) return;
            DeleteAll();
            PlayerPrefs.SetString(Key, info.wipeToken);
            PlayerPrefs.Save();
            Debug.Log("[DungeonDice] 세이브 초기화 빌드: 저장을 모두 지웠습니다.");
#endif
        }

        /// <summary>
        /// 새로 설치했는지 / 업데이트했는지 구분 (Windows). 설치 폴더(_Data)에 표식 파일을 남겨 둔다.
        /// - 표식이 있으면: 같은 폴더에서 계속 실행 중이거나 인게임 업데이트(zip을 같은 폴더에 덮어 풂) → 저장 유지.
        /// - 표식이 없고 받은 업데이트 zip(Updates 폴더)도 없으면: 새로 설치한 것 → 이전 설치가 남긴 저장을 지우고 새로 시작.
        /// - 표식이 없지만 업데이트 zip이 있으면: 표식이 생기기 전 버전에서 인게임 업데이트로 온 것 → 저장 유지.
        /// 표식을 쓸 수 없는 폴더(예: Program Files)면 아무것도 지우지 않는다 (매번 지워지는 사고 방지).
        /// </summary>
        static void FreshInstallCheck()
        {
            string marker = Path.Combine(Application.dataPath, "install.id");
            string upd = Path.Combine(Application.persistentDataPath, "Updates");
            if (File.Exists(marker))
            {
                // 이미 적용된(또는 받기만 한) 업데이트 zip 정리: 다음 실행에서 다시 받으면 된다
                try { if (Directory.Exists(upd)) Directory.Delete(upd, true); } catch { }
                return;
            }
            bool fromUpdate = Directory.Exists(upd) && Directory.GetFiles(upd, "*.zip").Length > 0;
            try { File.WriteAllText(marker, System.DateTime.UtcNow.ToString("o")); }
            catch (System.Exception e) { Debug.LogWarning("[DungeonDice] 설치 표식을 쓸 수 없어 새 설치 확인을 건너뜁니다: " + e.Message); return; }
            if (fromUpdate)
            {
                // 적용이 끝난 업데이트 zip은 지운다 (남겨 두면 나중에 새로 설치해도 업데이트로 착각함)
                try { Directory.Delete(upd, true); } catch { }
                Debug.Log("[DungeonDice] 인게임 업데이트로 실행: 저장을 유지합니다.");
            }
            else
            {
                DeleteAll();
                Debug.Log("[DungeonDice] 새로 설치: 이전 저장을 지우고 새로 시작합니다.");
            }
        }

        /// <summary>이 게임의 저장을 모두 지운다: 세이브 슬롯 · 캠프 진행 · 계정 · 받은 업데이트 · PlayerPrefs(업적 · 설정 · 개발자 수치).</summary>
        public static void DeleteAll()
        {
            string dir = Application.persistentDataPath;
            try
            {
                if (Directory.Exists(dir))
                {
                    foreach (var f in Directory.GetFiles(dir, "dungeondice_*.json")) File.Delete(f);
                    var acc = Path.Combine(dir, "account.json");
                    if (File.Exists(acc)) File.Delete(acc);
                    var upd = Path.Combine(dir, "Updates");
                    if (Directory.Exists(upd)) Directory.Delete(upd, true);
                }
            }
            catch (System.Exception e) { Debug.LogWarning("[DungeonDice] 저장 삭제 중 오류: " + e.Message); }
            PlayerPrefs.DeleteAll();
            PlayerPrefs.Save();
        }
    }

    /// <summary>
    /// 개발자 모드는 개발자 PC에서만: 에디터, 또는 BuildInfo.devDevices에 기록된 PC(에디터를 연 적 있는 PC)에서 실행한 빌드.
    /// </summary>
    public static class DevAccess
    {
        static int cached = -1;
        public static bool Allowed
        {
            get
            {
                if (Application.isEditor) return true;
                if (cached < 0)
                {
                    cached = 0;
                    var info = Resources.Load<BuildInfo>("DungeonDice/BuildInfo");
                    string me = SystemInfo.deviceUniqueIdentifier;
                    if (info != null && info.devDevices != null && !string.IsNullOrEmpty(me) && me != SystemInfo.unsupportedIdentifier)
                        foreach (var d in info.devDevices) if (d == me) { cached = 1; break; }
                }
                return cached == 1;
            }
        }
    }
}
