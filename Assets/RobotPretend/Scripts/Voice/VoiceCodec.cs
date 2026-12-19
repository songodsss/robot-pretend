namespace RobotPretend
{
    /// <summary>
    /// 목소리를 작게 압축하는 μ-law 방식 (전화기에서 쓰던 방법).
    /// 16비트 소리를 8비트로 줄여서 네트워크로 보낸다. 16 kHz 기준 1초에 16 KB.
    /// </summary>
    public static class VoiceCodec
    {
        const int Bias = 0x84;
        const int Clip = 32635;

        public static byte Encode(float sample)
        {
            int pcm = (int)(UnityEngine.Mathf.Clamp(sample, -1f, 1f) * 32767f);
            int sign = (pcm >> 8) & 0x80;
            if (sign != 0) pcm = -pcm;
            if (pcm > Clip) pcm = Clip;
            pcm += Bias;
            int exponent = 7;
            for (int mask = 0x4000; (pcm & mask) == 0 && exponent > 0; mask >>= 1) exponent--;
            int mantissa = (pcm >> (exponent + 3)) & 0x0F;
            return (byte)~(sign | (exponent << 4) | mantissa);
        }

        public static float Decode(byte ulaw)
        {
            int u = ~ulaw & 0xFF;
            int sign = u & 0x80;
            int exponent = (u >> 4) & 0x07;
            int mantissa = u & 0x0F;
            int pcm = ((mantissa << 3) + Bias) << exponent;
            pcm -= Bias;
            return (sign != 0 ? -pcm : pcm) / 32768f;
        }
    }
}
