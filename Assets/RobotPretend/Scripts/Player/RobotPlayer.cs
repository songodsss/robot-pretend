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

        [Header("속도 (m/s)")]
        [Tooltip("평범한 작업 로봇의 걸음. 카메라 앞에서는 이 속도로 걸어야 안전하다.")]
        public float walkSpeed = 2.2f;
        [Tooltip("로봇 능력: 질주. 감시 구역에서 쓰면 의심이 크게 오른다.")]
        public float runSpeed = 8f;
        public float smallCarrySpeedMultiplier = 0.8f;
        public float heavyCarrySpeedMultiplier = 0.55f;
        public float turnDegreesPerSecond = 540f;

        [Header("점프")]
        [Tooltip("로봇 능력: 높이 뛰기 (m)")]
        public float jumpHeight = 2.8f;
        public float gravity = -22f;

        [Header("배터리")]
        public float batteryMax = 100f;
        public float runDrainPerSecond = 14f;
        public float jumpCost = 18f;
        [Tooltip("충전소 근처에 서 있으면 초당 이만큼 찬다.")]
        public float chargePerSecond = 30f;

        [Header("상호작용")]
        public float interactRange = 2.0f;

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
        }

        readonly NetworkVariable<float> m_Battery = new NetworkVariable<float>(100f,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<byte> m_Flags = new NetworkVariable<byte>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<byte> m_Carry = new NetworkVariable<byte>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        CharacterController m_Controller;
        NetworkTransform m_NetTransform;
        SuspicionMeter m_Suspicion;
        float m_VerticalVelocity;

        // 작업대 동작 (Q → E → Q 반복)
        static readonly char[] s_WorkPattern = { 'Q', 'E', 'Q' };
        int m_WorkIndex;
        float m_WorkingUntil;

        public float Battery => m_Battery.Value;
        public float Battery01 => batteryMax > 0f ? m_Battery.Value / batteryMax : 0f;
        public CarryKind Carry => (CarryKind)m_Carry.Value;
        public SuspicionMeter Suspicion => m_Suspicion;
        public bool Has(Flag f) => ((Flag)m_Flags.Value & f) != 0;

        /// <summary>카메라가 확인하는 몸 위치 (가슴 높이).</summary>
        public Vector3 ChestPoint => transform.position + Vector3.up * 1.2f;
        public Vector3 HeadPoint => transform.position + Vector3.up * 1.65f;

        /// <summary>화면에 보일 유닛 번호. U-07, U-11, U-15 ...</summary>
        public string UnitName => $"U-{7 + (int)OwnerClientId * 4:00}";

        /// <summary>작업대에서 다음에 눌러야 할 키 (HUD용). 작업대가 아니면 '\0'.</summary>
        public char NextWorkKey => Workstation.FindNear(transform.position) != null ? s_WorkPattern[m_WorkIndex] : '\0';

        void Awake()
        {
            m_Controller = GetComponent<CharacterController>();
            m_NetTransform = GetComponent<NetworkTransform>();
            m_Suspicion = GetComponent<SuspicionMeter>();
        }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            if (IsOwner)
            {
                Local = this;
                m_Battery.Value = batteryMax;
                if (PlayerCamera.Instance != null) PlayerCamera.Instance.SetTarget(this);

                // 시작 위치: 내 번호에 맞는 작업대 앞
                var spawn = SpawnPoint.Get((int)OwnerClientId);
                if (spawn != null) TeleportLocal(spawn.position, spawn.eulerAngles.y);
            }
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            if (Local == this) Local = null;
        }

        void Update()
        {
            if (!IsSpawned || !IsOwner) return;

            bool inputEnabled = PlayerCamera.Instance == null || PlayerCamera.Instance.InputEnabled;
            Vector2 move = inputEnabled ? GameInput.Move : Vector2.zero;
            var carry = Carry;

            // ---- 이동 방향 (카메라 기준) ----
            float yaw = PlayerCamera.Instance != null ? PlayerCamera.Instance.Yaw : transform.eulerAngles.y;
            Quaternion yawRot = Quaternion.Euler(0f, yaw, 0f);
            Vector3 wishDir = yawRot * new Vector3(move.x, 0f, move.y);
            bool moving = wishDir.sqrMagnitude > 0.01f;

            // ---- 달리기 (로봇 능력, 배터리 소모) ----
            bool canRun = carry == CarryKind.None || carry == CarryKind.Small;
            bool running = inputEnabled && moving && GameInput.RunHeld && canRun && m_Battery.Value > 0f;

            float speed = running ? runSpeed : walkSpeed;
            if (carry == CarryKind.Small) speed *= smallCarrySpeedMultiplier;
            else if (carry == CarryKind.HeavyPair) speed *= heavyCarrySpeedMultiplier;
            else if (carry == CarryKind.HeavyAlone) speed *= 0.35f; // 혼자서는 거의 못 끈다

            // ---- 점프 (로봇 능력, 배터리 소모) ----
            bool grounded = m_Controller.isGrounded;
            if (grounded && m_VerticalVelocity < 0f) m_VerticalVelocity = -2f;
            if (inputEnabled && GameInput.JumpPressed && grounded && carry == CarryKind.None && m_Battery.Value >= jumpCost)
            {
                m_VerticalVelocity = Mathf.Sqrt(2f * jumpHeight * -gravity);
                m_Battery.Value = Mathf.Max(0f, m_Battery.Value - jumpCost);
            }
            m_VerticalVelocity += gravity * Time.deltaTime;

            Vector3 velocity = wishDir * speed + Vector3.up * m_VerticalVelocity;
            m_Controller.Move(velocity * Time.deltaTime);

            if (moving)
            {
                Quaternion target = Quaternion.LookRotation(wishDir, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnDegreesPerSecond * Time.deltaTime);
            }

            // ---- 배터리 ----
            bool charging = false;
            float battery = m_Battery.Value;
            if (running) battery -= runDrainPerSecond * Time.deltaTime;
            else if (ChargingStation.IsNear(transform.position))
            {
                charging = battery < batteryMax;
                battery += chargePerSecond * Time.deltaTime;
            }
            battery = Mathf.Clamp(battery, 0f, batteryMax);
            if (!Mathf.Approximately(battery, m_Battery.Value)) m_Battery.Value = battery;

            // ---- 작업대 동작 / 상호작용 ----
            if (inputEnabled)
            {
                HandleWork();
                if (GameInput.InteractPressed) HandleInteract();
            }

            // ---- 호스트에게 보낼 행동 표시 ----
            Flag flags = Flag.None;
            if (running) flags |= Flag.Running;
            if (!m_Controller.isGrounded) flags |= Flag.Airborne;
            if (inputEnabled && GameInput.TalkHeld) flags |= Flag.Talking;
            if (Time.time < m_WorkingUntil) flags |= Flag.Working;
            if (moving) flags |= Flag.Moving;
            if (charging) flags |= Flag.Charging;
            if ((byte)flags != m_Flags.Value) m_Flags.Value = (byte)flags;
        }

        void HandleWork()
        {
            if (Workstation.FindNear(transform.position) == null)
            {
                m_WorkIndex = 0;
                return;
            }

            char pressed = '\0';
            if (GameInput.WorkQPressed) pressed = 'Q';
            else if (GameInput.WorkEPressed) pressed = 'E';
            if (pressed == '\0') return;

            if (pressed == s_WorkPattern[m_WorkIndex])
            {
                m_WorkIndex = (m_WorkIndex + 1) % s_WorkPattern.Length;
                m_WorkingUntil = Time.time + 1.6f;
            }
            else
            {
                // 동작을 틀렸다! 카메라가 보고 있었다면 의심이 오른다.
                m_WorkIndex = 0;
                m_WorkingUntil = 0f;
                if (m_Suspicion != null) m_Suspicion.ReportWorkMistakeRpc();
            }
        }

        void HandleInteract()
        {
            // 1) 들고 있으면 내려놓기
            foreach (var part in Part.All)
            {
                if (part.IsHeldBy(OwnerClientId))
                {
                    part.ToggleHoldRpc();
                    return;
                }
            }

            // 2) 가까운 부품 줍기
            Part best = null;
            float bestDist = interactRange;
            foreach (var part in Part.All)
            {
                if (!part.CanBeGrabbed) continue;
                float d = Vector3.Distance(transform.position, part.transform.position);
                if (d < bestDist) { bestDist = d; best = part; }
            }
            if (best != null)
            {
                best.ToggleHoldRpc();
                return;
            }

            // 3) 음성 기록 재생
            var log = VoiceLog.FindNear(transform.position, interactRange);
            if (log != null && ChapterDirector.Instance != null)
            {
                ChapterDirector.Instance.PlayVoiceLogRpc();
            }
        }

        /// <summary>HUD에 띄울 "F: ..." 안내 문구.</summary>
        public string GetInteractHint()
        {
            foreach (var part in Part.All)
                if (part.IsHeldBy(OwnerClientId))
                    return part.IsHeavy && Carry == CarryKind.HeavyAlone
                        ? $"[F] {part.DisplayName} 놓기  (혼자서는 못 들어요. 동료가 반대쪽을 잡아야 해요)"
                        : $"[F] {part.DisplayName} 내려놓기";

            foreach (var part in Part.All)
                if (part.CanBeGrabbed && Vector3.Distance(transform.position, part.transform.position) < interactRange)
                    return part.IsHeavy ? $"[F] {part.DisplayName} 잡기 (둘이 들어야 함)" : $"[F] {part.DisplayName} 줍기";

            if (VoiceLog.FindNear(transform.position, interactRange) != null)
                return "[F] 음성 기록 듣기";
            return null;
        }

        // ---------------- 서버 → 소유자 ----------------

        /// <summary>서버가 정한 들기 상태를 바꾼다 (서버 전용).</summary>
        public void ServerSetCarry(CarryKind kind)
        {
            if (!IsServer) return;
            m_Carry.Value = (byte)kind;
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
            m_Battery.Value = batteryMax;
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
