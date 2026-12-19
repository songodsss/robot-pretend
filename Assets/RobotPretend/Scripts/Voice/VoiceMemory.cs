using System.Collections.Generic;

namespace RobotPretend
{
    /// <summary>
    /// 오르도가 흉내 낼 "녹음"을 잠시 보관하는 곳.
    /// 플레이어가 한 말을 말 덩어리(1~4초)로 잘라 메모리에만 둔다.
    /// 파일로 저장하지 않고, 접속이 끝나면 지운다 (기획 규칙: 기기 밖에 저장하지 않음).
    /// 각 컴퓨터가 자기가 들은(또는 자기가 한) 말만 갖고 있다.
    /// </summary>
    public static class VoiceMemory
    {
        public const int SampleRate = 16000;
        const int MinSamples = SampleRate / 2;      // 0.5초보다 짧으면 버림
        const int MaxSamples = SampleRate * 4;      // 4초에서 자름
        const int MaxPhrasesPerSpeaker = 12;

        static readonly Dictionary<ulong, List<float[]>> s_Phrases = new Dictionary<ulong, List<float[]>>();
        static readonly Dictionary<ulong, List<float>> s_Current = new Dictionary<ulong, List<float>>();

        /// <summary>목소리 조각을 이어 붙인다 (필터 씌우기 전 원본).</summary>
        public static void Append(ulong speaker, float[] samples, int count)
        {
            if (!s_Current.TryGetValue(speaker, out var cur)) s_Current[speaker] = cur = new List<float>(MaxSamples);
            for (int i = 0; i < count; i++) cur.Add(samples[i]);
            if (cur.Count >= MaxSamples) EndPhrase(speaker);
        }

        /// <summary>말이 끊겼다 (버튼을 놓음, 조용해짐): 지금까지를 한 덩어리로 저장.</summary>
        public static void EndPhrase(ulong speaker)
        {
            if (!s_Current.TryGetValue(speaker, out var cur) || cur.Count == 0) return;
            if (cur.Count >= MinSamples)
            {
                if (!s_Phrases.TryGetValue(speaker, out var list)) s_Phrases[speaker] = list = new List<float[]>();
                list.Add(cur.ToArray());
                if (list.Count > MaxPhrasesPerSpeaker) list.RemoveAt(0);
            }
            cur.Clear();
        }

        public static bool HasAny(ulong speaker) => s_Phrases.TryGetValue(speaker, out var l) && l.Count > 0;

        public static float[] Pick(ulong speaker, int seed)
        {
            if (!s_Phrases.TryGetValue(speaker, out var list) || list.Count == 0) return null;
            int i = (seed & 0x7fffffff) % list.Count;
            return list[i];
        }

        public static void Clear()
        {
            s_Phrases.Clear();
            s_Current.Clear();
        }
    }
}
