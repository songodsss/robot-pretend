using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace RobotPretend
{
    /// <summary>
    /// 경비 로봇. 평소엔 경비 초소에 서서 지켜보고,
    /// 펌웨어 업데이트가 끝나면 한 바퀴 순찰하고,
    /// 누군가의 의심 게이지가 100%가 되면 쫓아가서 잡는다.
    /// 잡힌 플레이어는 "수용 케이지"에 갇히고, 동료가 구출해야 나온다.
    /// 움직임은 호스트만 계산하고, 위치는 NetworkTransform으로 전해진다.
    /// </summary>
    public class GuardRobot : NetworkBehaviour
    {
        public static readonly List<GuardRobot> All = new List<GuardRobot>();
        [Tooltip("어느 챕터의 경비 로봇인가 (1부터)")]
        public int chapter = 1;
        /// <summary>지금 챕터의 경비 로봇.</summary>
        public static GuardRobot Instance
        {
            get
            {
                int ch = ChapterDirector.Current;
                foreach (var g in All) if (g.chapter == ch) return g;
                return null;
            }
        }

        public enum Mode : byte { Idle, Patrol, Chase, Return, Investigate, Charge, Escort }

        [Header("길")]
        public Transform home;
        public Transform[] patrolPoints;

        [Header("속도")]
        public float patrolSpeed = 2.4f;
        public float chaseSpeed = 4.8f;

        [Header("순찰 (지금 챕터일 때 계속 돈다)")]
        [Tooltip("초소에 서 있다가 이만큼 지나면 순찰을 시작한다 (초)")]
        public float idleSeconds = 8f;
        [Tooltip("순찰 지점마다 멈춰 서서 둘러보는 시간 (초)")]
        public float pauseAtPoint = 2.5f;
        [Tooltip("둘러볼 때 좌우로 고개를 돌리는 각도")]
        public float lookAngle = 70f;
        [Tooltip("이 거리 안에서 대시, 슬라이딩, 두드리기 소리가 나면 확인하러 간다 (m). 0이면 안 듣는다")]
        public float hearRadius = 12f;
        [Tooltip("소리 난 곳에 가서 둘러보는 시간 (초)")]
        public float investigateSeconds = 5f;

        [Header("배터리 (닳으면 충전대로 돌아가 쉰다)")]
        [Tooltip("가득 찬 배터리로 움직일 수 있는 시간 (초). 쫓을 때는 두 배로 닳는다")]
        public float batterySeconds = 260f;
        [Tooltip("빈 배터리를 가득 채우는 시간 (초)")]
        public float chargeSeconds = 35f;

        [Header("추격")]
        public float catchDistance = 1.3f;
        [Tooltip("목표가 이 시간 동안 안 보이면 추격을 포기한다 (초)")]
        public float loseSightSeconds = 6f;

        [Header("연결")]
        public GuardEye eye;
        public Light alarmLight;

        [Header("NavMesh 범위 (맵 전체를 덮게)")]
        public Vector3 navBoundsCenter = new Vector3(4f, 0f, 0f);
        public Vector3 navBoundsSize = new Vector3(48f, 8f, 32f);

        readonly NetworkVariable<float> m_Battery = new NetworkVariable<float>(1f,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<byte> m_Mode = new NetworkVariable<byte>((byte)Mode.Idle,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        NavMeshAgent m_Agent;
        RobotPlayer m_Target;
        int m_PatrolIndex;
        float m_LastSeenTarget;
        float m_RepathTimer;
        float m_IdleTimer, m_PauseLeft, m_PauseYaw, m_HearTimer, m_LookLeft, m_IgnoreNoiseUntil;
        Vector3 m_InvestigatePos;
        bool m_InvestigateArrived;

        public Mode CurrentMode => (Mode)m_Mode.Value;
        public bool IsChasing => CurrentMode == Mode.Chase;
        /// <summary>충전대에서 충전 중 (눈이 꺼져 있다).</summary>
        public bool IsCharging => CurrentMode == Mode.Charge;
        public float Battery01 => m_Battery.Value;
        /// <summary>충전이 끝날 때까지 남은 대략의 초.</summary>
        public float ChargeSecondsLeft => (1f - m_Battery.Value) * chargeSeconds;
        bool m_WantCharge;

        void Awake()
        {
            All.Add(this);
            m_Agent = GetComponent<NavMeshAgent>();
        }

        public override void OnDestroy()
        {
            base.OnDestroy();
            All.Remove(this);
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                RuntimeNavMesh.EnsureBuilt(new Bounds(navBoundsCenter, navBoundsSize));
                if (m_Agent != null)
                {
                    m_Agent.enabled = true;
                    m_Agent.Warp(transform.position);
                }
            }
            else if (m_Agent != null)
            {
                m_Agent.enabled = false; // 손님 컴퓨터에서는 위치만 받아서 보여준다
            }
        }

        void Update()
        {
            UpdateAlarmLight();
            if (!IsSpawned || !IsServer) return;

            // 펌웨어 업데이트: 경비도 하던 일을 멈추고, 끝나면 이어서 한다 (그 틈에 동료가 붙잡힌 사람을 풀어 줄 수 있다)
            bool frozen = FirmwareUpdate.Instance != null && FirmwareUpdate.Instance.IsFrozen;
            if (m_Agent != null && m_Agent.enabled && m_Agent.isOnNavMesh && m_Agent.isStopped != frozen)
            {
                m_Agent.isStopped = frozen;
                if (frozen) m_Agent.velocity = Vector3.zero;
            }
            if (frozen) { m_LastSeenTarget += Time.deltaTime; return; } // 멈춘 시간은 놓친 시간으로 세지 않는다

            bool active = IsActiveChapter;
            UpdateBattery(active);
            if (active && CurrentMode != Mode.Chase && CurrentMode != Mode.Charge) ListenForNoise();
            switch (CurrentMode)
            {
                case Mode.Idle:
                    if (active && patrolPoints != null && patrolPoints.Length > 0 && (m_IdleTimer += Time.deltaTime) > idleSeconds)
                    {
                        m_IdleTimer = 0f;
                        ServerStartPatrolLap();
                    }
                    break;
                case Mode.Patrol:
                    if (!active) { ReturnHome(); break; }
                    MaybeSearchLocker();
                    if (CurrentMode != Mode.Patrol) break;
                    UpdatePatrol();
                    break;
                case Mode.Investigate: UpdateInvestigate(); break;
                case Mode.Escort: UpdateEscort(); break;
                case Mode.Chase: UpdateChase(); break;
                case Mode.Return:
                    if (Arrived())
                    {
                        FaceHome(); m_IdleTimer = 0f;
                        SetMode(m_WantCharge ? Mode.Charge : Mode.Idle);
                        m_WantCharge = false;
                    }
                    break;
                case Mode.Charge:
                    // 가득 찼고 충전 시간대가 아니면 다시 일하러 나간다
                    if (m_Battery.Value >= 0.999f && !InChargingBlock()) { SetMode(Mode.Idle); m_IdleTimer = idleSeconds * 0.5f; }
                    break;
            }
        }

        // ---------------- 서버 명령 ----------------

        /// <summary>의심 게이지가 가득 찬 플레이어를 쫓는다.</summary>
        public void ServerAlert(RobotPlayer player)
        {
            if (!IsServer || player == null || player.Suspicion == null || player.Suspicion.IsDetained || player.IsBusyScreen) return;
            if (CurrentMode == Mode.Chase && m_Target != null) return;
            if (CurrentMode == Mode.Escort || player.Suspicion.IsCaptured) return; // 이미 누군가를 끌고 가는 중
            if (CurrentMode == Mode.Charge && m_Battery.Value < 0.35f) return; // 충전 중이라 쫓아갈 힘이 없다
            m_WantCharge = false;
            m_Target = player;
            m_LastSeenTarget = Time.time;
            SetMode(Mode.Chase);
        }

        /// <summary>펌웨어 업데이트 후 한 바퀴 순찰.</summary>
        public void ServerStartPatrolLap()
        {
            if (!IsServer || CurrentMode == Mode.Chase || CurrentMode == Mode.Escort || CurrentMode == Mode.Charge || m_WantCharge) return;
            if (patrolPoints == null || patrolPoints.Length == 0) return;
            if (CurrentMode == Mode.Patrol || CurrentMode == Mode.Investigate) return; // 이미 돌고 있다
            m_PatrolIndex = 0;
            m_PauseLeft = 0f;
            SetMode(Mode.Patrol);
            GoTo(patrolPoints[0].position, patrolSpeed);
        }

        static bool InChargingBlock()
        {
            var d = ChapterDirector.Instance;
            return d != null && d.IsSpawned && d.CurrentSlot.block == WorkSchedule.Block.Charging;
        }

        void UpdateBattery(bool active)
        {
            float b = m_Battery.Value;
            var mode = CurrentMode;
            if (mode == Mode.Charge) b += Time.deltaTime / Mathf.Max(1f, chargeSeconds);
            else if (mode == Mode.Patrol || mode == Mode.Investigate || mode == Mode.Return) b -= Time.deltaTime / Mathf.Max(1f, batterySeconds);
            else if (mode == Mode.Chase) b -= 2f * Time.deltaTime / Mathf.Max(1f, batterySeconds);
            b = Mathf.Clamp01(b);
            if (Mathf.Abs(b - m_Battery.Value) > 0.002f || b >= 1f || b <= 0f) m_Battery.Value = b;

            if (!active || mode == Mode.Chase || mode == Mode.Charge || m_WantCharge) return;
            // 배터리가 낮거나, 공장 충전 시간이면 충전대로 돌아간다 (교대: 그동안 이 구역은 비어 있다)
            if (b < 0.15f || (InChargingBlock() && b < 0.9f))
            {
                m_WantCharge = true;
                if (mode == Mode.Idle) { SetMode(Mode.Charge); m_WantCharge = false; }
                else ReturnHome();
            }
        }

        public bool IsActiveChapter
        {
            get
            {
                var d = ChapterDirector.Instance;
                return d != null && d.IsSpawned && !d.IsInLobby && ChapterDirector.Current == chapter
                       && !(FirmwareUpdate.Instance != null && FirmwareUpdate.Instance.IsFrozen);
            }
        }

        /// <summary>
        /// 어떤 곳을 확인하러 보낸다 (소리, 비상 정지 레버 등). 거기서 seconds 동안 둘러보고 순찰로 돌아간다.
        /// 추격 중이면 무시한다.
        /// </summary>
        public void ServerInvestigate(Vector3 pos, float seconds)
        {
            if (!IsServer) return;
            if (CurrentMode == Mode.Escort && !TrySetDownForNoise(ref seconds)) return;
            if (CurrentMode == Mode.Chase || CurrentMode == Mode.Charge || m_WantCharge) return;
            m_SearchLocker.Value = -1; m_OpenAt = -1f;
            m_InvestigatePos = pos;
            m_InvestigateArrived = false;
            m_LookLeft = seconds;
            SetMode(Mode.Investigate);
            GoTo(pos, patrolSpeed * 1.25f);
        }

        /// <summary>소리가 났다 (서버). 지금 챕터의 경비 로봇이 들을 수 있는 거리면 확인하러 간다.</summary>
        public static void ServerNoise(Vector3 pos, float loudness = 1f)
        {
            foreach (var g in All)
            {
                if (g == null || !g.IsServer || !g.IsActiveChapter || g.hearRadius <= 0f) continue;
                if (Time.time < g.m_IgnoreNoiseUntil || g.CurrentMode == Mode.Chase || g.CurrentMode == Mode.Charge) continue;
                if (Mathf.Abs(pos.y - g.transform.position.y) > 4f) continue;
                if ((pos - g.transform.position).sqrMagnitude > (g.hearRadius * loudness) * (g.hearRadius * loudness)) continue;
                g.m_IgnoreNoiseUntil = Time.time + g.investigateSeconds + 6f;
                g.ServerInvestigate(pos, g.investigateSeconds);
            }
        }

        void ListenForNoise()
        {
            if ((m_HearTimer -= Time.deltaTime) > 0f) return;
            m_HearTimer = 0.4f;
            if (hearRadius <= 0f || Time.time < m_IgnoreNoiseUntil) return;
            foreach (var p in RobotPlayer.All)
            {
                if (p == null || p.Suspicion == null || p.Suspicion.IsDetained) continue;
                if (!p.IsDashing && !p.Has(RobotPlayer.Flag.Dashing) && !p.Has2(RobotPlayer.Flag2.Sliding)) continue;
                if (JamField.SecondsLeftAt(p.transform.position) > 0f) continue; // 통신 방해 안은 조용하다
                ServerNoise(p.transform.position);
                return;
            }
        }

        // ================= 숨는 칸 열기 =================
        readonly NetworkVariable<int> m_SearchLocker = new NetworkVariable<int>(-1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>지금 열러 가는 숨는 칸 번호 (-1 = 없음). 그 칸 위에 빨간 불이 깜빡인다.</summary>
        public int SearchLockerId => m_SearchLocker.Value;
        float m_OpenAt = -1f, m_NextLockerSearch;
        public bool IsChasingPlayer(RobotPlayer p) => CurrentMode == Mode.Chase && m_Target == p;

        /// <summary>서버: 그 칸을 열러 간다. urgent = 들어가는 걸 봤다 (달려간다).</summary>
        public void ServerOpenLocker(HideLocker l, bool urgent)
        {
            if (!IsServer || l == null || CurrentMode == Mode.Escort || CurrentMode == Mode.Charge) return;
            m_Target = null;
            m_SearchLocker.Value = l.id;
            m_OpenAt = -1f;
            m_InvestigatePos = l.FrontPosition;
            m_InvestigateArrived = false;
            m_LookLeft = 1.5f;
            SetMode(Mode.Investigate);
            GoTo(l.FrontPosition, urgent ? chaseSpeed : patrolSpeed * 1.1f);
        }

        /// <summary>칸 앞에 왔다: 연다. 누가 있으면 끌어내 데려간다.</summary>
        void OpenTargetLocker()
        {
            var l = HideLocker.ById(m_SearchLocker.Value);
            m_SearchLocker.Value = -1;
            if (l == null) return;
            var who = l.Occupant;
            if (who != null && who.Suspicion != null && !who.IsBusyScreen)
            {
                who.Suspicion.ServerUnhide();
                StartEscort(who);
            }
        }

        /// <summary>반전 뒤 수색 때: 가끔 가까운 칸 하나를 골라 열어 본다 (미리 빨간 불로 보인다).</summary>
        void MaybeSearchLocker()
        {
            if (!Searching || Time.time < m_NextLockerSearch || m_SearchLocker.Value >= 0) return;
            m_NextLockerSearch = Time.time + Random.Range(18f, 30f);
            HideLocker.EnsureInit();
            var near = new List<HideLocker>();
            foreach (var l in HideLocker.All)
                if (l != null && Mathf.Abs(l.transform.position.y - transform.position.y) < 4f && Vector3.Distance(l.transform.position, transform.position) < 35f
                    && !NightDoor.Sealed(l.transform.position, transform.position)) near.Add(l);
            if (near.Count == 0) return;
            ServerOpenLocker(near[Random.Range(0, near.Count)], false);
        }

        // ================= 붙잡은 사람 끌고 가기 =================
        [Header("끌고 가기")]
        [Tooltip("붙잡은 사람을 끌고 걷는 속도")]
        public float escortSpeed = 3.4f;
        [Tooltip("걸어서 끌고 가는 최대 시간. 지나면 비행 운반 로봇(하늘이 열린 곳)이나 어두운 화면으로 넘긴다")]
        public float escortWalkSeconds = 16f;
        RobotPlayer m_Captive;           // 끌고 가는 사람
        RobotPlayer m_SetDown;           // 소리 때문에 잠깐 내려놓은 사람 (확인하고 돌아온다)
        float m_EscortLeft, m_EscortStuck, m_EscortBestDist;
        int m_Fooled;                    // 이번 판에 소리에 속은 횟수: 두 번째부터 덜 속는다

        void StartEscort(RobotPlayer p)
        {
            if (p == null || p.Suspicion == null || p.IsBusyScreen) { ReturnHome(); return; }
            m_Captive = p;
            p.Suspicion.ServerCapture(this);
            m_EscortLeft = escortWalkSeconds;
            m_EscortStuck = 0f; m_EscortBestDist = float.MaxValue;
            SetMode(Mode.Escort);
            if (home != null) GoTo(home.position, escortSpeed);
        }

        /// <summary>소리가 났다: 끌고 가던 사람을 내려놓고 확인하러 갈까. 두 번째부터는 덜 속는다.</summary>
        bool TrySetDownForNoise(ref float seconds)
        {
            if (m_Captive == null) return true;
            float chance = m_Fooled == 0 ? 1f : m_Fooled == 1 ? 0.5f : 0.2f;
            if (Random.value > chance) return false;
            m_Fooled++;
            seconds = Mathf.Max(2.5f, seconds * (m_Fooled == 1 ? 1.2f : 0.6f)); // 속을수록 빨리 돌아온다
            m_SetDown = m_Captive;
            m_Captive = null;
            m_SetDown.Suspicion.ServerSetDown(true);
            SetMode(Mode.Idle); // ServerInvestigate가 이어서 확인하러 가게
            return true;
        }

        /// <summary>서버: 붙잡았던 사람이 풀려났다 (동료, 통신 방해).</summary>
        public void ServerLostCaptive(RobotPlayer p)
        {
            if (m_Captive == p) { m_Captive = null; if (CurrentMode == Mode.Escort) ServerInvestigate(p.transform.position, investigateSeconds); }
            if (m_SetDown == p) m_SetDown = null;
        }

        void UpdateEscort()
        {
            if (m_Captive == null || !m_Captive.IsSpawned || m_Captive.Suspicion == null || m_Captive.Suspicion.EscortStage != SuspicionMeter.Escort.Dragged)
            {
                m_Captive = null; ReturnHome(); return;
            }
            m_EscortLeft -= Time.deltaTime;
            Vector3 dest = home != null ? home.position : transform.position;
            if (m_Agent == null || !m_Agent.enabled || !m_Agent.isOnNavMesh) MoveStraight(dest, escortSpeed);
            float dist = Vector3.Distance(new Vector3(dest.x, 0, dest.z), new Vector3(transform.position.x, 0, transform.position.z));
            if (dist < m_EscortBestDist - 0.3f) { m_EscortBestDist = dist; m_EscortStuck = 0f; }
            else m_EscortStuck += Time.deltaTime;

            // 다 왔거나, 오래 걸렸거나, 길에 끼었다: 걸어서는 여기까지 (멈추지 않게)
            if (dist < 1.2f || m_EscortLeft <= 0f || m_EscortStuck > 5f)
            {
                var c = m_Captive;
                m_Captive = null;
                c.Suspicion.ServerEndWalk();
                SetMode(Mode.Idle); FaceHome(); m_IdleTimer = 0f;
            }
        }

        void UpdateInvestigate()
        {
            if (!m_InvestigateArrived)
            {
                Vector3 d = m_InvestigatePos - transform.position; d.y = 0f;
                bool stuck = m_Agent != null && m_Agent.enabled && m_Agent.isOnNavMesh && !m_Agent.pathPending && !m_Agent.hasPath && d.magnitude > 1.5f;
                if (Arrived() || d.magnitude < 1.2f || stuck)
                {
                    m_InvestigateArrived = true;
                    m_PauseYaw = transform.eulerAngles.y;
                    // 소리가 난 곳 바로 옆 숨는 칸에 누가 있으면 연다 (안에서 두드렸다)
                    if (m_SearchLocker.Value < 0)
                    {
                        foreach (var l in HideLocker.All)
                            if (l != null && l.Occupant != null && Vector3.Distance(l.FrontPosition, m_InvestigatePos) < 2.6f) { m_SearchLocker.Value = l.id; break; }
                    }
                    if (m_SearchLocker.Value >= 0) m_OpenAt = Time.time + 0.8f;
                }
                return;
            }
            if (m_OpenAt > 0f && Time.time >= m_OpenAt) { m_OpenAt = -1f; OpenTargetLocker(); if (CurrentMode == Mode.Escort) return; }
            m_LookLeft -= Time.deltaTime;
            LookAround(1.4f);
            if (m_LookLeft > 0f) return;
            // 내려놓았던 사람이 아직 그 자리에 잠겨 있으면 돌아가서 다시 끌고 간다
            if (m_SetDown != null)
            {
                var p = m_SetDown;
                if (p.IsSpawned && p.Suspicion != null && p.Suspicion.EscortStage == SuspicionMeter.Escort.Dropped)
                {
                    m_InvestigatePos = p.transform.position;
                    Vector3 to = p.transform.position - transform.position; to.y = 0f;
                    if (to.magnitude < catchDistance + 0.4f)
                    {
                        m_SetDown = null;
                        m_Captive = p;
                        p.Suspicion.ServerSetDown(false);
                        SetMode(Mode.Escort);
                        m_EscortStuck = 0f; m_EscortBestDist = float.MaxValue;
                        if (home != null) GoTo(home.position, escortSpeed);
                        return;
                    }
                    GoTo(p.transform.position, patrolSpeed * 1.3f);
                    if (m_Agent == null || !m_Agent.enabled || !m_Agent.isOnNavMesh) MoveStraight(p.transform.position, patrolSpeed * 1.3f);
                    m_LookLeft = 0.1f;
                    return;
                }
                m_SetDown = null;
            }
            // 가장 가까운 순찰 지점부터 다시 돈다
            if (patrolPoints == null || patrolPoints.Length == 0) { ReturnHome(); return; }
            int best = 0; float bd = float.MaxValue;
            for (int i = 0; i < patrolPoints.Length; i++)
            {
                if (patrolPoints[i] == null) continue;
                float dd = (patrolPoints[i].position - transform.position).sqrMagnitude;
                if (dd < bd) { bd = dd; best = i; }
            }
            m_PatrolIndex = best;
            m_PauseLeft = 0f;
            SetMode(Mode.Patrol);
            GoTo(patrolPoints[best].position, patrolSpeed);
        }

        void LookAround(float speed)
        {
            float yaw = m_PauseYaw + Mathf.Sin(Time.time * speed) * lookAngle;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.Euler(0f, yaw, 0f), 120f * Time.deltaTime);
        }

        /// <summary>재시작용: 초소로 즉시 돌아간다.</summary>
        /// <summary>서버: 보이지 않는 곳(통로 문)에서 나타나 그 사람을 쫓는다 (챕터 8 끝 기지 습격).</summary>
        public void ServerWarpAndHunt(Vector3 pos, RobotPlayer target)
        {
            if (!IsServer) return;
            if (m_Agent != null && m_Agent.enabled && m_Agent.isOnNavMesh && UnityEngine.AI.NavMesh.SamplePosition(pos, out var hit, 2f, ~0)) m_Agent.Warp(hit.position);
            else { if (m_Agent != null) m_Agent.enabled = false; transform.position = pos; }
            m_Battery.Value = 1f; m_WantCharge = false;
            if (target != null) ServerAlert(target);
        }

        public void ServerReset()
        {
            if (!IsServer) return;
            if (m_Agent != null && !m_Agent.enabled) { m_Agent.enabled = true; } // 기지 습격 때 꺼 둔 길 찾기를 되살린다
            m_Target = null;
            // 끌고 가던 사람은 놓아 준다 (걸어서 다음 챕터로 넘어가면 그 사람만 잠긴 채 남지 않게)
            RobotPlayer captive = m_Captive, setDown = m_SetDown;
            m_Captive = null; m_SetDown = null; m_Fooled = 0;
            m_SearchLocker.Value = -1; m_OpenAt = -1f;
            if (captive != null && captive.Suspicion != null) captive.Suspicion.ServerReleaseCapture("경비가 다른 곳으로 불려 갔어요");
            if (setDown != null && setDown.Suspicion != null) setDown.Suspicion.ServerReleaseCapture("경비가 다른 곳으로 불려 갔어요");
            m_IdleTimer = 0f; m_PauseLeft = 0f; m_WantCharge = false;
            m_Battery.Value = 1f;
            SetMode(Mode.Idle);
            if (home != null)
            {
                if (m_Agent != null && m_Agent.enabled && m_Agent.isOnNavMesh) m_Agent.Warp(home.position);
                else transform.position = home.position;
                FaceHome();
            }
        }

        // ---------------- 내부 ----------------

        void UpdatePatrol()
        {
            if (m_PauseLeft > 0f)
            {
                // 멈춰 서서 좌우를 둘러본다
                m_PauseLeft -= Time.deltaTime;
                LookAround(1.1f);
                if (m_PauseLeft > 0f) return;
                NextPatrolPoint();
                return;
            }
            if (!Arrived()) return;
            m_PauseLeft = pauseAtPoint * Random.Range(0.7f, 1.3f) * (Searching ? 0.45f : 1f);
            m_PauseYaw = transform.eulerAngles.y;
            if (m_PauseLeft <= 0f) NextPatrolPoint();
        }

        /// <summary>
        /// 반전 뒤 점호와 전수 검사 때: 다른 로봇들이 줄에 서서 복도가 비면, 경비는 순서 없이 빠르게 빈 곳을 뒤진다.
        /// </summary>
        static bool Searching
        {
            get
            {
                var d = ChapterDirector.Instance;
                if (d == null || !ChapterDirector.Fugitive) return false;
                var b = d.CurrentBlock;
                return b == WorkSchedule.Block.RollCall || b == WorkSchedule.Block.Closing || b == WorkSchedule.Block.FullScan;
            }
        }

        void NextPatrolPoint()
        {
            if (Searching && patrolPoints.Length > 2)
            {
                int n = m_PatrolIndex;
                while (n == m_PatrolIndex) n = Random.Range(0, patrolPoints.Length);
                m_PatrolIndex = n;
                GoTo(patrolPoints[m_PatrolIndex].position, patrolSpeed * 1.35f);
                return;
            }
            m_PatrolIndex = (m_PatrolIndex + 1) % patrolPoints.Length; // 끝나면 처음부터 다시 돈다
            GoTo(patrolPoints[m_PatrolIndex].position, patrolSpeed);
        }

        void UpdateChase()
        {
            if (m_Target == null || !m_Target.IsSpawned || m_Target.Suspicion.IsDetained || m_Target.IsBusyScreen)
            {
                m_Target = null;
                ReturnHome();
                return;
            }

            if (eye != null && eye.CanSee(m_Target)) m_LastSeenTarget = Time.time;

            Vector3 targetPos = m_Target.transform.position;
            m_RepathTimer -= Time.deltaTime;
            if (m_RepathTimer <= 0f)
            {
                m_RepathTimer = 0.2f;
                GoTo(targetPos, chaseSpeed);
            }
            if (m_Agent == null || !m_Agent.enabled || !m_Agent.isOnNavMesh) MoveStraight(targetPos, chaseSpeed);

            Vector3 flat = targetPos - transform.position;
            bool sameFloor = Mathf.Abs(flat.y) < 2f; flat.y = 0f; // 위아래 층에서는 붙잡지 못한다
            if (sameFloor && flat.magnitude < catchDistance)
            {
                StartEscort(m_Target);
                m_Target = null;
                return;
            }

            if (Time.time - m_LastSeenTarget > loseSightSeconds)
            {
                // 놓쳤다. 의심은 조금만 내려준다.
                m_Target.Suspicion.Add(-30f);
                m_Target = null;
                ReturnHome();
            }
        }

        void ReturnHome()
        {
            m_SearchLocker.Value = -1; m_OpenAt = -1f;
            SetMode(Mode.Return);
            if (home != null) GoTo(home.position, patrolSpeed);
        }

        void FaceHome()
        {
            if (home != null) transform.rotation = Quaternion.Euler(0f, home.eulerAngles.y, 0f);
        }

        void GoTo(Vector3 pos, float speed)
        {
            if (m_Agent != null && m_Agent.enabled && m_Agent.isOnNavMesh)
            {
                m_Agent.speed = speed;
                m_Agent.SetDestination(pos);
            }
        }

        void MoveStraight(Vector3 pos, float speed)
        {
            Vector3 to = pos - transform.position; to.y = 0f;
            if (to.sqrMagnitude < 0.0001f) return;
            transform.position += to.normalized * Mathf.Min(speed * Time.deltaTime, to.magnitude);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 360f * Time.deltaTime);
        }

        bool Arrived()
        {
            if (m_Agent != null && m_Agent.enabled && m_Agent.isOnNavMesh)
                return !m_Agent.pathPending && m_Agent.remainingDistance <= Mathf.Max(0.4f, m_Agent.stoppingDistance);

            // NavMesh가 없을 때: 직선 이동
            Vector3 dest = CurrentMode == Mode.Patrol && patrolPoints != null && m_PatrolIndex < patrolPoints.Length
                ? patrolPoints[m_PatrolIndex].position
                : (home != null ? home.position : transform.position);
            MoveStraight(dest, patrolSpeed);
            Vector3 d = dest - transform.position; d.y = 0f;
            return d.magnitude < 0.4f;
        }

        void SetMode(Mode m)
        {
            if (m_Mode.Value != (byte)m) m_Mode.Value = (byte)m;
        }

        void UpdateAlarmLight()
        {
            if (alarmLight == null) return;
            bool chasing = IsSpawned && IsChasing;
            alarmLight.enabled = chasing;
            if (chasing) alarmLight.intensity = 2f + Mathf.PingPong(Time.time * 8f, 3f);
        }
    }
}
