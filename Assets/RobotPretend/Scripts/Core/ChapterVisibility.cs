using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 최적화: 한 씬에 챕터 1~10이 다 들어 있어서, 지금 챕터가 아닌 챕터 묶음의 렌더러와 불빛을 끈다.
    /// 충돌체와 스크립트는 그대로라 게임 규칙은 바뀌지 않는다. 다시 켤 때는 처음 상태(원래 꺼져 있던 건 꺼진 채)로 되돌린다.
    /// 씬 만들기 메뉴가 Chapter2 ~ Chapter10 묶음에 붙인다.
    /// </summary>
    public class ChapterVisibility : MonoBehaviour
    {
        public int chapter = 2;

        Renderer[] m_Renderers;
        bool[] m_RendererStart;
        Light[] m_Lights;
        bool[] m_LightStart;
        int m_Shown = -1; // -1 = 아직 모름, 0 = 숨김, 1 = 보임

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void TuneQuality()
        {
            // 실내 공장이라 해 그림자는 가까이만 있으면 된다 (기본 150 m → 45 m)
            QualitySettings.shadowDistance = 45f;
        }

        void Awake()
        {
            m_Renderers = GetComponentsInChildren<Renderer>(true);
            m_RendererStart = new bool[m_Renderers.Length];
            for (int i = 0; i < m_Renderers.Length; i++) m_RendererStart[i] = m_Renderers[i].enabled;
            m_Lights = GetComponentsInChildren<Light>(true);
            m_LightStart = new bool[m_Lights.Length];
            for (int i = 0; i < m_Lights.Length; i++) m_LightStart[i] = m_Lights[i].enabled;
        }

        void LateUpdate()
        {
            var d = ChapterDirector.Instance;
            bool show = d != null && d.IsSpawned && !d.IsInLobby && ChapterDirector.Current == chapter;
            int want = show ? 1 : 0;
            if (want == m_Shown) return;
            m_Shown = want;
            for (int i = 0; i < m_Renderers.Length; i++)
                if (m_Renderers[i] != null) m_Renderers[i].enabled = show && m_RendererStart[i];
            for (int i = 0; i < m_Lights.Length; i++)
                if (m_Lights[i] != null) m_Lights[i].enabled = show && m_LightStart[i];
        }
    }
}
