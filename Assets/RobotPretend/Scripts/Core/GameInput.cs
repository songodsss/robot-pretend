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

        // ---- 바꿀 수 있는 조작 (설정 > 입력 배선 변경) ----
        public enum Act { Forward, Back, Left, Right, Run, Dash, Jump, Interact, WorkQ, WorkE, Talk, Knock, Memo, Jam, Disguise, KeyVoice, Map, Journal, Help, Music, Invite, Objective, Slot1, Slot2, Slot3, Slot4, Slot5 }

        public struct ActInfo { public Act act; public KeyCode def; public string robot; public string plain; public string label; }

        /// <summary>조작 목록: 기본 키, 로봇 이름, 쉬운 이름, 화면 안내에 쓰인 기본 글자.</summary>
        public static readonly ActInfo[] Acts =
        {
            A(Act.Forward, KeyCode.W, "전진 구동", "앞으로", "W"),
            A(Act.Back, KeyCode.S, "후진 구동", "뒤로", "S"),
            A(Act.Left, KeyCode.A, "좌측 이동", "왼쪽", "A"),
            A(Act.Right, KeyCode.D, "우측 이동", "오른쪽", "D"),
            A(Act.Run, KeyCode.LeftShift, "고속 구동", "달리기", "Shift"),
            A(Act.Dash, KeyCode.LeftControl, "순간 가속", "대시 · 달리며 누르면 저자세 활주(슬라이딩)", "Ctrl"),
            A(Act.Jump, KeyCode.Space, "도약 출력", "점프", "Space"),
            A(Act.Interact, KeyCode.F, "집게 조작", "줍기 · 내려놓기 · 상호작용", "F"),
            A(Act.WorkQ, KeyCode.Q, "체결 동작 1", "작업 Q", "Q"),
            A(Act.WorkE, KeyCode.E, "체결 동작 2", "작업 E", "E"),
            A(Act.Talk, KeyCode.V, "음성 송출", "말하기", "V"),
            A(Act.Knock, KeyCode.K, "외피 타격", "세 번 두드리기", "K"),
            A(Act.Memo, KeyCode.T, "시각 표식", "시야 메모", "T"),
            A(Act.Jam, KeyCode.G, "전파 교란", "통신 방해", "G"),
            A(Act.Disguise, KeyCode.X, "식별 위장", "스캔 위장", "X"),
            A(Act.KeyVoice, KeyCode.Y, "열쇠 음성 재생", "열쇠 목소리 녹음기", "Y"),
            A(Act.Map, KeyCode.Tab, "구역 도면", "지도", "Tab"),
            A(Act.Journal, KeyCode.J, "기록 열람", "단서 수첩", "J"),
            A(Act.Help, KeyCode.H, "조작 안내", "도움말", "H"),
            A(Act.Music, KeyCode.M, "배경 신호", "배경음악 끄기/켜기", "M"),
            A(Act.Invite, KeyCode.I, "동료 호출", "Steam 친구 초대", "I"),
            A(Act.Objective, KeyCode.O, "작업 지시서", "목표 목록 펴기 · 접기", "O"),
            A(Act.Slot1, KeyCode.Alpha1, "수납 칸 1", "소지품 1 · 대답 1", "1"),
            A(Act.Slot2, KeyCode.Alpha2, "수납 칸 2", "소지품 2 · 대답 2", "2"),
            A(Act.Slot3, KeyCode.Alpha3, "수납 칸 3", "소지품 3 · 대답 3", "3"),
            A(Act.Slot4, KeyCode.Alpha4, "수납 칸 4", "소지품 4 · 대답 4", "4"),
            A(Act.Slot5, KeyCode.Alpha5, "수납 칸 5", "소지품 5", "5"),
        };
        static ActInfo A(Act a, KeyCode k, string robot, string plain, string label) => new ActInfo { act = a, def = k, robot = robot, plain = plain, label = label };

        static KeyCode[] s_Bind;
        /// <summary>키를 바꾸는 중이면 게임 입력을 모두 막는다.</summary>
        public static bool Suspended;

        static KeyCode[] Binds
        {
            get
            {
                if (s_Bind == null)
                {
                    s_Bind = new KeyCode[Acts.Length];
                    for (int i = 0; i < Acts.Length; i++) s_Bind[i] = (KeyCode)PlayerPrefs.GetInt("key_" + Acts[i].act, (int)Acts[i].def);
                    s_Version++;
                }
                return s_Bind;
            }
        }
        static int s_Version;

        public static KeyCode Get(Act a) => Binds[(int)a];
        public static void Set(Act a, KeyCode k) { Binds[(int)a] = k; PlayerPrefs.SetInt("key_" + a, (int)k); PlayerPrefs.Save(); s_Version++; }
        public static void ResetAll() { for (int i = 0; i < Acts.Length; i++) Set(Acts[i].act, Acts[i].def); }
        /// <summary>그 키를 쓰는 다른 조작 (없으면 null).</summary>
        public static Act? UsedBy(KeyCode k, Act except)
        {
            for (int i = 0; i < Acts.Length; i++) if ((Act)i != except && Binds[i] == k) return (Act)i;
            return null;
        }

        public static bool Held(Act a) => !Suspended && HeldCode(Get(a));
        public static bool Pressed(Act a) => !Suspended && PressedCode(Get(a));

        /// <summary>화면에 보여 줄 키 이름.</summary>
        public static string Label(KeyCode k)
        {
            switch (k)
            {
                case KeyCode.LeftShift: case KeyCode.RightShift: return "Shift";
                case KeyCode.LeftControl: case KeyCode.RightControl: return "Ctrl";
                case KeyCode.LeftAlt: case KeyCode.RightAlt: return "Alt";
                case KeyCode.Space: return "Space";
                case KeyCode.Tab: return "Tab";
                case KeyCode.Return: return "Enter";
                case KeyCode.Backspace: return "Backspace";
                case KeyCode.UpArrow: return "↑";
                case KeyCode.DownArrow: return "↓";
                case KeyCode.LeftArrow: return "←";
                case KeyCode.RightArrow: return "→";
                case KeyCode.CapsLock: return "CapsLock";
                case KeyCode.BackQuote: return "`";
            }
            if (k >= KeyCode.Alpha0 && k <= KeyCode.Alpha9) return ((int)(k - KeyCode.Alpha0)).ToString();
            if (k >= KeyCode.Keypad0 && k <= KeyCode.Keypad9) return "Num" + (int)(k - KeyCode.Keypad0);
            return k.ToString();
        }
        public static string Label(Act a) => Label(Get(a));

        static int s_LocVersion = -1;
        static bool s_LocEnglish;
        static System.Text.RegularExpressions.Regex s_LocRegex;
        static System.Collections.Generic.Dictionary<string, string> s_LocMap;

        /// <summary>
        /// 지금 언어로 바꾸고(Lang), 화면 글자에 쓰인 기본 키 이름(F, Shift, Q→E→Q 등)을 지금 바꾼 키 이름으로 바꾼다. 안 바꿨으면 그대로.
        /// 영어 글자나 숫자에 붙어 있으면 건드리지 않는다 (U-07 같은 이름은 안전).
        /// </summary>
        public static string Localize(string text)
        {
            text = Lang.T(text);
            if (string.IsNullOrEmpty(text)) return text;
            var b = Binds;
            bool english = Lang.IsEnglish;
            if (s_LocVersion != s_Version || s_LocEnglish != english)
            {
                s_LocVersion = s_Version;
                s_LocEnglish = english;
                s_LocMap = new System.Collections.Generic.Dictionary<string, string>();
                for (int i = 0; i < Acts.Length; i++)
                {
                    if (Acts[i].act >= Act.Slot1) continue; // 숫자는 문장 속 숫자와 헷갈려서 바꾸지 않는다
                    if (b[i] == Acts[i].def) continue;
                    s_LocMap[Acts[i].label] = Label(b[i]);
                }
                bool wasd = b[(int)Act.Forward] != KeyCode.W || b[(int)Act.Left] != KeyCode.A || b[(int)Act.Back] != KeyCode.S || b[(int)Act.Right] != KeyCode.D;
                if (wasd) s_LocMap["WASD"] = Label(Act.Forward) + Label(Act.Left) + Label(Act.Back) + Label(Act.Right);
                if (s_LocMap.Count == 0) s_LocRegex = null;
                else
                {
                    var keys = new System.Collections.Generic.List<string>(s_LocMap.Keys);
                    keys.Sort((x, y) => y.Length.CompareTo(x.Length));
                    for (int i = 0; i < keys.Count; i++)
                    {
                        string k = System.Text.RegularExpressions.Regex.Escape(keys[i]);
                        // 영어의 A와 I는 보통 낱말이라, [I] · (I) · A/D · 도움말의 "I  설명"처럼 키로 적힌 것만 바꾼다
                        if (english && (k == "A" || k == "I")) k = $"(?<=[\\[(/]){k}(?=[\\])]|  )|{k}(?=/|  )";
                        keys[i] = k;
                    }
                    s_LocRegex = new System.Text.RegularExpressions.Regex("(?<![A-Za-z0-9\\-])(" + string.Join("|", keys) + ")(?![A-Za-z0-9\\-])");
                }
            }
            if (s_LocRegex == null) return text;
            // <color=#..> 같은 태그 안은 건드리지 않게 태그 밖만 바꾼다
            var sb = new System.Text.StringBuilder(text.Length + 8);
            int pos = 0;
            while (pos < text.Length)
            {
                int lt = text.IndexOf('<', pos);
                if (lt < 0) lt = text.Length;
                if (lt > pos) sb.Append(s_LocRegex.Replace(text.Substring(pos, lt - pos), m => s_LocMap[m.Value]));
                if (lt >= text.Length) break;
                int gt = text.IndexOf('>', lt);
                if (gt < 0) { sb.Append(text.Substring(lt)); break; }
                sb.Append(text, lt, gt - lt + 1);
                pos = gt + 1;
            }
            return sb.ToString();
        }

        /// <summary>키 바꾸기: 이번 프레임에 눌린 키 (없으면 false). Esc는 취소용이라 잡지 않는다.</summary>
        public static bool TryCapture(out KeyCode key)
        {
            foreach (var k in Capturable)
                if (PressedCode(k)) { key = k; return true; }
            key = KeyCode.None;
            return false;
        }

        static KeyCode[] s_Capturable;
        static KeyCode[] Capturable
        {
            get
            {
                if (s_Capturable != null) return s_Capturable;
                var list = new System.Collections.Generic.List<KeyCode>();
                for (var k = KeyCode.A; k <= KeyCode.Z; k++) list.Add(k);
                for (var k = KeyCode.Alpha0; k <= KeyCode.Alpha9; k++) list.Add(k);
                for (var k = KeyCode.Keypad0; k <= KeyCode.Keypad9; k++) list.Add(k);
                for (var k = KeyCode.F1; k <= KeyCode.F12; k++) list.Add(k);
                list.AddRange(new[] { KeyCode.LeftShift, KeyCode.RightShift, KeyCode.LeftControl, KeyCode.RightControl, KeyCode.LeftAlt, KeyCode.RightAlt,
                    KeyCode.Space, KeyCode.Tab, KeyCode.Return, KeyCode.Backspace, KeyCode.CapsLock, KeyCode.BackQuote,
                    KeyCode.UpArrow, KeyCode.DownArrow, KeyCode.LeftArrow, KeyCode.RightArrow,
                    KeyCode.Minus, KeyCode.Equals, KeyCode.LeftBracket, KeyCode.RightBracket, KeyCode.Semicolon, KeyCode.Quote, KeyCode.Comma, KeyCode.Period, KeyCode.Slash, KeyCode.Backslash });
                return s_Capturable = list.ToArray();
            }
        }

        /// <summary>앞뒤좌우 이동 (x = 좌우, y = 앞뒤), 길이는 최대 1.</summary>
        public static Vector2 Move
        {
            get
            {
                float x = 0f, y = 0f;
                if (Held(Act.Right)) x += 1f;
                if (Held(Act.Left)) x -= 1f;
                if (Held(Act.Forward)) y += 1f;
                if (Held(Act.Back)) y -= 1f;
                var v = new Vector2(x, y);
                return v.sqrMagnitude > 1f ? v.normalized : v;
            }
        }

        public static bool RunHeld => Held(Act.Run);
        /// <summary>대시 (로봇 능력)</summary>
        public static bool DashPressed => Pressed(Act.Dash);
        public static bool JumpPressed => Pressed(Act.Jump);
        public static bool InteractPressed => Pressed(Act.Interact);
        public static bool WorkQPressed => Pressed(Act.WorkQ);
        public static bool WorkEPressed => Pressed(Act.WorkE);
        public static bool TalkHeld => Held(Act.Talk);
        public static bool EscapePressed => Pressed(Key2.Escape);
        public static bool HelpPressed => Pressed(Act.Help);
        public static bool RestartPressed => Pressed(Key2.R);
        /// <summary>결과 화면에서 숨은 기지로 돌아가기</summary>
        public static bool ReturnToBasePressed => Pressed(Key2.B);
        /// <summary>튜토리얼 건너뛰기 (테스트용)</summary>
        public static bool SkipPressed => Pressed(Key2.Enter);
        /// <summary>단서 수첩 열기/닫기</summary>
        public static bool JournalPressed => Pressed(Act.Journal);
        /// <summary>목록 위/아래 (W/S 또는 화살표)</summary>
        public static bool MenuUpPressed => Pressed(Act.Forward) || Pressed(Key2.Up);
        public static bool MenuDownPressed => Pressed(Act.Back) || Pressed(Key2.Down);
        /// <summary>방향키만 (걸으면서도 쓰는 목록: 기지 단말기).</summary>
        public static bool ArrowUpPressed => Pressed(Key2.Up);
        public static bool ArrowDownPressed => Pressed(Key2.Down);
        /// <summary>몸 화면: 녹음 다시 듣기.</summary>
        public static bool ReplayPressed => Pressed(Key2.R);
        public static bool MenuLeftPressed => Pressed(Act.Left) || Pressed(Key2.LeftArrow);
        public static bool MenuRightPressed => Pressed(Act.Right) || Pressed(Key2.RightArrow);
        /// <summary>배경음악 끄기/켜기</summary>
        public static bool MusicTogglePressed => Pressed(Act.Music);
        /// <summary>Steam 친구 초대창 열기</summary>
        public static bool InvitePressed => Pressed(Act.Invite);
        /// <summary>로봇 말투 시험 대답 고르기</summary>
        public static bool Answer1Pressed => Pressed(Act.Slot1);
        public static bool Answer2Pressed => Pressed(Act.Slot2);
        public static bool Answer3Pressed => Pressed(Act.Slot3);
        public static bool Answer4Pressed => Pressed(Act.Slot4);
        /// <summary>소지품 칸 1~5 (0~4). 아무것도 안 눌렀으면 -1.</summary>
        public static int SlotPressed => Pressed(Act.Slot1) ? 0 : Pressed(Act.Slot2) ? 1 : Pressed(Act.Slot3) ? 2 : Pressed(Act.Slot4) ? 3 : Pressed(Act.Slot5) ? 4 : -1;
        /// <summary>K: 톡, 톡, 톡 세 번 두드리기 (사람이었던 로봇만 대답한다)</summary>
        public static bool KnockPressed => Pressed(Act.Knock);
        /// <summary>T: 시야 메모 붙이기 / 지우기 (나만 보임)</summary>
        public static bool MemoPressed => Pressed(Act.Memo);
        /// <summary>G: 통신 방해 (주변 카메라와 녹음을 잠깐 끊는다)</summary>
        public static bool JamPressed => Pressed(Act.Jam);
        /// <summary>X: 스캔 위장 (검문소, 전수 검사를 정상 유닛처럼 통과)</summary>
        public static bool DisguisePressed => Pressed(Act.Disguise);
        /// <summary>Y: 열쇠 목소리 녹음기 (재세뇌된 동료를 깨운다)</summary>
        public static bool KeyVoicePressed => Pressed(Act.KeyVoice);
        /// <summary>공장 지도 켜고 끄기 (M 은 음악이라 Tab).</summary>
        public static bool MapPressed => Pressed(Act.Map);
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

        /// <summary>마우스 왼쪽 / 오른쪽 버튼을 이번 프레임에 눌렀는지 (지휘 메뉴에서 씀).</summary>
        public static bool MouseLeftPressed
        {
            get
            {
                if (Suspended) return false;
#if ENABLE_INPUT_SYSTEM
                var m = Mouse.current; return m != null && m.leftButton.wasPressedThisFrame;
#else
                return Input.GetMouseButtonDown(0);
#endif
            }
        }
        public static bool MouseRightPressed
        {
            get
            {
                if (Suspended) return false;
#if ENABLE_INPUT_SYSTEM
                var m = Mouse.current; return m != null && m.rightButton.wasPressedThisFrame;
#else
                return Input.GetMouseButtonDown(1);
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

        /// <summary>마우스 위치 (화면 픽셀, 왼쪽 아래 0).</summary>
        public static Vector2 MousePosition
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                var m = Mouse.current;
                return m != null ? m.position.ReadValue() : Vector2.zero;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.mousePosition;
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
        enum Key2 { W, A, S, D, LeftShift, Space, F, Q, E, V, Escape, H, R, Enter, M, I, LeftCtrl, B, J, Up, Down, LeftArrow, RightArrow, D1, D2, D3, D4, D5, K, T, G, X, Y, Tab }

        static bool HeldCode(KeyCode k)
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            var nk = ToNew(k);
            return kb != null && nk != Key.None && kb[nk].isPressed;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKey(k);
#else
            return false;
#endif
        }

        static bool PressedCode(KeyCode k)
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            var nk = ToNew(k);
            return kb != null && nk != Key.None && kb[nk].wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(k);
#else
            return false;
#endif
        }

#if ENABLE_INPUT_SYSTEM
        static Key ToNew(KeyCode k)
        {
            if (k >= KeyCode.A && k <= KeyCode.Z) return Key.A + (k - KeyCode.A);
            if (k == KeyCode.Alpha0) return Key.Digit0; // 새 Input System은 Digit1..9 다음에 Digit0이 온다
            if (k >= KeyCode.Alpha1 && k <= KeyCode.Alpha9) return Key.Digit1 + (k - KeyCode.Alpha1);
            if (k >= KeyCode.Keypad0 && k <= KeyCode.Keypad9) return Key.Numpad0 + (k - KeyCode.Keypad0);
            if (k >= KeyCode.F1 && k <= KeyCode.F12) return Key.F1 + (k - KeyCode.F1);
            switch (k)
            {
                case KeyCode.LeftShift: return Key.LeftShift;
                case KeyCode.RightShift: return Key.RightShift;
                case KeyCode.LeftControl: return Key.LeftCtrl;
                case KeyCode.RightControl: return Key.RightCtrl;
                case KeyCode.LeftAlt: return Key.LeftAlt;
                case KeyCode.RightAlt: return Key.RightAlt;
                case KeyCode.Space: return Key.Space;
                case KeyCode.Tab: return Key.Tab;
                case KeyCode.Return: return Key.Enter;
                case KeyCode.Backspace: return Key.Backspace;
                case KeyCode.CapsLock: return Key.CapsLock;
                case KeyCode.BackQuote: return Key.Backquote;
                case KeyCode.UpArrow: return Key.UpArrow;
                case KeyCode.DownArrow: return Key.DownArrow;
                case KeyCode.LeftArrow: return Key.LeftArrow;
                case KeyCode.RightArrow: return Key.RightArrow;
                case KeyCode.Minus: return Key.Minus;
                case KeyCode.Equals: return Key.Equals;
                case KeyCode.LeftBracket: return Key.LeftBracket;
                case KeyCode.RightBracket: return Key.RightBracket;
                case KeyCode.Semicolon: return Key.Semicolon;
                case KeyCode.Quote: return Key.Quote;
                case KeyCode.Comma: return Key.Comma;
                case KeyCode.Period: return Key.Period;
                case KeyCode.Slash: return Key.Slash;
                case KeyCode.Backslash: return Key.Backslash;
                case KeyCode.Escape: return Key.Escape;
                default: return Key.None;
            }
        }
#endif

        static bool Held(Key2 k)
        {
            if (Suspended) return false;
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
            if (Suspended && k != Key2.Escape) return false;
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
                case Key2.LeftArrow: return Key.LeftArrow;
                case Key2.RightArrow: return Key.RightArrow;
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
                case Key2.LeftArrow: return KeyCode.LeftArrow;
                case Key2.RightArrow: return KeyCode.RightArrow;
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
