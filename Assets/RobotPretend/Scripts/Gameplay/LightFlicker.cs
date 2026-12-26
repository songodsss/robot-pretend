using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 오래된 형광등처럼 가끔 깜빡이는 조명 (분위기용, 네트워크 동기화 없음).
    /// 평소에는 켜져 있다가 몇 초에 한 번 짧게 지직거린다.
    /// </summary>
    [RequireComponent(typeof(Light))]
    public class LightFlicker : MonoBehaviour
    {
        public float minGap = 3f;
        public float maxGap = 9f;
        public float burstLength = 0.6f;
        [Range(0f, 1f)] public float dimTo = 0.15f;

        Light m_Light;
        Renderer m_Panel;
        float m_Base;
        float m_Next;
        float m_BurstEnd;

        void Awake()
        {
            m_Light = GetComponent<Light>();
            m_Base = m_Light.intensity;
            var panel = transform.parent != null ? transform.parent.Find(name + "_Panel") : null;
            if (panel != null) m_Panel = panel.GetComponent<Renderer>();
            m_Next = Time.time + Random.Range(minGap, maxGap);
        }

        void Update()
        {
            float t = Time.time;
            if (t >= m_Next)
            {
                m_BurstEnd = t + burstLength;
                m_Next = t + Random.Range(minGap, maxGap);
            }

            bool on = true;
            if (t < m_BurstEnd)
                on = Mathf.PerlinNoise(t * 22f, 0.37f) > 0.45f;

            m_Light.intensity = (on ? m_Base : m_Base * dimTo) * NightShift.Brightness;
            if (m_Panel != null) m_Panel.enabled = on;
        }
    }
}
