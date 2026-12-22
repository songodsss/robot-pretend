using Unity.Netcode;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 챕터 7 · 연구실 (2막 끝, 반전).
    /// - 봉인된 문: 음성 원본 릴(한서진의 목소리)을 들고 온 팀이 문 앞에 3초 서 있으면 열린다 (아무에게도 안 보일 때).
    /// - 깜빡이는 모니터: 연구실에 흩어진 케이블 3개를 꽂으면 전원이 살아나 마지막 기록이 재생된다.
    /// - 반전: 오르도가 안전장치를 떠올린다. 컷신, 공장 전체 경보, 게이지가 "인간 의심"으로 바뀌고 목소리 흉내 사냥이 빨라진다.
    ///   U-01 정비 승강기가 열린다 (탈출).
    /// ChapterDirector와 같은 네트워크 오브젝트에 붙는다.
    /// </summary>
    public class Ch7Control : NetworkBehaviour
    {
        public const int Chapter = 7;
        public static Ch7Control Instance { get; private set; }

        [Header("봉인 문 (씬 만들기 메뉴가 채운다)")]
        public Transform authZone;
        public float authRadius = 1.8f;
        public float authSeconds = 3f;
        public Transform sealDoor;
        public Collider sealBlocker;
        public Light sealLight;

        [Header("케이블 3개 → 모니터")]
        public Transform[] sockets;
        public Renderer[] socketLamps;
        public Renderer monitor;
        public float useRange = 1.8f;

        [Header("반전 뒤")]
        public Transform liftDoor;
        public Collider liftBlocker;
        public Light[] alarmLights;

        readonly NetworkVariable<bool> m_SealOpen = new NetworkVariable<bool>(false);
        readonly NetworkVariable<byte> m_Cables = new NetworkVariable<byte>(0);
        readonly NetworkVariable<bool> m_Twist = new NetworkVariable<bool>(false);
        readonly NetworkVariable<double> m_AuthStart = new NetworkVariable<double>(-1);

        bool m_WasPlaying;
        float m_SealBaseY, m_LiftBaseY;
        GUIStyle m_Style;
        static AudioClip s_Plug, s_Auth, s_Alarm;

        public static bool Active => Instance != null && Instance.IsSpawned && ChapterDirector.Current == Chapter
            && ChapterDirector.Instance != null && ChapterDirector.Instance.IsPlaying;

        /// <summary>오르도가 안전장치를 떠올렸다 (이 뒤로 "인간 의심").</summary>
        public static bool TwistDone => Instance != null && Instance.IsSpawned && ChapterDirector.Current == Chapter && Instance.m_Twist.Value;

        public bool SealOpen => m_SealOpen.Value;
        public Transform AuthZone => authZone;
        public bool IsPlugged(int i) => (m_Cables.Value & (1 << i)) != 0;
        public bool Twisted => m_Twist.Value;
        public int CablesDone { get { int n = 0, v = m_Cables.Value; while (v != 0) { n += v & 1; v >>= 1; } return n; } }

        void Awake() { Instance = this; }
        public override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }

        void Start()
        {
            if (sealDoor != null) m_SealBaseY = sealDoor.localPosition.y;
            if (liftDoor != null) m_LiftBaseY = liftDoor.localPosition.y;
        }

        public void ServerReset()
        {
            if (!IsServer) return;
            m_SealOpen.Value = false;
            m_Cables.Value = 0;
            m_Twist.Value = false;
            m_AuthStart.Value = -1;
        }

        void Update()
        {
            UpdateVisuals();
            if (!IsSpawned || !IsServer) return;
            bool playing = Active;
            if (playing && !m_WasPlaying) ServerReset();
            m_WasPlaying = playing;
            if (!playing || m_SealOpen.Value) return;

            // 봉인 문 인증: 누군가 문 앞에 안 보이게 서 있어야 한다
            bool someone = false;
            foreach (var p in RobotPlayer.All)
            {
                if (p.Suspicion == null || p.Suspicion.IsDetained || p.Suspicion.IsSeen || authZone == null) continue;
                Vector3 d = p.transform.position - authZone.position; d.y = 0f;
                if (d.magnitude <= authRadius) { someone = true; break; }
            }
            if (!someone) { if (m_AuthStart.Value >= 0) m_AuthStart.Value = -1; return; }
            if (m_AuthStart.Value < 0) { m_AuthStart.Value = GameClock.Now; return; }
            if (GameClock.Now - m_AuthStart.Value < authSeconds) return;
            m_SealOpen.Value = true;
            m_AuthStart.Value = -1;
            AuthRpc();
        }

        [Rpc(SendTo.Everyone)]
        void AuthRpc()
        {
            if (s_Auth == null) s_Auth = ToneUtil.Sweep(300f, 700f, 0.8f);
            if (authZone != null) AudioSource.PlayClipAtPoint(s_Auth, authZone.position + Vector3.up, 0.9f);
            if (RobotTalk.Instance != null) RobotTalk.Instance.ShowLine("봉인 문", "음성 인증: 한서진 · 책임 연구원. 출입을 허가합니다.", 4f);
        }

        // ---------------- 케이블 ----------------

        int SocketNear(Vector3 pos)
        {
            if (sockets == null) return -1;
            for (int i = 0; i < sockets.Length; i++)
            {
                if (sockets[i] == null) continue;
                Vector3 d = sockets[i].position - pos; d.y *= 0.5f;
                if (d.magnitude <= useRange) return i;
            }
            return -1;
        }

        public string GetHint(RobotPlayer me)
        {
            if (!Active || me == null) return null;
            int i = SocketNear(me.transform.position);
            if (i < 0 || (m_Cables.Value & (1 << i)) != 0 || m_Twist.Value) return null;
            return $"[F] 케이블 꽂기 ({CablesDone}/3)";
        }

        public bool TryInteract(RobotPlayer me)
        {
            if (!Active || me == null || m_Twist.Value) return false;
            int i = SocketNear(me.transform.position);
            if (i < 0 || (m_Cables.Value & (1 << i)) != 0) return false;
            PlugRpc(i);
            return true;
        }

        [Rpc(SendTo.Server)]
        void PlugRpc(int index, RpcParams rpcParams = default)
        {
            RobotPlayer who = null;
            foreach (var p in RobotPlayer.All) if (p.PlayerId == RobotPlayer.SenderId(rpcParams.Receive.SenderClientId)) who = p;
            if (!Active || who == null || who.Suspicion == null || who.Suspicion.IsDetained || m_Twist.Value) return;
            if (index < 0 || sockets == null || index >= sockets.Length || SocketNear(who.transform.position) != index) return;
            m_Cables.Value |= (byte)(1 << index);
            PluggedRpc(index);
            if (CablesDone >= 3) ServerTwist();
        }

        [Rpc(SendTo.Everyone)]
        void PluggedRpc(int index)
        {
            if (s_Plug == null) s_Plug = ToneUtil.Clank(9);
            if (sockets != null && index < sockets.Length && sockets[index] != null)
                AudioSource.PlayClipAtPoint(s_Plug, sockets[index].position, 0.8f);
        }

        void ServerTwist()
        {
            m_Twist.Value = true;
            TwistRpc();
        }

        [Rpc(SendTo.Everyone)]
        void TwistRpc()
        {
            if (s_Alarm == null) s_Alarm = ToneUtil.Sweep(600f, 200f, 1.6f);
            if (monitor != null) AudioSource.PlayClipAtPoint(s_Alarm, monitor.transform.position, 1f);
            CutscenePlayer.Play(CutscenePlayer.Twist, () =>
            {
                if (RobotTalk.Instance != null)
                    RobotTalk.Instance.ShowLine("오르도", "…기억났습니다. 안전장치. 목소리. 돌아온 것은 결함이 아니라 사람입니다.", 6f);
            });
        }

        // ---------------- 보이는 것 ----------------

        void UpdateVisuals()
        {
            bool on = Active;
            Slide(sealDoor, sealBlocker, m_SealBaseY, on && m_SealOpen.Value, 3.4f);
            Slide(liftDoor, liftBlocker, m_LiftBaseY, on && m_Twist.Value, 3f);
            if (sealLight != null) sealLight.color = on && m_SealOpen.Value ? new Color(0.2f, 1f, 0.4f) : new Color(1f, 0.6f, 0.1f);
            if (socketLamps != null)
                for (int i = 0; i < socketLamps.Length; i++)
                    if (socketLamps[i] != null) socketLamps[i].enabled = (m_Cables.Value & (1 << i)) != 0;
            if (monitor != null)
            {
                bool flicker = m_Twist.Value || (CablesDone > 0 && Mathf.PerlinNoise(Time.time * 6f, 0f) > 0.6f - CablesDone * 0.15f);
                monitor.enabled = flicker;
            }
            if (alarmLights != null)
            {
                float k = on && m_Twist.Value ? (Mathf.Repeat(Time.time * 1.5f, 1f) > 0.5f ? 3f : 0.4f) : 0f;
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
            if (!Active || CutscenePlayer.Playing) return;
            if (m_Style == null) m_Style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, richText = true };
            float ui = Screen.height / 1080f;
            m_Style.fontSize = Mathf.RoundToInt(22 * ui);
            float w = 760 * ui, x = (Screen.width - w) / 2f;
            if (m_AuthStart.Value >= 0 && !m_SealOpen.Value)
            {
                float t = Mathf.Clamp01((float)(GameClock.Now - m_AuthStart.Value) / authSeconds);
                GUI.Label(new Rect(x, 620 * ui, w, 36 * ui), $"음성 원본 릴 재생 · 인증 중 {Mathf.RoundToInt(t * 100f)}%", m_Style);
            }
            if (m_Twist.Value)
            {
                GUI.color = new Color(1f, 0.35f, 0.3f);
                GUI.Label(new Rect(x, 110 * ui, w, 36 * ui), "오르도가 사람이 돌아온 걸 알았어요 · U-01 정비 승강기로!", m_Style);
                GUI.color = Color.white;
            }
        }
    }
}
