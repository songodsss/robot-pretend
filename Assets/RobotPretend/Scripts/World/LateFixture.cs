using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 이 챕터부터 달려 있는 물건 (앞 챕터에선 렌더러와 불빛을 숨긴다).
    /// 앞쪽 챕터(1~3)의 방에 붙은 장식용 카메라를 줄이는 데 쓴다 (은률 2026-12-23: 앞 챕터는 카메라가 적어도 된다).
    /// </summary>
    public class LateFixture : MonoBehaviour
    {
        public int fromChapter = 4;

        Renderer[] m_Renderers;
        Light[] m_Lights;
        bool m_Shown = true;
        float m_Next;

        void Awake()
        {
            m_Renderers = GetComponentsInChildren<Renderer>(true);
            m_Lights = GetComponentsInChildren<Light>(true);
        }

        void Update()
        {
            if (Time.time < m_Next) return;
            m_Next = Time.time + 1f;
            var d = ChapterDirector.Instance;
            bool show = d == null || d.Chapter >= fromChapter;
            if (show == m_Shown) return;
            m_Shown = show;
            foreach (var r in m_Renderers) if (r != null) r.forceRenderingOff = !show;
            foreach (var l in m_Lights) if (l != null) l.enabled = show;
        }
    }
}
