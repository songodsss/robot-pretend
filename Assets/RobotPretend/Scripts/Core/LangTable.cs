using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace RobotPretend
{
    /// <summary>
    /// 한국어 문장을 다른 언어로 바꾸는 표 (Resources/Lang/en.txt).
    /// 한 줄에 하나씩 "한국어[탭]영어". 줄바꿈은 \n, 바뀌는 자리(이름, 숫자)는 {0} {1}로 적는다.
    /// 한국어 쪽에 {1:d}라고 적으면 그 자리는 숫자만 받는다 (앞 자리와 빈칸 하나로 붙어 있을 때).
    ///
    /// 게임 코드와 네트워크에는 한국어 문장이 그대로 흐르고, 화면에 그리기 직전에만 바꾼다.
    /// 그래서 한 방에서 한국어와 영어를 쓰는 사람이 섞여도 된다.
    ///
    /// 찾는 순서: 문장 그대로 → {0} 틀 → 줄마다 → 색 태그마다 → " · " 같은 구분 → 아는 낱말로 쪼개기.
    /// 그래도 못 찾으면 한국어를 그대로 돌려준다.
    /// </summary>
    public class LangTable
    {
        class Template
        {
            public string value;
            public string pattern;
            public string literal;   // 틀에서 가장 긴 고정 글자 (이게 없으면 정규식을 돌릴 필요도 없다)
            public int literalLength;
            public List<int> args;   // 정규식 묶음 순서대로 {번호}
            public Regex regex;
        }

        const int MaxDepth = 5;
        const int MaxCache = 4000;

        static readonly Regex s_Hole = new Regex(@"\{(\d+)(:d)?\}");
        static readonly Regex s_Unit = new Regex(@"U-\d+");
        static readonly Regex s_Tag = new Regex(@"</?(?:color|size|b|i)[^>]*>");
        static readonly string[] s_Separators = { " · ", "  ", " (", ": " };

        readonly Dictionary<string, string> m_Exact = new Dictionary<string, string>();
        readonly List<Template> m_Templates = new List<Template>();
        readonly HashSet<string> m_Labels = new HashSet<string>(); // "손: {0}"처럼 사람 이름이 아닌 앞말
        readonly Dictionary<string, string> m_Cache = new Dictionary<string, string>();
        readonly Dictionary<char, int> m_LongestKey = new Dictionary<char, int>(); // 첫 글자마다 가장 긴 글의 길이

        public int Count => m_Exact.Count + m_Templates.Count;

        public LangTable(string source)
        {
            foreach (var raw in (source ?? "").Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                int tab = line.IndexOf('\t');
                if (tab <= 0 || line.StartsWith("# ", System.StringComparison.Ordinal)) continue;
                Add(line.Substring(0, tab).Replace("\\n", "\n"), line.Substring(tab + 1).Replace("\\n", "\n"));
            }
            m_Templates.Sort((a, b) => b.literalLength.CompareTo(a.literalLength));
        }

        void Add(string key, string value)
        {
            AddOne(key, value, true);
            // 화면에서 한 줄씩 나눠 그리는 글도 있어서, 줄 수가 같으면 줄마다도 넣어 둔다
            if (key.IndexOf('\n') < 0) return;
            var k = key.Split('\n');
            var v = value.Split('\n');
            if (k.Length != v.Length) return;
            for (int i = 0; i < k.Length; i++) if (HasHangul(k[i])) AddOne(k[i].Trim(), v[i].Trim(), false);
        }

        void AddOne(string key, string value, bool replace)
        {
            var holes = s_Hole.Matches(key);
            if (holes.Count == 0)
            {
                if (replace || !m_Exact.ContainsKey(key)) m_Exact[key] = value;
                if (!m_LongestKey.TryGetValue(key[0], out int longest) || key.Length > longest) m_LongestKey[key[0]] = key.Length;
                return;
            }
            int colon = key.IndexOf(": ", System.StringComparison.Ordinal);
            if (colon > 0) m_Labels.Add(key.Substring(0, colon));
            var t = new Template { value = value, args = new List<int>(), literal = "" };
            var sb = new StringBuilder("^");
            int pos = 0;
            for (int i = 0; i <= holes.Count; i++)
            {
                int end = i < holes.Count ? holes[i].Index : key.Length;
                string lit = key.Substring(pos, end - pos);
                sb.Append(Regex.Escape(lit));
                t.literalLength += lit.Length;
                if (lit.Length > t.literal.Length) t.literal = lit;
                if (i == holes.Count) break;
                int arg = int.Parse(holes[i].Groups[1].Value);
                int seen = t.args.IndexOf(arg);
                if (seen >= 0) sb.Append("\\").Append(seen + 1).Append("(?:)");
                else { t.args.Add(arg); sb.Append(holes[i].Groups[2].Success ? "(\\d+)" : "(.+?)"); }
                pos = holes[i].Index + holes[i].Length;
            }
            t.pattern = sb.Append('$').ToString();
            m_Templates.Add(t);
        }

        public static bool IsHangul(char c) => (c >= 0xAC00 && c <= 0xD7A3) || (c >= 0x3131 && c <= 0x318E);

        public static bool HasHangul(string s) => HangulCount(s) > 0;

        static int HangulCount(string s)
        {
            int n = 0;
            if (s != null) foreach (char c in s) if (IsHangul(c)) n++;
            return n;
        }

        public string Translate(string text)
        {
            if (string.IsNullOrEmpty(text) || !HasHangul(text)) return text;
            if (m_Cache.TryGetValue(text, out var done)) return done;
            if (m_Cache.Count > MaxCache) m_Cache.Clear(); // 남은 시간처럼 계속 바뀌는 글이 쌓이지 않게
            done = Find(text, 0);
            m_Cache[text] = done;
            return done;
        }

        string Find(string text, int depth)
        {
            if (!HasHangul(text) || depth > MaxDepth) return text;

            // 앞뒤 빈칸은 떼었다가 그대로 돌려놓는다
            int a = 0, b = text.Length;
            while (a < b && char.IsWhiteSpace(text[a])) a++;
            while (b > a && char.IsWhiteSpace(text[b - 1])) b--;
            if (a > 0 || b < text.Length)
                return text.Substring(0, a) + Find(text.Substring(a, b - a), depth) + text.Substring(b);

            if (Exact(text, out var hit)) return hit;

            // 동료 무전 "이름: 대사". 이름은 직접 지은 것일 수 있어서 대사만 다 바뀌면 된 것으로 친다
            int colon = text.IndexOf(": ", System.StringComparison.Ordinal);
            if (colon > 0 && colon <= 12 && text.IndexOf(' ') > colon && !m_Labels.Contains(text.Substring(0, colon)) && !m_Exact.ContainsKey(text.Substring(0, colon + 1)))
            {
                string said = Find(text.Substring(colon + 2), depth + 1);
                if (!HasHangul(said)) return Find(text.Substring(0, colon), depth + 1) + ": " + said;
            }

            string best = text;
            int bestLeft = HangulCount(text);
            bool Take(string s)
            {
                int left = HangulCount(s);
                if (left < bestLeft) { best = s; bestLeft = left; }
                return bestLeft == 0;
            }

            foreach (var t in m_Templates)
            {
                if (text.Length < t.literalLength || text.IndexOf(t.literal, System.StringComparison.Ordinal) < 0) continue;
                if (t.regex == null) t.regex = new Regex(t.pattern, RegexOptions.Singleline | RegexOptions.CultureInvariant);
                var m = t.regex.Match(text);
                if (m.Success && Take(Fill(t, m, depth))) return best;
            }

            // 끝에 붙은 깜빡이는 커서나 늘어나는 점(...)
            int tail = text.Length;
            while (tail > 0 && (text[tail - 1] == '.' || text[tail - 1] == '_')) tail--;
            if (tail > 0 && tail < text.Length && Take(Find(text.Substring(0, tail), depth + 1) + text.Substring(tail))) return best;

            if (text.IndexOf('\n') >= 0)
            {
                var lines = text.Split('\n');
                for (int i = 0; i < lines.Length; i++) lines[i] = Find(lines[i], depth + 1);
                if (Take(string.Join("\n", lines))) return best;
            }
            if (text.IndexOf('<') >= 0 && Take(Between(text, s_Tag, depth))) return best;
            foreach (var sep in s_Separators)
            {
                // 구분 글자 앞뒤로 둘씩 나눠 본다. 뒤쪽은 다시 나뉜다
                for (int at = text.IndexOf(sep, System.StringComparison.Ordinal); at > 0; at = text.IndexOf(sep, at + 1, System.StringComparison.Ordinal))
                {
                    int cut = sep == " (" ? at + 1 : at + sep.Length;
                    if (cut >= text.Length) break;
                    string left = text.Substring(0, at);
                    if (depth > 2 && HasHangul(left) && !Exact(left, out _)) continue; // 긴 글에서 갈래가 너무 많아지지 않게
                    if (Take(Find(left, depth + 1) + text.Substring(at, cut - at) + Find(text.Substring(cut), depth + 1))) return best;
                }
            }
            Take(Words(text));
            return best;
        }

        bool Exact(string text, out string value)
        {
            if (m_Exact.TryGetValue(text, out value)) return true;
            // 좁은 벽에 맞춰 줄을 나눠 둔 글자판
            if (text.IndexOf('\n') >= 0 && m_Exact.TryGetValue(text.Replace('\n', ' '), out value)) return true;
            // 대사에는 U-07로 적혀 있지만 게임에서는 내 번호로 바뀌어 나온다
            var u = s_Unit.Match(text);
            if (u.Success && u.Value != "U-07" && m_Exact.TryGetValue(text.Replace(u.Value, "U-07"), out value))
            {
                value = value.Replace("U-07", u.Value);
                return true;
            }
            value = null;
            return false;
        }

        string Fill(Template t, Match m, int depth)
        {
            var sb = new StringBuilder();
            int pos = 0;
            foreach (Match h in s_Hole.Matches(t.value))
            {
                sb.Append(t.value, pos, h.Index - pos);
                int at = t.args.IndexOf(int.Parse(h.Groups[1].Value));
                sb.Append(at >= 0 ? Find(m.Groups[at + 1].Value, depth + 1) : h.Value);
                pos = h.Index + h.Length;
            }
            return sb.Append(t.value, pos, t.value.Length - pos).ToString();
        }

        string Between(string text, Regex cut, int depth)
        {
            var sb = new StringBuilder();
            int pos = 0;
            foreach (Match m in cut.Matches(text))
            {
                if (m.Index > pos) sb.Append(Find(text.Substring(pos, m.Index - pos), depth + 1));
                sb.Append(m.Value);
                pos = m.Index + m.Length;
            }
            if (pos == 0) return text;
            if (pos < text.Length) sb.Append(Find(text.Substring(pos), depth + 1));
            return sb.ToString();
        }

        /// <summary>마지막 방법: 앞에서부터 아는 가장 긴 글을 찾아 바꾼다. 낱말 중간에서는 자르지 않는다.</summary>
        string Words(string text)
        {
            var sb = new StringBuilder();
            int i = 0;
            while (i < text.Length)
            {
                if ((i == 0 || !IsHangul(text[i]) || !IsHangul(text[i - 1])) && m_LongestKey.TryGetValue(text[i], out int len))
                {
                    string found = null;
                    len = System.Math.Min(len, text.Length - i);
                    for (; len > 0; len--)
                    {
                        if (i + len < text.Length && IsHangul(text[i + len]) && IsHangul(text[i + len - 1])) continue;
                        if (m_Exact.TryGetValue(text.Substring(i, len), out found)) break;
                    }
                    if (found != null) { sb.Append(found); i += len; continue; }
                }
                sb.Append(text[i++]);
            }
            return sb.ToString();
        }
    }
}
