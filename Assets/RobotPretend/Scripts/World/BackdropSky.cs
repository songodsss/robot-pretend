using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 막마다 바깥 하늘과 풍경 색을 바꾼다. 1막 뿌연 흰 아침, 2막 주황빛 해 질 녘, 3막 남색 밤(오르도 눈만 밝게),
    /// 엔딩(챕터 10 탈출) 해 뜨는 새벽. 풍경 재질(_Tint, _Haze)과 RenderSettings.skybox만 건드린다.
    /// 장면 안개 · 주변광 · 해(directional light)는 씬 빌더 쪽 몫이라 손대지 않는다.
    /// </summary>
    public class BackdropSky : MonoBehaviour
    {
        struct Look { public Color tint, haze, sky, ground; public float exposure, thick; }

        static readonly Look[] Looks =
        {
            new Look { tint = new Color(1.00f, 0.99f, 0.97f), haze = new Color(0.84f, 0.86f, 0.89f), sky = new Color(0.72f, 0.76f, 0.82f), ground = new Color(0.62f, 0.62f, 0.62f), exposure = 1.25f, thick = 1.6f }, // 1막 아침
            new Look { tint = new Color(1.05f, 0.82f, 0.62f), haze = new Color(0.95f, 0.72f, 0.52f), sky = new Color(0.95f, 0.62f, 0.38f), ground = new Color(0.45f, 0.36f, 0.3f), exposure = 1.1f, thick = 2.4f },  // 2막 해 질 녘
            new Look { tint = new Color(0.30f, 0.36f, 0.52f), haze = new Color(0.10f, 0.13f, 0.22f), sky = new Color(0.12f, 0.16f, 0.32f), ground = new Color(0.06f, 0.07f, 0.1f), exposure = 0.35f, thick = 0.7f },  // 3막 밤
            new Look { tint = new Color(1.05f, 0.90f, 0.78f), haze = new Color(0.98f, 0.82f, 0.66f), sky = new Color(0.98f, 0.78f, 0.62f), ground = new Color(0.5f, 0.44f, 0.4f), exposure = 1.3f, thick = 1.9f }    // 엔딩 새벽
        };

        Material[] m_Mats;
        Material m_Sky;
        int m_Current = -1;
        float m_Blend = 1f;
        Look m_From, m_To;

        void Start()
        {
            var list = new System.Collections.Generic.List<Material>();
            foreach (var r in GetComponentsInChildren<MeshRenderer>(true))
                if (r.sharedMaterial != null && r.sharedMaterial.HasProperty("_Haze") && !list.Contains(r.sharedMaterial))
                    list.Add(new Material(r.sharedMaterial));
            // 씬의 자산 재질을 바꾸지 않게 복사본을 쓴다
            foreach (var r in GetComponentsInChildren<MeshRenderer>(true))
                foreach (var m in list)
                    if (r.sharedMaterial != null && r.sharedMaterial.name == m.name) { r.sharedMaterial = m; break; }
            m_Mats = list.ToArray();
            var sh = Shader.Find("Skybox/Procedural");
            if (sh != null)
            {
                m_Sky = new Material(sh);
                RenderSettings.skybox = m_Sky;
            }
            int a = ActNow();
            m_From = m_To = Looks[a]; m_Current = a; m_Blend = 1f;
            Apply(Looks[a]);
        }

        static int ActNow()
        {
            var d = ChapterDirector.Instance;
            if (d == null) return 0;
            int ch = d.Chapter;
            if (ch >= 10 && d.CurrentState == ChapterDirector.State.Escaped) return 3;
            return ch <= 3 ? 0 : ch <= 7 ? 1 : 2;
        }

        void Update()
        {
            int a = ActNow();
            if (a != m_Current) { m_From = Lerp(m_From, m_To, m_Blend); m_To = Looks[a]; m_Current = a; m_Blend = 0f; }
            if (m_Blend < 1f)
            {
                m_Blend = Mathf.Min(1f, m_Blend + Time.deltaTime / 6f); // 6초에 걸쳐 바뀐다
                Apply(Lerp(m_From, m_To, m_Blend));
            }
        }

        static Look Lerp(Look a, Look b, float t) => new Look
        {
            tint = Color.Lerp(a.tint, b.tint, t), haze = Color.Lerp(a.haze, b.haze, t), sky = Color.Lerp(a.sky, b.sky, t),
            ground = Color.Lerp(a.ground, b.ground, t), exposure = Mathf.Lerp(a.exposure, b.exposure, t), thick = Mathf.Lerp(a.thick, b.thick, t)
        };

        void Apply(Look l)
        {
            if (m_Mats != null)
                foreach (var m in m_Mats)
                {
                    if (m == null) continue;
                    bool glow = m.HasProperty("_Emit") && m.GetFloat("_Emit") > 1.5f;
                    m.SetColor("_Tint", glow ? Color.white : l.tint); // 오르도 눈은 밤에도 밝게
                    m.SetColor("_Haze", l.haze);
                }
            if (m_Sky != null)
            {
                if (m_Sky.HasProperty("_SkyTint")) m_Sky.SetColor("_SkyTint", l.sky);
                if (m_Sky.HasProperty("_GroundColor")) m_Sky.SetColor("_GroundColor", l.ground);
                if (m_Sky.HasProperty("_Exposure")) m_Sky.SetFloat("_Exposure", l.exposure);
                if (m_Sky.HasProperty("_AtmosphereThickness")) m_Sky.SetFloat("_AtmosphereThickness", l.thick);
            }
        }
    }
}
