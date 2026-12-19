using UnityEngine;

namespace RobotPretend
{
    /// <summary>점호와 전수 검사 때 조립 라인을 훑고 지나가는 빨간 스캔 빔 (보이기만 한다).</summary>
    public class ScanBeam : MonoBehaviour
    {
        public float fromX = -12f;
        public float toX = 12f;
        public float period = 4f;
        public int chapter = 1;
        Renderer[] m_Renderers;
        Light m_Light;

        void Awake()
        {
            m_Renderers = GetComponentsInChildren<Renderer>();
            m_Light = GetComponentInChildren<Light>();
        }

        void Update()
        {
            var d = ChapterDirector.Instance;
            bool on = d != null && d.IsPlaying && d.Chapter == chapter && (d.CurrentBlock == WorkSchedule.Block.RollCall || d.CurrentBlock == WorkSchedule.Block.FullScan);
            foreach (var r in m_Renderers) r.enabled = on;
            if (m_Light != null) m_Light.enabled = on;
            if (!on) return;
            float t = Mathf.PingPong(Time.time / period, 1f);
            var p = transform.position;
            p.x = Mathf.Lerp(fromX, toX, t);
            transform.position = p;
        }
    }
}
