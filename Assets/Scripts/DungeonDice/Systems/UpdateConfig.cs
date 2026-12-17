using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 업데이트 설정. Assets/Resources/DungeonDice/UpdateConfig.asset (없으면 에디터가 만든다).
    /// manifestUrl에 올려 둔 manifest.json을 게임 시작 때 읽어 새 버전을 알린다.
    /// manifest.json과 업데이트 zip은 메뉴 DungeonDice > Release > Build Windows + Update Package 가 만든다.
    /// 아무 정적 호스팅(GitHub Releases, S3, 사내 웹서버 등)에 두 파일을 올리면 된다.
    /// 파일 이름 = 클래스 이름이어야 한다: 다르면 Unity가 에셋의 스크립트를 찾지 못해 값을 읽지 못한다.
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
}
