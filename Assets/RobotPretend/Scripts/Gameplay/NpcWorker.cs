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

        RobotVisual m_Visual;
        bool m_GoingToB = true;
        float m_Pause;

        void Start()
        {
            m_Visual = GetComponent<RobotVisual>();
            if (m_Visual != null) m_Visual.workingOverride = job == Job.Work;
        }

        void Update()
        {
            bool frozen = FirmwareUpdate.Instance != null && FirmwareUpdate.Instance.IsFrozen;
            if (m_Visual != null)
            {
                m_Visual.frozen = frozen;
                m_Visual.workingOverride = job == Job.Work && !frozen;
            }
            if (frozen || job != Job.Carry || pointA == null || pointB == null) return;

            if (m_Pause > 0f) { m_Pause -= Time.deltaTime; return; }

            Vector3 target = m_GoingToB ? pointB.position : pointA.position;
            Vector3 to = target - transform.position; to.y = 0f;
            float step = walkSpeed * Time.deltaTime;
            if (to.magnitude <= step)
            {
                transform.position = new Vector3(target.x, transform.position.y, target.z);
                m_GoingToB = !m_GoingToB;
                m_Pause = pauseSeconds;
                return;
            }
            // 앞이 막혔으면 (벽, 상자, 다른 로봇) 뚫고 가지 않는다. 사람(플레이어)이면 비켜 줄 때까지 서 있고, 물건이면 돌아선다.
            if (Blocked(to.normalized, out bool byPlayer))
            {
                if (!byPlayer) { m_GoingToB = !m_GoingToB; m_Pause = pauseSeconds; }
                return;
            }
            transform.position += to.normalized * step;
            // 로봇답게 방향을 딱딱 바꾼다
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 240f * Time.deltaTime);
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
