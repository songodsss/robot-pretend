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

        const int TapLength = (int)(0.12f * Rate);
        static float[] s_Taps;

        /// <summary>손가락으로 마이크를 두드린 실제 녹음 (Resources/Sfx/mic_taps, 0.12초씩 네 번). 못 읽으면 빈 배열.</summary>
        static float[] Taps()
        {
            if (s_Taps != null) return s_Taps;
            s_Taps = new float[0];
            var clip = Resources.Load<AudioClip>("Sfx/mic_taps");
            if (clip != null && clip.channels == 1 && clip.frequency == Rate && clip.samples >= TapLength)
            {
                var data = new float[clip.samples];
                if (clip.LoadAudioData() && clip.GetData(data, 0)) s_Taps = data;
            }
            return s_Taps;
        }

        /// <summary>두드리는 소리 한 번. index마다 조금씩 다른 녹음을 쓴다. Resources/Voice 녹음 속 소리와 같다.</summary>
        static void AddKnock(float[] data, int start, int length, int index, System.Random rng)
        {
            var taps = Taps();
            float strength = 0.7f + 0.15f * (float)rng.NextDouble(); // 매번 조금씩 다르게
            if (taps.Length >= TapLength)
            {
                int from = index % (taps.Length / TapLength) * TapLength;
                for (int i = 0; i < length && i < TapLength && start + i < data.Length; i++) data[start + i] += taps[from + i] * strength;
                return;
            }
            // 녹음 파일이 없을 때만 쓰는 둔탁한 소리
            for (int i = 0; i < length && start + i < data.Length; i++)
            {
                float t = i / (float)Rate;
                data[start + i] += (Wave(82f, t) + Wave(165f, t) * 0.5f) * Mathf.Exp(-t * 90f) * Mathf.Min(1f, t / 0.0015f) * 0.35f * strength;
            }
        }

        static float Wave(float freq, float t) => Mathf.Sin(2f * Mathf.PI * freq * t);

        /// <summary>"톡, 톡, 톡" 두드림 (한서진이 녹음 전에 마이크를 두드리던 소리).</summary>
        public static AudioClip Knocks(int count = 3, float gapSeconds = 0.3f)
        {
            int knock = (int)(0.12f * Rate);
            int gap = (int)(gapSeconds * Rate);
            int total = count * gap + knock;
            var data = new float[total];
            var rng = new System.Random(11);
            for (int k = 0; k < count; k++)
            {
                AddKnock(data, k * gap, knock, k, rng);
            }
            var clip = AudioClip.Create("Knocks", total, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>"톡톡, 톡, 톡톡": 늦게 들어온 날 방문을 두드리던 신호 (통신 방해 암호).</summary>
        public static AudioClip KnockCode()
        {
            float[] at = { 0f, 0.22f, 0.75f, 1.28f, 1.5f };
            int knock = (int)(0.12f * Rate);
            int total = (int)(1.5f * Rate) + knock;
            var data = new float[total];
            var rng = new System.Random(13);
            for (int k = 0; k < at.Length; k++)
            {
                AddKnock(data, (int)(at[k] * Rate), knock, k, rng);
            }
            var clip = AudioClip.Create("KnockCode", total, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>
        /// 임시 콧노래 (지우를 재울 때 부르던 노래 자리). 진짜 음악은 은률 님이 고른다.
        /// full = false 면 같은 데서 멈춘다 (U-01은 끝까지 부르지 못한다).
        /// </summary>
        public static AudioClip Hum(bool full)
        {
            // 도 미 솔 미 · 레 파 미 레 · 도 (마지막 소절은 끝까지 부를 때만)
            float[] notes = { 261.6f, 329.6f, 392f, 329.6f, 293.7f, 349.2f, 329.6f, 293.7f, 261.6f };
            float[] lens = { 0.5f, 0.5f, 0.8f, 0.5f, 0.5f, 0.5f, 0.6f, 0.5f, 1.2f };
            int count = full ? notes.Length : 6;
            float sec = 0f; for (int n = 0; n < count; n++) sec += lens[n];
            int total = (int)(sec * Rate);
            var data = new float[total];
            int pos = 0;
            for (int n = 0; n < count; n++)
            {
                int len = (int)(lens[n] * Rate);
                for (int i = 0; i < len && pos + i < total; i++)
                {
                    float t = i / (float)Rate;
                    float env = Mathf.Min(1f, i / 2200f) * Mathf.Min(1f, (len - i) / 3000f);
                    float vib = 1f + 0.006f * Mathf.Sin(2f * Mathf.PI * 5f * t);
                    float f = notes[n] * vib;
                    // 입을 다문 허밍: 낮은 배음 위주
                    float v = Mathf.Sin(2f * Mathf.PI * f * t) * 0.7f + Mathf.Sin(2f * Mathf.PI * f * 2f * t) * 0.2f + Mathf.Sin(2f * Mathf.PI * f * 0.5f * t) * 0.15f;
                    data[pos + i] = v * env * 0.35f;
                }
                pos += len;
            }
            var clip = AudioClip.Create(full ? "HumFull" : "Hum", total, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>허밍 소리로 아무 음 줄 (몸 화면의 콧노래 고르기용 다른 멜로디).</summary>
        public static AudioClip Tune(float[] notes, float[] lens, string name)
        {
            float sec = 0f; foreach (var l in lens) sec += l;
            int total = (int)(sec * Rate);
            var data = new float[total];
            int pos = 0;
            for (int n = 0; n < notes.Length && n < lens.Length; n++)
            {
                int len = (int)(lens[n] * Rate);
                for (int i = 0; i < len && pos + i < total; i++)
                {
                    float t = i / (float)Rate;
                    float env = Mathf.Min(1f, i / 2200f) * Mathf.Min(1f, (len - i) / 3000f);
                    float f = notes[n] * (1f + 0.006f * Mathf.Sin(2f * Mathf.PI * 5f * t));
                    float v = Mathf.Sin(2f * Mathf.PI * f * t) * 0.7f + Mathf.Sin(2f * Mathf.PI * f * 2f * t) * 0.2f + Mathf.Sin(2f * Mathf.PI * f * 0.5f * t) * 0.15f;
                    data[pos + i] = v * env * 0.35f;
                }
                pos += len;
            }
            var clip = AudioClip.Create(name, total, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>전화벨 (쿠키 영상).</summary>
        public static AudioClip PhoneRing()
        {
            int total = (int)(2.4f * Rate);
            var data = new float[total];
            for (int i = 0; i < total; i++)
            {
                float t = i / (float)Rate;
                bool on = (t % 1.2f) < 0.8f && (t % 0.1f) < 0.05f;
                if (!on) continue;
                data[i] = (Mathf.Sin(2f * Mathf.PI * 440f * t) + Mathf.Sin(2f * Mathf.PI * 480f * t)) * 0.18f;
            }
            var clip = AudioClip.Create("PhoneRing", total, 1, Rate, false);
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
            float f1 = 88f + seed * 17 % 20, f2 = 640f + seed * 53 % 180;
            float lowPass = 1f - Mathf.Exp(-2f * Mathf.PI * 2200f / Rate);
            float scuff = 0f;
            for (int i = 0; i < total; i++)
            {
                float t = i / (float)Rate;
                // 음이 또렷하게 울리면 "통통" 튀는 소리가 된다. 그래서 짧게 끊고, 걸러 낸 잡음을 섞는다
                float thump = Wave(f1, t) * Mathf.Exp(-t * 62f) + Wave(f1 * 2.3f, t) * 0.4f * Mathf.Exp(-t * 95f);
                float ring = (Wave(f2, t) + 0.6f * Wave(f2 * 1.47f, t)) * 0.1f * Mathf.Exp(-t * 110f);
                scuff += lowPass * ((float)rng.NextDouble() * 2f - 1f - scuff);
                data[i] = (thump * 0.7f + ring + scuff * Mathf.Exp(-t * 70f)) * Mathf.Min(1f, t / 0.002f) * 0.42f;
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
            float lowPass = 1f - Mathf.Exp(-2f * Mathf.PI * 900f / Rate);
            float rattle = 0f;
            for (int i = 0; i < total; i++)
            {
                float t = i / (float)Rate;
                // 높이가 미끄러지면 공이 튀는 소리처럼 들려서, 낮은 음 하나로 짧게 눌러 준다
                float body = Wave(62f, t) * Mathf.Exp(-t * 24f) + Wave(143f, t) * 0.4f * Mathf.Exp(-t * 48f);
                rattle += lowPass * ((float)rng.NextDouble() * 2f - 1f - rattle);
                data[i] = (body + rattle * 1.4f * Mathf.Exp(-t * 40f)) * Mathf.Min(1f, t / 0.003f) * 0.6f;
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
