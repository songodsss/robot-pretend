using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// AI 동료로 빈자리 채우기: 사람이 4명보다 적으면 남은 자리를 AI 로봇이 채운다 (방장이 켜고 끈다).
    /// 명령 키(기본 C)로 가리킨 것에 따라: 부품 = 이거 옮겨, 장치 = 저거 눌러, 바닥 = 여기 지켜, 로봇/허공 = 따라와.
    /// 명령을 받은 AI에게 한 번 더 가리키고 누르면 명령을 풀고 원래 일로 돌아간다.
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

        readonly List<RobotPlayer> m_Bots = new List<RobotPlayer>();
        float m_NextSync;
        string m_Toast; float m_ToastUntil;
        Vector3 m_PingPos; float m_PingUntil;

        void Awake() { Instance = this; }
        public override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }

        void Update()
        {
            if (!IsSpawned) return;
            if (IsServer && Time.time >= m_NextSync) { m_NextSync = Time.time + 2f; ServerSync(); }
            if (GameInput.Pressed(GameInput.Act.Command)) LocalCommand();
        }

        // ---------------- 서버: 빈자리 채우기 ----------------

        /// <summary>서버: 사람 수에 맞춰 AI 동료를 늘리거나 줄인다. 챕터 시작 때도 부른다.</summary>
        public void ServerSync()
        {
            if (!IsServer) return;
            m_Bots.RemoveAll(b => b == null || !b.IsSpawned);
            var d = ChapterDirector.Instance;
            bool playing = d != null && d.IsPlaying;
            int want = Enabled && playing ? Mathf.Max(0, TeamSize - RobotPlayer.HumanCount) : 0;
            while (m_Bots.Count > want)
            {
                var b = m_Bots[m_Bots.Count - 1];
                m_Bots.RemoveAt(m_Bots.Count - 1);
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
        }

        // ---------------- 명령 ----------------

        void LocalCommand()
        {
            var me = RobotPlayer.Local;
            var cam = Camera.main;
            var d = ChapterDirector.Instance;
            if (me == null || cam == null || d == null || !d.IsPlaying || KeyBindMenu.IsOpen) return;
            bool anyBot = false;
            foreach (var p in RobotPlayer.All) if (p != null && p.IsBot) anyBot = true;
            if (!anyBot) { Show("AI 동료가 없어요 (방장이 환경 설정에서 \"AI 동료로 빈자리 채우기\"를 켜면 생겨요)"); return; }

            var ray = new Ray(cam.transform.position, cam.transform.forward);
            Vector3 point = ray.origin + ray.direction * 4f;
            byte kind = (byte)BotBrain.Order.Follow;
            ulong partId = ulong.MaxValue, botId = 0;
            if (Physics.Raycast(ray, out var hit, 30f, ~0, QueryTriggerInteraction.Ignore))
            {
                point = hit.point;
                var bot = hit.collider.GetComponentInParent<RobotPlayer>();
                var part = hit.collider.GetComponentInParent<Part>();
                if (bot != null && bot.IsBot) { botId = bot.PlayerId; kind = (byte)BotBrain.Order.Follow; }
                else if (part != null && part.CanBeGrabbed) { partId = part.NetworkObjectId; kind = (byte)BotBrain.Order.Carry; }
                else if (NearDevice(hit.point)) kind = (byte)BotBrain.Order.Press;
                else if (hit.normal.y > 0.6f) kind = (byte)BotBrain.Order.Guard;
            }
            // 부품은 콜라이더가 꺼져 있을 수 있어서 가리킨 곳 근처도 본다
            if (kind != (byte)BotBrain.Order.Carry)
                foreach (var part in Part.All)
                    if (part != null && part.CanBeGrabbed && Vector3.Cross(ray.direction, part.transform.position - ray.origin).magnitude < 0.5f
                        && Vector3.Dot(ray.direction, part.transform.position - ray.origin) is float t && t > 0f && t < 12f)
                    { partId = part.NetworkObjectId; kind = (byte)BotBrain.Order.Carry; point = part.transform.position; break; }
            m_PingPos = point; m_PingUntil = Time.time + 1.5f;
            CommandRpc(kind, point, partId, botId);
        }

        static readonly List<Vector3> s_Dev = new List<Vector3>();
        static bool NearDevice(Vector3 p)
        {
            CoopControl.BotDevices(s_Dev);
            foreach (var v in s_Dev) if ((v - p).sqrMagnitude < 2.5f * 2.5f) return true;
            return false;
        }

        [Rpc(SendTo.Server)]
        void CommandRpc(byte kind, Vector3 point, ulong partId, ulong botId, RpcParams rp = default)
        {
            ulong sender = rp.Receive.SenderClientId;
            RobotPlayer commander = null;
            foreach (var p in RobotPlayer.All) if (p != null && !p.IsBot && p.PlayerId == sender) commander = p;
            if (commander == null) return;

            // 누구에게: 가리킨 AI → 명령 없는 가장 가까운 AI → 가장 가까운 AI
            RobotPlayer target = null;
            foreach (var p in RobotPlayer.All) if (p != null && p.IsBot && p.PlayerId == botId) target = p;
            if (target != null)
            {
                var tb = target.GetComponent<BotBrain>();
                if (tb != null && tb.CurrentOrder != BotBrain.Order.None)
                {
                    tb.ClearOrder();
                    ReplyRpc(sender, $"{target.UnitName}: 명령 해제. 작업으로 복귀합니다");
                    return;
                }
            }
            if (target == null) target = Nearest(commander.transform.position, true) ?? Nearest(commander.transform.position, false);
            var brain = target != null ? target.GetComponent<BotBrain>() : null;
            if (brain == null) return;

            Part part = null;
            if (partId != ulong.MaxValue && NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(partId, out var no)) part = no.GetComponent<Part>();
            var order = (BotBrain.Order)kind;
            if (order == BotBrain.Order.Carry && part == null) order = BotBrain.Order.Guard;
            brain.Command(order, commander.PlayerId, point, part);
            string what = order switch
            {
                BotBrain.Order.Follow => "따라갑니다",
                BotBrain.Order.Guard => "이 자리를 지킵니다",
                BotBrain.Order.Press => "장치를 조작합니다",
                BotBrain.Order.Carry => part != null && part.heavy ? $"{part.DisplayName}을(를) 같이 듭니다" : $"{(part != null ? part.DisplayName : "부품")}을(를) 조합대로 옮깁니다",
                _ => "알겠습니다",
            };
            ReplyRpc(sender, $"{target.UnitName}: {what}");
        }

        RobotPlayer Nearest(Vector3 pos, bool idleOnly)
        {
            RobotPlayer best = null; float bd = float.MaxValue;
            foreach (var p in RobotPlayer.All)
            {
                if (p == null || !p.IsBot || p.Suspicion == null || p.Suspicion.IsDetained || p.IsBrainwashed) continue;
                var b = p.GetComponent<BotBrain>();
                if (idleOnly && (b == null || b.CurrentOrder != BotBrain.Order.None)) continue;
                float d = (p.transform.position - pos).sqrMagnitude;
                if (d < bd) { bd = d; best = p; }
            }
            return best;
        }

        [Rpc(SendTo.Everyone)]
        void ReplyRpc(ulong target, string text)
        {
            var me = RobotPlayer.Local;
            if (me == null || me.PlayerId != target) return;
            Show(text);
        }

        void Show(string text) { m_Toast = text; m_ToastUntil = Time.time + 3.5f; }

        void OnGUI()
        {
            if (RobotPlayer.Local != null && ChapterDirector.Instance != null && ChapterDirector.Instance.IsPlaying)
            {
                int bots = 0;
                foreach (var p in RobotPlayer.All) if (p != null && p.IsBot) bots++;
                if (bots > 0)
                    ConnectionMenu.Label(new Rect(20, Screen.height - 64, 520, 30), $"<color=#7fd8ff>AI 동료 {bots}</color>  C: 가리키고 명령 (부품 = 옮겨, 장치 = 눌러, 바닥 = 지켜, 그 밖 = 따라와)", 15, TextAnchor.MiddleLeft, new Color(0.8f, 0.85f, 0.9f));
            }
            if (Time.time < m_ToastUntil && !string.IsNullOrEmpty(m_Toast))
                ConnectionMenu.Label(new Rect(0, Screen.height * 0.70f, Screen.width, 40), $"<color=#7fd8ff>{m_Toast}</color>", 22, TextAnchor.MiddleCenter);
            if (Time.time < m_PingUntil)
            {
                var cam = Camera.main;
                if (cam == null) return;
                Vector3 s = cam.WorldToScreenPoint(m_PingPos);
                if (s.z > 0f) ConnectionMenu.Label(new Rect(s.x - 40, Screen.height - s.y - 20, 80, 40), "<color=#7fd8ff>◆</color>", 26, TextAnchor.MiddleCenter);
            }
        }
    }
}
