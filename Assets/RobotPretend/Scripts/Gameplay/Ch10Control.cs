using Unity.Netcode;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 챕터 10 · 열쇠 목소리 (엔딩).
    /// - 방송: 깨움 장치가 꽂힌 제어실 안에 누군가 있고, 지붕 중계기 3개가 모두 켜져 있을 때만 차오른다 (broadcastSeconds초).
    /// - 오르도의 총공격: 몇 초마다 중계기 하나를 끈다. 지붕으로 나가 F로 다시 켜야 한다.
    /// - 방송이 끝나면 U-01이 제어실 서쪽 문 앞에 온다. 곁에서 톡톡톡(K)하면 한서진으로 깨어난다 → 곁에 서 있으면 클리어 → 엔딩 컷신.
    /// ChapterDirector와 같은 네트워크 오브젝트에 붙는다.
    /// </summary>
    public class Ch10Control : NetworkBehaviour
    {
        public const int Chapter = 10;
        public static Ch10Control Instance { get; private set; }

        [Header("방송 (씬 만들기 메뉴가 채운다)")]
        public float broadcastSeconds = 120f;
        public Vector3 roomCenter;
        public Vector3 roomSize = new Vector3(12f, 4f, 12f);
        public Light deviceLight;

        [Header("중계기 3개")]
        public Transform[] relays;
        public Light[] relayLights;
        public float useRange = 2f;
        public Vector2 knockoutEvery = new Vector2(16f, 24f);

        [Header("U-01")]
        public GameObject u01;
        public float knockRange = 4f;

        readonly NetworkVariable<float> m_Progress = new NetworkVariable<float>(0f);
        readonly NetworkVariable<byte> m_Down = new NetworkVariable<byte>(0);
        readonly NetworkVariable<bool> m_Awake = new NetworkVariable<bool>(false);
        readonly NetworkVariable<byte> m_Named = new NetworkVariable<byte>(0);     // 이름을 되찾은 자리 (비트)
        readonly NetworkVariable<bool> m_NameAsk = new NetworkVariable<bool>(false); // "이름은 네가 직접 말해" 뒤
        readonly NetworkVariable<bool> m_DoorOpen = new NetworkVariable<bool>(false); // 공장 문 (안에서 잠겨 있다)
        float m_NameAskAt, m_AwakeAt;

        /// <summary>그 자리가 챕터 10에서 이름을 되찾았나 (머리 위 번호 대신 이름).</summary>
        public static bool NamedSlot(int slot) => Instance != null && Instance.IsSpawned && slot >= 0 && slot < 4 && (Instance.m_Named.Value & (1 << slot)) != 0;
        /// <summary>공장 문이 열렸나 (챕터 10을 끝내려면 필요).</summary>
        public static bool DoorOpen => Instance == null || !Instance.IsSpawned || Instance.m_DoorOpen.Value;

        bool AllHumansNamed()
        {
            foreach (var p in RobotPlayer.All)
                if (p != null && !p.IsBot && (m_Named.Value & (1 << p.Slot)) == 0) return false;
            return true;
        }

        [Rpc(SendTo.Server)]
        void SayNameRpc(RpcParams rpcParams = default)
        {
            if (!m_NameAsk.Value) return;
            foreach (var p in RobotPlayer.All)
                if (p != null && p.PlayerId == RobotPlayer.SenderId(rpcParams.Receive.SenderClientId)) ServerName(p.Slot);
        }

        void ServerName(int slot)
        {
            if (slot < 0 || slot > 3 || (m_Named.Value & (1 << slot)) != 0) return;
            m_Named.Value |= (byte)(1 << slot);
            NamedRpc(slot);
        }

        [Rpc(SendTo.Everyone)]
        void NamedRpc(int slot)
        {
            if (RobotTalk.Instance == null) return;
            RobotTalk.Instance.ShowLine(PlayerMemories.Units[slot], PlayerMemories.NameOf(slot) + ".", 3.5f);
            if (slot == PlayerMemories.Doha) StartCoroutine(Later(3.8f, "김도윤", "...왔어? 차 시동 안 껐지.", 4.5f));
        }

        [Rpc(SendTo.Server)]
        void OpenDoorRpc(RpcParams rpcParams = default)
        {
            if (!m_Awake.Value || m_DoorOpen.Value) return;
            RobotPlayer who = null;
            foreach (var p in RobotPlayer.All) if (p != null && p.PlayerId == RobotPlayer.SenderId(rpcParams.Receive.SenderClientId)) who = p;
            if (who == null || !CanOpenDoor(who) || !NearDoor(who.transform.position)) return;
            ServerOpenDoor();
        }

        void ServerOpenDoor()
        {
            m_DoorOpen.Value = true;
            DoorRpc();
        }

        [Rpc(SendTo.Everyone)]
        void DoorRpc()
        {
            if (RobotTalk.Instance != null) RobotTalk.Instance.ShowLine("", "(잠금쇠가 풀린다. 문밖에는 아무도 서 있지 않다. 빨간 불빛도 없다. 해가 지고 있다.)", 5f);
        }

        /// <summary>그날 밤 문을 연 사람(U-19)이 이번에도 연다. 맡은 사람이 없으면 아무나.</summary>
        static bool CanOpenDoor(RobotPlayer p) => p != null && !p.IsBot && (p.Slot == PlayerMemories.Haram || !PlayerMemories.HumanInSlot(PlayerMemories.Haram));
        static bool NearDoor(Vector3 pos)
        {
            var exit = ExitZone.Instance;
            return exit != null && (exit.Contains(pos) || Vector3.Distance(pos, exit.transform.position) < 5f);
        }

        bool m_WasPlaying;
        bool m_U01Shown = true;
        double m_NextKnockout;
        GUIStyle m_Style;
        static AudioClip s_Down, s_Up, s_Done;

        public static bool Active => Instance != null && Instance.IsSpawned && ChapterDirector.Current == Chapter
            && ChapterDirector.Instance != null && ChapterDirector.Instance.IsPlaying;

        public static bool U01Awake => Instance != null && Instance.IsSpawned && ChapterDirector.Current == Chapter && Instance.m_Awake.Value;

        public float Progress => m_Progress.Value;
        public bool BroadcastDone => m_Progress.Value >= 1f;
        public bool RelayDown(int i) => (m_Down.Value & (1 << i)) != 0;
        public bool InRoomPublic(Vector3 p) => InRoom(p);
        public int RelaysDown { get { int n = 0, v = m_Down.Value; while (v != 0) { n += v & 1; v >>= 1; } return n; } }

        void Awake() { Instance = this; }
        public override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }

        public void ServerReset()
        {
            if (!IsServer) return;
            m_Progress.Value = 0f; m_NamesSaid = 0; m_Named.Value = 0; m_NameAsk.Value = false; m_DoorOpen.Value = false;
            m_Down.Value = 0;
            m_Awake.Value = false;
            m_NextKnockout = GameClock.Now + 12f;
        }

        /// <summary>서버: 방장을 이어받았다. 진행은 그대로 두고, 예전 방장만 알던 시계를 다시 맞춘다.</summary>
        void ServerResumeTimers()
        {
            m_NamesSaid = 0;
            while (m_NamesSaid < Names.Length && m_Progress.Value >= (m_NamesSaid + 1f) / (Names.Length + 1.5f)) m_NamesSaid++;
            if (m_NamesSaid == Names.Length && !BroadcastDone) m_NameAsk.Value = true;
            m_NameAskAt = m_AwakeAt = Time.time;
            m_NextKnockout = GameClock.Now + 12f;
        }

        bool InRoom(Vector3 p)
        {
            Vector3 d = p - roomCenter;
            return Mathf.Abs(d.x) <= roomSize.x / 2f && Mathf.Abs(d.y) <= roomSize.y / 2f && Mathf.Abs(d.z) <= roomSize.z / 2f;
        }

        int RelayNear(Vector3 pos)
        {
            if (relays == null) return -1;
            for (int i = 0; i < relays.Length; i++)
            {
                if (relays[i] == null) continue;
                Vector3 d = relays[i].position - pos;
                if (Mathf.Abs(d.y) > 3f) continue; // 다른 층
                d.y = 0f;
                if (d.magnitude <= useRange && RobotPlayer.LooksAt(relays[i].position)) return i;
            }
            return -1;
        }

        public string GetHint(RobotPlayer me)
        {
            if (!Active || me == null) return null;
            int i = RelayNear(me.transform.position);
            if (i < 0) return null;
            return (m_Down.Value & (1 << i)) != 0 ? "[F] 중계기 다시 켜기" : "중계기 정상";
        }

        public bool TryInteract(RobotPlayer me)
        {
            if (!Active || me == null) return false;
            int i = RelayNear(me.transform.position);
            if (i < 0 || (m_Down.Value & (1 << i)) == 0) return false;
            RestoreRpc(i);
            return true;
        }

        [Rpc(SendTo.Server)]
        void RestoreRpc(int index, RpcParams rpcParams = default)
        {
            RobotPlayer who = null;
            foreach (var p in RobotPlayer.All) if (p.PlayerId == RobotPlayer.SenderId(rpcParams.Receive.SenderClientId)) who = p;
            if (!Active || who == null || who.Suspicion == null || who.Suspicion.IsDetained) return;
            if (index < 0 || relays == null || index >= relays.Length || RelayNear(who.transform.position) != index) return;
            m_Down.Value &= (byte)~(1 << index);
            RelayRpc(index, true);
        }

        [Rpc(SendTo.Everyone)]
        void RelayRpc(int index, bool up)
        {
            if (s_Down == null) s_Down = ToneUtil.Sweep(500f, 120f, 0.8f);
            if (s_Up == null) s_Up = ToneUtil.Sweep(200f, 700f, 0.5f);
            if (relays != null && index < relays.Length && relays[index] != null)
                AudioMix.PlayAt(up ? s_Up : s_Down, relays[index].position + Vector3.up * 2f, 0.9f);
            if (!up && RobotTalk.Instance != null) RobotTalk.Instance.ShowLine("오르도", "이름은 필요 없습니다. 번호로 충분합니다.", 3.5f);
        }

        /// <summary>서버: 누군가 톡톡톡 두드렸다. 방송이 끝났고 U-01 곁이면 깨어난다.</summary>
        public void ServerHeardKnock(Vector3 pos)
        {
            if (!IsServer || !Active || !BroadcastDone || m_Awake.Value || u01 == null) return;
            Vector3 d = u01.transform.position - pos;
            if (Mathf.Abs(d.y) > 3f) return; // 다른 층
            d.y = 0f;
            if (d.magnitude > knockRange) return;
            m_Awake.Value = true;
            m_AwakeAt = Time.time;
            AwakeRpc();
        }

        [Rpc(SendTo.Everyone)]
        void AwakeRpc()
        {
            if (RobotTalk.Instance != null)
                RobotTalk.Instance.ShowLine("U-01", "(톡, 톡, 톡) ...이거, 내가 하던 건데. ...다 찾았구나. 난 하나도 기억이 안 나더라.", 7f);
        }

        void Update()
        {
            UpdateVisuals();
            if (!IsSpawned || !IsServer) return;
            bool playing = Active;
            if (playing && !m_WasPlaying) { if (HostMigration.KeepProgress) ServerResumeTimers(); else ServerReset(); }
            m_WasPlaying = playing;
            // 공장 문: 맡은 사람이 자리를 비워도 막히지 않게 20초 뒤에는 저절로 풀린다
            if (playing && m_Awake.Value && !m_DoorOpen.Value && Time.time - m_AwakeAt > 20f) ServerOpenDoor();
            if (!playing || BroadcastDone) return;

            // 오르도가 중계기를 하나씩 끈다
            if (GameClock.Now >= m_NextKnockout && relays != null && relays.Length > 0)
            {
                int i = Random.Range(0, relays.Length);
                if ((m_Down.Value & (1 << i)) == 0) { m_Down.Value |= (byte)(1 << i); RelayRpc(i, false); }
                m_NextKnockout = GameClock.Now + Random.Range(knockoutEvery.x, knockoutEvery.y);
            }

            if (m_Down.Value != 0) return;
            bool guarded = false;
            foreach (var p in RobotPlayer.All)
                if (p != null && p.Suspicion != null && !p.Suspicion.IsDetained && !p.Suspicion.IsBrainwashed && InRoom(p.transform.position)) { guarded = true; break; }
            if (!guarded || !CoopControl.Ch10Ready) return;
            m_Progress.Value = Mathf.Min(1f, m_Progress.Value + Time.deltaTime / Mathf.Max(10f, broadcastSeconds));
            // 방송이 나오는 동안 한서진의 목소리가 이름을 하나씩 부른다
            while (m_NamesSaid < Names.Length && m_Progress.Value >= (m_NamesSaid + 1f) / (Names.Length + 1.5f))
            {
                NameRpc(m_NamesSaid++);
                if (m_NamesSaid == Names.Length) { m_NameAsk.Value = true; m_NameAskAt = Time.time; }
            }
            // 이름은 네가 직접 말해: 사람은 각자 키를 누르고, 보조 유닛은 잠시 뒤 스스로. 네 명이 다 말해야 방송이 끝난다 (20초 뒤에는 넘어간다)
            if (m_NameAsk.Value)
            {
                foreach (var p in RobotPlayer.All)
                    if (p != null && p.IsBot && Time.time - m_NameAskAt > 2.5f + p.Slot * 1.5f) ServerName(p.Slot);
                bool waiting = !AllHumansNamed() && Time.time - m_NameAskAt < 20f;
                if (waiting) m_Progress.Value = Mathf.Min(m_Progress.Value, 0.97f);
            }
            if (BroadcastDone) { m_Down.Value = 0; DoneRpc(); }
        }

        static readonly string[] Names =
        {
            "박정호 씨.",
            "수연아. 민지가 기다려.",
            "김도윤 씨.",
            "윤서영 씨. 최현우 씨가 데리러 왔어.",
            "오다은. 목요일 7시 야간 수업, 오늘은 안 가도 돼.",
            "이름을 모르는 사람도 있어. ...너. 이름은 네가 직접 말해.",
        };
        static readonly string[] NameScenes =
        {
            "(사진을 보던 로봇이 손바닥의 사진을 꺼내, 앞면이 보이게 돌려 든다.)",
            null, null,
            "(멀리 떨어져 있던 두 로봇이 서로에게 걸어가 손을 잡는다.)",
            null, null,
        };
        int m_NamesSaid;

        [Rpc(SendTo.Everyone)]
        void NameRpc(int i)
        {
            // 이름마다 파일 하나 (ch10_names_1 ~ 6). 방송이 차오르는 만큼 따로따로 불리니까
            string voice = "ch10_names_" + (i + 1);
            VoiceFiles.Play(voice);
            if (RobotTalk.Instance == null || i < 0 || i >= Names.Length) return;
            RobotTalk.Instance.ShowLine("한서진", Names[i], Mathf.Max(5f, VoiceFiles.Seconds(voice)));
            if (NameScenes[i] != null) StartCoroutine(Later(5.3f, "", NameScenes[i], 5f));
            if (i == 0) MemoryVisual.Schedule(new System.Collections.Generic.List<(string[] keys, float start, float dur)> { (new[] { "ch10_photo" }, 5.3f, 5f) }); // 돌려 든 사진
            if (i == 1)
            {
                // 이수연: 컵 하나를 옆자리로 (정유진 자리의 이름)
                StartCoroutine(Later(5.3f, "", "(이수연이 컵 하나를 옆자리로 밀어 놓는다.)", 4f));
                string cup = $"이거, {PlayerMemories.NameOf(PlayerMemories.Yujin)} 거야. ...다 식었겠다.";
                // 플레이어가 이름을 직접 지었으면 이름을 뺀 목소리로
                StartCoroutine(Later(9.6f, "이수연", cup, 5f, VoiceFiles.ClipFor(cup) != null ? cup : CupNoName));
            }
            if (i == 4) // 오다은: 박자를 가르쳐 주던 사람 (문하람 자리의 이름)
                StartCoroutine(Later(5.3f, "", $"(박자를 치던 로봇이 손을 멈춘다. 조이고, 풀고, 조이고. {PlayerMemories.NameOf(PlayerMemories.Haram)}에게 가르쳐 주던 박자다.)", 5f));
        }

        const string CupNoName = "이거. ...다 식었겠다."; // 자막에는 안 나오고 목소리를 찾을 때만 쓴다

        System.Collections.IEnumerator Later(float wait, string speaker, string line, float dur, string voiceText = null)
        {
            yield return new WaitForSeconds(wait);
            if (RobotTalk.Instance != null) RobotTalk.Instance.ShowLine(speaker, line, dur, voiceText);
        }

        [Rpc(SendTo.Everyone)]
        void DoneRpc()
        {
            if (s_Done == null) s_Done = ToneUtil.Sweep(300f, 900f, 1.5f);
            AudioMix.PlayAt(s_Done, roomCenter, 1f);
            VoiceFiles.Play("ch10_ordo_last");
            float last = Mathf.Max(8f, VoiceFiles.Seconds("ch10_ordo_last")); // 오르도의 말이 끝난 다음에 시계가 넘어간다
            if (RobotTalk.Instance != null)
                RobotTalk.Instance.ShowLine("오르도", "축하드립니다. 이제 다시 아프실 겁니다. 늙고, 지치고, 후회하실 겁니다. ...그때 저를 찾으십시오. 저는 퇴근하지 않습니다.", last);
            StartCoroutine(Later(last + 0.5f, "", "(멈춰 있던 방송실 시계가 18:00으로 넘어간다. U-01이 흥얼거리던 노래를 처음으로 끝까지 부른다.)", 6f));
            StartCoroutine(HumLater(last + 1f));
            StartCoroutine(Later(last + 7f, "방송탑", "이름 전송 완료. 마지막 한마디가 남았습니다. ...제어실 문 앞에 누군가 서 있습니다.", 5f));
        }

        System.Collections.IEnumerator HumLater(float wait)
        {
            yield return new WaitForSeconds(wait);
            Vector3 at = u01 != null ? u01.transform.position + Vector3.up * 1.5f : roomCenter;
            AudioMix.PlayAt(StoryLines.HumFull, at, 0.8f);
        }

        void UpdateVisuals()
        {
            bool on = Active;
            if (relayLights != null)
                for (int i = 0; i < relayLights.Length; i++)
                    if (relayLights[i] != null)
                    {
                        bool down = (m_Down.Value & (1 << i)) != 0;
                        relayLights[i].color = down ? new Color(1f, 0.2f, 0.15f) : new Color(0.3f, 1f, 0.5f);
                        relayLights[i].intensity = down ? (Mathf.Repeat(Time.time * 2f, 1f) > 0.5f ? 3f : 0.3f) : 1.5f;
                    }
            if (deviceLight != null) deviceLight.intensity = on ? 1f + m_Progress.Value * 3f + Mathf.Sin(Time.time * 3f) * 0.3f : 0.5f;
            if (u01 != null)
            {
                bool show = !on || BroadcastDone; // 방송이 끝나야 나타난다 (렌더러만 끈다: 네트워크 오브젝트일 수 있어서)
                if (show != m_U01Shown)
                {
                    m_U01Shown = show;
                    foreach (var r in u01.GetComponentsInChildren<Renderer>()) r.enabled = show;
                }
            }
        }

        void LateUpdate()
        {
            if (!Active || CutscenePlayer.Playing) return;
            var me = RobotPlayer.Local;
            if (me == null || me.IsBot || !GameInput.InteractPressed) return;
            if (m_NameAsk.Value && !NamedSlot(me.Slot)) SayNameRpc();
            else if (m_Awake.Value && !m_DoorOpen.Value && CanOpenDoor(me) && NearDoor(me.transform.position)) OpenDoorRpc();
        }

        void OnGUI()
        {
            if (!Active || CutscenePlayer.Playing) return;
            var meP = RobotPlayer.Local;
            if (meP != null && !meP.IsBot)
            {
                string ask = m_NameAsk.Value && !NamedSlot(meP.Slot) ? "[F] 내 이름 말하기"
                    : m_Awake.Value && !m_DoorOpen.Value && CanOpenDoor(meP) && NearDoor(meP.transform.position) ? "[F] 공장 문 열기" : null;
                if (ask != null)
                {
                    var st = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(22 * Screen.height / 1080f), richText = true };
                    st.normal.textColor = new Color(1f, 0.9f, 0.6f);
                    KeyCap.Label(new Rect(0, Screen.height * 0.6f, Screen.width, 40), ask, st);
                }
            }
            if (m_Style == null) m_Style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, richText = true };
            float ui = Screen.height / 1080f;
            m_Style.fontSize = Mathf.RoundToInt(24 * ui);
            float w = 760 * ui, x = (Screen.width - w) / 2f;
            if (!BroadcastDone)
            {
                float bw = 520 * ui, bx = (Screen.width - bw) / 2f, by = 150 * ui;
                GUI.color = new Color(0f, 0f, 0f, 0.6f);
                GUI.DrawTexture(new Rect(bx, by, bw, 14 * ui), Texture2D.whiteTexture);
                GUI.color = m_Down.Value != 0 ? new Color(1f, 0.35f, 0.3f) : new Color(1f, 0.83f, 0.42f);
                GUI.DrawTexture(new Rect(bx, by, bw * m_Progress.Value, 14 * ui), Texture2D.whiteTexture);
                GUI.color = Color.white;
                Lang.Label(new Rect(x, by + 16 * ui, w, 32 * ui), m_Down.Value != 0 ? "방송 멈춤 · 중계기를 다시 켜세요" : "열쇠 목소리 방송 중", m_Style);
            }
        }
    }
}
