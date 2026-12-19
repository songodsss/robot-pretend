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
                return All.Count > 0 ? All[0] : null;
            }
        }

        public enum Mode : byte { Idle, Patrol, Chase, Return }

        [Header("길")]
        public Transform home;
        public Transform[] patrolPoints;

        [Header("속도")]
        public float patrolSpeed = 2.4f;
        public float chaseSpeed = 4.8f;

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

        readonly NetworkVariable<byte> m_Mode = new NetworkVariable<byte>((byte)Mode.Idle,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        NavMeshAgent m_Agent;
        RobotPlayer m_Target;
        int m_PatrolIndex;
        float m_LastSeenTarget;
        float m_RepathTimer;

        public Mode CurrentMode => (Mode)m_Mode.Value;
        public bool IsChasing => CurrentMode == Mode.Chase;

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

            switch (CurrentMode)
            {
                case Mode.Idle: break;
                case Mode.Patrol: UpdatePatrol(); break;
                case Mode.Chase: UpdateChase(); break;
                case Mode.Return:
                    if (Arrived()) { SetMode(Mode.Idle); FaceHome(); }
                    break;
            }
        }

        // ---------------- 서버 명령 ----------------

        /// <summary>의심 게이지가 가득 찬 플레이어를 쫓는다.</summary>
        public void ServerAlert(RobotPlayer player)
        {
            if (!IsServer || player == null || player.Suspicion == null || player.Suspicion.IsDetained) return;
            if (CurrentMode == Mode.Chase && m_Target != null) return;
            m_Target = player;
            m_LastSeenTarget = Time.time;
            SetMode(Mode.Chase);
        }

        /// <summary>펌웨어 업데이트 후 한 바퀴 순찰.</summary>
        public void ServerStartPatrolLap()
        {
            if (!IsServer || CurrentMode == Mode.Chase) return;
            if (patrolPoints == null || patrolPoints.Length == 0) return;
            m_PatrolIndex = 0;
            SetMode(Mode.Patrol);
            GoTo(patrolPoints[0].position, patrolSpeed);
        }

        /// <summary>재시작용: 초소로 즉시 돌아간다.</summary>
        public void ServerReset()
        {
            if (!IsServer) return;
            m_Target = null;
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
            if (!Arrived()) return;
            m_PatrolIndex++;
            if (m_PatrolIndex >= patrolPoints.Length) { ReturnHome(); return; }
            GoTo(patrolPoints[m_PatrolIndex].position, patrolSpeed);
        }

        void UpdateChase()
        {
            if (m_Target == null || !m_Target.IsSpawned || m_Target.Suspicion.IsDetained)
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

            Vector3 flat = targetPos - transform.position; flat.y = 0f;
            if (flat.magnitude < catchDistance)
            {
                m_Target.Suspicion.ServerDetain();
                m_Target = null;
                ReturnHome();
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
