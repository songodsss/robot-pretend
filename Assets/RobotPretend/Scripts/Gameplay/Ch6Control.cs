using Unity.Netcode;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 챕터 6 · 기록 보관소 전용 장치들.
    /// - 검문소 스캔 게이트: 시간표의 "기록 운반" 시간(운반 교대)에 줄 서서 지나가거나, 스캔 위장(X) 중일 때만 통과.
    ///   아니면 멈춰 세우고 되돌려 보낸다 (의심 +35).
    /// - 중앙 금고: 색인 단말기로 위치를 알아낸 뒤, 금고 패널 앞에서 기록 조각을 순서대로 재생한다 (6초, 들키면 끊김).
    ///   열리면 음성 원본 릴을 꺼낼 수 있고, 공장 경보가 울린다 → 상층 비상구가 열리고 카메라가 예민해진다.
    /// ChapterDirector와 같은 네트워크 오브젝트에 붙는다.
    /// </summary>
    public class Ch6Control : NetworkBehaviour
    {
        public const int Chapter = 6;
        public static Ch6Control Instance { get; private set; }

        [Header("검문소 (씬 만들기 메뉴가 채운다)")]
        public Transform gateZone;
        public Vector3 gateSize = new Vector3(2f, 3f, 4f);
        public Transform pushBack;
        [Tooltip("안쪽(보관소)에서 나가다 걸리면 여기로 돌려보낸다. 없으면 pushBack")]
        public Transform pushBackInside;
        public Light gateLight;
        public float gatePenalty = 35f;

        [Header("금고")]
        public string indexClueId = "ch6_c_index";
        public Transform vaultPanel;
        public Transform vaultDoor;
        public Collider vaultBlocker;
        public float playSeconds = 6f;
        public float useRange = 1.8f;

        [Header("경보")]
        public Transform exitDoor;
        public Collider exitBlocker;
        public Light[] alarmLights;
        public float alarmSuspicionMultiplier = 1.6f;

        readonly NetworkVariable<bool> m_VaultOpen = new NetworkVariable<bool>(false);
        readonly NetworkVariable<double> m_PlayStart = new NetworkVariable<double>(-1);
        readonly NetworkVariable<ulong> m_Player = new NetworkVariable<ulong>(ulong.MaxValue);

        readonly System.Collections.Generic.Dictionary<ulong, double> m_GateCooldown = new System.Collections.Generic.Dictionary<ulong, double>();
        bool m_WasPlaying;
        float m_VaultBaseY, m_ExitBaseY;
        GUIStyle m_Style;
        static AudioClip s_Stop, s_Play, s_Alarm;

        public static bool Active => Instance != null && Instance.IsSpawned && ChapterDirector.Current == Chapter
            && ChapterDirector.Instance != null && ChapterDirector.Instance.IsPlaying;

        /// <summary>금고가 열려 경보가 울리는 중.</summary>
        public static bool Alarm => Active && Instance.m_VaultOpen.Value;

        /// <summary>지금 검문소를 정상 통과할 수 있는 시간 (기록 운반 = 운반 교대).</summary>
        public static bool QueueTime
        {
            get
            {
                var d = ChapterDirector.Instance;
                return d != null && d.IsPlaying && d.CurrentBlock == WorkSchedule.Block.Delivery;
            }
        }

        public bool VaultOpen => m_VaultOpen.Value;
        public Transform VaultPanel => vaultPanel;
        public bool IndexFound => ClueDirector.IsFoundId(indexClueId);

        /// <summary>서버: AI가 금고 패널에서 재생을 시작한다 (색인 단서를 팀이 찾은 뒤에만).</summary>
        public bool ServerBotStartPlay(RobotPlayer bot)
        {
            if (!Active || bot == null || m_VaultOpen.Value || m_PlayStart.Value >= 0) return false;
            if (!IndexFound || !NearPanel(bot.transform.position)) return false;
            m_Player.Value = bot.PlayerId;
            m_PlayStart.Value = GameClock.Now;
            PlayRpc();
            return true;
        }

        /// <summary>AI: 지금 검문소를 지나가면 안 되는가 (운반 교대가 아닐 때 반대쪽으로 가려 할 때).</summary>
        public static bool BotMustWait(Vector3 pos, Vector3 target)
        {
            var c = Instance;
            if (!Active || QueueTime || c.gateZone == null) return false;
            Vector3 a = c.gateZone.InverseTransformPoint(pos), b = c.gateZone.InverseTransformPoint(target);
            if (Mathf.Sign(a.x) == Mathf.Sign(b.x)) return false;
            return Mathf.Abs(a.x) < c.gateSize.x / 2f + 2.5f && Mathf.Abs(a.z) < c.gateSize.z / 2f + 2f;
        }

        void Awake() { Instance = this; }
        public override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }

        void Start()
        {
            if (vaultDoor != null) m_VaultBaseY = vaultDoor.localPosition.y;
            if (exitDoor != null) m_ExitBaseY = exitDoor.localPosition.y;
        }

        public void ServerReset()
        {
            if (!IsServer) return;
            m_VaultOpen.Value = false;
            m_PlayStart.Value = -1;
            m_Player.Value = ulong.MaxValue;
            m_GateCooldown.Clear();
        }

        void Update()
        {
            UpdateVisuals();
            if (!IsSpawned || !IsServer) return;
            bool playing = Active;
            if (playing && !m_WasPlaying && !HostMigration.KeepProgress) ServerReset();
            m_WasPlaying = playing;
            if (!playing) return;
            ServerGate();
            ServerVault();
        }

        // ---------------- 검문소 ----------------

        bool InGate(Vector3 p)
        {
            if (gateZone == null) return false;
            Vector3 local = gateZone.InverseTransformPoint(p);
            return Mathf.Abs(local.x) <= gateSize.x / 2f && local.y >= -0.5f && local.y <= gateSize.y && Mathf.Abs(local.z) <= gateSize.z / 2f;
        }

        void ServerGate()
        {
            if (QueueTime) return;
            foreach (var p in RobotPlayer.All)
            {
                if (p.Suspicion == null || p.Suspicion.IsDetained || p.IsDisguised) continue;
                if (!InGate(p.transform.position)) continue;
                if (m_GateCooldown.TryGetValue(p.PlayerId, out var until) && GameClock.Now < until) continue;
                m_GateCooldown[p.PlayerId] = GameClock.Now + 2.0;
                p.Suspicion.Add(gatePenalty);
                // 들어가다 걸리면 로비로, 나가다 걸리면 보관소 안으로 돌려보낸다
                bool fromInside = gateZone != null && gateZone.InverseTransformPoint(p.transform.position).x > 0f;
                var back = fromInside && pushBackInside != null ? pushBackInside : pushBack;
                if (back != null) p.TeleportRpc(back.position, back.eulerAngles.y);
                GateStopRpc();
                if (RobotTalk.Instance != null)
                    RobotTalk.Instance.ServerBroadcastLine("검문소", "시간표에 없는 이동. 정지. 기록 운반 시간에 다시 오십시오.", 3.5f);
            }
        }

        [Rpc(SendTo.Everyone)]
        void GateStopRpc()
        {
            if (s_Stop == null) s_Stop = ToneUtil.Beeps(220f, 3, 0.15f, 0.07f);
            if (gateZone != null) AudioMix.PlayAt(s_Stop, gateZone.position + Vector3.up, 0.9f);
        }

        // ---------------- 금고 ----------------

        bool NearPanel(Vector3 pos)
        {
            if (vaultPanel == null) return false;
            Vector3 d = vaultPanel.position - pos; d.y *= 0.5f;
            return d.magnitude <= useRange && RobotPlayer.LooksAt(vaultPanel.position);
        }

        RobotPlayer PlayerById(ulong id)
        {
            foreach (var p in RobotPlayer.All) if (p.PlayerId == id) return p;
            return null;
        }

        void ServerVault()
        {
            if (m_VaultOpen.Value || m_PlayStart.Value < 0) return;
            var p = PlayerById(m_Player.Value);
            bool broken = p == null || p.Suspicion == null || p.Suspicion.IsDetained || !NearPanel(p.transform.position) || p.Suspicion.IsSeen;
            if (broken)
            {
                m_PlayStart.Value = -1;
                m_Player.Value = ulong.MaxValue;
                return;
            }
            if (GameClock.Now - m_PlayStart.Value < playSeconds) return;
            m_VaultOpen.Value = true;
            m_PlayStart.Value = -1;
            AlarmRpc();
            if (RobotTalk.Instance != null)
                RobotTalk.Instance.ServerBroadcastLine("오르도", "보관소 금고 무단 개방. 전 구역 경보. 출구를 봉쇄합니다.", 5f);
        }

        [Rpc(SendTo.Server)]
        void StartPlayRpc(RpcParams rpcParams = default)
        {
            var p = PlayerById(RobotPlayer.SenderId(rpcParams.Receive.SenderClientId));
            if (!Active || p == null || m_VaultOpen.Value || m_PlayStart.Value >= 0) return;
            if (!ClueDirector.IsFoundId(indexClueId) || !NearPanel(p.transform.position)) return;
            m_Player.Value = p.PlayerId;
            m_PlayStart.Value = GameClock.Now;
            PlayRpc();
        }

        [Rpc(SendTo.Everyone)]
        void PlayRpc()
        {
            if (s_Play == null) s_Play = ToneUtil.Static(1.2f, 41);
            if (vaultPanel != null) AudioMix.PlayAt(s_Play, vaultPanel.position, 0.7f);
        }

        [Rpc(SendTo.Everyone)]
        void AlarmRpc()
        {
            if (s_Alarm == null) s_Alarm = ToneUtil.Sweep(500f, 1100f, 1.2f);
            if (vaultPanel != null) AudioMix.PlayKeyAt(s_Alarm, vaultPanel.position, 1f);
        }

        public string GetHint(RobotPlayer me)
        {
            if (!Active || me == null || m_VaultOpen.Value || !NearPanel(me.transform.position)) return null;
            if (!ClueDirector.IsFoundId(indexClueId)) return "금고 패널 · 색인 단말기를 먼저 조사하세요";
            if (m_PlayStart.Value >= 0) return "재생 중... 들키면 안 돼요";
            return "[F] 기록 조각 재생 · 6초 동안 들키지 않기";
        }

        public bool TryInteract(RobotPlayer me)
        {
            if (!Active || me == null || m_VaultOpen.Value || !NearPanel(me.transform.position)) return false;
            if (ClueDirector.IsFoundId(indexClueId)) StartPlayRpc();
            return true;
        }

        // ---------------- 보이는 것 ----------------

        void UpdateVisuals()
        {
            bool open = Active && m_VaultOpen.Value;
            Slide(vaultDoor, vaultBlocker, m_VaultBaseY, open, 3f);
            Slide(exitDoor, exitBlocker, m_ExitBaseY, open, 2.8f);
            if (gateLight != null) gateLight.color = (!Active || QueueTime) ? new Color(0.2f, 1f, 0.4f) : new Color(1f, 0.6f, 0.1f);
            if (alarmLights != null)
            {
                float k = open ? (Mathf.Repeat(Time.time * 2f, 1f) > 0.5f ? 3f : 0.3f) : 0f;
                foreach (var l in alarmLights) if (l != null) l.intensity = k;
            }
        }

        static void Slide(Transform door, Collider blocker, float baseY, bool open, float height)
        {
            if (blocker != null && blocker.enabled == open) blocker.enabled = !open;
            if (door == null) return;
            var lp = door.localPosition;
            lp.y = Mathf.MoveTowards(lp.y, baseY + (open ? height : 0f), Time.deltaTime * 2.5f);
            door.localPosition = lp;
        }

        void OnGUI()
        {
            if (!Active || CutscenePlayer.Playing || MemoryVisual.Holding) return;
            var me = RobotPlayer.Local;
            if (me == null) return;
            if (m_Style == null) m_Style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, richText = true };
            float ui = Screen.height / 1080f;
            m_Style.fontSize = Mathf.RoundToInt(22 * ui);
            float w = 700 * ui, x = (Screen.width - w) / 2f;

            if (m_PlayStart.Value >= 0)
            {
                float t = Mathf.Clamp01((float)(GameClock.Now - m_PlayStart.Value) / playSeconds);
                string[] parts = { "#1 \"일, 팔, 공, 공\"", "#2 \"준비, ...땅\"", "#3 \"꼬마야, 꼬마야, 뒤를 돌아라\"", "#5 \"톡톡, 톡, 톡톡\"" };
                string now = parts[Mathf.Min(3, (int)(t * 4f))];
                Lang.Label(new Rect(x, 620 * ui, w, 36 * ui), $"금고에 기록 조각 재생 중: {now}", m_Style);
                GUI.Box(new Rect(x + w * 0.2f, 660 * ui, w * 0.6f * t, 10 * ui), GUIContent.none);
            }
            if (m_VaultOpen.Value)
            {
                GUI.color = new Color(1f, 0.4f, 0.3f);
                Lang.Label(new Rect(x, (GameHud.TopFree + 4f) * ui, w, 36 * ui), (pushBackInside != null ? "경보! 카메라가 예민해졌어요 · 릴을 3층 연구실 복도 차단문까지" : "경보! 카메라가 예민해졌어요 · 상층 비상구가 열렸어요"), m_Style);
                GUI.color = Color.white;
            }
            else if (InGate(me.transform.position + me.transform.forward * 2f) || (gateZone != null && Vector3.Distance(me.transform.position, gateZone.position) < 5f))
            {
                string s = QueueTime ? "<color=#66ff88>기록 운반 시간: 지금은 검문소를 지나갈 수 있어요</color>"
                    : me.IsDisguised ? "<color=#7fffd4>스캔 위장 중: 정상 유닛으로 찍혀요</color>"
                    : "검문소: 기록 운반 시간(운반 교대)에만 통과 · 스캔 위장(X)이면 언제든";
                Lang.Label(new Rect(x, (GameHud.TopFree + 4f) * ui, w, 36 * ui), s, m_Style);
            }
        }
    }
}
