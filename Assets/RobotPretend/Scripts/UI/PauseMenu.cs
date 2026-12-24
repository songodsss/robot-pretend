using Unity.Netcode;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 게임 중 메뉴. Esc로 마우스를 풀면 뜨고, 다시 Esc를 누르거나 "계속하기"를 누르면 닫힌다.
    /// 소리, 마이크, 마우스 감도, 키, 화면 품질, 언어, AI 동료(방장)를 바꾸고 타이틀로 나간다.
    /// 여럿이 하는 게임이라 시간은 멈추지 않는다.
    /// </summary>
    public class PauseMenu : MonoBehaviour
    {
        const float W = 620f;
        static PauseMenu s_Instance;
        bool m_ConfirmLeave;

        public static bool IsOpen => RobotPlayer.Local != null && PlayerCamera.Instance != null && !PlayerCamera.Instance.InputEnabled
            && !KeyBindMenu.IsOpen && !ClueJournal.IsOpen && !PlayerMemories.Runner.NamingOpen && !CutscenePlayer.Playing
            && !HostMigration.Active && !HostMigration.Leaving;

        static bool IsHost => NetworkManager.Singleton != null && NetworkManager.Singleton.IsHost;

        /// <summary>메뉴 칸 (세로 1080 기준 좌표).</summary>
        static Rect Panel
        {
            get
            {
                float h = IsHost ? 812f : 756f;
                return new Rect((Screen.width * 1080f / Screen.height - W) / 2f, (1080f - h) / 2f, W, h);
            }
        }

        /// <summary>메뉴 위에 마우스가 있는가 (그 클릭으로 마우스가 다시 잠기지 않게).</summary>
        public static bool BlocksClick
        {
            get
            {
                if (KeyBindMenu.IsOpen) return true;
                if (!IsOpen) return false;
                var m = GameInput.MousePosition;
                float scale = Screen.height / 1080f;
                return Panel.Contains(new Vector2(m.x, Screen.height - m.y) / scale);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (s_Instance != null) return;
            var go = new GameObject("PauseMenu");
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<PauseMenu>();
        }

        void Update()
        {
            if (m_ConfirmLeave && !IsOpen) m_ConfirmLeave = false;
        }

        void OnGUI()
        {
            if (!IsOpen) return;
            GUI.depth = -5;
            float scale = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

            var r = Panel;
            TerminalStyle.Panel(r);
            TerminalStyle.Text(new Rect(r.x + 24, r.y + 14, r.width - 48, 34), "> 메뉴", 24, TerminalStyle.Green);
            TerminalStyle.Text(new Rect(r.x + 24, r.y + 14, r.width - 48, 34), "게임은 멈추지 않아요", 18, TerminalStyle.Dim, TextAnchor.MiddleRight);
            float y = r.y + 60;
            if (Row(r, ref y, "계속하기", "[Esc]")) PlayerCamera.Instance.Resume();
            y += 14;
            ConnectionMenu.DrawSoundAndMouse(r, ref y);

            if (Row(r, ref y, ConnectionMenu.MicText, "눌러서 바꾸기")) VoiceChat.NextDevice();
            if (Row(r, ref y, "입력 배선 변경", "키 바꾸기")) KeyBindMenu.Open();
            if (Row(r, ref y, $"화면 품질: {GraphicsQuality.Names[(int)GraphicsQuality.Current]}", "렉이면 낮춤"))
                GraphicsQuality.Current = (GraphicsQuality.Level)(((int)GraphicsQuality.Current + 2) % 3);
            if (Row(r, ref y, Lang.IsEnglish ? "Language: English" : "Language: 한국어", Lang.IsEnglish ? "한국어로 바꾸기" : "Switch to English", false)) Lang.Set(!Lang.IsEnglish);
            if (IsHost && Row(r, ref y, $"보조 유닛: {(CoopBots.Enabled ? "켜짐" : "꺼짐")}", "AI 동료"))
            {
                CoopBots.Enabled = !CoopBots.Enabled;
                if (CoopBots.Instance != null) CoopBots.Instance.ServerSync();
            }
            if (Row(r, ref y, m_ConfirmLeave ? "정말 나갈까요? 한 번 더 누르면 나가요" : "타이틀로 나가기", null))
            {
                if (m_ConfirmLeave) { PlayerPrefs.Save(); HostMigration.LeaveToTitle(); }
                m_ConfirmLeave = !m_ConfirmLeave;
            }
            if (m_ConfirmLeave)
                TerminalStyle.Text(new Rect(r.x + 32, y, r.width - 64, 40),
                    !IsHost ? "내 로봇은 AI가 움직여요 · 방에 다시 들어오면 돌려받아요"
                    : RobotPlayer.HumanCount > 1 ? "'작업 재개'로 마지막 저장부터 이어서 할 수 있어요 · 친구들은 계속해요"
                    : "'작업 재개'로 마지막 저장부터 이어서 할 수 있어요", 17, TerminalStyle.Amber);
        }

        static bool Row(Rect r, ref float y, string text, string note, bool translate = true)
        {
            bool hit = TerminalStyle.Item(new Rect(r.x + 16, y, r.width - 32, 50), text, true, note, translate);
            y += 56;
            return hit;
        }
    }
}
