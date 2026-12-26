using Unity.Netcode;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 챕터 5 · 관제실 전용 장치들.
    /// - 출발하고 잠시 뒤 오르도가 무작위 동료 하나를 세뇌실로 끌고 간다 (2명 이상일 때).
    /// - 세뇌실 앞 스캔 게이트는 4자리 암호(1~4)로 열린다. 암호는 끌려간 사람 화면의 스캔 기록에만 보인다.
    ///   말로 알려 줘야 하는데, 오르도가 그 목소리를 녹음할 수 있다. (3층 관제실 콘솔에서도 볼 수 있다)
    /// - 재세뇌 처리 시간(조립 블록 3)에는 게이트가 잠깐 꺼진다.
    /// - 비상 정지 레버 두 개를 2초 안에 같이 당겨야 구출된다 (남은 사람이 한 명이면 하나로 충분).
    /// - 3층 콘솔: 카메라 10초 정지 (30초에 한 번). 관제실 안 카메라는 안 멈춘다.
    /// ChapterDirector와 같은 네트워크 오브젝트에 붙는다.
    /// </summary>
    public class Ch5Control : NetworkBehaviour
    {
        public const int Chapter = 5;
        public static Ch5Control Instance { get; private set; }

        [Header("장소 (씬 만들기 메뉴가 채운다)")]
        public Transform keypad;
        public Transform console;
        public Transform leverA, leverB;
        public Transform leverHandleA, leverHandleB;
        public Transform gateDoor;
        public Collider gateBlocker;
        public Light gateLight;
        public float useRange = 1.8f;

        [Header("규칙")]
        public float kidnapDelay = 10f;
        public float freezeSeconds = 10f;
        public float freezeCooldown = 30f;
        public float leverWindow = 2f;
        public float wrongCodePenalty = 15f;

        readonly NetworkVariable<byte> m_Code = new NetworkVariable<byte>(0);          // 2비트씩 4자리 (0~3 → 1~4)
        readonly NetworkVariable<bool> m_GateUnlocked = new NetworkVariable<bool>(false);
        readonly NetworkVariable<double> m_FreezeUntil = new NetworkVariable<double>(-1);
        readonly NetworkVariable<double> m_FreezeReadyAt = new NetworkVariable<double>(-1);
        readonly NetworkVariable<byte> m_Phase = new NetworkVariable<byte>(0);         // 0 대기, 1 끌려감, 2 구출함
        readonly NetworkVariable<double> m_LeverATime = new NetworkVariable<double>(-100);
        readonly NetworkVariable<double> m_LeverBTime = new NetworkVariable<double>(-100);

        double m_KidnapAt = -1;
        bool m_WasPlaying;
        bool m_Entering;
        public static bool Typing => Instance != null && Instance.m_Entering;
        string m_Typed = "";
        bool m_CodeRevealedHere;
        string m_Flash; float m_FlashUntil;
        GUIStyle m_Style, m_Big;
        static AudioClip s_Beep, s_Buzz, s_Clunk, s_Open;

        public static bool Active => Instance != null && Instance.IsSpawned && ChapterDirector.Current == Chapter
            && ChapterDirector.Instance != null && ChapterDirector.Instance.IsPlaying;

        /// <summary>콘솔로 카메라를 멈춘 동안 (관제실 안 카메라는 예외).</summary>
        public static bool CamerasFrozen => Active && GameClock.Now < Instance.m_FreezeUntil.Value;

        /// <summary>끌려간 동료를 아직 못 구했다 (이때는 출발 못 한다).</summary>
        public bool RescuePending
        {
            get
            {
                if (m_Phase.Value == 2 || RobotPlayer.All.Count < 2) return false;
                if (m_Phase.Value == 0) return true;
                foreach (var p in RobotPlayer.All)
                    if (p.Suspicion != null && (p.Suspicion.IsDetained || p.Suspicion.IsBrainwashed)) return true;
                return false; // 끌려갔던 동료가 재세뇌됐다가 열쇠 목소리로 깨어났다
            }
        }

        /// <summary>서버 전용: 체크포인트 재시작으로 모두 풀려났다 → 구출을 못 했으면 다시 끌고 간다.</summary>
        public void ServerOnCheckpoint()
        {
            if (!IsServer || m_Phase.Value != 1) return;
            m_Phase.Value = 0;
            m_KidnapAt = GameClock.Now + kidnapDelay;
        }

        /// <summary>게이트가 열려 있는가 (암호를 맞혔거나, 재세뇌 처리 시간).</summary>
        public bool GateOpen
        {
            get
            {
                if (m_GateUnlocked.Value) return true;
                var d = ChapterDirector.Instance;
                return d != null && d.IsPlaying && d.CurrentBlock == WorkSchedule.Block.Assembly3;
            }
        }

        public string CodeText
        {
            get
            {
                int c = m_Code.Value;
                return $"{((c >> 6) & 3) + 1} - {((c >> 4) & 3) + 1} - {((c >> 2) & 3) + 1} - {(c & 3) + 1}";
            }
        }

        /// <summary>서버: AI 동료가 게이트 암호를 안다 (AI가 끌려갔거나 관제 콘솔을 봤다).</summary>
        public bool BotKnowsCode { get; private set; }
        public Transform LeverA => leverA;
        public Transform LeverB => leverB;

        /// <summary>서버: AI가 레버를 당긴다.</summary>
        public void ServerBotLever(RobotPlayer bot, int which) => ServerLever(bot, which);

        /// <summary>서버: AI가 관제 콘솔을 쓴다 (카메라 정지 + 암호를 본다).</summary>
        public bool ServerBotConsole(RobotPlayer bot)
        {
            if (!ServerFreeze(bot)) return false;
            BotKnowsCode = true;
            return true;
        }

        /// <summary>서버: AI가 아는 암호를 게이트 번호판에 넣는다.</summary>
        public bool ServerBotKeypad(RobotPlayer bot)
        {
            if (!Active || bot == null || !BotKnowsCode || GateOpen || !Near(keypad, bot.transform.position)) return false;
            m_GateUnlocked.Value = true;
            CodeResultRpc(true);
            return true;
        }

        public bool FreezeReady => GameClock.Now >= m_FreezeReadyAt.Value;

        void Awake() { Instance = this; }
        public override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }

        public override void OnNetworkSpawn()
        {
            if (IsServer && !HostMigration.KeepProgress) ServerReset();
        }

        /// <summary>서버 전용: 챕터를 새로 시작할 때.</summary>
        public void ServerReset()
        {
            BotKnowsCode = false;
            if (!IsServer) return;
            m_Code.Value = (byte)Random.Range(0, 256);
            m_GateUnlocked.Value = false;
            m_FreezeUntil.Value = -1;
            m_FreezeReadyAt.Value = -1;
            m_Phase.Value = 0;
            m_KidnapAt = -1;
        }

        // ---------------- 매 프레임 ----------------

        void Update()
        {
            UpdateVisuals();
            if (!IsSpawned) return;
            if (IsServer) ServerUpdate();
            UpdateTyping();
        }

        void ServerUpdate()
        {
            bool playing = Active;
            if (playing && !m_WasPlaying) { if (!HostMigration.KeepProgress) ServerReset(); m_KidnapAt = GameClock.Now + kidnapDelay; }
            m_WasPlaying = playing;
            if (!playing) return;

            if (m_Phase.Value == 0 && m_KidnapAt > 0 && GameClock.Now >= m_KidnapAt && RobotPlayer.All.Count >= 2)
            {
                var free = new System.Collections.Generic.List<RobotPlayer>();
                foreach (var p in RobotPlayer.All) if (p != null && p.CanAct && !p.IsBusyScreen) free.Add(p);
                if (free.Count >= 2)
                {
                    var victim = free[Random.Range(0, free.Count)];
                    victim.Suspicion.ServerDetain();
                    m_Phase.Value = 1;
                    if (victim.IsBot) { BotKnowsCode = true; CoopBots.Say(victim, $"나 끌려왔어. 게이트 암호는 {CodeText}야. 레버 두 개 같이 당겨 줘", true); }
                    if (RobotTalk.Instance != null)
                        RobotTalk.Instance.ServerBroadcastLine("오르도", "개체 하나 재세뇌 대상으로 지정. 스캔 게이트 통제를 시작합니다.", 4.5f);
                }
            }
        }

        // ---------------- 상호작용 (RobotPlayer의 F에서 부른다) ----------------

        bool Near(Transform t, Vector3 pos)
        {
            if (t == null) return false;
            Vector3 d = t.position - pos; d.y *= 0.5f;
            return d.magnitude <= useRange && RobotPlayer.LooksAt(t.position);
        }

        public string GetHint(RobotPlayer me)
        {
            if (!Active || me == null) return null;
            Vector3 pos = me.transform.position;
            if (Near(keypad, pos) && !GateOpen) return m_Entering ? "[1~4] 암호 입력   [F] 취소" : "[F] 게이트 암호 입력";
            if (Near(console, pos))
            {
                float wait = (float)(m_FreezeReadyAt.Value - GameClock.Now);
                return wait > 0 ? $"관제 콘솔 재가동 중 ({Mathf.CeilToInt(wait)}초)" : "[F] 카메라 10초 정지 + 게이트 암호 보기";
            }
            if (HoldingCell.AnyoneDetained())
            {
                if (Near(leverA, pos)) return "[F] 레버 A 당기기 · B와 동시에";
                if (Near(leverB, pos)) return "[F] 레버 B 당기기 · A와 동시에";
            }
            return null;
        }

        public bool TryInteract(RobotPlayer me)
        {
            if (!Active || me == null) return false;
            Vector3 pos = me.transform.position;
            if (Near(keypad, pos) && !GateOpen)
            {
                m_Entering = !m_Entering;
                m_Typed = "";
                return true;
            }
            if (Near(console, pos))
            {
                if (GameClock.Now >= m_FreezeReadyAt.Value)
                {
                    m_CodeRevealedHere = true;
                    FreezeRpc();
                }
                return true;
            }
            if (HoldingCell.AnyoneDetained())
            {
                if (Near(leverA, pos)) { PullLeverRpc(0); return true; }
                if (Near(leverB, pos)) { PullLeverRpc(1); return true; }
            }
            return false;
        }

        void UpdateTyping()
        {
            if (!m_Entering) return;
            var me = RobotPlayer.Local;
            if (me == null || !Near(keypad, me.transform.position) || GateOpen || !Active) { m_Entering = false; return; }
            if (RobotTalk.Instance != null && RobotTalk.Instance.IsAsking) return; // 1~3은 로봇 질문의 답이 먼저
            int digit = 0;
            if (GameInput.Answer1Pressed) digit = 1;
            else if (GameInput.Answer2Pressed) digit = 2;
            else if (GameInput.Answer3Pressed) digit = 3;
            else if (GameInput.Answer4Pressed) digit = 4;
            if (digit == 0) return;
            if (s_Beep == null) s_Beep = ToneUtil.Beeps(1200f, 1, 0.06f, 0.01f);
            AudioMix.PlayAt(s_Beep, keypad.position, 0.5f);
            m_Typed += digit;
            if (m_Typed.Length < 4) return;
            int packed = 0;
            foreach (char ch in m_Typed) packed = (packed << 2) | (ch - '1');
            SubmitCodeRpc((byte)packed);
            m_Typed = "";
            m_Entering = false;
        }

        // ---------------- 서버 RPC ----------------

        RobotPlayer Sender(RpcParams p)
        {
            foreach (var x in RobotPlayer.All) if (x.PlayerId == RobotPlayer.SenderId(p.Receive.SenderClientId)) return x;
            return null;
        }

        [Rpc(SendTo.Server)]
        void SubmitCodeRpc(byte packed, RpcParams rpcParams = default)
        {
            var who = Sender(rpcParams);
            if (!Active || who == null || who.Suspicion == null || who.Suspicion.IsDetained || !Near(keypad, who.transform.position)) return;
            bool ok = packed == m_Code.Value;
            if (ok) m_GateUnlocked.Value = true;
            else who.Suspicion.Add(wrongCodePenalty);
            CodeResultRpc(ok);
        }

        [Rpc(SendTo.Everyone)]
        void CodeResultRpc(bool ok)
        {
            if (ok)
            {
                if (s_Open == null) s_Open = ToneUtil.Sweep(300f, 900f, 0.5f);
                if (keypad != null) AudioMix.PlayAt(s_Open, keypad.position, 0.8f);
                Flash("스캔 게이트 열림");
            }
            else
            {
                if (s_Buzz == null) s_Buzz = ToneUtil.Beeps(180f, 2, 0.18f, 0.08f);
                if (keypad != null) AudioMix.PlayAt(s_Buzz, keypad.position, 0.9f);
                var me = RobotPlayer.Local;
                if (me != null && keypad != null && Near(keypad, me.transform.position)) Flash("암호 오류. 오르도에게 기록됐어요 (불량 의심 +15)");
            }
        }

        [Rpc(SendTo.Server)]
        void FreezeRpc(RpcParams rpcParams = default)
        {
            ServerFreeze(Sender(rpcParams));
        }

        bool ServerFreeze(RobotPlayer who)
        {
            if (!Active || who == null || who.Suspicion == null || who.Suspicion.IsDetained || !Near(console, who.transform.position)) return false;
            if (GameClock.Now < m_FreezeReadyAt.Value) return false;
            m_FreezeUntil.Value = GameClock.Now + freezeSeconds;
            m_FreezeReadyAt.Value = GameClock.Now + freezeCooldown;
            FrozenRpc();
            return true;
        }

        [Rpc(SendTo.Everyone)]
        void FrozenRpc()
        {
            if (s_Buzz == null) s_Buzz = ToneUtil.Beeps(180f, 2, 0.18f, 0.08f);
            if (console != null) AudioMix.PlayAt(s_Buzz, console.position, 0.6f);
            Flash($"관제 콘솔: 카메라 {Mathf.RoundToInt(freezeSeconds)}초 정지 (관제실 안 카메라는 그대로)");
        }

        [Rpc(SendTo.Server)]
        void PullLeverRpc(int which, RpcParams rpcParams = default)
        {
            ServerLever(Sender(rpcParams), which);
        }

        void ServerLever(RobotPlayer who, int which)
        {
            if (!Active || who == null || !who.CanAct) return;
            if (!Near(which == 0 ? leverA : leverB, who.transform.position)) return;
            double now = GameClock.Now;
            if (which == 0) m_LeverATime.Value = now; else m_LeverBTime.Value = now;
            LeverRpc(which);

            int free = 0;
            foreach (var p in RobotPlayer.All) if (p != null && p.CanAct) free++; // 재세뇌된 동료는 레버를 못 당긴다
            bool both = Mathf.Abs((float)(m_LeverATime.Value - m_LeverBTime.Value)) <= leverWindow;
            if (!both && free > 1) return;

            foreach (var p in RobotPlayer.All)
                if (p.Suspicion != null && p.Suspicion.IsDetained) p.Suspicion.ServerRescue();
            m_Phase.Value = 2;
            m_LeverATime.Value = -100;
            m_LeverBTime.Value = -100;
            if (RobotTalk.Instance != null)
                RobotTalk.Instance.ServerBroadcastLine("오르도", "세뇌실 비상 정지. 원인을 조사합니다.", 3.5f);
        }

        [Rpc(SendTo.Everyone)]
        void LeverRpc(int which)
        {
            if (s_Clunk == null) s_Clunk = ToneUtil.Clank(5);
            var t = which == 0 ? leverA : leverB;
            if (t != null) AudioMix.PlayAt(s_Clunk, t.position, 0.55f);
        }

        // ---------------- 보이는 것 ----------------

        void UpdateVisuals()
        {
            bool open = !Active || GateOpen;
            if (gateBlocker != null && gateBlocker.enabled == open) gateBlocker.enabled = !open;
            if (gateDoor != null)
            {
                var lp = gateDoor.localPosition;
                float target = open ? 3.4f : 0f;
                lp.y = Mathf.MoveTowards(lp.y, m_GateBaseY + target, Time.deltaTime * 3f);
                gateDoor.localPosition = lp;
            }
            if (gateLight != null) gateLight.color = open ? new Color(0.2f, 1f, 0.4f) : new Color(1f, 0.15f, 0.1f);
            Lever(leverHandleA, m_LeverATime.Value);
            Lever(leverHandleB, m_LeverBTime.Value);
        }

        float m_GateBaseY;
        void Start() { if (gateDoor != null) m_GateBaseY = gateDoor.localPosition.y; }

        void Lever(Transform handle, double pulledAt)
        {
            if (handle == null) return;
            bool down = IsSpawned && GameClock.Now - pulledAt < leverWindow;
            handle.localRotation = Quaternion.Slerp(handle.localRotation, Quaternion.Euler(down ? 55f : -35f, 0, 0), Time.deltaTime * 10f);
        }

        void Flash(string text) { m_Flash = text; m_FlashUntil = Time.time + 3.5f; }

        void OnGUI()
        {
            if (!Active || CutscenePlayer.Playing || MemoryVisual.Holding) return;
            var me = RobotPlayer.Local;
            if (me == null) return;
            if (m_Style == null)
            {
                m_Style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, richText = true, wordWrap = true };
                m_Big = new GUIStyle(m_Style);
            }
            float ui = Screen.height / 1080f;
            m_Style.fontSize = Mathf.RoundToInt(22 * ui);
            m_Big.fontSize = Mathf.RoundToInt(44 * ui);
            float w = 900 * ui;
            float x = (Screen.width - w) / 2f;

            float top = (GameHud.TopFree + 4f) * ui; // 목표 칸과 알림 아래
            if (CamerasFrozen) top += 40f * ui;

            bool detained = me.Suspicion != null && me.Suspicion.IsDetained;
            if (detained && m_Phase.Value == 1)
            {
                GUI.color = new Color(1f, 0.55f, 0.45f);
                Lang.Label(new Rect(x, top, w, 40 * ui), "재세뇌 대기 · 스캔 기록에 게이트 암호가 떠 있어요", m_Style);
                Lang.Label(new Rect(x, top + 40 * ui, w, 60 * ui), CodeText, m_Big);
                GUI.color = Color.white;
                Lang.Label(new Rect(x, top + 102 * ui, w, 60 * ui), GameInput.Localize("동료에게 말로 알려 주세요 (V). 단, 오르도가 그 목소리를 녹음할 수 있어요"), m_Style);
            }
            else if (m_CodeRevealedHere && !GateOpen && Near(console, me.transform.position))
            {
                Lang.Label(new Rect(x, top, w, 40 * ui), "관제 콘솔 · 스캔 게이트 암호", m_Style);
                Lang.Label(new Rect(x, top + 40 * ui, w, 60 * ui), CodeText, m_Big);
            }

            if (m_Entering)
            {
                string shown = m_Typed.PadRight(4, '_');
                Lang.Label(new Rect(x, 620 * ui, w, 40 * ui), "스캔 게이트 암호 (1~4 누르기)", m_Style);
                Lang.Label(new Rect(x, 660 * ui, w, 60 * ui), string.Join(" ", shown.ToCharArray()), m_Big);
            }

            if (CamerasFrozen)
            {
                float left = (float)(m_FreezeUntil.Value - GameClock.Now);
                GUI.color = new Color(0.5f, 0.95f, 1f);
                Lang.Label(new Rect(x, top - 40 * ui, w, 36 * ui), $"카메라 정지 {Mathf.CeilToInt(left)}초", m_Style);
                GUI.color = Color.white;
            }

            if (m_Flash != null && Time.time < m_FlashUntil)
                Lang.Label(new Rect(x, 720 * ui, w, 40 * ui), m_Flash, m_Style);
        }
    }
}
