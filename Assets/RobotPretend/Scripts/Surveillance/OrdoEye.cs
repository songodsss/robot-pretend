using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 벽에 달린 오르도의 빨간 눈. 천천히 고개를 돌리다가 가끔 멈춰서 한곳을 오래 본다.
    /// 분위기용이라 판정은 하지 않는다 (실제 감시는 SecurityCamera).
    /// </summary>
    public class OrdoEye : MonoBehaviour
    {
        public Transform head;
        public float sweepAngle = 50f;
        public float speed = 0.35f;
        public Light glow;

        float m_Base;
        float m_HoldUntil;
        float m_HoldYaw;
        float m_Phase;

        void Start()
        {
            if (head == null) head = transform;
            m_Base = head.localEulerAngles.y;
        }

        void Update()
        {
            if (Time.time < m_HoldUntil)
            {
                head.localRotation = Quaternion.Slerp(head.localRotation, Quaternion.Euler(18f, m_HoldYaw, 0f), Time.deltaTime * 3f);
            }
            else
            {
                m_Phase += Time.deltaTime * speed;
                float yaw = m_Base + Mathf.Sin(m_Phase) * sweepAngle;
                head.localRotation = Quaternion.Slerp(head.localRotation, Quaternion.Euler(18f, yaw, 0f), Time.deltaTime * 2f);
                if (Random.value < Time.deltaTime * 0.08f)
                {
                    m_HoldYaw = m_Base + Random.Range(-sweepAngle, sweepAngle);
                    m_HoldUntil = Time.time + Random.Range(1.5f, 3.5f);
                }
            }
            if (glow != null) glow.intensity = 1.6f + Mathf.Sin(Time.time * 2.1f) * 0.4f;
        }
    }
}
