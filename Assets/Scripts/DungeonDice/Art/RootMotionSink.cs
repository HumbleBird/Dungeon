using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// OnAnimatorMove를 구현해 루트 모션을 소비(무시)한다.
    /// 이동은 게임 로직이 직접 처리하므로 애니메이션은 제자리에서 재생된다.
    /// </summary>
    public class RootMotionSink : MonoBehaviour
    {
        void OnAnimatorMove() { }
    }
}
