using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 효과음 파일이 아직 없어서, 삐- 소리를 코드로 만든다.
    /// 나중에 진짜 효과음(.wav)이 생기면 그걸로 바꾸면 된다.
    /// </summary>
    public static class ToneUtil
    {
        const int Rate = 44100;

        /// <summary>같은 높이의 삐 소리를 여러 번.</summary>
        public static AudioClip Beeps(float freq, int count, float beepSeconds, float gapSeconds)
        {
            int beep = (int)(beepSeconds * Rate);
            int gap = (int)(gapSeconds * Rate);
            int total = count * (beep + gap);
            var data = new float[total];
            for (int b = 0; b < count; b++)
            {
                int start = b * (beep + gap);
                for (int i = 0; i < beep; i++)
                {
                    float env = Mathf.Min(1f, Mathf.Min(i, beep - i) / 400f);
                    float t = i / (float)Rate;
                    // 사각파를 섞어 기계음 느낌
                    float s = Mathf.Sin(2f * Mathf.PI * freq * t);
                    data[start + i] = (s * 0.7f + Mathf.Sign(s) * 0.3f) * env * 0.5f;
                }
            }
            var clip = AudioClip.Create("Beeps", total, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>"톡, 톡, 톡" 두드림 (한서진이 녹음 전에 마이크를 두드리던 소리).</summary>
        public static AudioClip Knocks(int count = 3, float gapSeconds = 0.42f)
        {
            int knock = (int)(0.12f * Rate);
            int gap = (int)(gapSeconds * Rate);
            int total = count * gap + knock;
            var data = new float[total];
            var rng = new System.Random(11);
            for (int k = 0; k < count; k++)
            {
                int start = k * gap;
                for (int i = 0; i < knock && start + i < total; i++)
                {
                    float t = i / (float)Rate;
                    float env = Mathf.Exp(-t * 45f);
                    float body = Mathf.Sin(2f * Mathf.PI * 180f * t) * 0.8f + Mathf.Sin(2f * Mathf.PI * 420f * t) * 0.3f;
                    float click = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 300f);
                    data[start + i] += (body * env + click * 0.6f) * 0.6f;
                }
            }
            var clip = AudioClip.Create("Knocks", total, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>높이가 내려가는 "우우웅" 소리 (정지 신호).</summary>
        public static AudioClip Sweep(float fromFreq, float toFreq, float seconds)
        {
            int total = (int)(seconds * Rate);
            var data = new float[total];
            float phase = 0f;
            for (int i = 0; i < total; i++)
            {
                float k = i / (float)total;
                float f = Mathf.Lerp(fromFreq, toFreq, k);
                phase += 2f * Mathf.PI * f / Rate;
                float env = Mathf.Min(1f, i / 600f) * (1f - k);
                data[i] = Mathf.Sin(phase) * env * 0.6f;
            }
            var clip = AudioClip.Create("Sweep", total, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>"지직지직" 잡음 (끊겼다 이어졌다 하는 노이즈).</summary>
        public static AudioClip Static(float seconds, int seed = 7)
        {
            int total = (int)(seconds * Rate);
            var data = new float[total];
            var rng = new System.Random(seed);
            float gate = 1f;
            float last = 0f;
            for (int i = 0; i < total; i++)
            {
                if (i % 1800 == 0) gate = rng.NextDouble() < 0.6 ? 1f : 0.05f; // 지직, 지직
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                last = last * 0.55f + n * 0.45f; // 살짝 거친 소리
                float env = Mathf.Min(1f, i / 300f) * Mathf.Min(1f, (total - i) / 600f);
                data[i] = last * gate * env * 0.45f;
            }
            var clip = AudioClip.Create("Static", total, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>금속 발소리 "철컥" (seed마다 조금씩 다르다).</summary>
        public static AudioClip Clank(int seed)
        {
            int total = (int)(0.16f * Rate);
            var data = new float[total];
            var rng = new System.Random(seed);
            float f1 = 140f + seed * 17 % 40, f2 = 900f + seed * 53 % 300;
            for (int i = 0; i < total; i++)
            {
                float t = i / (float)Rate;
                float thump = Mathf.Sin(2f * Mathf.PI * f1 * t) * Mathf.Exp(-t * 38f);
                float ring = Mathf.Sin(2f * Mathf.PI * f2 * t) * Mathf.Exp(-t * 55f) * 0.25f;
                float hit = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 220f) * 0.5f;
                data[i] = (thump + ring + hit) * 0.5f;
            }
            var clip = AudioClip.Create("Clank", total, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>착지 "쿵".</summary>
        public static AudioClip Thud()
        {
            int total = (int)(0.3f * Rate);
            var data = new float[total];
            var rng = new System.Random(5);
            for (int i = 0; i < total; i++)
            {
                float t = i / (float)Rate;
                float body = Mathf.Sin(2f * Mathf.PI * (70f + 40f * Mathf.Exp(-t * 20f)) * t) * Mathf.Exp(-t * 14f);
                float rattle = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 60f) * 0.35f;
                data[i] = (body + rattle) * 0.7f;
            }
            var clip = AudioClip.Create("Thud", total, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>관절 모터 "위잉" (높이가 올라간다). 뛰기, 대시에 쓴다.</summary>
        public static AudioClip Servo(float seconds, float fromFreq, float toFreq)
        {
            int total = (int)(seconds * Rate);
            var data = new float[total];
            float phase = 0f;
            for (int i = 0; i < total; i++)
            {
                float k = i / (float)total;
                float f = Mathf.Lerp(fromFreq, toFreq, k);
                phase += 2f * Mathf.PI * f / Rate;
                float env = Mathf.Sin(Mathf.PI * k);
                // 톱니파 비슷하게 (모터 느낌)
                float saw = Mathf.Sin(phase) + 0.5f * Mathf.Sin(phase * 2f) + 0.33f * Mathf.Sin(phase * 3f);
                data[i] = saw * env * 0.18f;
            }
            var clip = AudioClip.Create("Servo", total, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
