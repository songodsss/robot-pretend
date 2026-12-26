using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>들고 있는 물건의 종류. 서버가 정해서 모두에게 알려준다.</summary>
    public enum CarryKind : byte
    {
        None = 0,
        Small = 1,      // 혼자 드는 작은 부품
        HeavyAlone = 2, // 무거운 부품을 혼자 잡고 있음 (동료가 반대쪽을 잡아야 움직인다)
        HeavyPair = 3,  // 둘이 함께 들고 있음
    }

    /// <summary>
    /// 플레이어 로봇. 이동, 달리기, 점프, 배터리, 줍기, 작업 동작을 맡는다.
    ///
    /// 네트워크 방식: 움직임은 "내 컴퓨터가 직접" 계산하고(반응이 빠르다),
    /// 위치는 NetworkTransform이 다른 사람에게 전해준다.
    /// 의심 게이지 같은 규칙 판정은 호스트(서버)가 한다.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class RobotPlayer : NetworkBehaviour
    {
        public static RobotPlayer Local { get; private set; }
        public static readonly List<RobotPlayer> All = new List<RobotPlayer>();

        // ---- AI 동료 (빈자리를 채우는 로봇, 호스트가 움직인다) ----
        readonly NetworkVariable<byte> m_BotIndex = new NetworkVariable<byte>(0);
        // 게임 안 번호 (+1, 0 = 아직 안 정함). 나간 사람의 로봇을 AI가 이어받거나 다시 돌려줘도 그대로다
        readonly NetworkVariable<ulong> m_Identity = new NetworkVariable<ulong>(0);
        // 나간 사람 대신 AI가 움직이는 중
        readonly NetworkVariable<bool> m_StandIn = new NetworkVariable<bool>(false);
        /// <summary>AI가 움직이는 로봇인가 (빈자리를 채운 AI, 또는 나간 사람을 이어받은 AI).</summary>
        public bool IsBot => m_BotIndex.Value > 0 || m_StandIn.Value;
        /// <summary>나간 사람의 로봇을 AI가 이어받아 움직이는 중.</summary>
        public bool IsStandIn => m_StandIn.Value;
        public int BotIndex => m_BotIndex.Value;
        /// <summary>이 로봇 몸에서 푼 부위 (능력 비트 + ChapterDirector.QuietLand, RepairSignal). 사람마다 따로 푼다.</summary>
        readonly NetworkVariable<ushort> m_Body = new NetworkVariable<ushort>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public ushort Body => m_Body.Value;
        public bool BodyApplied; // 서버: 저장된 몸을 이미 입혔다
        public void ServerSetBody(ushort bits) { if (IsServer) m_Body.Value = bits; }
        /// <summary>조용한 착지: 숨은 기록 4-C를 찾았고 이 몸의 발바닥을 풀었다.</summary>
        public bool QuietLanding => (m_Body.Value & ChapterDirector.QuietLand) != 0 && ClueDirector.Instance != null && (ClueDirector.Instance.Upgrades & ClueUpgrade.SuperJumpQuiet) != 0;
        /// <summary>게임 안에서 쓰는 사람 번호 (사람 = 처음 접속 번호, 빈자리 AI = 1000+). 이어받아도 바뀌지 않는다.</summary>
        public ulong PlayerId => m_Identity.Value != 0 ? m_Identity.Value - 1 : m_BotIndex.Value > 0 ? 1000UL + m_BotIndex.Value : OwnerClientId;
        // 자리 (+1, 0 = 아직 안 정함). 서버가 빈자리를 골라 준다: 나갔다 다시 들어와도 번호가 겹치지 않는다
        readonly NetworkVariable<byte> m_Seat = new NetworkVariable<byte>(0);
        public ulong IdentityRaw => m_Identity.Value;
        public void ServerSetSeat(int slot) { if (IsServer) m_Seat.Value = (byte)(Mathf.Clamp(slot, 0, 3) + 1); }

        /// <summary>서버: 겹치지 않는 번호와 자리를 정한다 (사람은 앞자리부터, 빈자리 AI는 뒷자리부터).</summary>
        void ServerPickIdentityAndSeat()
        {
            if (m_Identity.Value == 0)
            {
                ulong want = (m_BotIndex.Value > 0 ? 1000UL + m_BotIndex.Value : OwnerClientId) + 1;
                bool taken = false; ulong top = 0;
                foreach (var p in All)
                {
                    if (p == null || p == this) continue;
                    if (p.m_Identity.Value == want) taken = true;
                    if (p.m_BotIndex.Value == 0 && p.m_Identity.Value > top) top = p.m_Identity.Value;
                }
                m_Identity.Value = taken ? top + 1 : want; // 방장이 바뀐 방에서는 접속 번호가 처음부터 다시 매겨진다
            }
            if (m_Seat.Value != 0) return;
            int used = 0, botSeat = -1;
            foreach (var p in All)
            {
                if (p == null || p == this || p.m_Seat.Value == 0) continue;
                used |= 1 << (p.m_Seat.Value - 1);
                if (p.m_BotIndex.Value > 0 && (botSeat < 0 || p.m_Seat.Value - 1 < botSeat)) botSeat = p.m_Seat.Value - 1;
            }
            int seat = -1;
            if (m_BotIndex.Value > 0) { for (int i = 3; i >= 0 && seat < 0; i--) if ((used & (1 << i)) == 0) seat = i; }
            else { for (int i = 0; i < 4 && seat < 0; i++) if ((used & (1 << i)) == 0) seat = i; }
            if (seat < 0) seat = m_BotIndex.Value == 0 && botSeat >= 0 ? botSeat : (int)(OwnerClientId % 4); // AI가 앉은 자리면 그 AI가 곧 비켜 준다
            m_Seat.Value = (byte)(seat + 1);
        }

        /// <summary>서버 (방장 이어받기): 스폰하기 전에 예전 번호와 자리를 정한다. standIn = 아직 안 돌아온 사람 대신 AI가 움직인다.</summary>
        public void ServerAdopt(ulong identity, int slot, bool standIn)
        {
            m_Identity.Value = identity;
            m_Seat.Value = (byte)(Mathf.Clamp(slot, 0, 3) + 1);
            if (standIn) m_StandIn.Value = true;
        }

        /// <summary>시작 자리와 번호판에 쓰는 순번 (빈자리 AI는 뒤쪽 자리부터).</summary>
        public int Slot => m_Seat.Value > 0 ? m_Seat.Value - 1 : m_BotIndex.Value > 0 ? Mathf.Max(1, 4 - m_BotIndex.Value) : (int)(PlayerId % 4);
        /// <summary>서버: AI 동료가 장치를 만지는 동안 그 AI (호스트가 대신 보내는 요청을 그 AI의 것으로 본다).</summary>
        public static RobotPlayer ActingBot;
        /// <summary>요청을 보낸 접속 번호 → 게임 안 번호 (돌아와서 이어받은 사람은 예전 번호).</summary>
        public static ulong SenderId(ulong sender)
        {
            if (ActingBot != null && sender == NetworkManager.ServerClientId) return ActingBot.PlayerId;
            foreach (var p in All) if (p != null && !p.IsBot && p.OwnerClientId == sender) return p.PlayerId;
            return sender;
        }
        public static int HumanCount { get { int n = 0; foreach (var p in All) if (p != null && !p.IsBot) n++; return n; } }
        /// <summary>서버: 스폰하기 전에 AI 동료로 정한다.</summary>
        public void ServerInitBot(byte index) { m_BotIndex.Value = index; }
        BotBrain m_Brain;

        /// <summary>서버: 나간 사람의 로봇을 AI가 이어받는다 (자리, 번호, 소지품, 의심, 갇힌 상태 그대로).</summary>
        public void ServerBecomeStandIn()
        {
            if (!IsServer || m_StandIn.Value) return;
            if (m_Identity.Value == 0) m_Identity.Value = OwnerClientId + 1;
            m_StandIn.Value = true;
            if (m_Brain == null) { m_Brain = gameObject.AddComponent<BotBrain>(); m_Brain.Init(this); }
            m_Battery.Value = Mathf.Max(m_Battery.Value, BatteryMax * 0.5f);
        }

        /// <summary>서버: 돌아온 사람에게 이 로봇을 돌려준다.</summary>
        public void ServerReturnTo(ulong clientId)
        {
            if (!IsServer || !m_StandIn.Value) return;
            if (m_Brain != null) { Destroy(m_Brain); m_Brain = null; }
            m_StandIn.Value = false;
            NetworkObject.ChangeOwnership(clientId);
        }

        /// <summary>서버: AI가 두드린다 (사람이 두드린 신호에 대답할 때).</summary>
        public void BotKnock() { if (IsServer && IsBot) KnockRpc(); }

        void OnStandInChanged(bool before, bool now)
        {
            var voice = GetComponent<VoiceChat>();
            if (voice != null) voice.enabled = !IsBot;
            if (now && Local == this) Local = null;
            if (!now) TryBecomeLocal();
        }

        public override void OnGainedOwnership()
        {
            base.OnGainedOwnership();
            TryBecomeLocal();
        }

        /// <summary>손님: 돌아와서 예전 로봇을 넘겨받았으면 그 로봇이 내 몸이 된다.</summary>
        void TryBecomeLocal()
        {
            if (IsServer || !IsOwner || IsBot || Local == this) return;
            Local = this;
            HideOwnBodyFromMyCamera();
            if (PlayerCamera.Instance != null) PlayerCamera.Instance.SetTarget(this);
            var voice = GetComponent<VoiceChat>();
            if (voice != null) { voice.enabled = true; voice.OwnerReturned(); }
        }

        [Header("속도 (m/s)")]
        [Tooltip("평범한 작업 로봇의 걸음. 카메라 앞에서는 이 속도로 걸어야 안전하다.")]
        public float walkSpeed = 2.2f;
        [Tooltip("로봇 능력: 질주. 감시 구역에서 쓰면 의심이 크게 오른다.")]
        public float runSpeed = 8f;
        public float smallCarrySpeedMultiplier = 0.8f;
        public float heavyCarrySpeedMultiplier = 0.55f;
        public float turnDegreesPerSecond = 1440f;

        [Header("점프")]
        [Tooltip("로봇 능력: 높이 뛰기 (m)")]
        public float jumpHeight = 2.8f;
        [Tooltip("능력을 풀기 전에도 쓸 수 있는 작은 점프 (m). 컨베이어 정도는 넘는다")]
        public float hopHeight = 1.2f;
        [Tooltip("로봇 능력: 슈퍼점프 (m). Shift를 누른 채 Space. 캣워크(2.5 m)에서 뛰면 천장 길(6 m)에 닿는다")]
        public float superJumpHeight = 4.4f;
        public float superJumpCost = 34f;
        public float gravity = -22f;

        [Header("배터리")]
        public float batteryMax = 100f;
        public float runDrainPerSecond = 14f;
        public float jumpCost = 18f;
        public float dashCost = 22f;
        public float jamCost = 25f;
        public float jamCooldown = 14f;
        public float disguiseCost = 35f;
        public float disguiseSeconds = 8f;

        [Header("대시 (음성 기록 #2로 해금)")]
        public float dashSpeed = 15f;
        public float dashSeconds = 0.22f;
        public float dashCooldown = 1.0f;
        [Tooltip("충전소 근처에 서 있으면 초당 이만큼 찬다.")]
        public float chargePerSecond = 30f;

        [Header("상호작용")]
        public float interactRange = 2.0f;

        [Header("테스트용")]
        [Tooltip("켜면 튜토리얼/음성 기록과 상관없이 모든 능력을 쓸 수 있다")]
        public bool debugAllAbilities;

        /// <summary>호스트가 의심 판정에 쓰는 행동 표시. 내 컴퓨터가 써서 보낸다.</summary>
        [System.Flags]
        public enum Flag : byte
        {
            None = 0,
            Running = 1,
            Airborne = 2,
            Talking = 4,
            Working = 8,
            Moving = 16,
            Charging = 32,
            InTutorial = 64, // 오프닝 튜토리얼 중 (의심 판정 제외)
            Dashing = 128,   // 대시 중 (카메라 앞이면 의심 크게)
        }

        readonly NetworkVariable<float> m_Battery = new NetworkVariable<float>(100f,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<byte> m_Flags = new NetworkVariable<byte>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        /// <summary>행동 표시 두 번째 묶음 (Flag가 꽉 차서).</summary>
        public enum Flag2 : byte { None = 0, Sliding = 1, Pressing = 2, Naming = 4, Watching = 8 }
        readonly NetworkVariable<byte> m_Flags2 = new NetworkVariable<byte>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        /// <summary>이름을 적거나 영상, 기억을 보느라 움직일 수 없는가. 그동안은 감시하지도 붙잡지도 않는다.</summary>
        public bool IsBusyScreen => Has2(Flag2.Naming) || Has2(Flag2.Watching);
        public bool Has2(Flag2 f) => ((Flag2)m_Flags2.Value & f) != 0;

        [Header("슬라이딩 (달리다가 대시)")]
        public float slideSeconds = 0.8f;
        public float slideStartSpeed = 8f;
        public float slideEndSpeed = 3f;
        public float slideHeight = 0.9f;
        float m_SlideUntil, m_PressUntil;
        Vector3 m_SlideDir;
        float m_StandHeight;
        Vector3 m_StandCenter;
        public bool IsSliding => Time.time < m_SlideUntil;

        /// <summary>근처에 미끄러지는 중인 사람이 있는가 (반쯤 닫힌 셔터 밑을 지나가게).</summary>
        public static bool AnySlidingNear(Vector3 pos, float radius)
        {
            foreach (var p in All)
                if (p != null && p.IsSpawned && p.Has2(Flag2.Sliding) && (p.transform.position - pos).sqrMagnitude < radius * radius) return true;
            return false;
        }
        readonly NetworkVariable<byte> m_Carry = new NetworkVariable<byte>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<double> m_DisguiseUntil = new NetworkVariable<double>(-1,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        /// <summary>스캔 위장 중 (검문소와 전수 검사를 정상 유닛처럼 통과).</summary>
        public bool IsDisguised => GameClock.Now < m_DisguiseUntil.Value;
        public float DisguiseSecondsLeft => Mathf.Max(0f, (float)(m_DisguiseUntil.Value - GameClock.Now));

        CharacterController m_Controller;
        NetworkTransform m_NetTransform;
        SuspicionMeter m_Suspicion;
        float m_VerticalVelocity;
        float m_DashUntil;
        float m_DashReadyAt;
        float m_KnockReadyAt;
        float m_JamReadyAt;
        static AudioClip s_KnockClip;
        Vector3 m_DashDir;

        // ---- 바라보고 있는 것만 만질 수 있다 ----
        const float LookHalfAngle = 60f;
        /// <summary>F 안내를 찾거나 F를 처리하는 동안의 사람 플레이어. 그때만 장치 찾기 함수들이 방향까지 따진다 (AI와 서버 판정은 거리만).</summary>
        static RobotPlayer s_Looker;

        /// <summary>지금 F를 쓰려는 사람이 이쪽을 보고 있는가 (그런 사람이 없으면 언제나 true).</summary>
        public static bool LooksAt(Vector3 target) => s_Looker == null || s_Looker.IsFacing(target);

        /// <summary>화면이 이쪽을 향해 있는가. 발밑처럼 아주 가까우면 방향은 따지지 않는다.</summary>
        public bool IsFacing(Vector3 target)
        {
            Vector3 to = target - transform.position; to.y = 0f;
            if (to.sqrMagnitude < 0.25f) return true;
            float yaw = !IsBot && PlayerCamera.Instance != null ? PlayerCamera.Instance.Yaw : transform.eulerAngles.y;
            return Vector3.Angle(Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, to) <= LookHalfAngle;
        }

        // 작업대 동작: 화면에 뜬 순서대로 Q와 E를 누른다. 튜토리얼에서는 늘 Q → E → Q,
        // 그 뒤로는 하나 만들 때마다 순서가 바뀌고, 챕터가 올라가면 길어진다
        char[] m_WorkPattern = { 'Q', 'E', 'Q' };
        static int WorkLength => ChapterDirector.Current >= 4 ? 5 : ChapterDirector.Current >= 2 ? 4 : 3;

        // 부품 하나 = 나사 4개 (나사마다 키 순서가 바뀐다)
        public const int ScrewsPerPart = 4;
        int m_Screws;
        /// <summary>지금 부품에서 조이고 있는 나사가 몇 번째인가 (1부터).</summary>
        public int ScrewNumber => m_Screws + 1;
        /// <summary>내가 배정받은 작업대 앞인가. 다른 작업대에서는 일하는 척만 되고 부품은 세지 않는다.</summary>
        public bool AtMyBench => WorkAssignment.AtBench(WorkAssignment.MyBench, transform.position);

        void NextWorkPattern()
        {
            if (Has(Flag.InTutorial)) { m_WorkPattern = new[] { 'Q', 'E', 'Q' }; return; }
            string before = new string(m_WorkPattern);
            var next = new char[WorkLength];
            for (int tries = 0; tries < 20; tries++)
            {
                bool q = false, e = false;
                for (int i = 0; i < next.Length; i++)
                {
                    next[i] = Random.value < 0.5f ? 'Q' : 'E';
                    if (next[i] == 'Q') q = true; else e = true;
                }
                if (q && e && new string(next) != before) break; // 한 키만 이어지거나 방금 것과 같은 순서는 피한다
            }
            m_WorkPattern = next;
        }

        /// <summary>지금 만드는 것의 키 순서를 화면 글자로: "[Q] [E] [Q]".</summary>
        public string WorkKeysText
        {
            get
            {
                var sb = new System.Text.StringBuilder();
                foreach (char c in m_WorkPattern) { if (sb.Length > 0) sb.Append(' '); sb.Append('[').Append(c).Append(']'); }
                return sb.ToString();
            }
        }

        int m_WorkIndex;
        float m_WorkingUntil;

        /// <summary>작업 동작을 끝까지 성공한 횟수 (튜토리얼용).</summary>
        public int WorkCyclesCompleted { get; private set; }

        public float Battery => m_Battery.Value;
        /// <summary>숨은 기록 업그레이드까지 더한 배터리 최대치.</summary>
        public float BatteryMax => batteryMax * ClueDirector.BatteryMultiplier;
        public float Battery01 => BatteryMax > 0f ? m_Battery.Value / BatteryMax : 0f;
        public bool IsDashing => Time.time < m_DashUntil;
        public CarryKind Carry => (CarryKind)m_Carry.Value;
        public SuspicionMeter Suspicion => m_Suspicion;
        public bool Has(Flag f) => ((Flag)m_Flags.Value & f) != 0;

        /// <summary>카메라가 확인하는 몸 위치 (가슴 높이).</summary>
        public Vector3 ChestPoint => transform.position + Vector3.up * 1.2f;
        public Vector3 HeadPoint => transform.position + Vector3.up * 1.65f;

        /// <summary>화면에 보일 유닛 번호. U-07, U-11, U-15 ...</summary>
        /// <summary>오르도와 공장 로봇이 부르는 이름: 번호 (챕터 10에서 이름을 말하면 이름).</summary>
        public string UnitName => Ch10Control.NamedSlot(Slot) ? PlayerMemories.NameOf(Slot) : m_Suspicion != null && m_Suspicion.Plate > 0 ? $"U-{m_Suspicion.Plate:00}" : $"U-{7 + Slot * 4:00}";
        /// <summary>동료끼리 보이는 이름: 챕터 2에서 정한 이름 (아직이면 번호).</summary>
        public string TeamName => PlayerMemories.TeamName(Slot) ?? UnitName;
        public bool IsBrainwashed => m_Suspicion != null && m_Suspicion.IsBrainwashed;
        /// <summary>지금 제 몸을 스스로 쓸 수 있는가 (갇혔거나 끌려가거나 재세뇌된 몸이 아니다). "몇 명이 할 수 있나"를 셀 때 쓴다.</summary>
        public bool CanAct => m_Suspicion != null && !m_Suspicion.IsDetained && !m_Suspicion.IsCaptured && !m_Suspicion.IsBrainwashed;

        /// <summary>작업 동작 가운데 지금 누를 차례 (0부터).</summary>
        public int WorkStep => m_WorkIndex;
        /// <summary>작업대에서 다음에 눌러야 할 키 (HUD용). 작업대 앞이 아니거나 작업대를 보고 있지 않으면 '\0'.</summary>
        public char NextWorkKey => Can(Ability.Work) && Workstation.FindFaced(this) != null ? m_WorkPattern[m_WorkIndex] : '\0';

        /// <summary>
        /// 이 능력을 지금 쓸 수 있는가.
        /// 기본 조작은 튜토리얼에서, 로봇 능력은 음성 기록으로 풀린다.
        /// </summary>
        public bool Can(Ability a)
        {
            if (debugAllAbilities) return true;
            Ability have = Ability.None;
            if (IsOwner && !IsBot)
                have |= TutorialDirector.Instance != null ? TutorialDirector.Instance.Unlocked : Ability.Basic;
            else
                have |= Ability.Basic;
            if (ChapterDirector.Instance != null && ChapterDirector.Instance.IsSpawned)
            {
                have |= (Ability)(m_Body.Value & ~(ChapterDirector.QuietLand | ChapterDirector.RepairSignal)); // 내 몸에서 푼 것만
                if (ChapterDirector.Instance.IsInLobby) have |= Ability.Basic; // 기지에서는 기본 조작 모두
            }
            return (have & a) == a;
        }

        void Awake()
        {
            m_Controller = GetComponent<CharacterController>();
            if (m_Controller != null) { m_StandHeight = m_Controller.height; m_StandCenter = m_Controller.center; }
            m_NetTransform = GetComponent<NetworkTransform>();
            m_Suspicion = GetComponent<SuspicionMeter>();
            // 나가도 로봇은 남는다 (AI가 이어받는다)
            var no = GetComponent<NetworkObject>();
            if (no != null) no.DontDestroyWithOwner = true;
        }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            m_StandIn.OnValueChanged += OnStandInChanged;
            if (IsServer) ServerPickIdentityAndSeat();
            if (IsBot)
            {
                if (IsServer)
                {
                    m_Battery.Value = BatteryMax;
                    m_Brain = gameObject.AddComponent<BotBrain>();
                    m_Brain.Init(this);
                }
                var voice = GetComponent<VoiceChat>();
                if (voice != null) voice.enabled = false;
            }
            else if (IsOwner)
            {
                Local = this;
                m_Battery.Value = BatteryMax;
                HideOwnBodyFromMyCamera();
                if (PlayerCamera.Instance != null) PlayerCamera.Instance.SetTarget(this);

                // 시작 위치: 내 번호에 맞는 작업대 앞
                // 시작 위치: 기지에 모여 있는 중이면 숨은 기지, 챕터 중이면 내 번호의 작업대 앞
                var director = ChapterDirector.Instance;
                bool lobby = director != null && director.IsInLobby;
                var spawn = SpawnPoint.Get(Slot, lobby);
                if (spawn != null) TeleportLocal(spawn.position + Vector3.up * 0.3f, spawn.eulerAngles.y);
            }
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            m_StandIn.OnValueChanged -= OnStandInChanged;
            if (Local == this) { Local = null; if (m_Muffle != null) m_Muffle.enabled = false; } // 재세뇌된 채 나가도 타이틀 소리는 먹먹하지 않게
        }

        /// <summary>1인칭이라 내 몸은 내 화면에서 숨긴다 (거울에는 비친다).</summary>
        void HideOwnBodyFromMyCamera()
        {
            var visual = GetComponent<RobotVisual>();
            Transform model = visual != null && visual.model != null ? visual.model : (transform.childCount > 0 ? transform.GetChild(0) : null);
            if (model == null) return;
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                r.gameObject.layer = PlayerCamera.LocalBodyLayer;
        }

        // 재세뇌된 몸의 습관: 세뇌된 지 얼마 안 돼서 아주 드물게 (약 3분에 한 번) 흥얼거린다
        public float brainwashedHabitPeriod = 180f;
        float m_HabitPlayedAt = -999f;

        void UpdateBrainwashedHabit()
        {
            var visual = GetComponent<RobotVisual>();
            if (visual == null) return;
            if (!IsBrainwashed) { if (m_HabitPlayedAt > -999f) { visual.habitHeadTilt = 0f; m_HabitPlayedAt = -999f; } return; }
            // 모든 컴퓨터에서 같은 때에 나오도록 게임 시계로 정한다
            double phase = (GameClock.Now + PlayerId * 47.0) % brainwashedHabitPeriod;
            const float dur = 3.2f;
            if (phase < dur)
            {
                if (Time.time - m_HabitPlayedAt > dur + 1f)
                {
                    m_HabitPlayedAt = Time.time;
                    AudioMix.PlayAt(NpcHabit.HumClip, transform.position + Vector3.up * 1.5f, 0.45f);
                }
                float t = (float)phase, w = Mathf.Sin(Mathf.PI * t / dur);
                visual.habitHeadTilt = Mathf.Sin(t * 2.4f) * 9f * w;
            }
            else visual.habitHeadTilt = 0f;
        }

        void Update()
        {
            if (!IsSpawned) return;
            UpdateBrainwashedHabit();
            if (!IsOwner) return;
            if (!IsBot && Local != this) return; // 방금 나간 사람의 로봇 (곧 AI가 이어받는다): 내 키로 움직이지 않는다
            if (UpdatePinned()) return; // 붙잡혀 끌려가는 중: 몸이 잠겨 있다
            CheckFellOutOfWorld();

            bool bot = IsBot && m_Brain != null;
            var tutorial = bot ? null : TutorialDirector.Instance;
            bool autopilot = tutorial != null && tutorial.IsAutopilot;
            bool inputEnabled = bot ? !IsBrainwashed
                : !autopilot && !ClueJournal.IsOpen && !PlayerMemories.Runner.NamingOpen && !CutscenePlayer.Playing && !MemoryVisual.Holding && !IsBrainwashed && (PlayerCamera.Instance == null || PlayerCamera.Instance.InputEnabled);
            if (!bot) UpdateMuffle();
            Vector2 move = !bot && inputEnabled && Can(Ability.Move) ? GameInput.Move : Vector2.zero;
            var carry = Carry;
            bool runIn = bot ? m_Brain.Run : GameInput.RunHeld;
            bool jumpIn = bot ? m_Brain.ConsumeJump() : GameInput.JumpPressed;
            bool dashIn = !bot && GameInput.DashPressed;

            // ---- 이동 방향 (카메라 기준, AI는 두뇌가 정한 방향) ----
            float yaw = bot ? m_Brain.Yaw : PlayerCamera.Instance != null ? PlayerCamera.Instance.Yaw : transform.eulerAngles.y;
            Quaternion yawRot = Quaternion.Euler(0f, yaw, 0f);
            Vector3 wishDir = bot ? (inputEnabled ? Vector3.ClampMagnitude(m_Brain.Wish, 1f) : Vector3.zero) : yawRot * new Vector3(move.x, 0f, move.y);
            bool moving = wishDir.sqrMagnitude > 0.01f;

            // ---- 달리기 (로봇 능력, 배터리 소모) ----
            bool canRun = carry == CarryKind.None || carry == CarryKind.Small;
            bool running = inputEnabled && moving && runIn && canRun && m_Battery.Value > 0f && Can(Ability.Run);

            float speed = running ? runSpeed : walkSpeed;
            if (carry == CarryKind.Small) speed *= smallCarrySpeedMultiplier;
            else if (carry == CarryKind.HeavyPair) speed *= heavyCarrySpeedMultiplier;
            else if (carry == CarryKind.HeavyAlone) speed *= 0.35f; // 혼자서는 거의 못 끈다

            // ---- 점프 (로봇 능력, 배터리 소모) ----
            bool grounded = m_Controller.isGrounded;
            if (grounded && m_VerticalVelocity < 0f) m_VerticalVelocity = -2f;
            bool super = runIn && Can(Ability.SuperJump);
            float cost = super ? superJumpCost * (QuietLanding ? 0.75f : 1f) : jumpCost;
            if (inputEnabled && Can(Ability.Jump) && jumpIn && grounded && carry == CarryKind.None && m_Battery.Value >= cost)
            {
                m_VerticalVelocity = Mathf.Sqrt(2f * (super ? superJumpHeight : jumpHeight) * -gravity);
                m_Battery.Value = Mathf.Max(0f, m_Battery.Value - cost);
            }
            // 기본 점프: 높이 뛰기를 풀기 전에도 낮게는 뛸 수 있다 (배터리 안 씀). 카메라에 보이면 공중에 뜬 만큼 의심은 오른다
            else if (inputEnabled && !Can(Ability.Jump) && Can(Ability.Move) && jumpIn && grounded && carry == CarryKind.None)
                m_VerticalVelocity = Mathf.Sqrt(2f * hopHeight * -gravity);
            m_VerticalVelocity += gravity * Time.deltaTime;

            // ---- 슬라이딩: 달리다가 대시 키 → 몸을 낮춰 미끄러진다. 낮은 틈이나 반쯤 닫힌 셔터 밑을 지나간다 ----
            if (inputEnabled && running && grounded && Can(Ability.Dash) && dashIn && Time.time >= m_DashReadyAt
                && carry == CarryKind.None && m_Battery.Value >= dashCost * 0.7f)
            {
                m_SlideDir = transform.forward;
                m_SlideUntil = Time.time + slideSeconds;
                m_DashReadyAt = Time.time + slideSeconds + 0.4f;
                m_Battery.Value = Mathf.Max(0f, m_Battery.Value - dashCost * 0.7f);
            }
            bool sliding = IsSliding;
            UpdateSlideCapsule(sliding);

            // ---- 대시 (로봇 능력, 배터리 소모): 짧게 확 튀어 나간다 ----
            if (!sliding && inputEnabled && Can(Ability.Dash) && dashIn && Time.time >= m_DashReadyAt
                && carry == CarryKind.None && m_Battery.Value >= dashCost)
            {
                m_DashDir = moving ? wishDir.normalized : yawRot * Vector3.forward;
                m_DashUntil = Time.time + dashSeconds;
                m_DashReadyAt = Time.time + dashCooldown;
                m_Battery.Value = Mathf.Max(0f, m_Battery.Value - dashCost);
            }
            bool dashing = IsDashing;

            Vector3 velocity = (dashing ? m_DashDir * dashSpeed : wishDir * speed) + Vector3.up * m_VerticalVelocity;
            if (sliding)
            {
                float t = 1f - (m_SlideUntil - Time.time) / slideSeconds;
                velocity = m_SlideDir * Mathf.Lerp(slideStartSpeed, slideEndSpeed, t) + Vector3.up * m_VerticalVelocity;
            }
            velocity += TramCar.CarryVelocity(transform.position); // 트램에 탔으면 차와 같이 간다
            m_Controller.Move(velocity * Time.deltaTime);

            // 1인칭: 몸은 항상 카메라가 보는 방향을 향한다
            transform.rotation = Quaternion.RotateTowards(transform.rotation, yawRot, turnDegreesPerSecond * Time.deltaTime);

            // ---- 배터리 ----
            bool charging = false;
            float battery = m_Battery.Value;
            if (running) battery -= runDrainPerSecond * Time.deltaTime;
            else if (ChargingStation.IsNear(transform.position))
            {
                charging = battery < BatteryMax;
                // 충전 시간에는 충전이 두 배 빠르다 (필요한 만큼만 충전하고 다시 움직이게)
                var director = ChapterDirector.Instance;
                bool chargeTime = director != null && director.IsPlaying && director.CurrentBlock == WorkSchedule.Block.Charging;
                battery += chargePerSecond * (chargeTime ? 2f : 1f) * Time.deltaTime;
            }
            battery -= Ch8Control.HeatDrainAt(transform.position) * Time.deltaTime; // 챕터 8 주조실 열기
            battery = Mathf.Clamp(battery, 0f, BatteryMax);
            if (!Mathf.Approximately(battery, m_Battery.Value)) m_Battery.Value = battery;

            // ---- 작업대 동작 / 상호작용 (AI는 두뇌가 직접 한다) ----
            if (inputEnabled && !bot)
            {
                if (Can(Ability.Work)) HandleWork();
                if (Can(Ability.Interact) && GameInput.InteractPressed) HandleInteract();
                if (Can(Ability.Interact)) HandleSlots();
                if (Can(Ability.Interact) && GameInput.KnockPressed && Time.time >= m_KnockReadyAt)
                {
                    m_KnockReadyAt = Time.time + 3f;
                    KnockRpc();
                }
                // ---- 통신 방해 (로봇 능력, 배터리 25): 반경 10 m 카메라·녹음이 몇 초 끊긴다 ----
                if (Can(Ability.Jam) && GameInput.JamPressed && Time.time >= m_JamReadyAt && m_Battery.Value >= jamCost)
                {
                    m_JamReadyAt = Time.time + jamCooldown;
                    m_Battery.Value -= jamCost;
                    JamRpc();
                }
                // ---- 열쇠 목소리 녹음기 (Y): 재세뇌된 동료의 몸에 틀면 깨어난다 ----
                if (GameInput.KeyVoicePressed && m_Suspicion != null && m_Suspicion.KeyCharged && Time.time >= m_KeyReadyAt)
                {
                    m_KeyReadyAt = Time.time + 1.5f;
                    KeyVoiceRpc();
                }
                // ---- 스캔 위장 (로봇 능력, 배터리 35): 8초 동안 스캔에 정상 유닛으로 찍힌다 ----
                if (Can(Ability.Disguise) && GameInput.DisguisePressed && !IsDisguised && m_Battery.Value >= disguiseCost)
                {
                    m_Battery.Value -= disguiseCost;
                    DisguiseRpc();
                }
            }

            // ---- 호스트에게 보낼 행동 표시 ----
            Flag flags = Flag.None;
            if (running) flags |= Flag.Running;
            if (dashing) flags |= Flag.Dashing;
            if (!m_Controller.isGrounded) flags |= Flag.Airborne;
            var voice = bot ? null : GetComponent<VoiceChat>();
            bool talking = !bot && (voice != null && voice.enabled ? voice.IsSpeaking : (inputEnabled && Can(Ability.Talk) && GameInput.TalkHeld));
            if (talking) flags |= Flag.Talking;
            if (Time.time < m_WorkingUntil || autopilot) flags |= Flag.Working;
            if (tutorial != null && !tutorial.IsComplete) flags |= Flag.InTutorial;
            if (moving) flags |= Flag.Moving;
            if (charging) flags |= Flag.Charging;
            if ((byte)flags != m_Flags.Value) m_Flags.Value = (byte)flags;
            Flag2 flags2 = Flag2.None;
            if (!bot && PlayerMemories.Runner.NamingOpen) flags2 |= Flag2.Naming;
            if (!bot && (CutscenePlayer.Playing || MemoryVisual.Protected)) flags2 |= Flag2.Watching;
            if (sliding || m_Controller.height < m_StandHeight - 0.05f) flags2 |= Flag2.Sliding;
            if (Time.time < m_PressUntil) flags2 |= Flag2.Pressing;
            if ((byte)flags2 != m_Flags2.Value) m_Flags2.Value = (byte)flags2;
        }

        void HandleWork()
        {
            if (Workstation.FindNear(transform.position) == null)
            {
                m_WorkIndex = 0;
                return;
            }
            if (Workstation.FindFaced(this) == null) return; // 등지고는 일할 수 없다

            char pressed = '\0';
            if (GameInput.WorkQPressed) pressed = 'Q';
            else if (GameInput.WorkEPressed) pressed = 'E';
            if (pressed == '\0') return;
            ProcessWorkKey(pressed);
        }

        /// <summary>AI 동료: 작업대 앞에서 다음 동작을 (틀리지 않고) 한 번 한다.</summary>
        public void BotWorkStep()
        {
            if (Workstation.FindNear(transform.position) == null) { m_WorkIndex = 0; return; }
            ProcessWorkKey(m_WorkPattern[m_WorkIndex]);
        }

        /// <summary>AI 동료: F를 누른 것처럼 (단서, 음성 기록, 기지 단말기는 건드리지 않는다).</summary>
        public void BotInteract()
        {
            ActingBot = this;
            try
            {
                foreach (var part in Part.All)
                    if (part.IsHeldBy(PlayerId))
                    {
                        if (part.CanPack && PackingStation.FindNear(transform.position) != null) part.PackRpc();
                        else part.ToggleHoldRpc();
                        return;
                    }
                var held = FreeableCaptiveNear();
                if (held != null) { m_PressUntil = Time.time + 0.9f; held.Suspicion.ServerBotFree(this); return; }
                var cage = HoldingCell.Instance;
                if (cage != null && cage.IsNearPanel(transform.position) && HoldingCell.AnyoneDetained() && ChapterDirector.Instance != null)
                {
                    m_PressUntil = Time.time + 0.9f;
                    ChapterDirector.Instance.RescueRpc();
                    return;
                }
                if (CoopControl.Instance != null && CoopControl.BotMayUse(transform.position))
                {
                    m_PressUntil = Time.time + 0.9f;
                    CoopControl.Instance.TryInteract(this);
                }
            }
            finally { ActingBot = null; }
        }

        /// <summary>AI 동료: 이 부품을 집는다.</summary>
        public void BotGrab(Part part)
        {
            if (part == null || !part.CanBeGrabbed) return;
            ActingBot = this;
            try { part.ToggleHoldRpc(); } finally { ActingBot = null; }
        }

        void ProcessWorkKey(char pressed)
        {
            if (pressed == m_WorkPattern[m_WorkIndex])
            {
                m_WorkIndex = (m_WorkIndex + 1) % m_WorkPattern.Length;
                m_WorkingUntil = Time.time + 1.6f;
                if (m_WorkIndex == 0)
                {
                    WorkCyclesCompleted++;
                    NextWorkPattern();
                    if (IsBot) { if (m_Suspicion != null) m_Suspicion.ReportWorkCycleRpc(); } // AI는 동료를 도울 시간이 남게 나사 하나로 친다
                    else if (!Has(Flag.InTutorial) && AtMyBench && ++m_Screws >= ScrewsPerPart)
                    {
                        m_Screws = 0;
                        if (m_Suspicion != null) m_Suspicion.ReportWorkCycleRpc();
                    }
                }
            }
            else
            {
                // 동작을 틀렸다! 카메라가 보고 있었다면 의심이 오른다.
                m_WorkIndex = 0;
                m_WorkingUntil = 0f;
                if (m_Suspicion != null) m_Suspicion.ReportWorkMistakeRpc();
            }
        }

        /// <summary>미끄러지는 동안 몸(충돌 캡슐)을 낮춘다. 끝나도 머리 위가 막혀 있으면 일어서지 않는다.</summary>
        void UpdateSlideCapsule(bool sliding)
        {
            if (m_Controller == null || m_StandHeight <= 0f) return;
            float want = sliding ? slideHeight : m_StandHeight;
            if (!sliding && m_Controller.height < m_StandHeight - 0.01f)
            {
                float r = m_Controller.radius * 0.95f;
                Vector3 bottom = transform.position + Vector3.up * (r + 0.05f);
                Vector3 top = transform.position + Vector3.up * (m_StandHeight - r);
                bool blocked = false;
                foreach (var c in Physics.OverlapCapsule(bottom, top, r, ~0, QueryTriggerInteraction.Ignore))
                    if (c != m_Controller && !c.transform.IsChildOf(transform)) { blocked = true; break; }
                if (blocked)
                {
                    // 아직 낮은 틈 밑: 일어서지 말고 앞으로 살짝 밀어 준다
                    m_Controller.Move(transform.forward * 1.5f * Time.deltaTime);
                    return;
                }
            }
            if (Mathf.Approximately(m_Controller.height, want)) return;
            m_Controller.height = want;
            m_Controller.center = new Vector3(m_StandCenter.x, m_StandCenter.y - (m_StandHeight - want) * 0.5f, m_StandCenter.z);
        }

        void HandleInteract()
        {
            s_Looker = IsBot ? null : this;
            try { InteractFaced(); } finally { s_Looker = null; }
        }

        void InteractFaced()
        {
            // 0) 튜토리얼 연습용 나사 통 (이 컴퓨터에만 있다)
            if (TutorialItem.TryUse(this)) return;

            // 1) 들고 있으면: 포장대 앞이면 상자에 담고, 아니면 내려놓기
            foreach (var part in Part.All)
            {
                if (part.IsHeldBy(PlayerId))
                {
                    if (ClueDirector.Instance != null && ClueDirector.Instance.CanUseHere(this, part))
                    {
                        m_PressUntil = Time.time + 0.9f;
                        ClueDirector.Instance.TryInteract(this); // 든 열쇠로 문 열기
                    }
                    else if (part.CanPack && PackingStation.FindNear(transform.position) != null) { part.PackRpc(); PlayerPrefs.SetInt("tip_pack", 1); }
                    else part.ToggleHoldRpc();
                    return;
                }
            }

            // 2) 가까운 부품 줍기
            Part best = null;
            float bestDist = interactRange;
            foreach (var part in Part.All)
            {
                if (!part.CanBeGrabbed || !LooksAt(part.transform.position)) continue;
                float d = Vector3.Distance(transform.position, part.transform.position);
                if (d < bestDist) { bestDist = d; best = part; }
            }
            if (best != null)
            {
                best.ToggleHoldRpc();
                return;
            }

            // 여기부터는 장치를 만지는 일: 다른 사람에게 버튼 누르는 동작이 보인다
            if (!string.IsNullOrEmpty(FacedHint())) m_PressUntil = Time.time + 0.9f;

            // 2-a) 붙잡혀 잠긴 동료 풀어 주기 (F 뒤 3초 곁에 있기). 사물함 옆이어도 안내(FacedHint)와 같은 순서로 동료가 먼저
            var captive = FreeableCaptiveNear();
            if (captive != null) { captive.Suspicion.FreeRpc(); return; }

            // 2-b) 숨는 칸
            var locker = HideLocker.FreeNear(transform.position);
            if (locker != null && Carry != CarryKind.HeavyAlone && Carry != CarryKind.HeavyPair && m_Suspicion != null) { m_Suspicion.HideRpc(locker.id); return; }

            // 3) 수용 케이지에 갇힌 동료 구출
            var cage = HoldingCell.Instance;
            if (cage != null && cage.IsNearPanel(transform.position) && HoldingCell.AnyoneDetained() && ChapterDirector.Instance != null)
            {
                ChapterDirector.Instance.RescueRpc();
                return;
            }

            // 3-1) 챕터 5 장치: 스캔 게이트 암호, 관제 콘솔, 비상 정지 레버
            if (CoopControl.Instance != null && CoopControl.Instance.TryInteract(this)) return; // 챕터 1~2 협동 장치
            if (Ch5Control.Instance != null && Ch5Control.Instance.TryInteract(this)) return;
            if (Ch6Control.Instance != null && Ch6Control.Instance.TryInteract(this)) return;
            if (Ch7Control.Instance != null && Ch7Control.Instance.TryInteract(this)) return;
            if (Ch8Control.Instance != null && Ch8Control.Instance.TryInteract(this)) return;
            if (Ch9Control.Instance != null && Ch9Control.Instance.TryInteract(this)) return;
            if (Ch10Control.Instance != null && Ch10Control.Instance.TryInteract(this)) return;

            // 3-2) 문 옆 카드 리더: 조립한 해킹기 꽂기
            var reader = ChapterGate.ReaderNear(transform.position);
            if (reader != null && ChapterDirector.Instance != null && ChapterDirector.Instance.Chapter == reader.chapter
                && ChapterDirector.Instance.HatchOpen && !ChapterDirector.Instance.GateKeyUsed)
            {
                ChapterDirector.Instance.UseGateKeyRpc();
                return;
            }

            // 4) 숨은 기지 단말기: 챕터 고르고 출발
            var terminal = LobbyTerminal.FindNear(transform.position);
            if (terminal != null)
            {
                terminal.Use(this);
                return;
            }

            // 5) 단서 조사 / 숨은 음성 기록 듣기
            if (ClueDirector.Instance != null && ClueDirector.Instance.TryInteract(this)) return;

            // 6) 음성 기록 재생
            var log = VoiceLog.FindNear(transform.position, interactRange);
            if (log != null && ChapterDirector.Instance != null)
            {
                ChapterDirector.Instance.PlayVoiceLogRpc();
            }
        }

        /// <summary>숫자 키 1~5: 소지품 칸. 들고 있는 작은 부품은 넣고, 손이 비었으면 그 칸 것을 꺼낸다.</summary>
        void HandleSlots()
        {
            // 숫자 키를 다른 데 쓰는 중이면 (로봇 질문 답, 관제실 암호, 시야 메모) 소지품을 건드리지 않는다
            if ((RobotTalk.Instance != null && RobotTalk.Instance.IsAsking) || Ch5Control.Typing || VisionMemo.Picking) return;
            int slot = GameInput.SlotPressed;
            if (slot < 0) return;
            Part held = null;
            foreach (var part in Part.All) if (part.IsHeldBy(PlayerId)) { held = part; break; }
            if (held != null)
            {
                if (!held.IsHeavy) held.StashRpc((byte)slot);
                return;
            }
            var inSlot = Part.StashedIn(PlayerId, slot);
            if (inSlot != null) inSlot.UnstashRpc();
        }

        /// <summary>HUD에 띄울 "F: ..." 안내 문구.</summary>
        public string GetInteractHint()
        {
            s_Looker = IsBot ? null : this;
            try { return FacedHint(); } finally { s_Looker = null; }
        }

        string FacedHint()
        {
            string practice = TutorialItem.Hint(this);
            if (practice != null) return practice;
            foreach (var part in Part.All)
                if (part.IsHeldBy(PlayerId))
                    return ClueDirector.Instance != null && ClueDirector.Instance.CanUseHere(this, part)
                        ? ClueDirector.Instance.GetInteractHint(this)
                        : part.CanPack && PackingStation.FindNear(transform.position) != null
                        ? "[F] 상자에 담기"
                        : part.IsHeavy && Carry == CarryKind.HeavyAlone
                        ? $"[F] {part.DisplayName} 놓기 · 동료가 반대쪽을 잡아야 해요"
                        : part.IsPacked
                            ? "[F] 상자 내려놓기   [1~5] 소지품"
                            : $"[F] 내려놓기   [1~5] 소지품" + (!part.IsItem && PlayerPrefs.GetInt("tip_pack", 0) == 0 ? "\n포장대에서 상자에 담으면 덜 수상해요" : "");

            foreach (var part in Part.All)
                if (part.CanBeGrabbed && Vector3.Distance(transform.position, part.transform.position) < interactRange && LooksAt(part.transform.position))
                    return part.IsHeavy ? $"[F] {part.DisplayName} 잡기 · 둘이서" : $"[F] {part.DisplayName} 줍기";

            if (FreeableCaptiveNear() != null) return "[F] 동료 풀어 주기 · 3초";
            if (HideLocker.FreeNear(transform.position) != null) return "[F] 숨기";

            var cage = HoldingCell.Instance;
            if (cage != null && cage.IsNearPanel(transform.position) && HoldingCell.AnyoneDetained())
                return ChapterDirector.Fugitive ? "[F] 동료 구하기 · 3초"
                    : ChapterDirector.CanOpenCell(this) ? "[F] 정비 신호로 풀어 주기" : "정비 신호가 필요해요 · 정비대 옆을 찾아보세요";

            if (CoopControl.Instance != null)
            {
                string hc = CoopControl.Instance.GetHint(this);
                if (hc != null) return hc;
            }
            if (Ch5Control.Instance != null)
            {
                string h5 = Ch5Control.Instance.GetHint(this);
                if (h5 != null) return h5;
            }
            if (Ch6Control.Instance != null)
            {
                string h6 = Ch6Control.Instance.GetHint(this);
                if (h6 != null) return h6;
            }
            if (Ch7Control.Instance != null)
            {
                string h7 = Ch7Control.Instance.GetHint(this);
                if (h7 != null) return h7;
            }
            if (Ch8Control.Instance != null)
            {
                string h8 = Ch8Control.Instance.GetHint(this);
                if (h8 != null) return h8;
            }
            if (Ch9Control.Instance != null)
            {
                string h9 = Ch9Control.Instance.GetHint(this);
                if (h9 != null) return h9;
            }
            if (Ch10Control.Instance != null)
            {
                string h10 = Ch10Control.Instance.GetHint(this);
                if (h10 != null) return h10;
            }

            var reader = ChapterGate.ReaderNear(transform.position);
            if (reader != null && ChapterDirector.Instance != null && ChapterDirector.Instance.Chapter == reader.chapter && !reader.IsOpen)
                return ChapterDirector.Instance.HatchOpen ? "[F] 출입 해킹기 꽂기" : "카드 리더 · 보급실에서 출입 해킹기부터 조립하세요";

            if (VoiceLog.FindNear(transform.position, interactRange) != null)
                return "[F] 음성 기록 듣기";

            var terminal = LobbyTerminal.FindNear(transform.position);
            if (terminal != null) return terminal.GetHint();

            if (ClueDirector.Instance != null)
            {
                string clueHint = ClueDirector.Instance.GetInteractHint(this);
                if (clueHint != null) return clueHint;
            }
            return null;
        }

        // ---------------- 서버 → 소유자 ----------------

        /// <summary>서버가 정한 들기 상태를 바꾼다 (서버 전용).</summary>
        public void ServerSetCarry(CarryKind kind)
        {
            if (!IsServer) return;
            m_Carry.Value = (byte)kind;
        }

        /// <summary>K: 톡, 톡, 톡. 카메라에 보이는 중이면 소음이라 불량 의심이 조금 오른다.</summary>
        float m_KeyReadyAt;
        static AudioClip s_KeyClip, s_WrongClip;
        AudioLowPassFilter m_Muffle;

        /// <summary>재세뇌된 내 귀: 소리가 물속처럼 먹먹하다.</summary>
        void UpdateMuffle()
        {
            bool on = IsBrainwashed;
            if (m_Muffle == null)
            {
                if (!on) return;
                var listener = FindFirstObjectByType<AudioListener>();
                if (listener == null) return;
                m_Muffle = listener.GetComponent<AudioLowPassFilter>();
                if (m_Muffle == null) m_Muffle = listener.gameObject.AddComponent<AudioLowPassFilter>();
            }
            m_Muffle.enabled = on;
            m_Muffle.cutoffFrequency = 650f;
        }

        /// <summary>눈앞 3.5 m 안의 로봇 (재세뇌된 플레이어 먼저, 없으면 작업 로봇). 없으면 null.</summary>
        Transform FindKeyTarget(out RobotPlayer brainwashed)
        {
            brainwashed = null;
            Vector3 eye = transform.position + Vector3.up * 1.5f;
            Vector3 fwd = transform.forward;
            float best = 3.5f;
            foreach (var p in All)
            {
                if (p == this || !p.IsBrainwashed || (p.Suspicion != null && p.Suspicion.IsBeingReformatted)) continue; // 밤사이 재세뇌되는 중에는 못 깨운다
                Vector3 to = p.transform.position + Vector3.up * 1.2f - eye;
                if (to.magnitude < best && Vector3.Angle(fwd, to) < 45f) { best = to.magnitude; brainwashed = p; }
            }
            if (brainwashed != null) return brainwashed.transform;
            Transform npcBest = null;
            best = 3.5f;
            foreach (var n in FindObjectsByType<NpcWorker>(FindObjectsSortMode.None))
            {
                Vector3 to = n.transform.position + Vector3.up * 1.2f - eye;
                if (to.magnitude < best && Vector3.Angle(fwd, to) < 45f) { best = to.magnitude; npcBest = n.transform; }
            }
            return npcBest;
        }

        /// <summary>서버: AI 동료가 앞에 있는 재세뇌된 사람에게 열쇠 목소리를 튼다. 앞에 그 사람이 없으면 틀지 않는다.</summary>
        public void BotKeyVoice()
        {
            FindKeyTarget(out var asleep);
            if (asleep != null) KeyVoiceRpc();
        }

        [Rpc(SendTo.Server)]
        void KeyVoiceRpc()
        {
            if (m_Suspicion == null || !m_Suspicion.KeyCharged || m_Suspicion.IsDetained || IsBrainwashed) return;
            var target = FindKeyTarget(out var brainwashed);
            if (target == null) return; // 앞에 로봇이 없으면 틀지 않는다
            m_Suspicion.ServerSetKeyCharged(false);
            if (brainwashed != null)
            {
                brainwashed.Suspicion.ServerWake();
                KeyVoiceHeardRpc(target.position, true);
            }
            else
            {
                m_Suspicion.Add(30f); // 엉뚱한 로봇: 큰 소리, 의심 급상승
                KeyVoiceHeardRpc(target.position, false);
            }
        }

        [Rpc(SendTo.Everyone)]
        void KeyVoiceHeardRpc(Vector3 pos, bool woke)
        {
            if (woke)
            {
                if (s_KeyClip == null) s_KeyClip = ToneUtil.Beeps(660f, 3, 0.22f, 0.1f);
                AudioMix.PlayAt(s_KeyClip, pos + Vector3.up * 1.4f, 0.8f);
            }
            else
            {
                if (s_WrongClip == null) s_WrongClip = ToneUtil.Static(1.4f, 77);
                AudioMix.PlayAt(s_WrongClip, pos + Vector3.up * 1.4f, 1f);
            }
            if (RobotTalk.Instance != null)
                RobotTalk.Instance.ShowLine("열쇠 목소리", woke ? "(…들려? 일어나. 여기서 나가야 해.) 동료가 깨어났다!" : "(지직— 엉뚱한 로봇이다. 큰 소리가 공장에 울렸다.)", 3.5f);
        }

        [Rpc(SendTo.Server)]
        void DisguiseRpc()
        {
            if (!Can(Ability.Disguise)) return;
            m_DisguiseUntil.Value = GameClock.Now + disguiseSeconds + (ClueDirector.DisguiseLonger ? 3f : 0f);
            DisguiseOnRpc(transform.position);
        }

        [Rpc(SendTo.Everyone)]
        void DisguiseOnRpc(Vector3 pos)
        {
            if (s_DisguiseClip == null) s_DisguiseClip = ToneUtil.Sweep(900f, 1400f, 0.35f);
            AudioMix.PlayAt(s_DisguiseClip, pos + Vector3.up * 1.2f, 0.5f);
        }
        static AudioClip s_DisguiseClip;

        [Rpc(SendTo.Server)]
        void JamRpc()
        {
            if (!Can(Ability.Jam)) return;
            JamHeardRpc(transform.position, ClueDirector.JamLonger ? 11f : 6f);
        }

        [Rpc(SendTo.Everyone)]
        void JamHeardRpc(Vector3 pos, float seconds)
        {
            JamField.Add(pos, seconds);
        }

        /// <summary>내 자리를 통신 방해가 덮고 있으면 남은 초 (HUD용).</summary>
        public float JamSecondsHere => JamField.SecondsLeftAt(transform.position);
        public float JamReadyIn => Mathf.Max(0f, m_JamReadyAt - Time.time);

        [Rpc(SendTo.Server)]
        void KnockRpc()
        {
            if (m_Suspicion != null && m_Suspicion.IsSeen) m_Suspicion.Add(8f);
            KnockHeardRpc(transform.position);
            CoopControl.ServerKnock(this);
            CoopBots.ServerHeardKnock(this); // 곁의 AI 동료가 사람처럼 두드려 대답한다
            GuardRobot.ServerNoise(transform.position); // 경비 로봇이 들으면 확인하러 온다
            if (Ch10Control.Instance != null) Ch10Control.Instance.ServerHeardKnock(transform.position); // 엔딩: U-01에게 톡톡톡
        }

        [Rpc(SendTo.Everyone)]
        void KnockHeardRpc(Vector3 pos)
        {
            if (s_KnockClip == null) s_KnockClip = ToneUtil.Knocks();
            AudioMix.PlayAt(s_KnockClip, pos + Vector3.up * 1.2f, 0.5f); // 경비가 듣는 거리는 GuardRobot.ServerNoise가 따로 정한다
            NpcHabit.HeardKnock(pos); // 원래 사람이었던 로봇만 똑같이 두드려 대답한다
        }

        /// <summary>서버가 이 플레이어를 순간이동시킨다 (잡혔을 때, 재시작할 때).</summary>
        [Rpc(SendTo.Owner)]
        public void TeleportRpc(Vector3 position, float yaw)
        {
            TeleportLocal(position, yaw);
        }

        /// <summary>서버가 배터리를 가득 채운다 (재시작용).</summary>
        [Rpc(SendTo.Owner)]
        public void RefillBatteryRpc()
        {
            m_Battery.Value = BatteryMax;
        }

        /// <summary>바닥 아래로 빠지면 내 시작 자리로 되돌린다 (안전망). 어디서 빠졌는지 Console에 남긴다.</summary>
        void CheckFellOutOfWorld()
        {
            if (transform.position.y > -60f) return;
            var director = ChapterDirector.Instance;
            bool lobby = director != null && director.IsInLobby;
            var spawn = SpawnPoint.Get(Slot, lobby);
            Debug.LogWarning($"[RobotPretend] 바닥 아래로 떨어짐: 위치 {transform.position}, 기지={lobby}, 시작 자리={(spawn != null ? spawn.name + " " + spawn.position : "없음")}");
            if (spawn != null) TeleportLocal(spawn.position + Vector3.up * 0.3f, spawn.eulerAngles.y);
            else TeleportLocal(new Vector3(0f, 2f, 0f), 0f);
        }

        /// <summary>곁에 있는, 지금 풀어 줄 수 있는 붙잡힌 동료.</summary>
        public RobotPlayer FreeableCaptiveNear()
        {
            foreach (var p in All)
            {
                if (p == null || p == this || p.Suspicion == null || !p.Suspicion.CanBeFreed) continue;
                if (Vector3.Distance(p.transform.position, transform.position) < 2.2f && LooksAt(p.transform.position)) return p;
            }
            return null;
        }

        bool m_WasPinned, m_HideLooked;
        HideLocker m_HideLocker;

        /// <summary>서버: AI 동료가 숨는 칸에 들어가고 나온다.</summary>
        public void BotHide(HideLocker l) { if (IsServer && IsBot && l != null && Suspicion != null) Suspicion.ServerHide(l.id); }
        public void BotUnhide() { if (IsServer && IsBot && Suspicion != null) Suspicion.ServerUnhide(); }

        /// <summary>
        /// 소유자: 경비에게 붙잡혀 끌려가는 동안 내 몸을 경비 앞에 (뒷걸음으로) 붙이거나, 비행 운반 로봇의 경로를 따라 옮긴다.
        /// 위치는 내 NetworkTransform으로 모두에게 보인다.
        /// </summary>
        bool UpdatePinned()
        {
            var sus = Suspicion;
            var st = sus != null ? sus.EscortStage : SuspicionMeter.Escort.None;
            // 숨는 칸 안: 칸 안에 서서 문 쪽을 본다. F로 나가고 K로 두드린다.
            if (st == SuspicionMeter.Escort.None && sus != null && sus.IsHidden)
            {
                var l = HideLocker.ById(sus.HiddenIn);
                if (l != null)
                {
                    m_HideLocker = l;
                    m_WasPinned = true;
                    m_Controller.enabled = false;
                    m_Flags.Value = 0;
                    transform.SetPositionAndRotation(l.InsidePosition, Quaternion.Euler(0f, l.Yaw, 0f));
                    if (!IsBot && PlayerCamera.Instance != null && !m_HideLooked) { PlayerCamera.Instance.SnapBehind(l.Yaw); m_HideLooked = true; }
                    if (!IsBot && GameInput.InteractPressed) sus.UnhideRpc();
                    if (!IsBot && GameInput.KnockPressed && Time.time >= m_KnockReadyAt) { m_KnockReadyAt = Time.time + 3f; KnockRpc(); }
                    return true;
                }
            }
            m_HideLooked = false;
            if (st == SuspicionMeter.Escort.None)
            {
                if (m_WasPinned)
                {
                    m_WasPinned = false;
                    // 숨는 칸에서 나왔다: 문 앞으로
                    if (m_HideLocker != null && (sus == null || !sus.IsDetained)) TeleportLocal(m_HideLocker.FrontPosition, m_HideLocker.Yaw);
                    m_HideLocker = null;
                    m_Controller.enabled = true; m_VerticalVelocity = 0f;
                }
                return false;
            }
            m_HideLocker = null;
            m_WasPinned = true;
            m_Controller.enabled = false;
            m_Flags.Value = 0;
            Vector3 pos = transform.position;
            float yaw = transform.eulerAngles.y;
            if (st == SuspicionMeter.Escort.Dragged)
            {
                var g = sus.Captor;
                if (g != null)
                {
                    Vector3 target = g.transform.position + g.transform.forward * 0.85f;
                    target.y = Mathf.Lerp(pos.y, g.transform.position.y, 8f * Time.deltaTime);
                    pos = Vector3.Lerp(pos, target, 10f * Time.deltaTime);
                    yaw = g.transform.eulerAngles.y + 180f; // 경비를 마주 본 채 뒷걸음으로 끌려간다
                }
            }
            else if (st == SuspicionMeter.Escort.Fly)
            {
                float t = Mathf.SmoothStep(0f, 1f, sus.StageT);
                Vector3 a = sus.FlyFrom, c = sus.FlyTo;
                Vector3 b = (a + c) * 0.5f + Vector3.up * (18f + Vector3.Distance(a, c) * 0.1f);
                pos = (1 - t) * (1 - t) * a + 2 * (1 - t) * t * b + t * t * c;
                Vector3 dir = c - a; dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f) yaw = Quaternion.LookRotation(dir).eulerAngles.y;
            }
            transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            if (!IsBot && PlayerCamera.Instance != null && (st == SuspicionMeter.Escort.Dragged || st == SuspicionMeter.Escort.Fly)) PlayerCamera.Instance.SnapBehind(yaw);
            return true;
        }

        void TeleportLocal(Vector3 position, float yaw)
        {
            Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
            m_Controller.enabled = false;
            transform.SetPositionAndRotation(position, rot);
            if (m_NetTransform != null && m_NetTransform.IsSpawned) m_NetTransform.Teleport(position, rot, transform.localScale);
            m_Controller.enabled = true;
            m_VerticalVelocity = 0f;
            if (PlayerCamera.Instance != null) PlayerCamera.Instance.SnapBehind(yaw);
        }
    }
}
