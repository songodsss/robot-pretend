using Unity.Netcode;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 챕터 9 · 방송탑 (지붕).
    /// - 드론 출격: droneCycle초마다 awaySeconds초 동안 드론이 모두 하늘 멀리 나간다 (GameClock 기준, 모든 컴퓨터에서 같다).
    /// - 층별 콘솔 3개: 거의 동시에 켜야 화물 승강기 잠금이 풀린다. 사람이 적으면 켜진 채 남는 시간이 길어진다.
    /// - 화물 승강기: 잠금이 풀린 뒤 안에 3초 서 있으면 안에 있는 모두가 꼭대기 제어실로 올라간다.
    /// ChapterDirector와 같은 네트워크 오브젝트에 붙는다.
    /// </summary>
    public class Ch9Control : NetworkBehaviour
    {
        public const int Chapter = 9;
        public static Ch9Control Instance { get; private set; }

        [Header("드론 출격")]
        public float droneCycle = 90f;
        public float awaySeconds = 40f;

        [Header("층별 콘솔 (씬 만들기 메뉴가 채운다)")]
        public Transform[] consoles;
        public Renderer[] consoleLamps;
        public float useRange = 1.8f;

        [Header("화물 승강기")]
        public Transform liftZone;
        public Vector3 liftSize = new Vector3(3f, 3f, 3f);
        public Transform liftTop;
        public Transform liftDoor;
        public Collider liftBlocker;
        public float rideSeconds = 3f;
        [Tooltip("문이 닫히고 승강기가 올라가는 시간 (초). 끝나면 꼭대기에 도착")]
        public float travelSeconds = 4f;

        readonly NetworkVariable<double> m_Lit0 = new NetworkVariable<double>(-1000);
        readonly NetworkVariable<double> m_Lit1 = new NetworkVariable<double>(-1000);
        readonly NetworkVariable<double> m_Lit2 = new NetworkVariable<double>(-1000);
        readonly NetworkVariable<bool> m_Unlocked = new NetworkVariable<bool>(false);
        readonly NetworkVariable<double> m_RideStart = new NetworkVariable<double>(-1);
        readonly NetworkVariable<double> m_Travel = new NetworkVariable<double>(-1);     // 올라가는 중 (시작 시각)
        readonly NetworkVariable<double> m_Arrive = new NetworkVariable<double>(-1000);  // 꼭대기 도착 시각
        public bool Traveling => m_Travel.Value >= 0;
        public Transform LiftZone => liftZone;
        public Transform LiftTop => liftTop;
        public bool IsLitPublic(int i) => IsLit(i);
        public bool InLiftPublic(Vector3 p) => InLift(p);
        static Texture2D s_Black;

        bool m_WasPlaying;
        float m_DoorBaseY;
        GUIStyle m_Style;
        static AudioClip s_Beep, s_Lift;

        public static bool Active => Instance != null && Instance.IsSpawned && ChapterDirector.Current == Chapter
            && ChapterDirector.Instance != null && ChapterDirector.Instance.IsPlaying;

        public static bool DronesAway => Active && (float)(GameClock.Now % Instance.droneCycle) < Instance.awaySeconds;

        public bool LiftUnlocked => m_Unlocked.Value;

        /// <summary>콘솔이 켜진 채 남는 시간: 3명 이상 4초, 2명 15초, 혼자 45초.</summary>
        float LitWindow
        {
            get
            {
                int n = 0;
                foreach (var p in RobotPlayer.All) if (p != null && p.Suspicion != null && !p.Suspicion.IsBrainwashed) n++;
                return n >= 3 ? 4f : n == 2 ? 15f : 45f;
            }
        }

        double LitAt(int i) => i == 0 ? m_Lit0.Value : i == 1 ? m_Lit1.Value : m_Lit2.Value;
        bool IsLit(int i) => m_Unlocked.Value || GameClock.Now - LitAt(i) < LitWindow;
        public int ConsolesLit { get { int n = 0; for (int i = 0; i < 3; i++) if (IsLit(i)) n++; return n; } }

        void Awake() { Instance = this; }
        public override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }
        void Start() { if (liftDoor != null) m_DoorBaseY = liftDoor.localPosition.y; }

        public void ServerReset()
        {
            if (!IsServer) return;
            m_Lit0.Value = m_Lit1.Value = m_Lit2.Value = -1000;
            m_Unlocked.Value = false;
            m_RideStart.Value = -1;
            m_Travel.Value = -1;
        }

        int ConsoleNear(Vector3 pos)
        {
            if (consoles == null) return -1;
            for (int i = 0; i < consoles.Length && i < 3; i++)
            {
                if (consoles[i] == null) continue;
                Vector3 d = consoles[i].position - pos; d.y *= 0.5f;
                if (d.magnitude <= useRange && RobotPlayer.LooksAt(consoles[i].position)) return i;
            }
            return -1;
        }

        public string GetHint(RobotPlayer me)
        {
            if (!Active || me == null || m_Unlocked.Value) return null;
            int i = ConsoleNear(me.transform.position);
            if (i < 0) return null;
            return IsLit(i) ? $"콘솔 켜짐 · 다른 층 콘솔도 켜세요 ({ConsolesLit}/3)" : $"[F] {i + 1}층 콘솔 켜기";
        }

        public bool TryInteract(RobotPlayer me)
        {
            if (!Active || me == null || m_Unlocked.Value) return false;
            int i = ConsoleNear(me.transform.position);
            if (i < 0) return false;
            LightRpc(i);
            return true;
        }

        [Rpc(SendTo.Server)]
        void LightRpc(int index, RpcParams rpcParams = default)
        {
            RobotPlayer who = null;
            foreach (var p in RobotPlayer.All) if (p.PlayerId == RobotPlayer.SenderId(rpcParams.Receive.SenderClientId)) who = p;
            if (!Active || who == null || who.Suspicion == null || who.Suspicion.IsDetained || m_Unlocked.Value) return;
            if (index < 0 || index > 2 || ConsoleNear(who.transform.position) != index) return;
            if (index == 0) m_Lit0.Value = GameClock.Now;
            else if (index == 1) m_Lit1.Value = GameClock.Now;
            else m_Lit2.Value = GameClock.Now;
            BeepRpc(index);
            if (ConsolesLit >= 3) { m_Unlocked.Value = true; UnlockRpc(); }
        }

        [Rpc(SendTo.Everyone)]
        void BeepRpc(int index)
        {
            if (s_Beep == null) s_Beep = ToneUtil.Sweep(500f, 800f, 0.25f);
            if (consoles != null && index < consoles.Length && consoles[index] != null)
                AudioMix.PlayAt(s_Beep, consoles[index].position, 0.8f);
        }

        [Rpc(SendTo.Everyone)]
        void UnlockRpc()
        {
            if (RobotTalk.Instance != null) RobotTalk.Instance.ShowLine("방송탑", "화물 승강기 잠금 해제. 제어실 출입 허가.", 4f);
        }

        bool InLift(Vector3 pos)
        {
            if (liftZone == null) return false;
            Vector3 d = pos - liftZone.position;
            return Mathf.Abs(d.x) <= liftSize.x / 2f && d.y > -0.5f && d.y < liftSize.y && Mathf.Abs(d.z) <= liftSize.z / 2f;
        }

        void Update()
        {
            UpdateVisuals();
            if (!IsSpawned || !IsServer) return;
            bool playing = Active;
            if (playing && !m_WasPlaying && !HostMigration.KeepProgress) ServerReset();
            m_WasPlaying = playing;
            if (!playing || !m_Unlocked.Value || liftTop == null) return;

            // 올라가는 중: 문이 닫혀 있다. 시간이 다 되면 안에 있는 사람을 꼭대기에 내려 준다
            if (Traveling)
            {
                if (GameClock.Now - m_Travel.Value < travelSeconds) return;
                m_Travel.Value = -1;
                m_Arrive.Value = GameClock.Now;
                int k = 0;
                foreach (var p in RobotPlayer.All)
                {
                    if (p == null || p.Suspicion == null || p.Suspicion.IsDetained || !InLift(p.transform.position)) continue;
                    Vector3 off = new Vector3((k % 2) * 1.2f - 0.6f, 0.3f, (k / 2) * 1.2f - 0.6f);
                    p.TeleportRpc(liftTop.position + off, liftTop.eulerAngles.y);
                    k++;
                }
                return;
            }

            bool anyone = false;
            foreach (var p in RobotPlayer.All)
                if (p != null && p.Suspicion != null && !p.Suspicion.IsDetained && InLift(p.transform.position)) { anyone = true; break; }
            if (!anyone) { if (m_RideStart.Value >= 0) m_RideStart.Value = -1; return; }
            if (m_RideStart.Value < 0) { m_RideStart.Value = GameClock.Now; return; }
            if (GameClock.Now - m_RideStart.Value < rideSeconds) return;
            m_RideStart.Value = -1;
            m_Travel.Value = GameClock.Now; // 문 닫힘 → 출발
            RideRpc();
        }

        [Rpc(SendTo.Everyone)]
        void RideRpc()
        {
            // 모터가 점점 높아지는 소리 (올라가는 시간 내내)
            if (s_Lift == null) s_Lift = ToneUtil.Sweep(70f, 220f, travelSeconds);
            if (liftZone != null) AudioMix.PlayAt(s_Lift, liftZone.position + Vector3.up * 1.5f, 1f);
        }

        void UpdateVisuals()
        {
            bool on = Active;
            if (consoleLamps != null)
                for (int i = 0; i < consoleLamps.Length; i++)
                    if (consoleLamps[i] != null) consoleLamps[i].enabled = on && IsLit(i);
            bool open = on && m_Unlocked.Value && !Traveling; // 올라가는 동안은 문이 닫힌다
            if (liftBlocker != null && liftBlocker.enabled == open) liftBlocker.enabled = !open;
            if (liftDoor != null)
            {
                var lp = liftDoor.localPosition;
                lp.y = Mathf.MoveTowards(lp.y, m_DoorBaseY + (open ? 3.2f : 0f), Time.deltaTime * 2.5f);
                liftDoor.localPosition = lp;
            }
        }

        void OnGUI()
        {
            if (!Active || CutscenePlayer.Playing || RobotPlayer.Local == null) return;
            if (m_Style == null) m_Style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, richText = true };
            float ui = Screen.height / 1080f;
            m_Style.fontSize = Mathf.RoundToInt(22 * ui);
            float w = 760 * ui, x = (Screen.width - w) / 2f;
            var me = RobotPlayer.Local.transform.position;
            if (Traveling && InLift(me))
            {
                // 층 표시: 1층 → 2층 → 3층 → 제어실, 끝에 화면이 어두워졌다가 꼭대기에서 밝아진다
                float t = Mathf.Clamp01((float)(GameClock.Now - m_Travel.Value) / travelSeconds);
                string[] floors = { "1층", "2층", "3층", "제어실" };
                string floor = floors[Mathf.Min(3, Mathf.FloorToInt(t * 4f))];
                Lang.Label(new Rect(x, 620 * ui, w, 36 * ui), $"▲ 화물 승강기 · {floor}", m_Style);
                DrawFade(Mathf.InverseLerp(0.8f, 1f, t));
                return;
            }
            float since = (float)(GameClock.Now - m_Arrive.Value);
            if (since < 0.8f && liftTop != null && Vector3.Distance(me, liftTop.position) < 4f)
                DrawFade(1f - since / 0.8f);
            if (m_RideStart.Value >= 0 && InLift(me))
            {
                float t = Mathf.Clamp01((float)(GameClock.Now - m_RideStart.Value) / rideSeconds);
                Lang.Label(new Rect(x, 620 * ui, w, 36 * ui), $"화물 승강기 출발 준비 {Mathf.RoundToInt(t * 100f)}%", m_Style);
            }
        }

        static void DrawFade(float a)
        {
            if (a <= 0f) return;
            if (s_Black == null) { s_Black = new Texture2D(1, 1); s_Black.SetPixel(0, 0, Color.black); s_Black.Apply(); }
            var c = GUI.color;
            GUI.color = new Color(0, 0, 0, Mathf.Clamp01(a));
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), s_Black);
            GUI.color = c;
        }
    }
}
