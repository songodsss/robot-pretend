using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// AI 동료 (호스트가 움직인다, 외부 AI 없이 게임 규칙으로만).
    /// - 빈자리 채우기: 방장 설정을 켜면 사람이 4명보다 적을 때 남은 자리를 AI가 채운다.
    /// - 이어받기 (늘 켜짐): 플레이 중에 누가 나가면 그 사람의 로봇을 AI가 그대로 이어받고, 누가 들어오면 그 로봇을 돌려준다.
    /// AI는 명령을 받지 않고 사람처럼 스스로 할 일을 고르며, 무엇을 할지 동료에게만 짧게 말한다 (무전).
    /// </summary>
    public class CoopBots : NetworkBehaviour
    {
        public static CoopBots Instance { get; private set; }
        const string PrefKey = "ai_fill";
        public const int TeamSize = 4;

        /// <summary>방장 설정: AI 동료로 빈자리 채우기.</summary>
        public static bool Enabled
        {
            get => PlayerPrefs.GetInt(PrefKey, 0) == 1;
            set { PlayerPrefs.SetInt(PrefKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        readonly List<RobotPlayer> m_Bots = new List<RobotPlayer>(); // 빈자리를 채운 AI (이어받은 로봇은 아님)
        float m_NextSync;
        int m_ChapterSeen = -1;
        float m_ChapterStartedAt;
        int m_BotDeliveries;
        readonly HashSet<ulong> m_SeenClients = new HashSet<ulong>();
        readonly Dictionary<ulong, float> m_SayReadyAt = new Dictionary<ulong, float>();

        // 무전 (내 화면)
        const float LineSeconds = 12f;
        struct Line { public string text; public float at; }
        readonly List<Line> m_Lines = new List<Line>();

        /// <summary>서버: 이번 챕터가 시작된 지 몇 초 (AI가 단말기를 너무 일찍 보지 않게).</summary>
        public float ChapterSeconds => Time.time - m_ChapterStartedAt;

        void Awake() { Instance = this; }
        public override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }

        public override void OnNetworkSpawn()
        {
            var nm = NetworkManager.Singleton;
            m_SeenClients.Clear(); m_FirstSeen.Clear(); m_Claims.Clear(); m_Bots.Clear();
            if (!HostMigration.KeepProgress) ForceFill = false;
            if (IsServer && nm != null) nm.OnClientDisconnectCallback += OnClientLeft;
        }

        public override void OnNetworkDespawn()
        {
            var nm = NetworkManager.Singleton;
            if (nm != null) nm.OnClientDisconnectCallback -= OnClientLeft;
        }

        void OnClientLeft(ulong clientId) { m_NextSync = 0f; m_SeenClients.Remove(clientId); m_FirstSeen.Remove(clientId); m_Claims.Remove(clientId); }

        /// <summary>방장을 이어받은 방: 예전 방장이 빈자리 AI를 켜 두었으면 내 설정과 상관없이 이 판 동안 이어 간다.</summary>
        public static bool ForceFill;
        readonly Dictionary<ulong, float> m_FirstSeen = new Dictionary<ulong, float>();
        readonly Dictionary<ulong, int> m_Claims = new Dictionary<ulong, int>(); // 접속 번호 → 예전 자리

        /// <summary>방장이 바뀐 방에 다시 들어온 사람: "내 자리는 여기였어".</summary>
        public void ClaimSeat(int slot) => ClaimSeatRpc((byte)Mathf.Clamp(slot, 0, 3));

        [Rpc(SendTo.Server)]
        void ClaimSeatRpc(byte slot, RpcParams rpcParams = default)
        {
            if (slot > 3) return;
            ulong cid = rpcParams.Receive.SenderClientId;
            m_Claims[cid] = slot;
            RobotPlayer mine = null, there = null;
            foreach (var p in RobotPlayer.All)
            {
                if (p == null) continue;
                if (!p.IsBot && p.OwnerClientId == cid) mine = p;
                else if (p.Slot == slot) there = p;
            }
            if (mine == null || mine.Slot == slot) return;
            if (there != null && there.IsStandIn) return; // 내 로봇을 AI가 움직이는 중: ServerTakeOver가 돌려준다
            if (there != null && m_Claims.TryGetValue(there.OwnerClientId, out int c) && c == slot && !there.IsBot) return;
            if (there != null) there.ServerSetSeat(mine.Slot);
            mine.ServerSetSeat(slot);
        }

        void Update()
        {
            if (!IsSpawned || !IsServer) return;
            int ch = ChapterDirector.Current;
            if (ch != m_ChapterSeen) { m_ChapterSeen = ch; m_ChapterStartedAt = Time.time; m_BotDeliveries = 0; }
            ServerTakeOver(); // 매 프레임: 나간 사람의 로봇이 잠깐이라도 멈춰 서지 않게
            if (Time.time >= m_NextSync) { m_NextSync = Time.time + 2f; ServerSync(); }
        }

        // ---------------- 서버: 이어받기 ----------------

        void ServerTakeOver()
        {
            var d = ChapterDirector.Instance;
            bool playing = d != null && d.IsPlaying;
            ulong host = NetworkManager.ServerClientId;
            for (int i = RobotPlayer.All.Count - 1; i >= 0; i--)
            {
                var p = RobotPlayer.All[i];
                if (p == null || p.IsBot) continue;
                // 나간 사람: 로봇은 서버에게 돌아왔는데 번호는 그 사람 것
                if (p.OwnerClientId == host && RobotPlayer.Local != null && p != RobotPlayer.Local)
                {
                    if (playing) { p.ServerBecomeStandIn(); Say(p, "나 연결이 끊겼어. 잠깐 내가 알아서 움직일게", true); }
                    else if (p.NetworkObject != null && p.NetworkObject.IsSpawned) p.NetworkObject.Despawn(true);
                }
            }
            // 새로 들어온 사람: 이어받은 로봇이 있으면 그 로봇을 돌려준다
            foreach (var p in new List<RobotPlayer>(RobotPlayer.All))
            {
                if (p == null || p.IsBot || p.OwnerClientId == host || m_SeenClients.Contains(p.OwnerClientId)) continue;
                // 방장이 바뀐 직후에는 여럿이 한꺼번에 돌아온다: 누가 어느 자리였는지 들을 때까지 잠깐 기다린다
                bool claimed = m_Claims.TryGetValue(p.OwnerClientId, out int claim);
                if (HostMigration.WaitingForFriends && !claimed)
                {
                    if (!m_FirstSeen.TryGetValue(p.OwnerClientId, out float seen)) m_FirstSeen[p.OwnerClientId] = seen = Time.time;
                    if (Time.time - seen < 2f) continue;
                }
                m_SeenClients.Add(p.OwnerClientId);
                RobotPlayer seat = null;
                foreach (var q in RobotPlayer.All) if (q != null && q.IsStandIn && (seat == null || claimed && q.Slot == claim)) seat = q;
                if (seat == null) continue;
                ulong cid = p.OwnerClientId;
                if (p.NetworkObject != null && p.NetworkObject.IsSpawned) p.NetworkObject.Despawn(true);
                seat.ServerReturnTo(cid);
                m_SeenClients.Add(cid);
                Say(seat, "다시 연결됐어. 이제 내가 직접 할게", true);
            }
        }

        // ---------------- 서버: 빈자리 채우기 ----------------

        /// <summary>서버: 사람 수에 맞춰 AI 동료를 늘리거나 줄인다. 챕터 시작 때도 부른다.</summary>
        public void ServerSync()
        {
            if (!IsServer) return;
            m_Bots.RemoveAll(b => b == null || !b.IsSpawned);
            var d = ChapterDirector.Instance;
            bool playing = d != null && d.IsPlaying;
            int standIns = 0;
            foreach (var p in RobotPlayer.All) if (p != null && p.IsStandIn) standIns++;
            int want = (Enabled || ForceFill) && playing ? Mathf.Max(0, TeamSize - RobotPlayer.HumanCount - standIns) : 0;
            while (m_Bots.Count > want)
            {
                // 새로 온 사람과 자리가 겹치는 AI부터 비킨다
                int at = m_Bots.FindIndex(x => RobotPlayer.All.Exists(p => p != null && p != x && p.Slot == x.Slot));
                if (at < 0) at = m_Bots.Count - 1;
                var b = m_Bots[at];
                m_Bots.RemoveAt(at);
                Part.ServerDropAllHeldBy(b.PlayerId);
                if (b.NetworkObject != null && b.NetworkObject.IsSpawned) b.NetworkObject.Despawn(true);
            }
            while (m_Bots.Count < want)
            {
                byte index = 1;
                while (m_Bots.Exists(b => b.BotIndex == index)) index++;
                var prefab = NetworkManager.Singleton != null ? NetworkManager.Singleton.NetworkConfig.PlayerPrefab : null;
                if (prefab == null) return;
                // 사람 곁에서 나타난다 (보이지 않는 뒤쪽)
                Vector3 pos = Vector3.zero; float yaw = 0f;
                foreach (var h in RobotPlayer.All)
                    if (h != null && !h.IsBot) { pos = h.transform.position - h.transform.forward * (1.5f + index) + h.transform.right * (index - 2); yaw = h.transform.eulerAngles.y; break; }
                var go = Instantiate(prefab, pos + Vector3.up * 0.3f, Quaternion.Euler(0f, yaw, 0f));
                var rp = go.GetComponent<RobotPlayer>();
                var no = go.GetComponent<NetworkObject>();
                if (rp == null || no == null) { Destroy(go); return; }
                rp.ServerInitBot(index);
                no.Spawn(true);
                m_Bots.Add(rp);
            }
        }

        /// <summary>서버: 기지로 돌아갈 때 등 AI를 모두 치운다.</summary>
        public void ServerClear()
        {
            foreach (var b in m_Bots) if (b != null && b.NetworkObject != null && b.NetworkObject.IsSpawned) { Part.ServerDropAllHeldBy(b.PlayerId); b.NetworkObject.Despawn(true); }
            m_Bots.Clear();
            // 이어받은 로봇도 기지에서는 치운다 (돌아오면 새 로봇으로)
            foreach (var p in new List<RobotPlayer>(RobotPlayer.All))
                if (p != null && p.IsStandIn && p.NetworkObject != null && p.NetworkObject.IsSpawned) { Part.ServerDropAllHeldBy(p.PlayerId); p.NetworkObject.Despawn(true); }
        }

        // ---------------- 서버: 부품 나눠 맡기 ----------------

        /// <summary>서버: AI가 부품을 하나 더 맡아도 되는가. 사람 몫을 남겨 두려고 AI 수만큼의 몫만 가져온다
        /// (이어받은 AI는 나간 사람 몫까지).</summary>
        public bool MayTakePart()
        {
            int total = Part.CountFor(ChapterDirector.Current);
            int ai = 0, all = 0, carrying = 0;
            foreach (var p in RobotPlayer.All)
            {
                if (p == null) continue;
                all++;
                if (!p.IsBot) continue;
                ai++;
                if (Part.HeldBy(p.PlayerId) != null) carrying++;
            }
            if (ai == 0) return false;
            if (ai >= all) return true; // 사람이 없다 (모두 나감): 끝까지 해낸다
            int share = Mathf.CeilToInt(total * ai / (float)Mathf.Max(1, all));
            return m_BotDeliveries + carrying < Mathf.Max(1, share);
        }

        public void ServerBotDelivered() { m_BotDeliveries++; }

        // ---------------- 서버: 두드리기 ----------------

        /// <summary>서버: 사람이 두드렸다. 곁에 있는 AI는 사람처럼 똑같이 두드려 대답한다.</summary>
        public static void ServerHeardKnock(RobotPlayer who)
        {
            if (who == null || who.IsBot) return;
            foreach (var p in RobotPlayer.All)
            {
                if (p == null || !p.IsBot || p.Suspicion == null || p.Suspicion.IsDetained || p.IsBrainwashed) continue;
                if ((p.transform.position - who.transform.position).sqrMagnitude > 12f * 12f) continue;
                var b = p.GetComponent<BotBrain>();
                if (b != null) b.HeardKnock(who);
            }
        }

        // ---------------- 무전 (동료에게만 보이는 짧은 말) ----------------

        /// <summary>서버: AI가 동료에게 말한다. 같은 AI가 너무 자주 말하지 않게 쉬는 시간을 둔다.</summary>
        public static void Say(RobotPlayer bot, string text, bool force = false)
        {
            var c = Instance;
            if (c == null || !c.IsServer || bot == null || string.IsNullOrEmpty(text)) return;
            if (!force && c.m_SayReadyAt.TryGetValue(bot.PlayerId, out var t) && Time.time < t) return;
            c.m_SayReadyAt[bot.PlayerId] = Time.time + 5f;
            c.RadioRpc($"{bot.TeamName}: {text}");
        }

        [Rpc(SendTo.Everyone)]
        void RadioRpc(string text)
        {
            m_Lines.Add(new Line { text = text, at = Time.time });
            if (m_Lines.Count > 4) m_Lines.RemoveAt(0);
        }

        void OnGUI()
        {
            if (RobotPlayer.Local == null || ChapterDirector.Instance == null || !ChapterDirector.Instance.IsPlaying) return;
            if (KeyBindMenu.IsOpen || FactoryMap.IsOpen || CutscenePlayer.Playing || MemoryVisual.Holding) return;
            // 왼쪽 아래 내 상태 칸과 할당량 칸 바로 위에, GameHud와 같은 세로 1080 기준으로 쌓는다 (새 말이 아래)
            float scale = Screen.height / 1080f;
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float y = 1080f - 262f;
            for (int i = m_Lines.Count - 1; i >= 0; i--)
            {
                float left = LineSeconds - (Time.time - m_Lines[i].at);
                if (left <= 0f) continue;
                float a = Mathf.Clamp01(left);
                y -= 56f;
                var prev = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, a);
                ConnectionMenu.PanelBox(new Rect(18f, y, 440f, 52f));
                GUI.color = prev;
                ConnectionMenu.Label(new Rect(30f, y + 2f, 416f, 48f), m_Lines[i].text, 18, TextAnchor.MiddleLeft, new Color(0.5f, 0.85f, 1f, a));
            }
            GUI.matrix = old;
        }
    }
}
