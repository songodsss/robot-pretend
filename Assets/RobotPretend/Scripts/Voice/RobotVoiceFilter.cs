using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 약한 기계음 필터. 동료의 진짜 목소리와 오르도가 틀어주는 녹음 모두에 똑같이 씌운다.
    /// 그래서 음질로는 진짜와 녹음을 구분할 수 없다 (기획 규칙).
    /// 링 모듈레이션(로봇 같은 웅웅거림) + 살짝 거친 비트크러시.
    /// </summary>
    public class RobotVoiceFilter
    {
        public float ringFrequency = 55f;
        [Range(0f, 1f)] public float ringDepth = 0.35f;
        public int bitSteps = 48;
        double m_Phase;

        public void Process(float[] samples, int count, int sampleRate)
        {
            double step = 2.0 * Mathf.PI * ringFrequency / sampleRate;
            float steps = Mathf.Max(4, bitSteps);
            for (int i = 0; i < count; i++)
            {
                float s = samples[i];
                float ring = (float)System.Math.Sin(m_Phase);
                m_Phase += step;
                if (m_Phase > 2.0 * Mathf.PI) m_Phase -= 2.0 * Mathf.PI;
                s = s * (1f - ringDepth) + s * ring * ringDepth * 2f;
                s = Mathf.Round(s * steps) / steps;
                samples[i] = Mathf.Clamp(s * 1.15f, -1f, 1f);
            }
        }
    }
}
