using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 시간표에 맞춰 열리는 셔터 (챕터 4 하역장: 트럭이 들어오는 운반 교대 시간과 충전 시간에만 열린다).
    /// 문짝이 위로 올라가고, 다 열리면 충돌이 꺼진다. 시간표는 공용 시계라 모든 화면에서 같다.
    /// </summary>
    public class TimedShutter : MonoBehaviour
    {
        public int chapter = 4;
        public Transform door;
        public Collider blocker;
        public float openHeight = 3.4f;
        public float speed = 1.2f;
        public WorkSchedule.Block[] openDuring = { WorkSchedule.Block.Delivery, WorkSchedule.Block.Charging };
        [Tooltip("문이 열리기 전 경고등")]
        public Light warnLight;

        Vector3 m_Closed;
        float m_Open;

        void Start()
        {
            if (door != null) m_Closed = door.localPosition;
        }

        public bool ShouldOpen()
        {
            var d = ChapterDirector.Instance;
            if (d == null || !d.IsPlaying || d.Chapter != chapter) return false;
            var b = d.CurrentBlock;
            foreach (var o in openDuring) if (o == b) return true;
            return false;
        }

        void Update()
        {
            bool open = ShouldOpen();
            m_Open = Mathf.MoveTowards(m_Open, open ? 1f : 0f, Time.deltaTime * speed / Mathf.Max(0.1f, openHeight) * 2f);
            if (door != null) door.localPosition = m_Closed + Vector3.up * openHeight * m_Open;
            // 반쯤(1 m 이상) 열려 있으면 슬라이딩으로 밑을 지나갈 수 있다
            if (blocker != null) blocker.enabled = m_Open < 0.8f && !(m_Open > 0.3f && RobotPlayer.AnySlidingNear(blocker.transform.position, 4f));
            if (warnLight != null) warnLight.enabled = open ? m_Open < 1f : m_Open > 0f;
        }
    }
}
