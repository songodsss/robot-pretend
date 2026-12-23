using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 음성 기록의 진짜 목소리 파일을 찾아 재생한다.
    ///
    /// 넣는 법: Assets/RobotPretend/Resources/Voice/ 폴더에 단서 id와 같은 이름으로 넣는다.
    ///   ch1_log1   = 음성 기록 #1 (정비실)
    ///   ch2_e_log2 = 음성 기록 #2 (계단실 층계참, 대시)
    ///   ch1_e_log1b = 숨은 기록 1-B
    ///   (확장자는 .wav, .mp3, .ogg 아무거나)
    /// 영어 목소리는 Voice/en/ 폴더에 같은 이름으로 넣는다. 영어로 하는데 영어 파일이 없으면 한국어 목소리 대신 자막만 나온다.
    /// 파일이 없으면 지금처럼 효과음 + 자막만 나온다.
    ///
    /// 오래된 녹음기 소리처럼 들리게 잡음과 좁은 음역 필터를 살짝 씌운다 (radioFilter).
    /// </summary>
    public static class VoiceFiles
    {
        static readonly Dictionary<string, AudioClip> s_Cache = new Dictionary<string, AudioClip>();
        static AudioSource s_Source;

        public static AudioClip Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            string path = (Lang.IsEnglish ? "Voice/en/" : "Voice/") + id;
            if (s_Cache.TryGetValue(path, out var c)) return c;
            c = Resources.Load<AudioClip>(path);
            s_Cache[path] = c;
            return c;
        }

        /// <summary>목소리 파일이 있으면 재생하고 true.</summary>
        public static bool Play(string id, bool radioFilter = true, float delay = 0f)
        {
            var clip = Find(id);
            if (clip == null) return false;
            if (s_Source == null)
            {
                var go = new GameObject("VoiceFilePlayer");
                Object.DontDestroyOnLoad(go);
                s_Source = go.AddComponent<AudioSource>();
                s_Source.playOnAwake = false;
                s_Source.spatialBlend = 0f;
                var hp = go.AddComponent<AudioHighPassFilter>();
                hp.cutoffFrequency = 350f;
                var lp = go.AddComponent<AudioLowPassFilter>();
                lp.cutoffFrequency = 3800f;
                go.AddComponent<AudioDistortionFilter>().distortionLevel = 0.12f;
            }
            foreach (var f in s_Source.GetComponents<Behaviour>())
                if (f is AudioHighPassFilter || f is AudioLowPassFilter || f is AudioDistortionFilter) f.enabled = radioFilter;
            s_Source.Stop();
            s_Source.clip = clip;
            s_Source.volume = AudioMix.Voice;
            if (delay > 0f) s_Source.PlayDelayed(delay); else s_Source.Play();
            return true;
        }

        public static void Stop()
        {
            if (s_Source != null) s_Source.Stop();
        }
    }
}
