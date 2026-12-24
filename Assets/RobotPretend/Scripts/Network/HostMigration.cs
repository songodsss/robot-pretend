using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 방장이 나가도 남은 사람끼리 이어서 한다.
    ///
    /// 흐름
    /// 1) 손님 컴퓨터는 접속해 있는 동안 로봇들의 상태를 0.5초마다 적어 둔다 (끊기면 로봇이 사라지므로).
    ///    공장 쪽 상태(챕터, 단서, 부품, 장치)는 맵에 놓인 물건에 남아 있어서 끊긴 순간에 읽는다.
    /// 2) 방장과 끊기면 남은 사람 중 한 명이 새 방장이 된다.
    ///    - Steam: 로비 주인이 저절로 넘어간 사람. 방을 다 열면 로비에 "rp_host"를 적고, 다른 사람은 그걸 보고 들어온다.
    ///    - IP: 방장이 미리 나눠 준 명단(ChapterDirector.Roster)에서 자리 번호가 앞선 사람부터.
    /// 3) 새 방장은 적어 둔 상태로 방을 다시 연다. 아직 안 돌아온 사람의 로봇은 AI가 움직이다가, 그 사람이 들어오면 돌려준다 (CoopBots).
    ///
    /// 그대로 이어지는 것: 챕터, 12분 시계, 단서, 부품, 장치, 의심 게이지, 푼 몸, 자리와 번호.
    /// 처음부터 다시 하는 것: 경비 로봇의 위치(초소로), 작업대 배정, 챕터 1 훈련 진행.
    /// </summary>
    public class HostMigration : MonoBehaviour
    {
        const float GiveUpAfterSteam = 90f; // Steam이 끊긴 방장을 알아채는 데 시간이 걸릴 수 있다
        const float GiveUpAfterIp = 75f;
        const float OldHostTry = 4f, NewHostTry = 12f;
        const float FriendsGrace = 25f;

        /// <summary>방장과 끊겨서 이어받는 중 (메뉴 대신 안내를 띄운다).</summary>
        public static bool Active { get; private set; }
        /// <summary>새 방장: 상태를 되돌리는 중이거나 막 되돌렸다. 이때 챕터 장치들은 처음 상태로 되돌리지 않는다.</summary>
        public static bool KeepProgress => s_TakingOver || Time.frameCount <= s_SettleFrame;
        /// <summary>새 방장: 친구들이 다시 들어올 시간을 주는 중.</summary>
        public static bool WaitingForFriends => Time.time < s_GraceUntil;
        /// <summary>이 방은 내가 이어받은 방이다.</summary>
        public static bool TookOver { get; private set; }
        /// <summary>내가 스스로 타이틀로 나가는 중 (이어받기를 시작하지 않는다).</summary>
        public static bool Leaving { get; private set; }
        /// <summary>끊긴 순간의 게임 시계. 이어받을 때까지 멈춰 있다.</summary>
        public static double FrozenNow { get; private set; }

        static HostMigration s_I;
        static bool s_TakingOver;
        static int s_SettleFrame = -1;
        static float s_GraceUntil = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Active = TookOver = Leaving = s_TakingOver = false;
            s_SettleFrame = -1; s_GraceUntil = -1f;
            GameClock.ServerOffset = 0;
            if (s_I != null) return;
            var go = new GameObject("HostMigration");
            DontDestroyOnLoad(go);
            s_I = go.AddComponent<HostMigration>();
        }

        // ---------------- 적어 두기 ----------------

        class PlayerShot
        {
            public ulong identity;
            public int slot;
            public bool local, fillBot;
            public Vector3 pos;
            public float yaw;
            public ushort body;
            public Dictionary<string, object> player, suspicion;
        }
        class Shot { public float at; public readonly List<PlayerShot> players = new List<PlayerShot>(); }

        Shot m_Last, m_Before;
        double m_LastNow;
        readonly List<(NetworkBehaviour on, Dictionary<string, object> values)> m_Scene = new List<(NetworkBehaviour, Dictionary<string, object>)>();
        string m_Roster = "";
        int m_MySlot;
        string m_Status = "";
        bool m_GaveUp;

        // 로봇에서 되살리지 않는 값: 번호와 자리는 따로 정하고, 끌고 가던 경비는 초소로 돌아간다
        static readonly HashSet<string> SkipPlayer = new HashSet<string> { "m_BotIndex", "m_Identity", "m_StandIn", "m_Seat", "m_Flags", "m_Flags2", "m_Carry", "m_Captor", "m_Seen", "m_SeenByGuard" };
        static readonly HashSet<string> SkipScene = new HashSet<string> { "m_ClockOffset", "m_Roster" };

        void Update()
        {
            var nm = NetworkManager.Singleton;
            if (Active)
            {
                if (GameInput.EscapePressed) m_GaveUp = true;
                return;
            }
            if (nm == null || !nm.IsListening)
            {
                if (GameClock.ServerOffset != 0) GameClock.ServerOffset = 0;
                TookOver = false;
                m_Last = m_Before = null;
                return;
            }
            if (nm.IsServer || !nm.IsConnectedClient) return;
            var d = ChapterDirector.Instance;
            if (d == null || !d.IsSpawned || RobotPlayer.Local == null) return;
            m_LastNow = GameClock.Now;
            if (m_Last != null && Time.unscaledTime - m_Last.at < 0.5f) return;
            m_Before = m_Last;
            m_Last = TakeShot();
            m_Roster = d.Roster;
            m_MySlot = RobotPlayer.Local.Slot;
        }

        static Shot TakeShot()
        {
            var shot = new Shot { at = Time.unscaledTime };
            foreach (var p in RobotPlayer.All)
            {
                if (p == null || !p.IsSpawned) continue;
                shot.players.Add(new PlayerShot
                {
                    identity = p.IdentityRaw, slot = p.Slot, local = p == RobotPlayer.Local, fillBot = p.BotIndex > 0,
                    pos = p.transform.position, yaw = p.transform.eulerAngles.y, body = p.Body,
                    player = Read(p, SkipPlayer), suspicion = Read(p.Suspicion, SkipPlayer),
                });
            }
            return shot;
        }

        /// <summary>방장과 끊겼을 때 부른다. 이어받기를 시작했으면 (또는 이미 하는 중이면) true.</summary>
        public static bool OnLostHost()
        {
            if (Active) return true;
            if (Leaving) return false;
            return s_I != null && s_I.Begin();
        }

        /// <summary>게임 중 메뉴: 방에서 나가 타이틀로. 방장이면 남은 사람끼리 이어받는다.</summary>
        public static void LeaveToTitle()
        {
            if (s_I == null || Active || Leaving) return;
            Leaving = true;
            s_I.StartCoroutine(s_I.Leave());
        }

        IEnumerator Leave()
        {
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.IsListening) nm.Shutdown();
            yield return Stopped(nm);
            if (SteamLobby.Instance != null) SteamLobby.Instance.OnSessionEnded(); // 로비에서도 나가야 Steam이 다음 방장을 정한다
            m_Last = m_Before = null;
            VoiceFiles.Stop(); VoiceFiles.StopText(); VoiceFiles.StopMemory(); // 듣던 녹음이 타이틀까지 따라오지 않게
            Leaving = false;
            ConnectionMenu.ShowStatus("");
        }

        bool Begin()
        {
            if (m_Last == null || Time.unscaledTime - m_Last.at > 5f) return false;
            var dir = ChapterDirector.Instance;
            if (dir != null && dir.Chapter == Ch10Control.Chapter && dir.CurrentState == ChapterDirector.State.Escaped) return false; // 엔딩을 보는 중: 끊지 않는다
            // 방장이 나가면서 로봇이 먼저 사라졌을 수 있다: 바로 앞에 적은 것이 더 온전하면 그걸 쓴다
            if (m_Before != null && m_Before.players.Count > m_Last.players.Count) m_Last = m_Before;
            bool hasMe = false;
            foreach (var p in m_Last.players) hasMe |= p.local;
            if (!hasMe) return false;
            m_Scene.Clear();
            foreach (var nb in FindObjectsByType<NetworkBehaviour>(FindObjectsSortMode.None))
                if (IsSceneState(nb)) m_Scene.Add((nb, Read(nb, SkipScene)));
            FrozenNow = m_LastNow;
            m_GaveUp = false;
            m_Status = "이어받을 준비를 하는 중...";
            Active = true;
            if (CutscenePlayer.Playing) CutscenePlayer.Stop();
            StartCoroutine(Run());
            return true;
        }

        static bool IsSceneState(NetworkBehaviour nb) =>
            nb is ChapterDirector || nb is ClueDirector || nb is Part || nb is CoopControl || nb is FirmwareUpdate
            || nb is Ch5Control || nb is Ch6Control || nb is Ch7Control || nb is Ch8Control || nb is Ch9Control || nb is Ch10Control;

        // ---------------- 네트워크 값 읽고 쓰기 ----------------

        static readonly Dictionary<System.Type, FieldInfo[]> s_Fields = new Dictionary<System.Type, FieldInfo[]>();
        static FieldInfo[] Fields(System.Type t)
        {
            if (s_Fields.TryGetValue(t, out var f)) return f;
            var list = new List<FieldInfo>();
            foreach (var x in t.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
                if (typeof(NetworkVariableBase).IsAssignableFrom(x.FieldType)) list.Add(x);
            return s_Fields[t] = list.ToArray();
        }

        static Dictionary<string, object> Read(NetworkBehaviour nb, HashSet<string> skip)
        {
            var d = new Dictionary<string, object>();
            if (nb == null) return d;
            foreach (var f in Fields(nb.GetType()))
                if (!skip.Contains(f.Name) && Get(f.GetValue(nb)) is object v) d[f.Name] = v;
            return d;
        }

        static void Write(NetworkBehaviour nb, Dictionary<string, object> values)
        {
            if (nb == null) return;
            foreach (var f in Fields(nb.GetType()))
                if (values.TryGetValue(f.Name, out var v)) Set(f.GetValue(nb), v);
        }

        static object Get(object v)
        {
            switch (v)
            {
                case NetworkVariable<bool> x: return x.Value;
                case NetworkVariable<byte> x: return x.Value;
                case NetworkVariable<ushort> x: return x.Value;
                case NetworkVariable<int> x: return x.Value;
                case NetworkVariable<ulong> x: return x.Value;
                case NetworkVariable<float> x: return x.Value;
                case NetworkVariable<double> x: return x.Value;
                case NetworkVariable<Vector3> x: return x.Value;
                case NetworkVariable<FixedString128Bytes> x: return x.Value;
                case NetworkList<double> x: { var a = new double[x.Count]; for (int i = 0; i < a.Length; i++) a[i] = x[i]; return a; }
                case NetworkList<ulong> x: { var a = new ulong[x.Count]; for (int i = 0; i < a.Length; i++) a[i] = x[i]; return a; }
                default: return null;
            }
        }

        static void Set(object v, object to)
        {
            switch (v)
            {
                case NetworkVariable<bool> x: x.Value = (bool)to; break;
                case NetworkVariable<byte> x: x.Value = (byte)to; break;
                case NetworkVariable<ushort> x: x.Value = (ushort)to; break;
                case NetworkVariable<int> x: x.Value = (int)to; break;
                case NetworkVariable<ulong> x: x.Value = (ulong)to; break;
                case NetworkVariable<float> x: x.Value = (float)to; break;
                case NetworkVariable<double> x: x.Value = (double)to; break;
                case NetworkVariable<Vector3> x: x.Value = (Vector3)to; break;
                case NetworkVariable<FixedString128Bytes> x: x.Value = (FixedString128Bytes)to; break;
                case NetworkList<double> x: { var a = (double[])to; if (a.Length == x.Count) for (int i = 0; i < a.Length; i++) x[i] = a[i]; break; }
                case NetworkList<ulong> x: { var a = (ulong[])to; if (a.Length == x.Count) for (int i = 0; i < a.Length; i++) x[i] = a[i]; break; }
            }
        }

        // ---------------- 새 방장 찾기 ----------------

        IEnumerator Run()
        {
            var nm = NetworkManager.Singleton;
            var steam = SteamLobby.Instance;
            bool bySteam = steam != null && steam.UsingSteam;
            float deadline = Time.unscaledTime + (bySteam ? GiveUpAfterSteam : GiveUpAfterIp);
            yield return Stopped(nm);
            if (bySteam) yield return RunSteam(nm, steam, deadline);
            else yield return RunIp(nm, deadline);

            if (nm != null && nm.IsListening && (nm.IsServer || Joined(nm)) && !m_GaveUp)
            {
                if (!nm.IsServer && CoopBots.Instance != null) CoopBots.Instance.ClaimSeat(m_MySlot);
                Active = false;
                m_Last = m_Before = null;
                yield break;
            }
            // 못 이어받았거나 그만뒀다: 메뉴로
            if (nm != null && nm.IsListening) nm.Shutdown();
            yield return Stopped(nm);
            Active = false;
            m_Last = m_Before = null;
            if (steam != null) steam.OnSessionEnded();
            ConnectionMenu.ShowStatus(m_GaveUp ? "" : "방을 이어받지 못했어요. 방장이 '작업 재개'로 다시 열면 이어서 할 수 있어요.");
        }

        static IEnumerator Stopped(NetworkManager nm)
        {
            yield return null;
            while (nm != null && (nm.IsListening || nm.ShutdownInProgress)) yield return null;
            yield return null;
        }

        static bool Joined(NetworkManager nm) =>
            nm != null && nm.IsConnectedClient && !nm.IsServer && RobotPlayer.Local != null
            && ChapterDirector.Instance != null && ChapterDirector.Instance.IsSpawned;

        /// <summary>접속을 시작한 뒤 들어가질 때까지 기다린다. 안 되면 깨끗이 끊는다.</summary>
        IEnumerator WaitJoin(NetworkManager nm, float seconds)
        {
            float until = Time.unscaledTime + seconds;
            while (Time.unscaledTime < until && nm.IsListening && !Joined(nm) && !m_GaveUp) yield return null;
            if (Joined(nm)) yield break;
            if (nm.IsListening) nm.Shutdown();
            yield return Stopped(nm);
        }

        IEnumerator RunSteam(NetworkManager nm, SteamLobby steam, float deadline)
        {
            while (Time.unscaledTime < deadline && !m_GaveUp)
            {
                switch (steam.NextRole())
                {
                    case SteamLobby.MigrationRole.None: yield break;
                    case SteamLobby.MigrationRole.Host:
                        m_Status = "내가 방장을 이어받는 중...";
                        yield return TakeOver(nm);
                        if (nm.IsServer) { steam.AnnounceAsHost(); yield break; }
                        break;
                    case SteamLobby.MigrationRole.Join:
                        m_Status = "새 방장에게 다시 접속하는 중...";
                        if (steam.ConnectToOwner(nm)) yield return WaitJoin(nm, NewHostTry);
                        if (Joined(nm)) yield break;
                        break;
                    default: m_Status = "누가 방장을 이어받을지 정하는 중..."; break;
                }
                yield return new WaitForSecondsRealtime(0.5f);
            }
        }

        IEnumerator RunIp(NetworkManager nm, float deadline)
        {
            var utp = nm.NetworkConfig.NetworkTransport as UnityTransport;
            if (utp == null) yield break;
            string oldHost = utp.ConnectionData.Address;
            ushort port = utp.ConnectionData.Port;

            // 잠깐 끊긴 것뿐일 수 있다: 원래 방장에게 한 번 더
            m_Status = "방장에게 다시 접속해 보는 중...";
            utp.SetConnectionData(oldHost, port);
            if (nm.StartClient()) yield return WaitJoin(nm, OldHostTry);
            if (Joined(nm)) yield break;
            yield return Stopped(nm);

            foreach (var (slot, address) in ParseRoster(m_Roster))
            {
                if (m_GaveUp || Time.unscaledTime > deadline) yield break;
                if (slot == m_MySlot)
                {
                    m_Status = "내가 방장을 이어받는 중...";
                    for (int i = 0; i < 6 && !nm.IsServer && !m_GaveUp; i++)
                    {
                        // 같은 컴퓨터에서 시험할 때: 예전 방장이 쓰던 포트가 비기를 잠깐 기다린다
                        if (i > 0) yield return new WaitForSecondsRealtime(1f);
                        utp.SetConnectionData("127.0.0.1", port, "0.0.0.0");
                        yield return TakeOver(nm);
                    }
                    yield break;
                }
                m_Status = "새 방장에게 다시 접속하는 중...";
                // 방장과 같은 컴퓨터에 있던 사람은 127.0.0.1로 적혀 있다: 다른 컴퓨터에서는 방장의 주소로 찾아간다
                utp.SetConnectionData(IsLoopback(address) ? oldHost : address, port);
                if (nm.StartClient()) yield return WaitJoin(nm, NewHostTry);
                if (Joined(nm)) yield break;
                yield return Stopped(nm);
            }
        }

        static bool IsLoopback(string a) => a == "localhost" || a == "::1" || a.StartsWith("127.");

        static List<(int slot, string address)> ParseRoster(string roster)
        {
            var list = new List<(int, string)>();
            foreach (var one in (roster ?? "").Split(';'))
            {
                int eq = one.IndexOf('=');
                if (eq > 0 && int.TryParse(one.Substring(0, eq), out int slot)) list.Add((slot, one.Substring(eq + 1)));
            }
            list.Sort((a, b) => a.Item1.CompareTo(b.Item1));
            return list;
        }

        /// <summary>서버: 지금 들어와 있는 손님의 "자리=주소;" 명단. Steam이면 로비가 대신하므로 비워 둔다.</summary>
        public static string ServerBuildRoster()
        {
            var nm = NetworkManager.Singleton;
            var utp = nm != null ? nm.NetworkConfig.NetworkTransport as UnityTransport : null;
            if (utp == null) return "";
            var sb = new StringBuilder();
            foreach (var p in RobotPlayer.All)
            {
                if (p == null || p.IsBot || p.OwnerClientId == NetworkManager.ServerClientId) continue;
                string at;
                try { at = utp.GetEndpoint(p.OwnerClientId).ToString(); }
                catch (System.Exception) { continue; } // 막 나간 사람
                int colon = at.LastIndexOf(':');
                if (colon <= 0) continue;
                string one = $"{p.Slot}={at.Substring(0, colon).Trim('[', ']')};";
                if (sb.Length + one.Length < 480) sb.Append(one);
            }
            return sb.ToString();
        }

        // ---------------- 새 방장: 방을 다시 연다 ----------------

        IEnumerator TakeOver(NetworkManager nm)
        {
            SaveGame.ResumeRequested = SaveGame.NewGameRequested = false;
            GameClock.ServerOffset = FrozenNow;
            s_TakingOver = true;
            if (!nm.StartHost())
            {
                s_TakingOver = false;
                GameClock.ServerOffset = 0;
                yield return Stopped(nm);
                yield break;
            }
            try { RestoreScene(); }
            catch (System.Exception e) { Debug.LogException(e); }
            float until = Time.unscaledTime + 3f; // 보통은 방을 여는 순간 내 로봇도 나온다
            while (RobotPlayer.Local == null && Time.unscaledTime < until) yield return null;
            TookOver = true;
            try { RestorePlayers(nm); }
            catch (System.Exception e) { Debug.LogException(e); }
            s_SettleFrame = Time.frameCount + 5;
            s_GraceUntil = Time.time + FriendsGrace;
            s_TakingOver = false;
        }

        void RestoreScene()
        {
            foreach (var (on, values) in m_Scene) if (on != null && on.IsSpawned) Write(on, values);
        }

        void RestorePlayers(NetworkManager nm)
        {
            var d = ChapterDirector.Instance;
            bool lobby = d == null || d.IsInLobby;
            var bodies = new ushort[4];
            var me = RobotPlayer.Local;
            CoopBots.ForceFill = false;
            foreach (var s in m_Last.players)
            {
                bodies[Mathf.Clamp(s.slot, 0, 3)] |= s.body;
                if (s.fillBot) { CoopBots.ForceFill = true; continue; } // 빈자리 AI는 CoopBots가 다시 채운다
                if (s.local)
                {
                    if (me == null) continue;
                    me.ServerAdopt(s.identity, s.slot, false);
                    Write(me, s.player);
                    Write(me.Suspicion, s.suspicion);
                    me.TeleportRpc(s.pos + Vector3.up * 0.05f, s.yaw);
                    continue;
                }
                if (lobby) continue; // 기지에서는 돌아오는 대로 새 로봇으로 들어온다
                var go = Instantiate(nm.NetworkConfig.PlayerPrefab, s.pos + Vector3.up * 0.05f, Quaternion.Euler(0f, s.yaw, 0f));
                var p = go.GetComponent<RobotPlayer>();
                p.ServerAdopt(s.identity, s.slot, true);
                go.GetComponent<NetworkObject>().Spawn(true);
                Write(p, s.player);
                Write(p.Suspicion, s.suspicion);
            }
            if (d != null) d.ServerAfterTakeover(bodies);
        }

        // ---------------- 화면 ----------------

        void OnGUI()
        {
            if (!Active) return;
            GUI.depth = -100;
            float scale = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float w = Screen.width / scale;
            GUI.color = new Color(0f, 0f, 0f, 0.8f);
            GUI.DrawTexture(new Rect(0, 0, w, 1080f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            ConnectionMenu.PanelBox(new Rect(w / 2 - 330, 420, 660, 210));
            ConnectionMenu.Label(new Rect(w / 2 - 310, 440, 620, 50), "방장이 나갔어요 · 이어서 할게요", 32, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.4f));
            ConnectionMenu.Label(new Rect(w / 2 - 310, 500, 620, 40), m_Status, 22, TextAnchor.MiddleCenter);
            ConnectionMenu.Label(new Rect(w / 2 - 310, 570, 620, 40), "[Esc] 그만두고 메뉴로", 18, TextAnchor.MiddleCenter, new Color(0.7f, 0.72f, 0.75f));
        }
    }
}
