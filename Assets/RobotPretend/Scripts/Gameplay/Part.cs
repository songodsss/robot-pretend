using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 훔쳐야 하는 탈출 부품.
    /// - 작은 부품: 혼자 F로 줍고 들고 다닌다.
    /// - 무거운 부품: 두 명이 각각 F로 잡아야 움직인다. 둘이 너무 멀어지면 떨어뜨린다.
    /// 탈출구(조립 지점) 안에 내려놓으면 "납품" 완료.
    /// 누가 들고 있는지는 호스트가 정하고, 위치도 호스트가 움직인다.
    /// </summary>
    public class Part : NetworkBehaviour
    {
        public static readonly List<Part> All = new List<Part>();
        const ulong NoOne = ulong.MaxValue;

        public string displayName = "부품";
        [Tooltip("켜면 둘이 들어야 하는 무거운 부품")]
        public bool heavy;
        /// <summary>챕터 8 서버 랙 부품: 랙 냉각 중에만 꺼낼 수 있다.</summary>
        public bool rackLocked;
        [Tooltip("어느 챕터의 부품인가 (1부터)")]
        public int chapter = 1;
        [Tooltip("무거운 부품을 혼자 잡고 이만큼 멀어지면 손을 놓는다")]
        public float aloneReleaseDistance = 2.4f;
        [Tooltip("둘이 들다가 이만큼 멀어지면 떨어뜨린다")]
        public float pairBreakDistance = 3.6f;

        readonly NetworkVariable<ulong> m_HolderA = new NetworkVariable<ulong>(NoOne,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<ulong> m_HolderB = new NetworkVariable<ulong>(NoOne,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<bool> m_Delivered = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        Vector3 m_StartPos;
        Quaternion m_StartRot;
        Collider[] m_Colliders;
        float m_HalfHeight = 0.25f;

        public string DisplayName => displayName;
        public bool IsHeavy => heavy;
        public bool IsDelivered => m_Delivered.Value;
        public bool IsHeld => m_HolderA.Value != NoOne || m_HolderB.Value != NoOne;
        public int HolderCount => (m_HolderA.Value != NoOne ? 1 : 0) + (m_HolderB.Value != NoOne ? 1 : 0);
        public bool IsHeldBy(ulong clientId) => m_HolderA.Value == clientId || m_HolderB.Value == clientId;

        public bool CanBeGrabbed => IsSpawned && !m_Delivered.Value &&
            (heavy ? (m_HolderA.Value == NoOne || m_HolderB.Value == NoOne) : m_HolderA.Value == NoOne) &&
            (!rackLocked || IsHeld || Ch8Control.RacksCooling);

        void Awake()
        {
            m_StartPos = transform.position;
            m_StartRot = transform.rotation;
            m_Colliders = GetComponentsInChildren<Collider>();
            foreach (var c in m_Colliders)
                m_HalfHeight = Mathf.Max(m_HalfHeight, c.bounds.extents.y);
        }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            m_HolderA.OnValueChanged += OnHolderChanged;
            m_HolderB.OnValueChanged += OnHolderChanged;
            m_Delivered.OnValueChanged += OnDeliveredChanged;
            RefreshColliders();
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            m_HolderA.OnValueChanged -= OnHolderChanged;
            m_HolderB.OnValueChanged -= OnHolderChanged;
            m_Delivered.OnValueChanged -= OnDeliveredChanged;
        }

        void OnHolderChanged(ulong prev, ulong next) => RefreshColliders();
        void OnDeliveredChanged(bool prev, bool next) => RefreshColliders();

        /// <summary>들고 있는 동안에는 몸에 걸리지 않게 충돌을 끈다.</summary>
        void RefreshColliders()
        {
            bool ghost = IsHeld || m_Delivered.Value;
            foreach (var c in m_Colliders)
            {
                if (c == null) continue;
                c.isTrigger = ghost;
            }
        }

        // ---------------- 요청 (플레이어 → 호스트) ----------------

        /// <summary>F 키: 잡기 / 놓기.</summary>
        [Rpc(SendTo.Server)]
        public void ToggleHoldRpc(RpcParams rpcParams = default)
        {
            ulong id = rpcParams.Receive.SenderClientId;
            if (m_Delivered.Value) return;

            if (IsHeldBy(id))
            {
                ServerRelease(id);
                return;
            }

            var player = FindPlayer(id);
            if (player == null || (player.Suspicion != null && player.Suspicion.IsDetained)) return;
            foreach (var other in All) if (other.IsHeldBy(id)) return; // 이미 다른 걸 들고 있음
            if (Vector3.Distance(player.transform.position, transform.position) > player.interactRange + 0.5f) return;

            if (m_HolderA.Value == NoOne) m_HolderA.Value = id;
            else if (heavy && m_HolderB.Value == NoOne) m_HolderB.Value = id;
            else return;

            ServerRefreshCarryStates();
        }

        // ---------------- 호스트 전용 ----------------

        void ServerRelease(ulong id)
        {
            if (heavy && HolderCount == 2)
            {
                // 무거운 부품은 둘 중 한 명만 놓아도 쿵 떨어진다
                m_HolderA.Value = NoOne;
                m_HolderB.Value = NoOne;
            }
            if (m_HolderA.Value == id) m_HolderA.Value = NoOne;
            if (m_HolderB.Value == id) m_HolderB.Value = NoOne;

            if (!IsHeld) ServerDropToGround();
            ServerRefreshCarryStates();

            if (!IsHeld) ServerTryDeliver();
        }

        void Update()
        {
            if (!IsSpawned || !IsServer || m_Delivered.Value || !IsHeld) return;

            var a = FindPlayer(m_HolderA.Value);
            var b = FindPlayer(m_HolderB.Value);
            if (m_HolderA.Value != NoOne && (a == null || a.Suspicion.IsDetained)) { ServerRelease(m_HolderA.Value); return; }
            if (m_HolderB.Value != NoOne && (b == null || b.Suspicion.IsDetained)) { ServerRelease(m_HolderB.Value); return; }

            if (!heavy)
            {
                Transform t = a.transform;
                Vector3 target = t.position + t.forward * 0.55f + Vector3.up * 1.0f;
                transform.SetPositionAndRotation(target, Quaternion.Euler(0f, t.eulerAngles.y, 0f));
                return;
            }

            if (a != null && b != null)
            {
                Vector3 pa = a.transform.position, pb = b.transform.position;
                if (Vector3.Distance(pa, pb) > pairBreakDistance)
                {
                    // 너무 멀어졌다! 떨어뜨린다.
                    m_HolderA.Value = NoOne;
                    m_HolderB.Value = NoOne;
                    ServerDropToGround();
                    ServerRefreshCarryStates();
                    ServerTryDeliver();
                    return;
                }
                Vector3 mid = (pa + pb) * 0.5f + Vector3.up * 0.85f;
                Vector3 across = pb - pa; across.y = 0f;
                Quaternion rot = across.sqrMagnitude > 0.01f
                    ? Quaternion.LookRotation(Vector3.Cross(across.normalized, Vector3.up), Vector3.up)
                    : transform.rotation;
                transform.SetPositionAndRotation(mid, rot);
            }
            else
            {
                // 혼자 잡고 있음: 부품은 그대로, 너무 멀어지면 손을 놓는다
                var holder = a != null ? a : b;
                if (holder != null && SoloMode)
                {
                    // 혼자 하는 중(접속 1명): 무거운 부품도 혼자 앞에 들고 간다
                    Transform t = holder.transform;
                    transform.SetPositionAndRotation(t.position + t.forward * 0.9f + Vector3.up * 0.85f, Quaternion.Euler(0f, t.eulerAngles.y + 90f, 0f));
                    return;
                }
                if (holder != null && Vector3.Distance(holder.transform.position, transform.position) > aloneReleaseDistance)
                    ServerRelease(holder.OwnerClientId);
            }
        }

        void ServerDropToGround()
        {
            Vector3 origin = transform.position + Vector3.up * 0.3f;
            var hits = Physics.RaycastAll(origin, Vector3.down, 10f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            Vector3 ground = new Vector3(transform.position.x, 0f, transform.position.z);
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (h.collider.GetComponentInParent<RobotPlayer>() != null) continue;
                if (h.distance < best) { best = h.distance; ground = h.point; }
            }
            transform.SetPositionAndRotation(ground + Vector3.up * m_HalfHeight,
                Quaternion.Euler(0f, transform.eulerAngles.y, 0f));
        }

        void ServerTryDeliver()
        {
            var exit = ExitZone.Instance;
            if (exit == null || !exit.Contains(transform.position)) return;
            m_Delivered.Value = true;
            Vector3 slot = exit.GetSlotPosition(CountDelivered(chapter) - 1);
            transform.SetPositionAndRotation(slot + Vector3.up * m_HalfHeight, exit.transform.rotation);
            if (ChapterDirector.Instance != null) ChapterDirector.Instance.ServerOnPartDelivered(this);
        }

        /// <summary>재시작용: 처음 자리로.</summary>
        public void ServerResetToStart()
        {
            if (!IsServer) return;
            m_HolderA.Value = NoOne;
            m_HolderB.Value = NoOne;
            m_Delivered.Value = false;
            transform.SetPositionAndRotation(m_StartPos, m_StartRot);
        }

        // ---------------- 도우미 ----------------

        public static int CountDelivered(int chapter)
        {
            int n = 0;
            foreach (var p in All) if (p.IsDelivered && p.chapter == chapter) n++;
            return n;
        }

        public static int CountFor(int chapter)
        {
            int n = 0;
            foreach (var p in All) if (p.chapter == chapter) n++;
            return n;
        }

        public static void ServerDropAllHeldBy(ulong clientId)
        {
            foreach (var p in All.ToArray())
                if (p.IsServer && p.IsHeldBy(clientId)) p.ServerRelease(clientId);
        }

        /// <summary>모든 플레이어의 "들고 있는 상태"를 다시 계산해 알려준다.</summary>
        /// <summary>접속한 사람이 1명뿐이면 무거운 부품도 혼자 들 수 있다 (혼자 테스트, 혼자 플레이).</summary>
        public static bool SoloMode => RobotPlayer.All.Count <= 1;

        public static void ServerRefreshCarryStates()
        {
            foreach (var player in RobotPlayer.All)
            {
                CarryKind kind = CarryKind.None;
                foreach (var part in All)
                {
                    if (!part.IsHeldBy(player.OwnerClientId)) continue;
                    kind = !part.heavy ? CarryKind.Small
                        : part.HolderCount == 2 || SoloMode ? CarryKind.HeavyPair : CarryKind.HeavyAlone;
                    break;
                }
                player.ServerSetCarry(kind);
            }
        }

        static RobotPlayer FindPlayer(ulong clientId)
        {
            if (clientId == NoOne) return null;
            foreach (var p in RobotPlayer.All)
                if (p.OwnerClientId == clientId) return p;
            return null;
        }
    }
}
