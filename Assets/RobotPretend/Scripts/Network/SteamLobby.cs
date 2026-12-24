#if !(UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX)
#define DISABLESTEAMWORKS
#endif

using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
#if !DISABLESTEAMWORKS
using Netcode.Transports;
using Steamworks;
#endif

namespace RobotPretend
{
    /// <summary>
    /// Steam 친구 초대로 같이 하기.
    ///
    /// 흐름
    /// 1) 방장: "Steam 친구와 방 만들기" → 게임이 호스트로 켜지고, 친구만 들어올 수 있는 Steam 로비가 생긴다.
    ///    곧바로 Steam 초대창이 뜬다. 게임 중에는 I 키로 다시 열 수 있다.
    /// 2) 친구: Steam 채팅에 온 초대에서 "게임 참가"를 누르거나, 친구 목록에서 방장 이름 → "게임 참가".
    ///    게임이 꺼져 있었다면 Steam이 게임을 켜면서 바로 들어온다(+connect_lobby).
    /// 3) 친구 쪽 게임이 로비에 들어가면 로비 주인(방장)의 Steam ID로 접속한다.
    ///    IP 주소, 포트 열기, 방화벽 설정이 필요 없다 (Steam 중계 서버를 거친다).
    ///
    /// Steam이 켜져 있지 않거나 Steam 파일이 없으면 IsReady=false가 되고,
    /// 접속 메뉴는 예전처럼 IP 접속만 보여 준다.
    ///
    /// 앱 ID: 정식 Steam 앱 ID를 받기 전에는 Valve의 테스트 앱 480(Spacewar)을 쓴다.
    /// 그래서 친구 화면에 "Spacewar 플레이 중"이라고 보일 수 있다. 앱 ID가 생기면
    /// appId 값과 프로젝트 폴더의 steam_appid.txt를 같이 바꾼다.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class SteamLobby : MonoBehaviour
    {
        public static SteamLobby Instance { get; private set; }

        [Tooltip("Steam 앱 ID. 정식 ID를 받기 전에는 480(테스트용 Spacewar).")]
        public uint appId = 480;
        public int maxPlayers = 4;

        /// <summary>Steam에 연결되어 친구 초대를 쓸 수 있는가.</summary>
        public bool IsReady { get; private set; }
        /// <summary>내 Steam 닉네임 (메뉴에 표시).</summary>
        public string PersonaName { get; private set; } = "";
        /// <summary>사용자에게 보여 줄 상태/오류 문구.</summary>
        public string Status { get; private set; } = "";
        /// <summary>지금 Steam 로비 안에 있는가.</summary>
        public bool InLobby { get; private set; }
        /// <summary>마지막 접속이 Steam으로 시작됐는가 (메뉴 문구용).</summary>
        public bool UsingSteam { get; private set; }

#if !DISABLESTEAMWORKS
        SteamNetworkingSocketsTransport m_SteamTransport;
        CallResult<LobbyCreated_t> m_LobbyCreated;
        Callback<GameLobbyJoinRequested_t> m_JoinRequested;
        Callback<LobbyEnter_t> m_LobbyEntered;
        CSteamID m_Lobby;
        bool m_WaitingToHost;
#endif

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
#if !DISABLESTEAMWORKS
            InitSteam();
#else
            Status = "이 플랫폼에서는 Steam을 쓸 수 없어요.";
#endif
        }

        void Start()
        {
#if !DISABLESTEAMWORKS
            if (!IsReady) return;
            var nm = NetworkManager.Singleton;
            if (nm != null) nm.OnClientDisconnectCallback += OnClientDisconnected;

            // 게임이 꺼진 상태에서 초대를 수락하면 Steam이 "+connect_lobby <로비ID>"를 붙여 실행한다
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "+connect_lobby" && ulong.TryParse(args[i + 1], out ulong id))
                {
                    JoinLobby(new CSteamID(id));
                    break;
                }
            }
#endif
        }

        void Update()
        {
#if !DISABLESTEAMWORKS
            if (!IsReady) return;
            SteamAPI.RunCallbacks();

            var nm = NetworkManager.Singleton;
            if (InLobby && nm != null && nm.IsServer && GameInput.InvitePressed)
                OpenInviteOverlay();
#endif
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            Instance = null;
#if !DISABLESTEAMWORKS
            var nm = NetworkManager.Singleton;
            if (nm != null) nm.OnClientDisconnectCallback -= OnClientDisconnected;
            if (IsReady)
            {
                LeaveLobby();
                SteamAPI.Shutdown();
                IsReady = false;
            }
#endif
        }

        // ------------------------------------------------------------------
        // 메뉴에서 부르는 함수
        // ------------------------------------------------------------------

        /// <summary>Steam 친구와 방 만들기: 호스트로 시작하고 친구 전용 로비를 만든다.</summary>
        public void HostWithFriends()
        {
#if !DISABLESTEAMWORKS
            if (!IsReady) return;
            var nm = NetworkManager.Singleton;
            if (nm == null || nm.IsListening) return;

            UseSteamTransport(nm);
            if (!nm.StartHost())
            {
                Status = "방을 만들지 못했어요.";
                return;
            }
            UsingSteam = true;
            m_WaitingToHost = true;
            Status = "Steam 로비를 만드는 중...";
            m_LobbyCreated.Set(SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly, maxPlayers));
#endif
        }

        /// <summary>Steam 초대창(오버레이)을 연다.</summary>
        public void OpenInviteOverlay()
        {
#if !DISABLESTEAMWORKS
            if (!IsReady || !InLobby) return;
            SteamFriends.ActivateGameOverlayInviteDialog(m_Lobby);
#endif
        }

        /// <summary>IP 접속을 고를 때 전송 방식을 원래(UnityTransport)로 되돌린다.</summary>
        public static void UseIpTransport(NetworkManager nm)
        {
            var utp = nm.GetComponent<UnityTransport>();
            if (utp != null) nm.NetworkConfig.NetworkTransport = utp;
            if (Instance != null) Instance.UsingSteam = false;
        }

#if !DISABLESTEAMWORKS
        // ------------------------------------------------------------------
        // 내부
        // ------------------------------------------------------------------

        void InitSteam()
        {
            try
            {
                if (!Packsize.Test()) { Status = "Steam 파일 버전이 맞지 않아요."; return; }
                if (!DllCheck.Test()) { Status = "Steam 파일(steam_api)이 맞지 않아요."; return; }

                IsReady = SteamAPI.Init();
                if (!IsReady)
                {
                    Status = "Steam이 켜져 있지 않아서 친구 초대를 쓸 수 없어요. IP 접속은 쓸 수 있어요.";
                    return;
                }
            }
            catch (System.DllNotFoundException)
            {
                IsReady = false;
                Status = "Steam 파일(steam_api64.dll)을 찾지 못했어요.";
                return;
            }

            PersonaName = SteamFriends.GetPersonaName();
            m_LobbyCreated = CallResult<LobbyCreated_t>.Create(OnLobbyCreated);
            m_JoinRequested = Callback<GameLobbyJoinRequested_t>.Create(OnJoinRequested);
            m_LobbyEntered = Callback<LobbyEnter_t>.Create(OnLobbyEntered);
        }

        void UseSteamTransport(NetworkManager nm)
        {
            if (m_SteamTransport == null)
            {
                m_SteamTransport = nm.GetComponent<SteamNetworkingSocketsTransport>();
                if (m_SteamTransport == null)
                    m_SteamTransport = nm.gameObject.AddComponent<SteamNetworkingSocketsTransport>();
            }
            nm.NetworkConfig.NetworkTransport = m_SteamTransport;
        }

        void OnLobbyCreated(LobbyCreated_t result, bool ioFailure)
        {
            m_WaitingToHost = false;
            if (ioFailure || result.m_eResult != EResult.k_EResultOK)
            {
                Status = "Steam 로비를 만들지 못했어요. 방은 열려 있지만 친구 초대는 안 돼요.";
                return;
            }

            m_Lobby = new CSteamID(result.m_ulSteamIDLobby);
            InLobby = true;
            SteamMatchmaking.SetLobbyData(m_Lobby, "rp_host", SteamUser.GetSteamID().m_SteamID.ToString());
            SteamMatchmaking.SetLobbyData(m_Lobby, "rp_version", Application.version);
            Status = "";
            OpenInviteOverlay();
        }

        void OnJoinRequested(GameLobbyJoinRequested_t request)
        {
            // 친구가 Steam에서 "게임 참가"를 눌렀다 (게임이 켜져 있을 때)
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.IsListening)
            {
                Status = "이미 다른 방에 있어요. 나간 뒤 다시 참가해 주세요.";
                return;
            }
            JoinLobby(request.m_steamIDLobby);
        }

        void JoinLobby(CSteamID lobby)
        {
            Status = "친구의 방에 들어가는 중...";
            SteamMatchmaking.JoinLobby(lobby);
        }

        void OnLobbyEntered(LobbyEnter_t entered)
        {
            m_Lobby = new CSteamID(entered.m_ulSteamIDLobby);
            var nm = NetworkManager.Singleton;
            if (nm == null) return;

            // 방장도 자기 로비에 들어갈 때 이 알림을 받는다
            if (nm.IsServer) { InLobby = true; return; }

            if (entered.m_EChatRoomEnterResponse != (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess)
            {
                Status = "방에 들어가지 못했어요. 방이 가득 찼거나 닫혔을 수 있어요.";
                return;
            }
            InLobby = true;

            CSteamID host = SteamMatchmaking.GetLobbyOwner(m_Lobby);
            string hostText = SteamMatchmaking.GetLobbyData(m_Lobby, "rp_host");
            if (ulong.TryParse(hostText, out ulong hostId) && hostId != 0) host = new CSteamID(hostId);

            if (host == SteamUser.GetSteamID())
            {
                Status = "내가 만든 방에는 참가할 수 없어요.";
                LeaveLobby();
                return;
            }

            UseSteamTransport(nm);
            m_SteamTransport.ConnectToSteamID = host.m_SteamID;
            UsingSteam = true;
            if (!nm.StartClient())
            {
                Status = "친구의 방에 접속하지 못했어요.";
                LeaveLobby();
                return;
            }
            Status = "";
        }

        void OnClientDisconnected(ulong clientId)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null) return;
            // 내가 손님인데 방장과 끊겼으면 로비에서도 나온다
            if (!nm.IsServer && clientId == nm.LocalClientId)
            {
                if (HostMigration.OnLostHost()) return; // 로비에 남아 있어야 다음 방장을 찾을 수 있다
                LeaveLobby();
                if (UsingSteam) Status = "친구의 방과 연결이 끊겼어요.";
            }
        }

        // ---- 방장 이어받기 (HostMigration) ----

        /// <summary>방장이 나간 뒤 이 로비에서 내가 할 일. Steam이 로비 주인을 남은 사람에게 저절로 넘긴다.</summary>
        public MigrationRole NextRole()
        {
            if (!IsReady || !InLobby || !m_Lobby.IsValid()) return MigrationRole.None;
            CSteamID owner = SteamMatchmaking.GetLobbyOwner(m_Lobby);
            if (!owner.IsValid()) return MigrationRole.Wait;
            if (owner == SteamUser.GetSteamID()) return MigrationRole.Host;
            // 새 주인은 방을 다 연 뒤에 rp_host를 자기 번호로 바꾼다
            return ulong.TryParse(SteamMatchmaking.GetLobbyData(m_Lobby, "rp_host"), out ulong h) && h == owner.m_SteamID ? MigrationRole.Join : MigrationRole.Wait;
        }

        /// <summary>새 방장: 방을 다 열었다. 친구들이 나에게 접속하게 한다.</summary>
        public void AnnounceAsHost()
        {
            if (!IsReady || !InLobby) return;
            SteamMatchmaking.SetLobbyData(m_Lobby, "rp_host", SteamUser.GetSteamID().m_SteamID.ToString());
        }

        /// <summary>지금 로비 주인에게 접속한다.</summary>
        public bool ConnectToOwner(NetworkManager nm)
        {
            if (!IsReady || !InLobby) return false;
            UseSteamTransport(nm);
            m_SteamTransport.ConnectToSteamID = SteamMatchmaking.GetLobbyOwner(m_Lobby).m_SteamID;
            return nm.StartClient();
        }

        void LeaveLobby()
        {
            if (InLobby && m_Lobby.IsValid())
                SteamMatchmaking.LeaveLobby(m_Lobby);
            InLobby = false;
            m_Lobby = CSteamID.Nil;
        }

        /// <summary>호스트가 방을 닫을 때 (NetworkManager.Shutdown 뒤) 부른다.</summary>
        public void OnSessionEnded()
        {
            if (IsReady) LeaveLobby();
            UsingSteam = false;
        }
#else
        public void OnSessionEnded() { UsingSteam = false; }
        public MigrationRole NextRole() => MigrationRole.None;
        public void AnnounceAsHost() { }
        public bool ConnectToOwner(NetworkManager nm) => false;
#endif

        /// <summary>None = 로비가 없다, Wait = 아직 정해지는 중, Host = 내가 새 방장, Join = 새 방장에게 접속.</summary>
        public enum MigrationRole { None, Wait, Host, Join }

        /// <summary>로비를 만드는 중인가 (메뉴에 "잠깐만요" 표시용).</summary>
        public bool IsBusy
        {
            get
            {
#if !DISABLESTEAMWORKS
                return m_WaitingToHost;
#else
                return false;
#endif
            }
        }
    }
}
