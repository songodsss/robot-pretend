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
            ApplySettings();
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

        /// <summary>메뉴에 한 줄 띄운다 (이어받기를 못 했을 때).</summary>
        public static void ShowStatus(string text)
        {
            foreach (var m in FindObjectsByType<ConnectionMenu>(FindObjectsSortMode.None)) { m.m_Status = text; m.m_Page = Page.Main; }
        }

        void OnConnected(ulong clientId)
        {
            var nm = NetworkManager.Singleton;
            if (nm != null && clientId == nm.LocalClientId) { m_Status = ""; m_Page = Page.Main; }
        }

        void OnDisconnected(ulong clientId)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null) return;
            if (!nm.IsServer && clientId == nm.LocalClientId)
            {
                if (HostMigration.OnLostHost()) return; // 방장이 나갔다: 남은 사람끼리 이어받는다
                var steam = SteamLobby.Instance;
                m_Status = steam != null && steam.UsingSteam
                    ? "친구의 방과 연결이 끊겼어요."
                    : "연결이 끊겼어요. IP 주소와 방화벽을 확인해 주세요.";
            }
        }

        void OnGUI()
        {
            if (CutscenePlayer.Playing || HostMigration.Active) return;
            var nm = NetworkManager.Singleton;
            if (nm == null)
            {
                Lang.Label(new Rect(20, 20, 600, 30), "NetworkManager가 씬에 없어요. 메뉴 Robot Pretend > 챕터 1 씬 만들기 를 먼저 실행하세요.", GUI.skin.label);
                return;
            }

            float scale = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float w = Screen.width / scale;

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
                if (GUI.Button(new Rect(w / 2 - 80, 520, 160, 36), Lang.T("취소")))
                {
                    nm.Shutdown();
                    if (steam != null) steam.OnSessionEnded();
                }
            }
        }

        enum Page { Language, Main, NewGame, Join, Settings, Videos }
        Page m_Page = Page.Main;

        const string PrefVolume = "rp_volume";
        const string PrefSensitivity = "rp_sensitivity";

        static void ApplySettings()
        {
            AudioListener.volume = PlayerPrefs.GetFloat(PrefVolume, 0.8f);
            if (PlayerCamera.Instance != null)
                PlayerCamera.Instance.mouseSensitivity = PlayerPrefs.GetFloat(PrefSensitivity, 2.2f);
        }

        /// <summary>
        /// 타이틀 메뉴. 오르도 공장의 작업 단말기 화면처럼 회사 말투로 쓴다.
        /// 작업 재개(이어하기) / 신규 배정(새 게임) / 동료 호출(친구 참가) / 설정 / 종료
        /// </summary>
        void DrawMainMenu(NetworkManager nm, float w)
        {
            if (!Lang.Chosen) m_Page = Page.Language; // 처음 켰을 때는 언어부터 고른다

            // 왼쪽 1/3은 부드럽게 어둡게 깔고 로고와 메뉴를 둔다. 오른쪽 2/3은 배경(조립 라인)이 그대로 보인다.
            DrawLeftGradient(w);

            // 왼쪽 위: 제목 (배경은 TitleScreen이 1인칭으로 조립 라인을 보여 준다)
            Label(new Rect(70, 70, 900, 90), "로봇인 척하기", 72, TextAnchor.MiddleLeft, new Color(1f, 0.85f, 0.4f));

            var r = new Rect(70, m_Page == Page.Settings ? 196 : 260, 620, m_Page == Page.Settings ? 856 : m_Page == Page.Main ? 620 : 560); // 설정은 항목이 많아 길게
            TerminalStyle.Panel(r);
            TerminalStyle.Text(new Rect(r.x + 24, r.y + 14, r.width - 48, 30), "ORDO 작업 단말기 v0.1  ::  UNIT U-07", 20, TerminalStyle.Dim);
            float blink = Mathf.Repeat(Time.time, 1f) < 0.5f ? 1f : 0f;
            string cursor = blink > 0f ? "_" : " ";

            switch (m_Page)
            {
                case Page.Language: DrawPageLanguage(r, cursor); break;
                case Page.Main: DrawPageMain(nm, r, cursor); break;
                case Page.NewGame: DrawPageNewGame(nm, r); break;
                case Page.Join: DrawPageJoin(nm, r); break;
                case Page.Settings: DrawPageSettings(r); break;
                case Page.Videos: DrawPageVideos(r); break;
            }

            string status = m_Status;
            var steam = SteamLobby.Instance;
            if (string.IsNullOrEmpty(status) && steam != null && steam.IsReady && !string.IsNullOrEmpty(steam.Status)) status = steam.Status;
            if (!string.IsNullOrEmpty(status))
                TerminalStyle.Text(new Rect(r.x + 24, r.yMax - 56, r.width - 48, 48), status, 18, TerminalStyle.Red);
        }

        static Texture2D s_Gradient;

        static void DrawLeftGradient(float w)
        {
            if (s_Gradient == null)
            {
                const int n = 256;
                s_Gradient = new Texture2D(n, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                for (int i = 0; i < n; i++)
                {
                    float x = i / (n - 1f);
                    // 왼쪽 0~55%는 진하게, 그 뒤로 부드럽게 사라진다
                    float a = x < 0.55f ? 0.82f : Mathf.Lerp(0.82f, 0f, Mathf.SmoothStep(0f, 1f, (x - 0.55f) / 0.45f));
                    s_Gradient.SetPixel(i, 0, new Color(0.02f, 0.03f, 0.04f, a));
                }
                s_Gradient.Apply();
            }
            GUI.DrawTexture(new Rect(0, 0, w * 0.48f, 1080f), s_Gradient);
        }

        void DrawPageMain(NetworkManager nm, Rect r, string cursor)
        {
            TerminalStyle.Text(new Rect(r.x + 24, r.y + 50, r.width - 48, 34), "> 작업 명령을 선택하십시오" + cursor, 24, TerminalStyle.Green);
            float y = r.y + 110;
            // 저장 기능이 아직 없어서 비활성
            if (TerminalStyle.Item(new Rect(r.x + 16, y, r.width - 32, 52), "작업 재개", SaveGame.Exists, SaveGame.Summary()))
            { m_Status = ""; SaveGame.ResumeRequested = true; SaveGame.NewGameRequested = false; m_Page = Page.NewGame; }
            y += 60;
            if (TerminalStyle.Item(new Rect(r.x + 16, y, r.width - 32, 52), "신규 배정", true, "새 게임 · 방 만들기")) { m_Status = ""; SaveGame.ResumeRequested = false; SaveGame.NewGameRequested = true; m_Page = Page.NewGame; }
            y += 60;
            if (TerminalStyle.Item(new Rect(r.x + 16, y, r.width - 32, 52), "동료 호출", true, "친구 방에 참가")) { m_Status = ""; m_Page = Page.Join; }
            y += 60;
            if (TerminalStyle.Item(new Rect(r.x + 16, y, r.width - 32, 52), "환경 설정", true, "소리 · 감도 · 키")) m_Page = Page.Settings;
            y += 60;
            if (TerminalStyle.Item(new Rect(r.x + 16, y, r.width - 32, 52), "기록 영상", true, "본 컷신 다시 보기")) m_Page = Page.Videos;
            y += 60;
            // 언어를 잘못 골라도 찾아올 수 있게 두 언어로 같이 적는다
            if (TerminalStyle.Item(new Rect(r.x + 16, y, r.width - 32, 52), "Language", true, "언어 · " + (Lang.IsEnglish ? "English" : "한국어"), false)) { m_Status = ""; m_Page = Page.Language; }
            y += 60;
            if (TerminalStyle.Item(new Rect(r.x + 16, y, r.width - 32, 52), "작업 종료", true, "게임 끄기"))
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
        }

        /// <summary>언어 고르기. 처음 켰을 때 먼저 나오고, 나중에는 메뉴의 Language로 다시 연다. 글은 바꾸지 않고 그대로 그린다.</summary>
        void DrawPageLanguage(Rect r, string cursor)
        {
            TerminalStyle.Text(new Rect(r.x + 24, r.y + 50, r.width - 48, 34), "> 언어를 선택하십시오 / SELECT LANGUAGE" + cursor, 24, TerminalStyle.Green, TextAnchor.MiddleLeft, false);
            float y = r.y + 130;
            if (TerminalStyle.Item(new Rect(r.x + 16, y, r.width - 32, 60), "한국어", true, "자막 · 메뉴 · 글자판", false)) PickLanguage(false);
            y += 72;
            if (TerminalStyle.Item(new Rect(r.x + 16, y, r.width - 32, 60), "English", true, "subtitles · menus · signs", false)) PickLanguage(true);
            y += 96;
            TerminalStyle.Text(new Rect(r.x + 32, y, r.width - 64, 60), "나중에 메뉴의 Language에서 바꿀 수 있어요.\nYou can change this later under Language in the menu.", 18, TerminalStyle.Dim, TextAnchor.UpperLeft, false);
        }

        void PickLanguage(bool english)
        {
            Lang.Set(english);
            m_Page = Page.Main;
        }

        void DrawPageNewGame(NetworkManager nm, Rect r)
        {
            TerminalStyle.Text(new Rect(r.x + 24, r.y + 50, r.width - 48, 34),
                SaveGame.ResumeRequested ? "> 작업 재개 :: " + SaveGame.Summary() : "> 신규 배정 :: 숨은 기지에서 동료를 모읍니다", 22, TerminalStyle.Green);
            if (!SaveGame.ResumeRequested && SaveGame.Exists)
                TerminalStyle.Text(new Rect(r.x + 24, r.y + 80, r.width - 48, 28), "챕터를 시작하면 이어하던 기록이 지워져요", 17, TerminalStyle.Amber);
            float y = r.y + 110;
            var steam = SteamLobby.Instance;
            bool steamReady = steam != null && steam.IsReady;
            if (TerminalStyle.Item(new Rect(r.x + 16, y, r.width - 32, 56), "Steam 친구와 방 만들기", steamReady && !steam.IsBusy, steamReady ? "추천" : "Steam 꺼짐"))
            {
                m_Status = "";
                steam.HostWithFriends();
            }
            y += 60;
            string line = steamReady
                ? $"Steam: {steam.PersonaName} · 방을 만들면 초대창이 떠요 · 게임 중 [I]"
                : (steam != null && !string.IsNullOrEmpty(steam.Status) ? steam.Status : "Steam을 켜고 게임을 다시 켜면 친구 초대를 쓸 수 있어요");
            TerminalStyle.Text(new Rect(r.x + 32, y, r.width - 64, 50), line, 17, TerminalStyle.Dim, TextAnchor.UpperLeft);
            y += 62;
            if (TerminalStyle.Item(new Rect(r.x + 16, y, r.width - 32, 56), "IP로 방 만들기", true, $"포트 {port}"))
            {
                SetConnection(nm, listenAll: true);
                if (!nm.StartHost()) m_Status = "방을 만들지 못했어요. 포트가 이미 쓰이고 있을 수 있어요.";
            }
            y += 64;
            TerminalStyle.Text(new Rect(r.x + 32, y, r.width - 64, 50), "혼자 시험: 게임을 두 개 켜서 하나는 여기, 하나는 '동료 호출'", 17, TerminalStyle.Dim, TextAnchor.UpperLeft);
            y += 52;
            if (TerminalStyle.Item(new Rect(r.x + 16, y, r.width - 32, 52), $"보조 유닛 배치: {(CoopBots.Enabled ? "켜짐" : "꺼짐")}", true, "빈자리를 AI 동료로 채워 4인으로"))
                CoopBots.Enabled = !CoopBots.Enabled;
            if (TerminalStyle.Item(new Rect(r.x + 16, r.yMax - 120, 200, 50), "← 뒤로", true)) { m_Status = ""; m_Page = Page.Main; }
        }

        void DrawPageJoin(NetworkManager nm, Rect r)
        {
            TerminalStyle.Text(new Rect(r.x + 24, r.y + 50, r.width - 48, 34), "> 동료 호출 :: 동료의 방에 합류합니다", 22, TerminalStyle.Green);
            float y = r.y + 104;
            TerminalStyle.Text(new Rect(r.x + 32, y, r.width - 64, 60),
                "Steam 친구: 게임을 켜 둔 채로 Steam 채팅에 온 초대에서 '게임 참가'를 누르면 저절로 들어가요.", 18, TerminalStyle.Green, TextAnchor.UpperLeft);
            y += 84;
            TerminalStyle.Text(new Rect(r.x + 32, y, 140, 40), "호스트 IP", 20, TerminalStyle.Amber);
            address = GUI.TextField(new Rect(r.x + 170, y, 260, 40), address, 64, FieldStyle());
            TerminalStyle.Text(new Rect(r.x + 440, y, 60, 40), "포트", 20, TerminalStyle.Amber);
            port = GUI.TextField(new Rect(r.x + 500, y, 90, 40), port, 5, FieldStyle());
            y += 58;
            if (TerminalStyle.Item(new Rect(r.x + 16, y, r.width - 32, 56), "IP로 참가하기", true))
            {
                SetConnection(nm, listenAll: false);
                if (!nm.StartClient()) m_Status = "참가를 시작하지 못했어요.";
                else m_Status = "";
            }
            y += 64;
            TerminalStyle.Text(new Rect(r.x + 32, y, r.width - 64, 50), "같은 컴퓨터: 127.0.0.1 · 같은 와이파이: 호스트의 내부 IP", 17, TerminalStyle.Dim, TextAnchor.UpperLeft);
            if (TerminalStyle.Item(new Rect(r.x + 16, r.yMax - 120, 200, 50), "← 뒤로", true)) { m_Status = ""; m_Page = Page.Main; }
        }

        bool m_ConfirmDelete;

        void DrawPageVideos(Rect r)
        {
            TerminalStyle.Text(new Rect(r.x + 24, r.y + 50, r.width - 48, 34), "> 기록 영상", 22, TerminalStyle.Green);
            float y = r.y + 110;
            for (int i = 0; i < CutscenePlayer.Cuts.Length; i++)
            {
                // Unity 에디터에서는 전부 열려 있다 (시험용)
                bool open = Application.isEditor || SaveGame.IsCutsceneSeen(i);
                string title = open ? CutscenePlayer.Cuts[i].title : "???";
                if (TerminalStyle.Item(new Rect(r.x + 16, y, r.width - 32, 56), title, open, open ? "재생" : "아직 못 본 영상"))
                    CutscenePlayer.Play(i);
                y += 64;
            }
            if (TerminalStyle.Item(new Rect(r.x + 16, r.yMax - 120, 200, 50), "← 뒤로", true)) m_Page = Page.Main;
        }

        /// <summary>소리 크기와 마우스 감도 칸 (타이틀 설정과 게임 중 메뉴가 같이 쓴다).</summary>
        public static void DrawSoundAndMouse(Rect r, ref float y)
        {
            float vol = PlayerPrefs.GetFloat(PrefVolume, 0.8f);
            TerminalStyle.Text(new Rect(r.x + 32, y, 220, 36), $"음성 출력  {Mathf.RoundToInt(vol * 100)}%  <size=15>(전체 소리)</size>", 22, TerminalStyle.Amber);
            float nv = GUI.HorizontalSlider(new Rect(r.x + 270, y + 12, 300, 20), vol, 0f, 1f);
            if (!Mathf.Approximately(nv, vol)) { PlayerPrefs.SetFloat(PrefVolume, nv); ApplySettings(); }
            y += 64;

            // 음악 / 효과음 / 목소리 크기 따로
            foreach (int k in new[] { 0, 1, 2 })
            {
                string name = k == 0 ? "음악 크기" : k == 1 ? "효과음 크기" : "목소리 크기";
                float cur = k == 0 ? AudioMix.Music : k == 1 ? AudioMix.Sfx : AudioMix.Voice;
                TerminalStyle.Text(new Rect(r.x + 48, y, 220, 30), $"{name}  {Mathf.RoundToInt(cur * 100)}%", 18, TerminalStyle.Amber);
                float nk = GUI.HorizontalSlider(new Rect(r.x + 270, y + 12, 300, 20), cur, 0f, 1f);
                if (!Mathf.Approximately(nk, cur)) { if (k == 0) AudioMix.Music = nk; else if (k == 1) AudioMix.Sfx = nk; else AudioMix.Voice = nk; PlayerPrefs.Save(); }
                y += 40;
            }
            y += 8;
            float sens = PlayerPrefs.GetFloat(PrefSensitivity, 2.2f);
            TerminalStyle.Text(new Rect(r.x + 32, y, 220, 36), $"시선 회전  {sens:0.0}  <size=15>(마우스 감도)</size>", 22, TerminalStyle.Amber);
            float ns = GUI.HorizontalSlider(new Rect(r.x + 270, y + 12, 300, 20), sens, 0.5f, 6f);
            if (!Mathf.Approximately(ns, sens)) { PlayerPrefs.SetFloat(PrefSensitivity, ns); ApplySettings(); }
            y += 64;
        }

        /// <summary>마이크 고르기 줄에 쓸 글 (타이틀 설정과 게임 중 메뉴가 같이 쓴다).</summary>
        public static string MicText
        {
            get
            {
                string name = VoiceChat.CurrentDevice;
                if (name == null) return "마이크: 없음";
                return $"마이크: {(name.Length > 24 ? name.Substring(0, 23) + "…" : name)}";
            }
        }

        void DrawPageSettings(Rect r)
        {
            TerminalStyle.Text(new Rect(r.x + 24, r.y + 50, r.width - 48, 34), "> 유닛 환경 설정", 22, TerminalStyle.Green);
            float y = r.y + 116;

            DrawSoundAndMouse(r, ref y);

            if (TerminalStyle.Item(new Rect(r.x + 16, y, r.width - 32, 52), MicText, true, "눌러서 바꾸기")) VoiceChat.NextDevice();
            y += 62;
            if (TerminalStyle.Item(new Rect(r.x + 16, y, r.width - 32, 52), "입력 배선 변경", true, "키 바꾸기")) KeyBindMenu.Open();
            y += 62;
            if (TerminalStyle.Item(new Rect(r.x + 16, y, r.width - 32, 52), $"로봇 시야 표시: {(RobotVision.Enabled ? "켜짐" : "꺼짐")}", true, "쓸 수 있는 것에 테두리"))
                RobotVision.Enabled = !RobotVision.Enabled;
            y += 62;
            if (TerminalStyle.Item(new Rect(r.x + 16, y, r.width - 32, 52), $"화면 품질: {GraphicsQuality.Names[(int)GraphicsQuality.Current]}", true, "렉이 있으면 낮춤"))
                GraphicsQuality.Current = (GraphicsQuality.Level)(((int)GraphicsQuality.Current + 2) % 3);
            y += 62;
            if (TerminalStyle.Item(new Rect(r.x + 16, y, r.width - 32, 52), $"보조 유닛 배치: {(CoopBots.Enabled ? "켜짐" : "꺼짐")}", true, "AI 동료로 빈자리 채우기 · 방장 설정"))
                CoopBots.Enabled = !CoopBots.Enabled;
            y += 62;
            TerminalStyle.Text(new Rect(r.x + 32, y, r.width - 64, 60), "게임 중   [M] 음악   [H] 조작법", 18, TerminalStyle.Dim, TextAnchor.UpperLeft);
            y += 30;
            if (SaveGame.Exists)
            {
                string label = m_ConfirmDelete ? "정말 지울까요? 한 번 더 누르면 지워져요" : "기억 소거 (저장 지우기)";
                if (TerminalStyle.Item(new Rect(r.x + 16, y, r.width - 32, 56), label, true, SaveGame.Summary()))
                {
                    if (m_ConfirmDelete) { SaveGame.Delete(); m_ConfirmDelete = false; }
                    else m_ConfirmDelete = true;
                }
            }
            if (TerminalStyle.Item(new Rect(r.x + 16, r.yMax - 62, 200, 50), "← 뒤로", true)) { PlayerPrefs.Save(); m_ConfirmDelete = false; m_Page = Page.Main; }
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
            KeyCap.Label(r, text, s_Label); // 바꾼 키 이름으로, [F]는 키 그림으로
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
