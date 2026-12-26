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

        [Header("찾아서 쓰는 물건 (열쇠, 손잡이, 카드)")]
        [Tooltip("처음 주우면 발견되는 단서 id. 비어 있지 않으면 부품이 아니라 물건: 납품과 포장을 안 하고, 챕터가 바뀌어도 든 사람이 계속 갖고 있다")]
        public string itemClue = "";
        [Tooltip("이 물건을 쓰는 자리(문)의 단서 id. 그 문이 열리면 물건은 거기 꽂힌 채 사라진다")]
        public string itemUse = "";
        [Tooltip("이 챕터부터 주울 수 있다")]
        public int itemFromChapter;
        public bool IsItem => !string.IsNullOrEmpty(itemClue);
        /// <summary>이미 문에 써서 없어진 물건.</summary>
        public bool IsSpent => IsItem && ClueDirector.IsFoundId(itemUse);
        public bool CanPack => !IsItem && !IsPacked;
        bool m_SpentShown;

        readonly NetworkVariable<ulong> m_HolderA = new NetworkVariable<ulong>(NoOne,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<ulong> m_HolderB = new NetworkVariable<ulong>(NoOne,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<bool> m_Delivered = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>포장대에서 운반 상자에 담았는지.</summary>
        readonly NetworkVariable<bool> m_Packed = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public bool IsPacked => m_Packed.Value;

        // 소지품 칸: 작은 부품은 주머니에 넣어 둘 수 있다 (안 보이고, 주인을 따라다닌다)
        public const int SlotCount = 5;
        readonly NetworkVariable<ulong> m_StashOwner = new NetworkVariable<ulong>(NoOne,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<byte> m_StashSlot = new NetworkVariable<byte>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public bool IsStashed => m_StashOwner.Value != NoOne;
        public int StashSlot => m_StashSlot.Value;
        public bool IsStashedBy(ulong clientId) => m_StashOwner.Value == clientId;
        Renderer[] m_Renderers;
        Light[] m_Lights;
        GameObject m_CarryBox;
        static AudioClip s_PackClip;

        public static Part StashedIn(ulong clientId, int slot)
        {
            foreach (var p in All) if (p.IsStashedBy(clientId) && p.StashSlot == slot) return p;
            return null;
        }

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

        [Tooltip("챕터 8 끝 기지 습격 때만 들 수 있는 완성된 깨움 장치 (납품 개수에 안 센다)")]
        public bool raidOnly;

        public bool CanBeGrabbed => IsSpawned && !m_Delivered.Value && !IsStashed && (!raidOnly || Ch8Raid.DeviceFree) &&
            (!IsItem || (ChapterDirector.Current >= itemFromChapter && !IsSpent)) &&
            (heavy ? (m_HolderA.Value == NoOne || m_HolderB.Value == NoOne) : m_HolderA.Value == NoOne) &&
            (!rackLocked || IsHeld || Ch8Control.RacksCooling || CoopControl.PartUnlocked(this));

        void Awake()
        {
            m_StartPos = transform.position;
            if (IsItem) m_HalfHeight = 0f; // 납작한 물건은 바닥에 붙게
            m_StartRot = transform.rotation;
            m_Colliders = GetComponentsInChildren<Collider>();
            var box = transform.Find("CarryBox");
            m_CarryBox = box != null ? box.gameObject : null;
            var list = new System.Collections.Generic.List<Renderer>();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                if (m_CarryBox == null || !r.transform.IsChildOf(m_CarryBox.transform)) list.Add(r);
            m_Renderers = list.ToArray();
            m_Lights = GetComponentsInChildren<Light>(true);
            foreach (var c in m_Colliders)
                m_HalfHeight = Mathf.Max(m_HalfHeight, c.bounds.extents.y);
        }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            m_HolderA.OnValueChanged += OnHolderChanged;
            m_HolderB.OnValueChanged += OnHolderChanged;
            m_Delivered.OnValueChanged += OnDeliveredChanged;
            m_StashOwner.OnValueChanged += OnHolderChanged;
            m_Packed.OnValueChanged += OnPackedChanged;
            RefreshColliders();
            // 새 방: 앞 판에서 들고 다니던 물건은 처음 자리로 (방장을 이어받을 때는 그대로)
            if (IsServer && IsItem && !HostMigration.KeepProgress) ServerResetToStart();
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            m_HolderA.OnValueChanged -= OnHolderChanged;
            m_HolderB.OnValueChanged -= OnHolderChanged;
            m_Delivered.OnValueChanged -= OnDeliveredChanged;
            m_StashOwner.OnValueChanged -= OnHolderChanged;
            m_Packed.OnValueChanged -= OnPackedChanged;
        }

        void OnHolderChanged(ulong prev, ulong next) => RefreshColliders();
        void OnDeliveredChanged(bool prev, bool next) => RefreshColliders();
        void OnPackedChanged(bool prev, bool next)
        {
            RefreshColliders();
            if (next && !prev)
            {
                if (s_PackClip == null) s_PackClip = ToneUtil.Clank(3);
                AudioMix.PlayAt(s_PackClip, transform.position, 0.35f);
            }
        }

        /// <summary>들고 있는 동안에는 몸에 걸리지 않게 충돌을 끈다.</summary>
        void RefreshColliders()
        {
            bool spent = IsSpent;
            bool ghost = IsHeld || m_Delivered.Value || IsStashed || spent;
            foreach (var c in m_Colliders)
            {
                if (c == null) continue;
                c.isTrigger = ghost;
            }
            // 포장대에서 상자에 담은 부품은 부품 대신 운반 상자가 보인다 (빛도 끈다).
            bool boxed = m_Packed.Value && !IsStashed && !m_Delivered.Value && m_CarryBox != null;
            if (m_Renderers != null)
                foreach (var r in m_Renderers) if (r != null) r.enabled = !IsStashed && !boxed && !spent;
            if (m_Lights != null)
                foreach (var l in m_Lights) if (l != null) l.enabled = !IsStashed && !boxed && !spent;
            if (m_CarryBox != null) m_CarryBox.SetActive(boxed);
        }

        // ---------------- 요청 (플레이어 → 호스트) ----------------

        /// <summary>포장대 앞에서 F: 들고 있는 부품을 운반 상자에 담는다.</summary>
        [Rpc(SendTo.Server)]
        public void PackRpc(RpcParams rpcParams = default)
        {
            ulong id = RobotPlayer.SenderId(rpcParams.Receive.SenderClientId);
            if (!CanPack || m_Delivered.Value || !IsHeldBy(id)) return;
            if (PackingStation.FindNear(transform.position) == null)
            {
                // 들고 있는 부품은 몸 앞에 있으니, 든 사람 위치로도 한 번 더 본다
                bool near = false;
                foreach (var p in RobotPlayer.All)
                    if (p != null && p.PlayerId == id && PackingStation.FindNear(p.transform.position) != null) near = true;
                if (!near) return;
            }
            m_Packed.Value = true;
        }

        /// <summary>F 키: 잡기 / 놓기.</summary>
        [Rpc(SendTo.Server)]
        public void ToggleHoldRpc(RpcParams rpcParams = default)
        {
            ulong id = RobotPlayer.SenderId(rpcParams.Receive.SenderClientId);
            if (m_Delivered.Value) return;

            if (IsHeldBy(id))
            {
                ServerRelease(id);
                return;
            }

            var player = FindPlayer(id);
            if (player == null || (player.Suspicion != null && player.Suspicion.IsDetained)) return;
            if (IsItem && !CanBeGrabbed) return;
            foreach (var other in All) if (other.IsHeldBy(id)) return; // 이미 다른 걸 들고 있음
            if (Vector3.Distance(player.transform.position, transform.position) > player.interactRange + 0.5f) return;

            if (m_HolderA.Value == NoOne) m_HolderA.Value = id;
            else if (heavy && m_HolderB.Value == NoOne) m_HolderB.Value = id;
            else return;

            if (IsItem && ClueDirector.Instance != null) ClueDirector.Instance.ServerFind(itemClue); // 처음 주웠다: 수첩에 남는다
            ServerRefreshCarryStates();
        }

        /// <summary>숫자 키: 들고 있는 작은 부품을 소지품 칸에 넣는다. 그 칸에 이미 있던 것은 손으로 꺼낸다.</summary>
        [Rpc(SendTo.Server)]
        public void StashRpc(byte slot, RpcParams rpcParams = default)
        {
            ulong id = RobotPlayer.SenderId(rpcParams.Receive.SenderClientId);
            if (heavy || m_Delivered.Value || slot >= SlotCount || m_HolderA.Value != id) return;
            var occupant = StashedIn(id, slot);
            m_HolderA.Value = NoOne;
            m_StashOwner.Value = id;
            m_StashSlot.Value = slot;
            if (occupant != null && occupant != this)
            {
                occupant.m_StashOwner.Value = NoOne;
                occupant.m_HolderA.Value = id;
            }
            ServerRefreshCarryStates();
        }

        /// <summary>숫자 키: 소지품 칸의 부품을 손에 꺼낸다 (손이 비어 있을 때).</summary>
        [Rpc(SendTo.Server)]
        public void UnstashRpc(RpcParams rpcParams = default)
        {
            ulong id = RobotPlayer.SenderId(rpcParams.Receive.SenderClientId);
            if (m_StashOwner.Value != id) return;
            foreach (var other in All) if (other.IsHeldBy(id)) return;
            var player = FindPlayer(id);
            if (player == null || (player.Suspicion != null && player.Suspicion.IsDetained)) return;
            m_StashOwner.Value = NoOne;
            m_HolderA.Value = id;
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
            if (!IsSpawned) return;
            if (IsItem && IsSpent != m_SpentShown) { m_SpentShown = IsSpent; RefreshColliders(); }
            if (!IsServer || m_Delivered.Value) return;
            if (IsItem && !ServerCarrierOk()) return;
            if (IsStashed)
            {
                var owner = FindPlayer(m_StashOwner.Value);
                if (owner == null) { m_StashOwner.Value = NoOne; ServerDropToGround(); return; } // 주인이 나갔다: 그 자리에 떨어뜨린다
                transform.position = owner.transform.position + Vector3.up * 1.0f;
                return;
            }
            if (!IsHeld) return;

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
                    ServerRelease(holder.PlayerId);
            }
        }

        /// <summary>
        /// 물건은 든 사람 한 명의 것이다. 잡히면 그 자리에 떨어지고, 나가면 처음 있던 곳으로 돌아간다 (잃어버리지 않게).
        /// 돌려주는 값: 이번 프레임에 든 사람을 계속 따라가도 되는가.
        /// </summary>
        bool ServerCarrierOk()
        {
            if (!IsHeld && !IsStashed) return false;
            if (IsSpent) { ServerLetGo(); return false; }
            if (HostMigration.KeepProgress) return false;
            var p = FindPlayer(IsStashed ? m_StashOwner.Value : m_HolderA.Value);
            if (p == null || p.IsStandIn)
            {
                if (!HostMigration.WaitingForFriends) { ServerResetToStart(); ServerRefreshCarryStates(); }
                return false;
            }
            if (p.CanAct) return true;
            ServerLetGo();
            ServerDropToGround(); // 아직 끌려가기 전 자리
            return false;
        }

        void ServerLetGo()
        {
            m_HolderA.Value = NoOne;
            m_HolderB.Value = NoOne;
            m_StashOwner.Value = NoOne;
            ServerRefreshCarryStates();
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
            if (raidOnly || IsItem || exit == null || !exit.Contains(transform.position)) return;
            if (!CoopControl.CanDeliver(chapter)) return; // 챕터 2: 적재대 문이 닫혀 있다
            m_Delivered.Value = true;
            Vector3 slot = heavy && exit.heavySlot != null ? exit.heavySlot.position : exit.GetSlotPosition(CountDelivered(chapter) - 1);
            transform.SetPositionAndRotation(slot + Vector3.up * m_HalfHeight, exit.transform.rotation);
            if (ChapterDirector.Instance != null) ChapterDirector.Instance.ServerOnPartDelivered(this);
        }

        /// <summary>재시작용: 처음 자리로.</summary>
        public void ServerResetToStart()
        {
            if (!IsServer) return;
            m_HolderA.Value = NoOne;
            m_HolderB.Value = NoOne;
            m_StashOwner.Value = NoOne;
            m_Delivered.Value = false;
            m_Packed.Value = false;
            transform.SetPositionAndRotation(m_StartPos, m_StartRot);
        }

        // ---------------- 도우미 ----------------

        /// <summary>서버: 찾아서 쓰는 물건을 모두 처음 자리로 (새 게임, 기지로 돌아갈 때).</summary>
        public static void ServerResetItems()
        {
            foreach (var p in All) if (p != null && p.IsItem) p.ServerResetToStart();
        }

        /// <summary>이 사람이 그 물건을 갖고 있는가 (손이나 소지품 칸).</summary>
        public static bool Carries(ulong clientId, string itemClue)
        {
            foreach (var p in All)
                if (p != null && p.IsItem && p.itemClue == itemClue && !p.IsSpent && (p.IsHeldBy(clientId) || p.IsStashedBy(clientId))) return true;
            return false;
        }

        /// <summary>이 사람이 지금 들고 있는 부품 (없으면 null).</summary>
        public static Part HeldBy(ulong clientId)
        {
            foreach (var p in All) if (p != null && p.IsHeldBy(clientId)) return p;
            return null;
        }

        public static int CountDelivered(int chapter)
        {
            int n = 0;
            foreach (var p in All) if (p.IsDelivered && p.chapter == chapter) n++;
            return n;
        }

        public static int CountFor(int chapter)
        {
            int n = 0;
            foreach (var p in All) if (p.chapter == chapter && !p.raidOnly) n++;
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
                    if (!part.IsHeldBy(player.PlayerId)) continue;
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
                if (p.PlayerId == clientId) return p;
            return null;
        }
    }
}
