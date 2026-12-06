using UnityEngine;
using UnityEngine.InputSystem;

namespace DungeonDice
{
    /// <summary>
    /// 모바일(터치) 조작. 마우스와 같은 자리에 끼워 쓰도록 한 프레임에 한 번 터치 상태를 읽어 둔다.
    /// - 탭 = 왼쪽 클릭 (선택 · 이동 · 공격 · 메뉴)
    /// - 길게 누르기(0.45초) = 오른쪽 클릭 (취소)
    /// - 한 손가락 끌기 = 카메라 이동 · 두 손가락 = 이동 + 벌리기/오므리기 확대·축소
    /// 화면 버튼(굴림 · 취소 · 다음 유닛 · 회전 · 메뉴)은 GameUI가 Visible일 때 그린다.
    /// </summary>
    public static class TouchInput
    {
        const float TapMove = 18f;        // 이보다 많이 움직이면 탭이 아니라 끌기 (픽셀)
        const float LongPress = 0.45f;

        /// <summary>마지막 입력이 터치였는가 (마우스를 움직이면 다시 꺼짐).</summary>
        public static bool Active { get; private set; }
        /// <summary>화면 버튼 표시: 모바일 기기, 터치를 쓴 적 있음, 또는 설정에서 켬.</summary>
        public static bool ShowButtons => ForceButtons || Application.isMobilePlatform || usedTouch;
        public static bool ForceButtons
        {
            get => PlayerPrefs.GetInt("dd.touchUi", 0) == 1;
            set { PlayerPrefs.SetInt("dd.touchUi", value ? 1 : 0); PlayerPrefs.Save(); }
        }

        public static Vector2 Position { get; private set; }
        public static bool Down { get; private set; }               // 한 손가락이 닿아 있음
        public static bool TapThisFrame { get; private set; }       // 떼었고, 끌거나 길게 누르지 않음
        public static bool PressedThisFrame { get; private set; }   // 처음 닿음
        public static bool LongPressThisFrame { get; private set; }
        public static Vector2 PanDelta { get; private set; }        // 화면 픽셀 (손가락이 움직인 만큼)
        public static float PinchDelta { get; private set; }        // + 벌림(확대) / - 오므림
        public static bool Dragging { get; private set; }

        static int frame = -1;
        static bool usedTouch, multi, longFired;
        static Vector2 startPos, lastPos;
        static float startTime, lastPinch;
        static Vector2 lastMouse;

        /// <summary>이번 프레임 상태를 읽는다 (여러 곳에서 불러도 한 번만).</summary>
        public static void Tick()
        {
            if (frame == Time.frameCount) return;
            frame = Time.frameCount;
            TapThisFrame = PressedThisFrame = LongPressThisFrame = false;
            PanDelta = Vector2.zero;
            PinchDelta = 0f;

            var m = Mouse.current;
            if (m != null)
            {
                var mp = m.position.ReadValue();
                if ((mp - lastMouse).sqrMagnitude > 4f && !Down) Active = false;   // 마우스를 쓰면 마우스로
                lastMouse = mp;
            }

            var ts = Touchscreen.current;
            if (ts == null) { Down = false; return; }
            int count = 0;
            Vector2 a = default, b = default;
            foreach (var t in ts.touches)
            {
                if (!t.press.isPressed) continue;
                if (count == 0) a = t.position.ReadValue(); else if (count == 1) b = t.position.ReadValue();
                count++;
            }

            if (count >= 2)
            {
                // 두 손가락: 가운데 점 이동 = 카메라 이동, 거리 변화 = 확대/축소. 탭은 취소.
                var mid = (a + b) / 2f;
                float dist = (a - b).magnitude;
                if (multi) { PanDelta = mid - lastPos; PinchDelta = dist - lastPinch; }
                multi = true;
                Dragging = true;
                lastPos = mid;
                lastPinch = dist;
                Position = mid;
                Down = true;
                Active = usedTouch = true;
                return;
            }
            if (count == 1)
            {
                Active = usedTouch = true;
                if (!Down) { PressedThisFrame = true; startPos = a; startTime = Time.unscaledTime; Dragging = false; longFired = false; lastPos = a; }
                else if (multi) { multi = false; Dragging = true; longFired = true; lastPos = a; }   // 두 손가락 → 한 손가락: 계속 끌기 (탭 아님)
                if (!Dragging && (a - startPos).magnitude > TapMove) Dragging = true;
                if (Dragging) PanDelta = a - lastPos;
                if (!Dragging && !longFired && !multi && Time.unscaledTime - startTime >= LongPress) { LongPressThisFrame = true; longFired = true; }
                lastPos = a;
                Position = a;
                Down = true;
                return;
            }
            // 손을 뗌
            if (Down && !Dragging && !longFired && !multi) TapThisFrame = true;
            Down = false;
            multi = false;
            Dragging = false;
        }

        /// <summary>지금 가리키는 화면 좌표 (터치 중이면 손가락, 아니면 마우스). 없으면 null.</summary>
        public static Vector2? PointerPosition()
        {
            Tick();
            if (Active) return Position;
            var m = Mouse.current;
            return m != null ? m.position.ReadValue() : (Vector2?)null;
        }
    }
}
