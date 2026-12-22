using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 설정 > 입력 배선 변경 (키 바꾸기). 제목 화면 설정과 게임 중(Esc로 마우스를 풀면 오른쪽 위 버튼)에서 연다.
    /// 조작을 고르고 새 키를 누르면 바뀐다. 이미 쓰는 키면 알려 주고 한 번 더 누르면 서로 맞바꾼다. 바꾼 키는 저장된다.
    /// </summary>
    public class KeyBindMenu : MonoBehaviour
    {
        public static bool IsOpen { get; private set; }
        static readonly Rect s_ButtonRect = new Rect(-330, 20, 310, 50); // 오른쪽 위 (x는 화면 오른쪽 기준)

        /// <summary>게임 중 열기 버튼 위에 마우스가 있는가 (그 클릭으로 마우스가 다시 잠기지 않게).</summary>
        public static bool BlocksClick
        {
            get
            {
                if (IsOpen) return true;
                var m = GameInput.MousePosition;
                var r = new Rect(Screen.width + s_ButtonRect.x, s_ButtonRect.y, s_ButtonRect.width, s_ButtonRect.height + 116);
                return r.Contains(new Vector2(m.x, Screen.height - m.y));
            }
        }
        static KeyBindMenu s_Instance;

        int m_Waiting = -1;          // 새 키를 기다리는 조작
        int m_ConflictAct = -1;      // 겹친 키를 맞바꿀지 묻는 중
        KeyCode m_ConflictKey;
        string m_Note = "";
        Vector2 m_Scroll;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (s_Instance != null) return;
            var go = new GameObject("KeyBindMenu");
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<KeyBindMenu>();
        }

        public static void Open()
        {
            if (s_Instance == null) Boot();
            IsOpen = true;
            s_Instance.m_Waiting = -1; s_Instance.m_ConflictAct = -1; s_Instance.m_Note = "";
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        }

        public static void Close()
        {
            IsOpen = false;
            GameInput.Suspended = false;
            if (s_Instance != null) s_Instance.m_Waiting = -1;
        }

        void Update()
        {
            if (!IsOpen) return;
            GameInput.Suspended = true; // 열려 있는 동안 게임 조작은 막는다
            if (m_Waiting >= 0)
            {
                if (GameInput.EscapePressed) { m_Waiting = -1; m_Note = "취소했어요"; return; }
                if (GameInput.TryCapture(out var k))
                {
                    var act = (GameInput.Act)m_Waiting;
                    var other = GameInput.UsedBy(k, act);
                    if (other.HasValue)
                    {
                        m_ConflictAct = m_Waiting; m_ConflictKey = k;
                        m_Note = $"<color=#ffb050>{GameInput.Label(k)} 키는 이미 '{GameInput.Acts[(int)other.Value].robot}'에 쓰여요.</color> 맞바꿀까요?";
                    }
                    else
                    {
                        GameInput.Set(act, k);
                        m_Note = $"'{GameInput.Acts[m_Waiting].robot}' → {GameInput.Label(k)}";
                    }
                    m_Waiting = -1;
                }
            }
            else if (m_ConflictAct < 0 && GameInput.EscapePressed) Close();
        }

        void OnGUI()
        {
            // 게임 중: 마우스를 풀면(Esc) 오른쪽 위에 열기 버튼
            if (!IsOpen)
            {
                if (RobotPlayer.Local != null && Cursor.lockState != CursorLockMode.Locked && !ClueJournal.IsOpen)
                {
                    GUI.depth = 0;
                    if (TerminalStyle.Item(new Rect(Screen.width + s_ButtonRect.x, s_ButtonRect.y, s_ButtonRect.width, s_ButtonRect.height), "입력 배선 변경", true, "키 바꾸기")) Open();
                    if (TerminalStyle.Item(new Rect(Screen.width + s_ButtonRect.x, s_ButtonRect.y + 116, s_ButtonRect.width, s_ButtonRect.height), $"화면 품질: {GraphicsQuality.Names[(int)GraphicsQuality.Current]}", true, "렉이면 낮춤"))
                        GraphicsQuality.Current = (GraphicsQuality.Level)(((int)GraphicsQuality.Current + 2) % 3);
                    var nm = Unity.Netcode.NetworkManager.Singleton;
                    if (nm != null && nm.IsHost
                        && TerminalStyle.Item(new Rect(Screen.width + s_ButtonRect.x, s_ButtonRect.y + 58, s_ButtonRect.width, s_ButtonRect.height), $"보조 유닛: {(CoopBots.Enabled ? "켜짐" : "꺼짐")}", true, "AI 동료"))
                    {
                        CoopBots.Enabled = !CoopBots.Enabled;
                        if (CoopBots.Instance != null) CoopBots.Instance.ServerSync();
                    }
                }
                return;
            }

            GUI.depth = -10;
            float w = Mathf.Min(980, Screen.width - 40), h = Mathf.Min(860, Screen.height - 40);
            var r = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
            TerminalStyle.Panel(r);
            TerminalStyle.Text(new Rect(r.x + 24, r.y + 14, r.width - 48, 34), "> 입력 배선 변경  ·  키 바꾸기", 24, TerminalStyle.Green);
            TerminalStyle.Text(new Rect(r.x + 24, r.y + 48, r.width - 48, 28), "바꿀 조작을 누른 뒤 새 키를 누르세요. Esc = 취소", 18, TerminalStyle.Dim);

            var list = GameInput.Acts;
            float rowH = 44;
            var view = new Rect(r.x + 16, r.y + 86, r.width - 32, r.height - 200);
            var content = new Rect(0, 0, view.width - 20, list.Length * rowH);
            m_Scroll = GUI.BeginScrollView(view, m_Scroll, content);
            for (int i = 0; i < list.Length; i++)
            {
                var a = list[i];
                float y = i * rowH;
                bool waiting = m_Waiting == i;
                bool changed = GameInput.Get(a.act) != a.def;
                TerminalStyle.Text(new Rect(10, y, 300, rowH), a.robot, 22, waiting ? TerminalStyle.Green : TerminalStyle.Amber);
                TerminalStyle.Text(new Rect(260, y + 2, 420, rowH), a.plain, 16, TerminalStyle.Dim);
                string keyText = waiting ? "새 키를 누르세요..." : GameInput.Label(a.act) + (changed ? "  *" : "");
                if (TerminalStyle.Item(new Rect(content.width - 260, y + 3, 250, rowH - 6), keyText, m_ConflictAct < 0))
                { m_Waiting = i; m_Note = ""; }
            }
            GUI.EndScrollView();

            float by = r.yMax - 104;
            TerminalStyle.Text(new Rect(r.x + 24, by, r.width - 48, 36), m_Note, 18, TerminalStyle.Amber);
            by += 44;
            if (m_ConflictAct >= 0)
            {
                if (TerminalStyle.Item(new Rect(r.x + 16, by, 260, 50), "맞바꾸기", true))
                {
                    var act = (GameInput.Act)m_ConflictAct;
                    var other = GameInput.UsedBy(m_ConflictKey, act);
                    var old = GameInput.Get(act);
                    if (other.HasValue) GameInput.Set(other.Value, old);
                    GameInput.Set(act, m_ConflictKey);
                    m_Note = "맞바꿨어요"; m_ConflictAct = -1;
                }
                if (TerminalStyle.Item(new Rect(r.x + 290, by, 200, 50), "그만두기", true)) { m_ConflictAct = -1; m_Note = ""; }
                return;
            }
            if (TerminalStyle.Item(new Rect(r.x + 16, by, 300, 50), "공장 초기화", true, "기본 키로 되돌리기")) { GameInput.ResetAll(); m_Note = "기본 키로 되돌렸어요"; }
            if (TerminalStyle.Item(new Rect(r.xMax - 216, by, 200, 50), "닫기", true))
            {
                Close(); // 게임 중이면 화면을 한 번 클릭하면 다시 조작해요
            }
        }
    }
}
