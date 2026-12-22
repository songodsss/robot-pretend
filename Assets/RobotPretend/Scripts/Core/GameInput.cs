using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace RobotPretend
{
    /// <summary>
    /// 키보드/마우스 입력을 한곳에 모은 곳.
    /// Unity 설정이 "새 Input System"이든 "예전 Input Manager"든 둘 다 동작하게 만들었다.
    /// 조작 키를 바꾸고 싶으면 이 파일만 고치면 된다.
    /// </summary>
    public static class GameInput
    {
        // ---- 조작 키 (README의 조작법 표와 같다) ----
        // WASD 이동, Shift 달리기, Space 점프, F 줍기/내려놓기,
        // Q/E 작업 동작, V 말하기(음성채팅이 생기기 전 임시 버튼), Esc 마우스 풀기, Enter 튜토리얼 건너뛰기

        /// <summary>앞뒤좌우 이동 (x = 좌우, y = 앞뒤), 길이는 최대 1.</summary>
        public static Vector2 Move
        {
            get
            {
                float x = 0f, y = 0f;
                if (Held(Key2.D)) x += 1f;
                if (Held(Key2.A)) x -= 1f;
                if (Held(Key2.W)) y += 1f;
                if (Held(Key2.S)) y -= 1f;
                var v = new Vector2(x, y);
                return v.sqrMagnitude > 1f ? v.normalized : v;
            }
        }

        public static bool RunHeld => Held(Key2.LeftShift);
        /// <summary>대시 (로봇 능력)</summary>
        public static bool DashPressed => Pressed(Key2.LeftCtrl);
        public static bool JumpPressed => Pressed(Key2.Space);
        public static bool InteractPressed => Pressed(Key2.F);
        public static bool WorkQPressed => Pressed(Key2.Q);
        public static bool WorkEPressed => Pressed(Key2.E);
        public static bool TalkHeld => Held(Key2.V);
        public static bool EscapePressed => Pressed(Key2.Escape);
        public static bool HelpPressed => Pressed(Key2.H);
        public static bool RestartPressed => Pressed(Key2.R);
        /// <summary>결과 화면에서 숨은 기지로 돌아가기</summary>
        public static bool ReturnToBasePressed => Pressed(Key2.B);
        /// <summary>튜토리얼 건너뛰기 (테스트용)</summary>
        public static bool SkipPressed => Pressed(Key2.Enter);
        /// <summary>단서 수첩 열기/닫기</summary>
        public static bool JournalPressed => Pressed(Key2.J);
        /// <summary>목록 위/아래 (W/S 또는 화살표)</summary>
        public static bool MenuUpPressed => Pressed(Key2.W) || Pressed(Key2.Up);
        public static bool MenuDownPressed => Pressed(Key2.S) || Pressed(Key2.Down);
        /// <summary>배경음악 끄기/켜기</summary>
        public static bool MusicTogglePressed => Pressed(Key2.M);
        /// <summary>Steam 친구 초대창 열기</summary>
        public static bool InvitePressed => Pressed(Key2.I);
        /// <summary>로봇 말투 시험 대답 고르기</summary>
        public static bool Answer1Pressed => Pressed(Key2.D1);
        public static bool Answer2Pressed => Pressed(Key2.D2);
        public static bool Answer3Pressed => Pressed(Key2.D3);
        public static bool Answer4Pressed => Pressed(Key2.D4);
        /// <summary>소지품 칸 1~5 (0~4). 아무것도 안 눌렀으면 -1.</summary>
        public static int SlotPressed => Pressed(Key2.D1) ? 0 : Pressed(Key2.D2) ? 1 : Pressed(Key2.D3) ? 2 : Pressed(Key2.D4) ? 3 : Pressed(Key2.D5) ? 4 : -1;
        /// <summary>K: 톡, 톡, 톡 세 번 두드리기 (사람이었던 로봇만 대답한다)</summary>
        public static bool KnockPressed => Pressed(Key2.K);
        /// <summary>T: 시야 메모 붙이기 / 지우기 (나만 보임)</summary>
        public static bool MemoPressed => Pressed(Key2.T);
        /// <summary>G: 통신 방해 (주변 카메라와 녹음을 잠깐 끊는다)</summary>
        public static bool JamPressed => Pressed(Key2.G);
        /// <summary>X: 스캔 위장 (검문소, 전수 검사를 정상 유닛처럼 통과)</summary>
        public static bool DisguisePressed => Pressed(Key2.X);
        /// <summary>Y: 열쇠 목소리 녹음기 (재세뇌된 동료를 깨운다)</summary>
        public static bool KeyVoicePressed => Pressed(Key2.Y);
        /// <summary>공장 지도 켜고 끄기 (M 은 음악이라 Tab).</summary>
        public static bool MapPressed => Pressed(Key2.Tab);
        public static bool MapFloorUpPressed => Pressed(Key2.Up);
        public static bool MapFloorDownPressed => Pressed(Key2.Down);
        /// <summary>마우스 휠 (위 +, 아래 -).</summary>
        public static float Scroll
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                var m = Mouse.current;
                return m != null ? m.scroll.ReadValue().y / 120f : 0f;
#else
                return Input.mouseScrollDelta.y;
#endif
            }
        }

        /// <summary>이번 프레임 마우스 이동량.</summary>
        public static Vector2 LookDelta
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                var m = Mouse.current;
                return m != null ? m.delta.ReadValue() * 0.1f : Vector2.zero;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));
#else
                return Vector2.zero;
#endif
            }
        }

        public static bool LeftClickPressed
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                var m = Mouse.current;
                return m != null && m.leftButton.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetMouseButtonDown(0);
#else
                return false;
#endif
            }
        }

        // ---- 내부 구현 ----
        enum Key2 { W, A, S, D, LeftShift, Space, F, Q, E, V, Escape, H, R, Enter, M, I, LeftCtrl, B, J, Up, Down, D1, D2, D3, D4, D5, K, T, G, X, Y, Tab }

        static bool Held(Key2 k)
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            return kb != null && kb[ToNew(k)].isPressed;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKey(ToOld(k));
#else
            return false;
#endif
        }

        static bool Pressed(Key2 k)
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            return kb != null && kb[ToNew(k)].wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(ToOld(k));
#else
            return false;
#endif
        }

#if ENABLE_INPUT_SYSTEM
        static Key ToNew(Key2 k)
        {
            switch (k)
            {
                case Key2.W: return Key.W;
                case Key2.A: return Key.A;
                case Key2.S: return Key.S;
                case Key2.D: return Key.D;
                case Key2.LeftShift: return Key.LeftShift;
                case Key2.LeftCtrl: return Key.LeftCtrl;
                case Key2.Space: return Key.Space;
                case Key2.F: return Key.F;
                case Key2.Q: return Key.Q;
                case Key2.E: return Key.E;
                case Key2.V: return Key.V;
                case Key2.Escape: return Key.Escape;
                case Key2.H: return Key.H;
                case Key2.Enter: return Key.Enter;
                case Key2.M: return Key.M;
                case Key2.J: return Key.J;
                case Key2.Up: return Key.UpArrow;
                case Key2.Down: return Key.DownArrow;
                case Key2.B: return Key.B;
                case Key2.D1: return Key.Digit1;
                case Key2.D2: return Key.Digit2;
                case Key2.D3: return Key.Digit3;
                case Key2.D4: return Key.Digit4;
                case Key2.D5: return Key.Digit5;
                case Key2.K: return Key.K;
                case Key2.T: return Key.T;
                case Key2.G: return Key.G;
                case Key2.X: return Key.X;
                case Key2.Y: return Key.Y;
                case Key2.I: return Key.I;
                case Key2.Tab: return Key.Tab;
                default: return Key.R;
            }
        }
#endif

#if ENABLE_LEGACY_INPUT_MANAGER
        static KeyCode ToOld(Key2 k)
        {
            switch (k)
            {
                case Key2.W: return KeyCode.W;
                case Key2.A: return KeyCode.A;
                case Key2.S: return KeyCode.S;
                case Key2.D: return KeyCode.D;
                case Key2.LeftShift: return KeyCode.LeftShift;
                case Key2.LeftCtrl: return KeyCode.LeftControl;
                case Key2.Space: return KeyCode.Space;
                case Key2.F: return KeyCode.F;
                case Key2.Q: return KeyCode.Q;
                case Key2.E: return KeyCode.E;
                case Key2.V: return KeyCode.V;
                case Key2.Escape: return KeyCode.Escape;
                case Key2.H: return KeyCode.H;
                case Key2.Enter: return KeyCode.Return;
                case Key2.M: return KeyCode.M;
                case Key2.J: return KeyCode.J;
                case Key2.Up: return KeyCode.UpArrow;
                case Key2.Down: return KeyCode.DownArrow;
                case Key2.B: return KeyCode.B;
                case Key2.D1: return KeyCode.Alpha1;
                case Key2.D2: return KeyCode.Alpha2;
                case Key2.D3: return KeyCode.Alpha3;
                case Key2.D4: return KeyCode.Alpha4;
                case Key2.D5: return KeyCode.Alpha5;
                case Key2.K: return KeyCode.K;
                case Key2.T: return KeyCode.T;
                case Key2.G: return KeyCode.G;
                case Key2.X: return KeyCode.X;
                case Key2.Tab: return KeyCode.Tab;
                case Key2.Y: return KeyCode.Y;
                case Key2.I: return KeyCode.I;
                default: return KeyCode.R;
            }
        }
#endif
    }
}
