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

        /// <summary>목소리 파일의 길이(초). 없으면 0.</summary>
        public static float Seconds(string id) { var c = Find(id); return c != null ? c.length : 0f; }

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

        // ---- 자막 시간: 목소리 파일 옆의 timing.txt ("id 초 초 초 ...", 자막 한 줄마다 하나) ----
        static readonly Dictionary<string, Dictionary<string, float[]>> s_Timing = new Dictionary<string, Dictionary<string, float[]>>();

        static float[] Timing(string id)
        {
            string path = (Lang.IsEnglish ? "Voice/en/" : "Voice/") + "timing";
            if (!s_Timing.TryGetValue(path, out var table))
            {
                table = new Dictionary<string, float[]>();
                var asset = Resources.Load<TextAsset>(path);
                if (asset != null)
                    foreach (var row in asset.text.Split('\n'))
                    {
                        var p = row.Trim().Split(' ');
                        if (p.Length < 2 || p[0].StartsWith("#")) continue;
                        var secs = new float[p.Length - 1];
                        bool ok = true;
                        for (int i = 0; i < secs.Length; i++)
                            ok &= float.TryParse(p[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out secs[i]);
                        if (ok) table[p[0]] = secs;
                    }
                s_Timing[path] = table;
            }
            return table.TryGetValue(id, out var v) ? v : null;
        }

        /// <summary>자막 한 줄을 띄울 시간. 목소리 파일이 있으면 그 줄을 읽는 시간, 없으면 fallback.</summary>
        public static float LineSeconds(string id, int line, int lineCount, float fallback)
        {
            if (string.IsNullOrEmpty(id) || Find(id) == null) return fallback;
            var t = Timing(id);
            return t != null && t.Length == lineCount && line >= 0 && line < t.Length ? t[line] : fallback;
        }

        /// <summary>시작하고 t초 뒤에 띄울 자막 줄 번호. 끝났으면 -1.</summary>
        public static int LineAt(string id, int lineCount, float fallback, double t)
        {
            if (t < 0) return -1;
            for (int i = 0; i < lineCount; i++)
            {
                t -= Mathf.Max(0.5f, LineSeconds(id, i, lineCount, fallback));
                if (t < 0) return i;
            }
            return -1;
        }

        // ---- 방송과 짧은 대사: 자막 글로 목소리 파일을 찾는다 (lines.txt: "id<탭>게임 속 한국어 문장") ----
        static Dictionary<string, string> s_Lines;
        static AudioSource s_LineSource;

        static string IdOf(string koreanText)
        {
            if (string.IsNullOrEmpty(koreanText)) return null;
            if (s_Lines == null)
            {
                s_Lines = new Dictionary<string, string>();
                var asset = Resources.Load<TextAsset>("Voice/lines");
                if (asset != null)
                    foreach (var row in asset.text.Split('\n'))
                    {
                        int tab = row.IndexOf('\t');
                        if (tab > 0 && row[0] != '#') s_Lines[row.Substring(tab + 1).Trim()] = row.Substring(0, tab);
                    }
            }
            string text = koreanText.Trim();
            if (s_Lines.TryGetValue(text, out var id)) return id;
            // "U-03, 재점검 통과. ..."처럼 파일이 없는 번호나 여러 번호로 시작하면, 번호를 뺀 목소리를 쓴다
            string rest = System.Text.RegularExpressions.Regex.Replace(text, @"^(U-\d+, )+", "");
            return rest != text && s_Lines.TryGetValue(rest, out id) ? id : null;
        }

        static AudioClip FindText(string koreanText)
        {
            string id = IdOf(koreanText);
            if (id == null) return null;
            // 챕터 7 반전 뒤의 오르도는 기계음이 벗겨져 한서진 목소리에 가깝다 ({id}_late 파일이 있으면)
            int ch = ChapterDirector.Current;
            bool late = Ch7Control.TwistDone || (ch >= 8 && ch != ChapterDirector.TestChapter);
            var clip = late ? Find(id + "_late") : null;
            return clip != null ? clip : Find(id);
        }

        /// <summary>이 글의 목소리 파일 (lines.txt). 없으면 null.</summary>
        public static AudioClip ClipFor(string koreanText) => FindText(koreanText);

        /// <summary>이 자막의 목소리 길이(초). 목소리가 없으면 0.</summary>
        public static float TextSeconds(string koreanText) { var c = FindText(koreanText); return c != null ? c.length : 0f; }

        /// <summary>이 자막의 목소리가 있으면 재생하고 길이(초)를 돌려준다. 없으면 0. 음성 기록과 따로 나와서 서로 끊지 않는다.</summary>
        public static float PlayText(string koreanText)
        {
            var clip = FindText(koreanText);
            if (clip == null) return 0f;
            if (s_LineSource == null)
            {
                var go = new GameObject("VoiceLinePlayer");
                Object.DontDestroyOnLoad(go);
                s_LineSource = go.AddComponent<AudioSource>();
                s_LineSource.playOnAwake = false;
                s_LineSource.spatialBlend = 0f;
            }
            s_LineSource.Stop();
            s_LineSource.clip = clip;
            // 음성 기록을 듣는 중이면 방송은 작게
            s_LineSource.volume = AudioMix.Voice * (s_Source != null && s_Source.isPlaying ? 0.45f : 1f);
            s_LineSource.Play();
            return clip.length;
        }

        // ---- 플레이어 네 사람의 기억과 그날 밤 대화 (방송이나 음성 기록을 끊지 않게 따로) ----
        static AudioSource s_MemorySource;

        /// <summary>이 줄을 띄울 시간. 장면이 모든 컴퓨터에서 같이 끝나야 해서 한국어와 영어 중 긴 쪽에 맞춘다. 목소리가 없으면 fallback.</summary>
        public static float MemorySeconds(string key, float fallback)
        {
            string id = IdOf(key);
            if (id == null) return fallback;
            float longest = Mathf.Max(LengthAt("Voice/" + id), LengthAt("Voice/en/" + id));
            return longest > 0f ? Mathf.Max(fallback, longest + 0.4f) : fallback;
        }

        static float LengthAt(string path)
        {
            if (!s_Cache.TryGetValue(path, out var c)) s_Cache[path] = c = Resources.Load<AudioClip>(path);
            return c != null ? c.length : 0f;
        }

        public static void PlayMemory(string key)
        {
            var clip = FindText(key);
            if (clip == null) return;
            if (s_MemorySource == null)
            {
                var go = new GameObject("VoiceMemoryPlayer");
                Object.DontDestroyOnLoad(go);
                s_MemorySource = go.AddComponent<AudioSource>();
                s_MemorySource.playOnAwake = false;
                s_MemorySource.spatialBlend = 0f;
            }
            s_MemorySource.Stop();
            s_MemorySource.clip = clip;
            s_MemorySource.volume = AudioMix.Voice;
            s_MemorySource.Play();
        }

        public static void StopMemory()
        {
            if (s_MemorySource != null) s_MemorySource.Stop();
        }

        public static void StopText()
        {
            if (s_LineSource != null) s_LineSource.Stop();
        }

        public static void Stop()
        {
            if (s_Source != null) s_Source.Stop();
        }
    }
}
