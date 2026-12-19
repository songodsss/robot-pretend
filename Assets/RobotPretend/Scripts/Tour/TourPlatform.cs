using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 방 디자인 씬의 움직이는 발판 (화물 승강기 케이지).
    /// 정해진 높이(stops)들을 차례로 오르내리고, 층마다 dwell 초 멈춘다.
    /// 위에 서 있는 둘러보기 플레이어(RoomTour)는 Delta 만큼 같이 움직인다.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class TourPlatform : MonoBehaviour
    {
        public float[] stops = { 0f, 7f };
        public float speed = 2f;
        public float dwell = 4f;

        public Vector3 Delta { get; private set; }

        Vector3 m_Base;
        int m_Index;
        int m_Dir = 1;
        float m_Wait;

        void Start()
        {
            m_Base = transform.localPosition - Vector3.up * (stops.Length > 0 ? stops[0] : 0f);
            m_Wait = dwell;
        }

        void Update()
        {
            Vector3 before = transform.position;
            if (stops == null || stops.Length < 2) { Delta = Vector3.zero; return; }

            if (m_Wait > 0f) m_Wait -= Time.deltaTime;
            else
            {
                int next = m_Index + m_Dir;
                float targetY = stops[next];
                Vector3 lp = transform.localPosition;
                float y = lp.y - m_Base.y;
                y = Mathf.MoveTowards(y, targetY, speed * Time.deltaTime);
                transform.localPosition = new Vector3(lp.x, m_Base.y + y, lp.z);
                if (Mathf.Abs(y - targetY) < 0.001f)
                {
                    m_Index = next;
                    if (m_Index == stops.Length - 1 || m_Index == 0) m_Dir = -m_Dir;
                    m_Wait = dwell;
                }
            }
            Delta = transform.position - before;
        }
    }
}
