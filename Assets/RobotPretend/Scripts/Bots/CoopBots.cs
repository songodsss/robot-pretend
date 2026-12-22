using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// AI 동료로 빈자리 채우기: 사람이 4명보다 적으면 남은 자리를 AI 로봇이 채운다 (방장이 켜고 끈다).
    /// 지휘 신호(기본 C): 짧게 누르면 가리킨 것에 맞는 명령 (부품 = 이거 옮겨, 장치 = 저거 눌러, 바닥 = 여기 지켜, 그 밖 = 따라와).
    /// 길게 누르면 명령 메뉴 (8가지, 휠로 고르고 우클릭으로 받는 대상: 가까운 동료 / 모두 / 한 명). 떼거나 좌클릭하면 보낸다.
    /// 명령을 받은 AI에게 짧게 누르면 명령을 풀고 원래 일로 돌아간다.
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

        public enum Cmd : byte { None, Follow, Guard, Carry, Press, Distract, Rescue, Quota, Resume }
        static readonly string[] CmdNames = { "", "따라와", "여기 지켜", "이거 옮겨", "저거 눌러", "시선 끌어", "동료 구해", "할당량 채워", "원래 일로" };
        static readonly string[] CmdHelp = { "", "나를 따라온다", "가리킨 자리에 서 있는다", "가리킨 부품을 조합대로", "가리킨 장치를 조작", "가리킨 곳에서 소리 내 경비를 부른다", "갇힌 동료를 풀어 준다", "작업대에서 일만 한다", "명령을 풀고 평소대로" };

        struct Aim { public Cmd cmd; public Vector3 point; public ulong partId, botId; public bool hasBox; public Bounds box; public string label; }
        Aim m_Aim;
        bool m_CDown, m_MenuOpen, m_Sent;
        float m_CDownAt;
        int m_Sel = 1;
        int m_Rec;   // 0 = 가까운 동료(가리킨 AI), 1 = 모두, 2+ = 한 명
        readonly List<RobotPlayer> m_BotList = new List<RobotPlayer>();
        const float HoldTime = 0.28f;

        void Awake() { Instance = this; }
        public override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }

        void Update()
        {
            if (!IsSpawned) return;
            if (IsServer && Time.time >= m_NextSync) { m_NextSync = Time.time + 2f; ServerSync(); }
            LocalInput();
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

        // ---------------- 명령 (내 화면) ----------------

        bool CanCommand()
        {
            var d = ChapterDirector.Instance;
            return RobotPlayer.Local != null && Camera.main != null && d != null && d.IsPlaying && !KeyBindMenu.IsOpen && !FactoryMap.IsOpen;
        }

        void LocalInput()
        {
            m_BotList.Clear();
            foreach (var p in RobotPlayer.All) if (p != null && p.IsBot) m_BotList.Add(p);
            m_BotList.Sort((a, b) => a.BotIndex.CompareTo(b.BotIndex));
            bool can = CanCommand();
            if (!can) { m_CDown = false; m_MenuOpen = false; m_Aim = default; return; }
            if (m_BotList.Count > 0 && !m_MenuOpen) m_Aim = ComputeAim();

            bool held = GameInput.Held(GameInput.Act.Command);
            if (held && !m_CDown)
            {
                m_CDown = true; m_CDownAt = Time.time; m_Sent = false;
                if (m_BotList.Count == 0) { Show("AI 동료가 없어요 (방장이 Esc 또는 환경 설정에서 \"AI 동료로 빈자리 채우기\"를 켜면 생겨요)"); m_Sent = true; }
            }
            if (!m_CDown) return;

            if (held && !m_MenuOpen && !m_Sent && Time.time - m_CDownAt >= HoldTime)
            {
                m_MenuOpen = true;
                m_Sel = m_Aim.cmd == Cmd.None ? 1 : (int)m_Aim.cmd;
                m_Rec = 0;
            }
            if (m_MenuOpen)
            {
                float w = GameInput.Scroll;
                if (w > 0.01f) m_Sel = m_Sel <= 1 ? 8 : m_Sel - 1;
                else if (w < -0.01f) m_Sel = m_Sel >= 8 ? 1 : m_Sel + 1;
                if (GameInput.MouseRightPressed) m_Rec = (m_Rec + 1) % (2 + m_BotList.Count);
                if (GameInput.MouseLeftPressed) { Send((Cmd)m_Sel); m_Sent = true; m_MenuOpen = false; }
            }
            if (!held)
            {
                m_CDown = false;
                if (m_MenuOpen) { m_MenuOpen = false; if (!m_Sent) Send((Cmd)m_Sel); }
                else if (!m_Sent) { m_Rec = 0; Send(m_Aim.cmd == Cmd.None ? Cmd.Follow : m_Aim.cmd); }
            }
        }

        void Send(Cmd cmd)
        {
            byte mode = (byte)(m_Rec == 0 ? 0 : m_Rec == 1 ? 1 : 2);
            ulong who = m_Rec >= 2 && m_Rec - 2 < m_BotList.Count ? m_BotList[m_Rec - 2].PlayerId : 0;
            m_PingPos = m_Aim.point; m_PingUntil = Time.time + 1.5f;
            CommandRpc((byte)cmd, m_Aim.point, m_Aim.partId, m_Aim.botId, mode, who);
        }

        static readonly RaycastHit[] s_Hits = new RaycastHit[16];

        /// <summary>지금 가리키는 것과 짧게 누르면 나갈 명령.</summary>
        Aim ComputeAim()
        {
            var me = RobotPlayer.Local;
            var cam = Camera.main;
            var a = new Aim { cmd = Cmd.Follow, label = "나를", point = cam.transform.position + cam.transform.forward * 4f, partId = ulong.MaxValue };
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            int n = Physics.RaycastNonAlloc(ray, s_Hits, 30f, ~0, QueryTriggerInteraction.Ignore);
            RaycastHit hit = default; float best = float.MaxValue; bool any = false;
            for (int i = 0; i < n; i++)
            {
                var h = s_Hits[i];
                if (h.collider == null || h.distance >= best) continue;
                if (me != null && h.collider.transform.IsChildOf(me.transform)) continue; // 내 몸, 들고 있는 상자
                var held = h.collider.GetComponentInParent<Part>();
                if (held != null && me != null && held.IsHeldBy(me.PlayerId)) continue;
                best = h.distance; hit = h; any = true;
            }
            if (any)
            {
                a.point = hit.point;
                var bot = hit.collider.GetComponentInParent<RobotPlayer>();
                var part = hit.collider.GetComponentInParent<Part>();
                if (bot != null && bot.IsBot)
                {
                    a.botId = bot.PlayerId;
                    var br = bot.GetComponent<BotBrain>();
                    a.cmd = br != null && br.CurrentOrder != BotBrain.Order.None ? Cmd.Resume : Cmd.Follow;
                    a.label = bot.UnitName; SetBox(ref a, bot.gameObject);
                }
                else if (part != null && part.CanBeGrabbed) { a.partId = part.NetworkObjectId; a.cmd = Cmd.Carry; a.label = part.DisplayName; SetBox(ref a, part.gameObject); }
                else if (NearDevice(hit.point, out var dev)) { a.cmd = Cmd.Press; a.label = "장치"; a.point = dev; a.hasBox = true; a.box = new Bounds(dev, Vector3.one * 0.8f); }
                else if (hit.normal.y > 0.6f) { a.cmd = Cmd.Guard; a.label = "이 자리"; a.hasBox = true; a.box = new Bounds(hit.point + Vector3.up * 0.05f, new Vector3(0.9f, 0.1f, 0.9f)); }
            }
            // 부품은 콜라이더가 꺼져 있을 수 있어서 가리킨 선 근처도 본다
            if (a.cmd != Cmd.Carry && a.cmd != Cmd.Resume && a.botId == 0)
                foreach (var part in Part.All)
                {
                    if (part == null || !part.CanBeGrabbed) continue;
                    Vector3 v = part.transform.position - ray.origin;
                    float t = Vector3.Dot(ray.direction, v);
                    if (t <= 0f || t > 12f || (any && t > best + 0.6f)) continue;
                    if (Vector3.Cross(ray.direction, v).magnitude > 0.5f) continue;
                    a.partId = part.NetworkObjectId; a.cmd = Cmd.Carry; a.label = part.DisplayName; a.point = part.transform.position; SetBox(ref a, part.gameObject);
                    break;
                }
            return a;
        }

        static void SetBox(ref Aim a, GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            bool first = true;
            foreach (var r in rs)
            {
                if (r == null || !r.enabled || r is ParticleSystemRenderer) continue;
                if (first) { a.box = r.bounds; first = false; } else a.box.Encapsulate(r.bounds);
            }
            a.hasBox = !first;
        }

        static readonly List<Vector3> s_Dev = new List<Vector3>();
        static bool NearDevice(Vector3 p, out Vector3 dev, float range = 2.5f)
        {
            CoopControl.BotDevices(s_Dev);
            dev = p; float bd = range * range; bool found = false;
            foreach (var v in s_Dev) { float d = (v - p).sqrMagnitude; if (d < bd) { bd = d; dev = v; found = true; } }
            return found;
        }

        // ---------------- 명령 (서버) ----------------

        [Rpc(SendTo.Server)]
        void CommandRpc(byte cmdByte, Vector3 point, ulong partId, ulong botId, byte mode, ulong recipient, RpcParams rp = default)
        {
            ulong sender = rp.Receive.SenderClientId;
            RobotPlayer commander = null;
            foreach (var p in RobotPlayer.All) if (p != null && !p.IsBot && p.PlayerId == sender) commander = p;
            if (commander == null) return;
            var cmd = (Cmd)cmdByte;

            // 받는 대상
            var free = new List<RobotPlayer>();
            foreach (var p in RobotPlayer.All)
                if (p != null && p.IsBot && p.Suspicion != null && !p.Suspicion.IsDetained && !p.IsBrainwashed && p.GetComponent<BotBrain>() != null) free.Add(p);
            var targets = new List<RobotPlayer>();
            if (mode == 1) targets.AddRange(free);
            else
            {
                ulong want = mode == 2 ? recipient : botId;
                RobotPlayer pick = null;
                foreach (var p in RobotPlayer.All) if (p != null && p.IsBot && want != 0 && p.PlayerId == want) pick = p;
                if (pick != null && !free.Contains(pick))
                {
                    ReplyRpc(sender, $"{pick.UnitName}: {(pick.IsBrainwashed ? "응답 없음" : "구속 상태. 명령 수행 불가")}");
                    return;
                }
                if (pick == null) pick = Nearest(free, commander.transform.position, true) ?? Nearest(free, commander.transform.position, false);
                if (pick != null) targets.Add(pick);
            }
            if (targets.Count == 0) { ReplyRpc(sender, "응답 가능한 AI 동료가 없습니다 (모두 갇혀 있음)"); return; }

            Part part = null;
            if (partId != ulong.MaxValue && NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(partId, out var no)) part = no.GetComponent<Part>();
            if (cmd == Cmd.Carry && part == null)
            {
                float bd = 2.5f * 2.5f;
                foreach (var pt in Part.All) if (pt != null && pt.CanBeGrabbed && (pt.transform.position - point).sqrMagnitude < bd) { bd = (pt.transform.position - point).sqrMagnitude; part = pt; }
            }

            string names = string.Join(", ", targets.ConvertAll(t => t.UnitName));
            switch (cmd)
            {
                case Cmd.Follow:
                    foreach (var t in targets) Brain(t).Command(BotBrain.Order.Follow, commander.PlayerId, point, null);
                    ReplyRpc(sender, $"{names}: 추종 모드. 따라갑니다"); break;

                case Cmd.Guard:
                    for (int i = 0; i < targets.Count; i++)
                    {
                        Vector3 off = targets.Count > 1 ? Quaternion.Euler(0f, i * 360f / targets.Count, 0f) * Vector3.forward * 1.3f : Vector3.zero;
                        Brain(targets[i]).Command(BotBrain.Order.Guard, commander.PlayerId, point + off, null);
                    }
                    ReplyRpc(sender, $"{names}: 지정 위치 대기. 이 자리를 지킵니다"); break;

                case Cmd.Carry:
                {
                    if (part == null || !part.CanBeGrabbed) { ReplyRpc(sender, $"{targets[0].UnitName}: 운반 대상 없음. 부품을 가리켜 주십시오"); return; }
                    var t = Nearest(targets, part.transform.position, false);
                    Brain(t).Command(BotBrain.Order.Carry, commander.PlayerId, part.transform.position, part);
                    ReplyRpc(sender, part.heavy ? $"{t.UnitName}: {part.DisplayName} 공동 운반. 한쪽을 듭니다" : $"{t.UnitName}: {part.DisplayName} 운반. 조합대로 옮깁니다");
                    break;
                }

                case Cmd.Press:
                {
                    if (!NearDevice(point, out var dev, 4f)) { ReplyRpc(sender, $"{targets[0].UnitName}: 조작 대상 없음. 제가 다룰 수 있는 장치를 가리켜 주십시오"); return; }
                    var t = Nearest(targets, dev, false);
                    Brain(t).Command(BotBrain.Order.Press, commander.PlayerId, dev, null);
                    ReplyRpc(sender, $"{t.UnitName}: 장치 조작. {(CoopControl.BotKeepsPressing(dev) ? "누르고 있겠습니다" : "한 번 누르고 복귀합니다")}");
                    break;
                }

                case Cmd.Distract:
                {
                    var t = Nearest(targets, point, false);
                    Brain(t).Command(BotBrain.Order.Distract, commander.PlayerId, point, null);
                    ReplyRpc(sender, $"{t.UnitName}: 소음 발생 지점으로 이동. 경비의 주의를 끕니다");
                    break;
                }

                case Cmd.Rescue:
                    if (!HoldingCell.AnyoneDetained() || HoldingCell.Instance == null || HoldingCell.Instance.panel == null) { ReplyRpc(sender, $"{targets[0].UnitName}: 구속된 동료 없음"); return; }
                    foreach (var t in targets) Brain(t).Command(BotBrain.Order.Rescue, commander.PlayerId, HoldingCell.Instance.panel.position, null);
                    ReplyRpc(sender, $"{names}: 구속실로 이동. 동료를 풀어 줍니다"); break;

                case Cmd.Quota:
                    foreach (var t in targets) Brain(t).Command(BotBrain.Order.Quota, commander.PlayerId, point, null);
                    ReplyRpc(sender, $"{names}: 할당량 우선. 작업대를 떠나지 않습니다"); break;

                default:
                    foreach (var t in targets) Brain(t).ClearOrder();
                    ReplyRpc(sender, $"{names}: 명령 해제. 정상 작업으로 복귀합니다"); break;
            }
        }

        static BotBrain Brain(RobotPlayer p) => p.GetComponent<BotBrain>();

        static RobotPlayer Nearest(List<RobotPlayer> list, Vector3 pos, bool idleOnly)
        {
            RobotPlayer best = null; float bd = float.MaxValue;
            foreach (var p in list)
            {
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

        void Show(string text) { m_Toast = text; m_ToastUntil = Time.time + 4f; }

        // ---------------- 화면 ----------------

        void OnGUI()
        {
            bool playing = RobotPlayer.Local != null && ChapterDirector.Instance != null && ChapterDirector.Instance.IsPlaying;
            string key = GameInput.Label(GameInput.Act.Command);
            if (playing && m_BotList.Count > 0)
            {
                ConnectionMenu.Label(new Rect(20, Screen.height - 64, 620, 30), $"<color=#7fd8ff>AI 동료 {m_BotList.Count}</color>  {key} 짧게: 가리킨 것에 명령 · {key} 길게: 명령 메뉴", 15, TextAnchor.MiddleLeft, new Color(0.8f, 0.85f, 0.9f));
                if (!m_MenuOpen && m_Aim.cmd != Cmd.None && CanCommand()) DrawAim(key);
            }
            if (m_MenuOpen) DrawMenu(key);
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

        void DrawAim(string key)
        {
            var cam = Camera.main;
            if (cam == null) return;
            // 가리킨 물건 테두리 (화면에 비친 상자 모서리)
            if (m_Aim.hasBox && m_Aim.cmd != Cmd.Follow)
            {
                var b = m_Aim.box;
                float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue; bool ok = true;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 s = cam.WorldToScreenPoint(c);
                    if (s.z <= 0f) { ok = false; break; }
                    x0 = Mathf.Min(x0, s.x); x1 = Mathf.Max(x1, s.x); y0 = Mathf.Min(y0, Screen.height - s.y); y1 = Mathf.Max(y1, Screen.height - s.y);
                }
                if (ok && x1 - x0 < Screen.width * 0.8f)
                {
                    x0 -= 6; y0 -= 6; x1 += 6; y1 += 6;
                    float L = Mathf.Min(18f, (x1 - x0) * 0.35f), T = 2f;
                    var col = new Color(0.5f, 0.85f, 1f, 0.95f);
                    Bracket(x0, y0, L, T, 1, 1, col); Bracket(x1, y0, L, T, -1, 1, col);
                    Bracket(x0, y1, L, T, 1, -1, col); Bracket(x1, y1, L, T, -1, -1, col);
                }
            }
            string txt = $"[{key}] {CmdNames[(int)m_Aim.cmd]}" + (string.IsNullOrEmpty(m_Aim.label) || m_Aim.cmd == Cmd.Follow ? "" : $" · {m_Aim.label}");
            ConnectionMenu.Label(new Rect(Screen.width * 0.5f - 200, Screen.height * 0.5f + 26, 400, 24), $"<color=#7fd8ff>{txt}</color>", 15, TextAnchor.MiddleCenter);
        }

        static void Bracket(float x, float y, float L, float T, int sx, int sy, Color c)
        {
            var old = GUI.color; GUI.color = c;
            GUI.DrawTexture(new Rect(sx > 0 ? x : x - L, sy > 0 ? y : y - T, L, T), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(sx > 0 ? x : x - T, sy > 0 ? y : y - L, T, L), Texture2D.whiteTexture);
            GUI.color = old;
        }

        void DrawMenu(string key)
        {
            float w = 380, rowH = 34, h = 96 + rowH * 8;
            var r = new Rect(Screen.width * 0.5f + 60, Screen.height * 0.5f - h * 0.5f, w, h);
            ConnectionMenu.PanelBox(r);
            string rec = m_Rec == 0 ? (m_Aim.botId != 0 ? FindName(m_Aim.botId) : "가까운 동료") : m_Rec == 1 ? "모두" : (m_Rec - 2 < m_BotList.Count ? m_BotList[m_Rec - 2].UnitName : "?");
            ConnectionMenu.Label(new Rect(r.x + 16, r.y + 8, w - 32, 26), "<b>지휘 신호</b>", 18, TextAnchor.MiddleLeft, new Color(0.5f, 0.85f, 1f));
            ConnectionMenu.Label(new Rect(r.x + 16, r.y + 34, w - 32, 22), $"받는 대상: <b>{rec}</b>  (우클릭: 바꾸기)", 14, TextAnchor.MiddleLeft, new Color(0.85f, 0.88f, 0.92f));
            for (int i = 1; i <= 8; i++)
            {
                var row = new Rect(r.x + 10, r.y + 60 + (i - 1) * rowH, w - 20, rowH - 2);
                bool sel = i == m_Sel;
                if (sel) { var old = GUI.color; GUI.color = new Color(0.3f, 0.7f, 0.95f, 0.35f); GUI.DrawTexture(row, Texture2D.whiteTexture); GUI.color = old; }
                ConnectionMenu.Label(new Rect(row.x + 8, row.y, 140, row.height), (sel ? "▶ " : "   ") + CmdNames[i], 17, TextAnchor.MiddleLeft, sel ? Color.white : new Color(0.78f, 0.82f, 0.88f));
                ConnectionMenu.Label(new Rect(row.x + 140, row.y, row.width - 148, row.height), CmdHelp[i], 13, TextAnchor.MiddleLeft, new Color(0.6f, 0.66f, 0.72f));
            }
            ConnectionMenu.Label(new Rect(r.x + 16, r.yMax - 32, w - 32, 24), $"휠: 고르기 · {key} 떼기 또는 좌클릭: 보내기", 13, TextAnchor.MiddleLeft, new Color(0.6f, 0.66f, 0.72f));
        }

        static string FindName(ulong id)
        {
            foreach (var p in RobotPlayer.All) if (p != null && p.PlayerId == id) return p.UnitName;
            return "가까운 동료";
        }
    }
}
