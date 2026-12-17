using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 빌드 정보. Assets/Resources/DungeonDice/BuildInfo.asset (릴리스 메뉴가 만든다).
    /// wipeToken이 바뀐 빌드를 처음 실행하면 기기의 모든 저장(세이브 슬롯 · 캠프 진행 · 계정 · 업적 · 설정)을 한 번 지운다.
    /// 파일 이름 = 클래스 이름이어야 한다: 다르면 Unity가 에셋의 스크립트를 찾지 못해 값을 읽지 못한다.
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
}
