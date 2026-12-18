using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 접속 메뉴. "방 만들기"를 누른 사람이 호스트(방장), 다른 사람은 호스트의 IP를 넣고 "참가하기".
    ///
    /// 접속 방법 두 가지
    /// - Steam 친구 초대 (SteamLobby): Steam이 켜져 있으면 "Steam 친구와 방 만들기" → 초대창에서 친구 초대
    /// - IP 직접 접속: 같은 컴퓨터에서 창 2개로 테스트하거나(127.0.0.1), 같은 와이파이의 친구(내부 IP)
    /// </summary>
    public class ConnectionMenu : MonoBehaviour
    {
        public string address = "127.0.0.1";
        public string port = "7777";

        string m_Status = "";

        void Awake()
        {
            // Steam 친구 초대 기능은 씬을 다시 만들지 않아도 저절로 붙는다
#if UNITY_2023_1_OR_NEWER
            var nm = FindAnyObjectByType<NetworkManager>();
#else
            var nm = FindObjectOfType<NetworkManager>();
#endif
            if (nm != null && nm.GetComponent<SteamLobby>() == null)
                nm.gameObject.AddComponent<SteamLobby>();
        }

        void Start()
        {
            var nm = NetworkManager.Singleton;
            if (nm != null)
            {
                nm.OnClientDisconnectCallback += OnDisconnected;
                nm.OnClientConnectedCallback += OnConnected;
            }
        }

        void OnDestroy()
        {
            var nm = NetworkManager.Singleton;
            if (nm != null)
            {
                nm.OnClientDisconnectCallback -= OnDisconnected;
                nm.OnClientConnectedCallback -= OnConnected;
            }
        }

        void OnConnected(ulong clientId)
        {
            var nm = NetworkManager.Singleton;
            if (nm != null && clientId == nm.LocalClientId) m_Status = "";
        }

        void OnDisconnected(ulong clientId)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null) return;
            if (!nm.IsServer && clientId == nm.LocalClientId)
            {
                var steam = SteamLobby.Instance;
                m_Status = steam != null && steam.UsingSteam
                    ? "친구의 방과 연결이 끊겼어요."
                    : "연결이 끊겼어요. IP 주소와 방화벽을 확인해 주세요.";
            }
        }

        void OnGUI()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null)
            {
                GUI.Label(new Rect(20, 20, 600, 30), "NetworkManager가 씬에 없어요. 메뉴 Robot Pretend > 챕터 1 씬 만들기 를 먼저 실행하세요.");
                return;
            }

            float scale = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float w = 1920f;

            if (!nm.IsListening)
            {
                DrawMainMenu(nm, w);
            }
            else if (!nm.IsServer && !nm.IsConnectedClient)
            {
                Box(new Rect(w / 2 - 250, 460, 500, 110), "");
                var steam = SteamLobby.Instance;
                string what = steam != null && steam.UsingSteam ? "친구의 방" : $"{address}:{port}";
                Label(new Rect(w / 2 - 230, 480, 460, 40), $"{what} 에 접속하는 중...", 26, TextAnchor.MiddleCenter);
                if (GUI.Button(new Rect(w / 2 - 80, 520, 160, 36), "취소"))
                {
                    nm.Shutdown();
                    if (steam != null) steam.OnSessionEnded();
                }
            }
        }

        void DrawMainMenu(NetworkManager nm, float w)
        {
            var area = new Rect(w / 2 - 330, 150, 660, 780);
            Box(area, "");
            Label(new Rect(area.x, area.y + 25, area.width, 60), "로봇인 척하기 (가제)", 44, TextAnchor.MiddleCenter);
            Label(new Rect(area.x, area.y + 85, area.width, 34), "챕터 1 프로토타입 · 2~4인 협동", 22, TextAnchor.MiddleCenter);

            float y = area.y + 140;

            // ----- Steam 친구 초대 -----
            var steam = SteamLobby.Instance;
            bool steamReady = steam != null && steam.IsReady;
            GUI.enabled = steamReady && !steam.IsBusy;
            if (GUI.Button(new Rect(area.x + 130, y, 400, 64), "Steam 친구와 방 만들기", ButtonStyle()))
            {
                m_Status = "";
                steam.HostWithFriends();
            }
            GUI.enabled = true;
            y += 70;
            string steamLine = steamReady
                ? $"Steam: {steam.PersonaName} · 방을 만들면 초대창이 떠요 (게임 중에는 I 키)\n친구는 Steam 초대에서 '게임 참가'만 누르면 돼요"
                : (steam != null && !string.IsNullOrEmpty(steam.Status) ? steam.Status : "Steam을 켜고 게임을 다시 켜면 친구 초대를 쓸 수 있어요");
            Label(new Rect(area.x + 30, y, area.width - 60, 56), steamLine, 18, TextAnchor.UpperCenter, steamReady ? (Color?)null : new Color(1f, 0.8f, 0.5f));
            y += 80;

            Label(new Rect(area.x, y, area.width, 30), "─────  또는 IP 주소로 직접  ─────", 18, TextAnchor.MiddleCenter, new Color(0.7f, 0.75f, 0.8f));
            y += 46;

            if (GUI.Button(new Rect(area.x + 130, y, 400, 64), "방 만들기 (IP)", ButtonStyle()))
            {
                SetConnection(nm, listenAll: true);
                if (!nm.StartHost()) m_Status = "방을 만들지 못했어요. 포트가 이미 쓰이고 있을 수 있어요.";
            }

            y += 100;
            Label(new Rect(area.x + 60, y, 200, 40), "호스트 IP", 22, TextAnchor.MiddleLeft);
            address = GUI.TextField(new Rect(area.x + 200, y, 260, 40), address, 64, FieldStyle());
            Label(new Rect(area.x + 470, y, 60, 40), "포트", 22, TextAnchor.MiddleLeft);
            port = GUI.TextField(new Rect(area.x + 530, y, 90, 40), port, 5, FieldStyle());

            y += 60;
            if (GUI.Button(new Rect(area.x + 130, y, 400, 64), "참가하기", ButtonStyle()))
            {
                SetConnection(nm, listenAll: false);
                if (!nm.StartClient()) m_Status = "참가를 시작하지 못했어요.";
                else m_Status = "";
            }

            y += 90;
            Label(new Rect(area.x + 30, y, area.width - 60, 80),
                "혼자 테스트: 이 게임을 두 번 켜서 하나는 '방 만들기 (IP)', 하나는 '참가하기'\n같은 와이파이 친구: 호스트 컴퓨터의 IP를 넣고 참가",
                18, TextAnchor.UpperCenter);

            string status = m_Status;
            if (string.IsNullOrEmpty(status) && steamReady && !string.IsNullOrEmpty(steam.Status)) status = steam.Status;
            if (!string.IsNullOrEmpty(status))
                Label(new Rect(area.x + 20, area.y + area.height - 50, area.width - 40, 40), status, 20, TextAnchor.MiddleCenter, new Color(1f, 0.5f, 0.4f));
        }

        void SetConnection(NetworkManager nm, bool listenAll)
        {
            SteamLobby.UseIpTransport(nm);
            var utp = nm.NetworkConfig.NetworkTransport as UnityTransport;
            if (utp == null) utp = nm.GetComponent<UnityTransport>();
            if (utp == null) { m_Status = "UnityTransport가 없어요."; return; }
            if (!ushort.TryParse(port, out ushort p)) p = 7777;
            string ip = string.IsNullOrWhiteSpace(address) ? "127.0.0.1" : address.Trim();
            utp.SetConnectionData(ip, p, listenAll ? "0.0.0.0" : null);
        }

        // ---------- IMGUI 꾸미기 도우미 ----------
        static GUIStyle s_Label, s_Field, s_Box;
        public static void PanelBox(Rect r) => Box(r, "");

        static void Box(Rect r, string text)
        {
            if (s_Box == null)
            {
                s_Box = new GUIStyle(GUI.skin.box);
                var tex = new Texture2D(1, 1);
                tex.SetPixel(0, 0, new Color(0.08f, 0.09f, 0.11f, 0.88f));
                tex.Apply();
                s_Box.normal.background = tex;
            }
            GUI.Box(r, text, s_Box);
        }

        public static void Label(Rect r, string text, int size, TextAnchor anchor, Color? color = null)
        {
            if (s_Label == null) s_Label = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = true };
            s_Label.fontSize = size;
            s_Label.alignment = anchor;
            s_Label.normal.textColor = color ?? Color.white;
            GUI.Label(r, text, s_Label);
        }

        static GUIStyle FieldStyle()
        {
            if (s_Field == null) s_Field = new GUIStyle(GUI.skin.textField) { fontSize = 22, alignment = TextAnchor.MiddleLeft };
            return s_Field;
        }

        static GUIStyle s_Button;
        static GUIStyle ButtonStyle()
        {
            if (s_Button == null) s_Button = new GUIStyle(GUI.skin.button) { fontSize = 28 };
            return s_Button;
        }
    }
}
