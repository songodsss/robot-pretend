using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RobotPretend
{
    /// <summary>
    /// 화면 언어 (한국어 / 영어). 처음 켤 때 고르고, 타이틀 메뉴에서 언제든 바꾼다. 사람마다 따로 저장된다.
    /// 코드에는 한국어를 그대로 쓰고, 그리기 직전에 Lang.T(글)로 바꾼다. 영어 글은 Resources/Lang/en.txt.
    /// 새 한국어 문장을 넣었으면 python3 Tools/check_lang.py 로 빠진 번역을 찾는다.
    /// </summary>
    public static class Lang
    {
        const string Pref = "lang";
        static int s_English = -1;
        static LangTable s_Table;

        /// <summary>언어를 고른 적이 있다 (없으면 타이틀에서 먼저 묻는다).</summary>
        public static bool Chosen => PlayerPrefs.HasKey(Pref);

        public static bool IsEnglish
        {
            get
            {
                if (s_English < 0)
                    s_English = Chosen ? (PlayerPrefs.GetString(Pref) == "en" ? 1 : 0)
                                       : (Application.systemLanguage == SystemLanguage.Korean ? 0 : 1);
                return s_English == 1;
            }
        }

        public static void Set(bool english)
        {
            s_English = english ? 1 : 0;
            PlayerPrefs.SetString(Pref, english ? "en" : "ko");
            PlayerPrefs.Save();
            s_Fit.Clear();
            Signs.Apply();
        }

        /// <summary>지금 언어로 바꾼 글. 한국어면 그대로.</summary>
        public static string T(string text)
        {
            if (!IsEnglish || string.IsNullOrEmpty(text)) return text;
            if (s_Table == null)
            {
                var file = Resources.Load<TextAsset>("Lang/en");
                if (file == null) Debug.LogWarning("Resources/Lang/en.txt가 없어서 한국어로 보여 줘요.");
                s_Table = new LangTable(file != null ? file.text : "");
            }
            return s_Table.Translate(text);
        }

        // ---------------- 화면 글씨 ----------------

        struct FitKey : System.IEquatable<FitKey>
        {
            public string text; public int size, w, h; public bool wrap;
            public bool Equals(FitKey o) => size == o.size && w == o.w && h == o.h && wrap == o.wrap && text == o.text;
            public override bool Equals(object o) => o is FitKey k && Equals(k);
            public override int GetHashCode() => (((text.GetHashCode() * 31 + size) * 31 + w) * 31 + h) * 2 + (wrap ? 1 : 0);
        }
        static readonly Dictionary<FitKey, int> s_Fit = new Dictionary<FitKey, int>();
        static readonly GUIContent s_Content = new GUIContent();

        /// <summary>GUI.Label 대신 쓴다. 지금 언어로 바꾸고, 영어가 길어서 칸을 넘으면 글씨를 조금 줄인다.</summary>
        public static void Label(Rect r, string text, GUIStyle style)
        {
            text = T(text);
            int size = style.fontSize;
            int fit = FitSize(r, text, style);
            style.fontSize = fit;
            GUI.Label(r, text, style);
            style.fontSize = size;
        }

        /// <summary>이 칸에 다 들어가는 글씨 크기 (한국어는 원래 크기 그대로, 영어는 60%까지만 줄인다).</summary>
        public static int FitSize(Rect r, string text, GUIStyle style)
        {
            int size = style.fontSize;
            if (!IsEnglish || size <= 0 || string.IsNullOrEmpty(text) || r.width < 1f) return size;
            var key = new FitKey { text = text, size = size, w = (int)r.width, h = (int)r.height, wrap = style.wordWrap };
            if (s_Fit.TryGetValue(key, out int fit)) return fit;
            if (s_Fit.Count > 2000) s_Fit.Clear();
            s_Content.text = text;
            int min = Mathf.Max(10, Mathf.RoundToInt(size * 0.6f));
            fit = size;
            for (; fit > min; fit--)
            {
                style.fontSize = fit;
                // 한 줄짜리 칸은 원래도 글씨보다 살짝 낮은 곳이 있어서, 한 줄 높이까지는 봐준다
                bool ok = style.wordWrap
                    ? style.CalcHeight(s_Content, r.width) <= Mathf.Max(r.height, size * 1.45f)
                    : style.CalcSize(s_Content).x <= r.width;
                if (ok) break;
            }
            style.fontSize = size;
            s_Fit[key] = fit;
            return fit;
        }

        // ---------------- 벽 글자판 ----------------

        /// <summary>씬에 한국어로 놓인 글자판(TextMesh)을 바꾼다. 원래 글을 기억해 뒀다가 한국어로도 되돌린다.</summary>
        static class Signs
        {
            struct Original { public string text; public float size; }
            static readonly Dictionary<TextMesh, Original> s_Signs = new Dictionary<TextMesh, Original>();

            [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
            static void Init()
            {
                SceneManager.sceneLoaded -= OnSceneLoaded;
                SceneManager.sceneLoaded += OnSceneLoaded;
                s_Signs.Clear();
                Apply();
            }

            static void OnSceneLoaded(Scene s, LoadSceneMode m)
            {
                if (m == LoadSceneMode.Single) s_Signs.Clear();
                Apply();
            }

            public static void Apply()
            {
                foreach (var tm in Object.FindObjectsByType<TextMesh>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (!s_Signs.TryGetValue(tm, out var o))
                    {
                        if (!LangTable.HasHangul(tm.text)) continue;
                        o = new Original { text = tm.text, size = tm.characterSize };
                        s_Signs[tm] = o;
                    }
                    string text = T(o.text);
                    float k = IsEnglish ? Fit(o.text, ref text) : 1f;
                    tm.text = text;
                    tm.characterSize = o.size * k;
                }
            }

            /// <summary>글자판 판자는 한국어 길이에 맞춰 만들어져 있다. 한 줄로 줄이거나 두 줄로 나눠서 더 크게 보이는 쪽을 고른다.</summary>
            static float Fit(string ko, ref string en)
            {
                float room = Mathf.Max(1.4f, Width(ko));
                float one = Mathf.Min(1f, room / Mathf.Max(0.1f, Width(en)));
                if (one > 0.7f || en.IndexOf('\n') >= 0) return one;
                string best = null;
                float bestWidth = float.MaxValue;
                for (int i = en.IndexOf(' '); i > 0; i = en.IndexOf(' ', i + 1))
                {
                    string two = en.Substring(0, i) + "\n" + en.Substring(i + 1);
                    float w = Width(two);
                    if (w < bestWidth) { bestWidth = w; best = two; }
                }
                // 두 줄이면 판자 높이 때문에 0.7배보다 크게는 못 쓴다
                float two2 = best != null ? Mathf.Min(0.7f, room / bestWidth) : 0f;
                if (two2 <= one) return one;
                en = best;
                return two2;
            }

            /// <summary>글 너비 추정 (글자 높이 = 1). Editor/SignBoards.TextSize와 같은 셈.</summary>
            static float Width(string text)
            {
                float max = 0f;
                foreach (var line in text.Split('\n'))
                {
                    float w = 0f;
                    foreach (char ch in line) w += ch == ' ' ? 0.3f : ch >= 0x1100 ? 0.95f : 0.58f;
                    max = Mathf.Max(max, w);
                }
                return max;
            }
        }
    }
}
