using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 소리 크기 나누기 (설정 > 음악 / 효과음 / 목소리). 전체 크기(AudioListener)는 따로 있다.
    /// 효과음은 모두 여기를 거친다. 경보처럼 꼭 들려야 하는 소리(Key)는 효과음을 줄여도 너무 작아지지 않는다.
    /// 경비가 듣는 거리(GuardRobot.ServerNoise)는 소리 크기와 상관없다.
    /// </summary>
    public static class AudioMix
    {
        const string PrefMusic = "vol_music", PrefSfx = "vol_sfx", PrefVoice = "vol_voice";
        static float s_Music = -1f, s_Sfx = -1f, s_Voice = -1f;

        public static float Music { get { if (s_Music < 0f) s_Music = PlayerPrefs.GetFloat(PrefMusic, 0.8f); return s_Music; } set { s_Music = Mathf.Clamp01(value); PlayerPrefs.SetFloat(PrefMusic, s_Music); } }
        public static float Sfx { get { if (s_Sfx < 0f) s_Sfx = PlayerPrefs.GetFloat(PrefSfx, 0.7f); return s_Sfx; } set { s_Sfx = Mathf.Clamp01(value); PlayerPrefs.SetFloat(PrefSfx, s_Sfx); } }
        public static float Voice { get { if (s_Voice < 0f) s_Voice = PlayerPrefs.GetFloat(PrefVoice, 1f); return s_Voice; } set { s_Voice = Mathf.Clamp01(value); PlayerPrefs.SetFloat(PrefVoice, s_Voice); } }

        /// <summary>효과음 크기를 곱한다.</summary>
        public static float S(float v) => v * Sfx;
        /// <summary>꼭 들려야 하는 소리 (경보, 펌웨어 경고): 효과음을 줄여도 60% 아래로는 안 내려간다.</summary>
        public static float Key(float v) => v * Mathf.Lerp(0.6f, 1f, Sfx);

        public static void PlayAt(AudioClip clip, Vector3 pos, float v = 1f)
        {
            if (clip != null) AudioSource.PlayClipAtPoint(clip, pos, S(v));
        }

        public static void PlayKeyAt(AudioClip clip, Vector3 pos, float v = 1f)
        {
            if (clip != null) AudioSource.PlayClipAtPoint(clip, pos, Key(v));
        }
    }
}
