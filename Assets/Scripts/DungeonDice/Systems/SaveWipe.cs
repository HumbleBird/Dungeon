using System.IO;
using UnityEngine;

namespace DungeonDice
{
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
            CleanUpdates();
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
        /// 이미 적용된(또는 받기만 한) 업데이트 zip 정리: 다음 실행에서 다시 받으면 된다.
        /// 설치 폴더가 바뀌어도 저장은 지우지 않는다. 처음부터 하려면 타이틀의 저장 슬롯에서 지운다.
        /// </summary>
        static void CleanUpdates()
        {
            string upd = Path.Combine(Application.persistentDataPath, "Updates");
            try { if (Directory.Exists(upd)) Directory.Delete(upd, true); }
            catch (System.Exception e) { Debug.LogWarning("[DungeonDice] 업데이트 파일을 정리하지 못했습니다: " + e.Message); }
        }

        /// <summary>이 게임의 저장을 모두 지운다: 세이브 슬롯 · 캠프 진행 · 계정 · 받은 업데이트 · PlayerPrefs(업적 · 설정 · 개발자 수치).</summary>
        public static void DeleteAll()
        {
            string dir = Application.persistentDataPath;
            try
            {
                if (Directory.Exists(dir))
                {
                    foreach (var f in Directory.GetFiles(dir, "dungeondice_*")) File.Delete(f);   // 사본(.bak 등)까지
                    SafeFile.Delete(Path.Combine(dir, "account.json"));
                    SaveBackup.DeleteAll();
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
