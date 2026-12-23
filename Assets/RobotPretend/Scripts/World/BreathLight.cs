using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 수면 캡슐 번호 옆 작은 불: 숨 쉬는 속도(4초에 한 번쯤)로 천천히 밝아졌다 어두워진다.
    /// 이 물체 아래에서 이름이 "BreathLamp"인 렌더러를 모두 찾아 캡슐마다 조금씩 어긋나게 깜빡인다.
    /// </summary>
    public class BreathLight : MonoBehaviour
    {
        public float period = 4.2f;
        public Color color = new Color(0.2f, 0.92f, 1f);

        readonly List<Renderer> m_Lamps = new List<Renderer>();
        readonly List<float> m_Phase = new List<float>();
        MaterialPropertyBlock m_Block;
        static readonly int s_Emission = Shader.PropertyToID("_EmissionColor");
        static readonly int s_Base = Shader.PropertyToID("_BaseColor");

        void Awake()
        {
            m_Block = new MaterialPropertyBlock();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                if (r.gameObject.name == "BreathLamp")
                {
                    m_Lamps.Add(r);
                    m_Phase.Add(Random.value * period);
                }
        }

        void Update()
        {
            for (int i = 0; i < m_Lamps.Count; i++)
            {
                var r = m_Lamps[i];
                if (r == null || !r.isVisible) continue;
                float k = 0.5f - 0.5f * Mathf.Cos((Time.time + m_Phase[i]) / period * Mathf.PI * 2f);
                float glow = Mathf.Lerp(0.08f, 2.2f, k * k);
                r.GetPropertyBlock(m_Block);
                m_Block.SetColor(s_Emission, color * glow);
                m_Block.SetColor(s_Base, Color.Lerp(color * 0.25f, color, k));
                r.SetPropertyBlock(m_Block);
            }
        }
    }
}
