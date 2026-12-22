using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 평범한 작업 로봇 (NPC). 플레이어와 똑같이 생겨서 플레이어가 섞여 숨을 수 있다.
    /// - Work: 작업대 앞에서 계속 작업 동작
    /// - Carry: 두 지점 사이를 일정한 속도로 왕복 (상자 옮기기)
    /// 펌웨어 업데이트 중에는 그 자리에서 멈춘다.
    /// 네트워크로 동기화하지 않는다 (화면마다 조금 달라도 게임 규칙엔 영향 없음).
    /// </summary>
    public class NpcWorker : MonoBehaviour
    {
        public enum Job { Work, Carry }

        public Job job = Job.Work;
        [Header("Carry 전용")]
        public Transform pointA;
        public Transform pointB;
        public float walkSpeed = 1.6f;
        public float pauseSeconds = 1.5f;

        [Header("Work 전용: 가끔 자리를 떠서 근처를 다녀온다 (가만히만 있지 않게)")]
        public bool wander = true;
        public Vector2 wanderEverySeconds = new Vector2(18f, 40f);

        RobotVisual m_Visual;
        bool m_GoingToB = true;
        float m_Pause;
        float m_BaseY;
        float m_HopT = -1f;          // 낮은 턱 넘기 (0..1)
        float m_BlockedByPlayer;     // 사람이 길을 막은 시간
        Vector3 m_LastPos; float m_StuckTimer;
        // Work 로봇의 짧은 외출
        Vector3 m_Home; Quaternion m_HomeRot;
        Vector3 m_TripTarget; int m_TripStage; // 0 = 작업 중, 1 = 가는 중, 2 = 돌아오는 중
        float m_NextTripAt;

        void Start()
        {
            m_Visual = GetComponent<RobotVisual>();
            if (m_Visual != null) m_Visual.workingOverride = job == Job.Work;
            m_BaseY = transform.position.y;
            m_Home = transform.position; m_HomeRot = transform.rotation;
            m_LastPos = transform.position;
            m_NextTripAt = Time.time + Random.Range(wanderEverySeconds.x, wanderEverySeconds.y);
        }

        void Update()
        {
            bool frozen = FirmwareUpdate.Instance != null && FirmwareUpdate.Instance.IsFrozen;
            if (m_Visual != null)
            {
                m_Visual.frozen = frozen;
                m_Visual.workingOverride = job == Job.Work && !frozen && m_TripStage == 0;
            }
            if (frozen) return;
            UpdateHop();
            if (job == Job.Work) { UpdateWorkTrip(); return; }
            if (job != Job.Carry || pointA == null || pointB == null) return;

            if (m_Pause > 0f) { m_Pause -= Time.deltaTime; return; }

            Vector3 target = m_GoingToB ? pointB.position : pointA.position;
            if (!StepToward(target, walkSpeed))
            {
                m_GoingToB = !m_GoingToB;
                m_Pause = pauseSeconds;
            }
        }

        /// <summary>Work 로봇: 가끔 근처(2.5~4 m)를 다녀와서 다시 일한다. 갈 수 없는 방향은 고르지 않는다.</summary>
        void UpdateWorkTrip()
        {
            if (!wander) return;
            if (m_TripStage == 0)
            {
                if (Time.time < m_NextTripAt) return;
                m_NextTripAt = Time.time + Random.Range(wanderEverySeconds.x, wanderEverySeconds.y);
                for (int tries = 0; tries < 6; tries++)
                {
                    Vector3 dir = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
                    float dist = Random.Range(2.5f, 4f);
                    if (Physics.SphereCast(transform.position + Vector3.up * 1.0f, 0.35f, dir, out _, dist + 0.4f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (Physics.SphereCast(transform.position + Vector3.up * 0.35f, 0.3f, dir, out _, dist + 0.4f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    m_TripTarget = m_Home + dir * dist;
                    m_TripStage = 1;
                    m_Pause = 0f;
                    break;
                }
                return;
            }
            if (m_Pause > 0f) { m_Pause -= Time.deltaTime; return; }
            Vector3 target = m_TripStage == 1 ? m_TripTarget : m_Home;
            bool moving = StepToward(target, walkSpeed * 0.8f);
            Vector3 flat = target - transform.position; flat.y = 0f;
            if (!moving || flat.magnitude < 0.05f)
            {
                if (m_TripStage == 1) { m_TripStage = 2; m_Pause = Random.Range(1.5f, 3.5f); } // 잠깐 서서 둘러본다
                else
                {
                    transform.position = new Vector3(m_Home.x, transform.position.y, m_Home.z);
                    transform.rotation = m_HomeRot;
                    m_TripStage = 0;
                }
            }
        }

        /// <summary>목표 쪽으로 한 걸음. 도착했거나 막혀서 돌아서야 하면 false.</summary>
        bool StepToward(Vector3 target, float speed)
        {
            Vector3 to = target - transform.position; to.y = 0f;
            float step = speed * Time.deltaTime;
            if (to.magnitude <= step)
            {
                transform.position = new Vector3(target.x, transform.position.y, target.z);
                return false;
            }
            Vector3 dir = to.normalized;
            // 무릎 높이의 낮은 턱(상자, 받침)은 폴짝 넘는다
            if (m_HopT < 0f && KneeBlocked(dir) && LowObstacleOnly(dir)) m_HopT = 0f;
            if (Blocked(dir, out bool byPlayer))
            {
                if (byPlayer)
                {
                    // 사람이 막고 있으면 잠깐 기다리다가, 오래 막으면 돌아선다
                    m_BlockedByPlayer += Time.deltaTime;
                    if (m_BlockedByPlayer < 2.5f) return true;
                    m_BlockedByPlayer = 0f;
                    return false;
                }
                // 낮은 턱이면 넘어간다, 아니면 돌아선다
                if (m_HopT < 0f && LowObstacleOnly(dir)) m_HopT = 0f;
                else if (m_HopT < 0f) return false;
            }
            m_BlockedByPlayer = 0f;
            transform.position += dir * step;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), 240f * Time.deltaTime);

            // 끼임 감시: 몇 초 동안 거의 못 움직였으면 돌아선다
            if ((transform.position - m_LastPos).sqrMagnitude > 0.04f) { m_LastPos = transform.position; m_StuckTimer = 0f; }
            else if ((m_StuckTimer += Time.deltaTime) > 3f) { m_StuckTimer = 0f; return false; }
            return true;
        }

        bool KneeBlocked(Vector3 dir)
        {
            int n = Physics.SphereCastNonAlloc(transform.position + Vector3.up * 0.35f, 0.25f, dir, s_Hits, 0.5f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = s_Hits[i].collider;
                if (c == null || c.transform.IsChildOf(transform) || s_Hits[i].distance <= 0f) continue;
                if (c.GetComponentInParent<RobotPlayer>() != null || c.GetComponentInParent<NpcWorker>() != null) continue;
                return true;
            }
            return false;
        }

        bool LowObstacleOnly(Vector3 dir)
        {
            // 무릎 높이는 막혔지만 가슴 높이는 열려 있고, 그 위가 0.7 m 안쪽이면 넘을 수 있다
            Vector3 chest = transform.position + Vector3.up * 1.0f;
            if (Physics.SphereCast(chest, 0.3f, dir, out _, 0.8f, ~0, QueryTriggerInteraction.Ignore)) return false;
            Vector3 top = transform.position + dir * 0.6f + Vector3.up * 1.2f;
            if (!Physics.Raycast(top, Vector3.down, out var hit, 1.2f, ~0, QueryTriggerInteraction.Ignore)) return false;
            return hit.point.y - m_BaseY <= 0.7f;
        }

        void UpdateHop()
        {
            if (m_HopT < 0f) return;
            m_HopT += Time.deltaTime / 0.55f;
            float y = m_HopT >= 1f ? 0f : Mathf.Sin(m_HopT * Mathf.PI) * 0.75f;
            transform.position = new Vector3(transform.position.x, m_BaseY + y, transform.position.z);
            if (m_HopT >= 1f) m_HopT = -1f;
        }

        static readonly RaycastHit[] s_Hits = new RaycastHit[8];

        bool Blocked(Vector3 dir, out bool byPlayer)
        {
            byPlayer = false;
            Vector3 from = transform.position + Vector3.up * 1.0f;
            int n = Physics.SphereCastNonAlloc(from, 0.3f, dir, s_Hits, 0.55f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = s_Hits[i].collider;
                if (c == null || c.transform.IsChildOf(transform)) continue;
                if (s_Hits[i].distance <= 0f) continue; // 처음부터 겹쳐 있던 것은 무시 (끼어서 못 움직이는 일 방지)
                byPlayer = c.GetComponentInParent<RobotPlayer>() != null;
                return true;
            }
            return false;
        }
    }
}
