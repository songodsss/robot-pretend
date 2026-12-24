using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 글 속의 [F], [Shift] 같은 키 이름을 네모난 키 그림으로 그린다.
    /// 화면 안내는 "[키] 한 단어"로 짧게 쓴다. ConnectionMenu.Label과 TerminalStyle.Text는 저절로 이걸 거친다.
    /// 다른 곳(직접 만든 GUIStyle)에서는 Lang.Label 대신 KeyCap.Label을 쓴다.
    /// </summary>
    public static class KeyCap
    {
        struct Piece
        {
            public string text;   // 색 태그까지 짝이 맞는 글, 또는 키 이름
            public bool key;
            public int size;      // <size=N> 안이면 N, 아니면 0
            public int before;    // 앞에 있던 빈칸 수
            public float width;
        }

        static readonly Regex s_Key = new Regex(@"\[([^\[\]<>]{1,12})\]");
        static readonly Regex s_Tag = new Regex(@"<(/?)(color|size|b|i)(=[^>]*)?>");
        static readonly HashSet<string> s_Names = new HashSet<string>
        {
            "WASD", "Shift", "Ctrl", "Alt", "Space", "Tab", "Enter", "Esc", "Backspace", "CapsLock", "1~4", "1~5", "1~7",
        };
        static readonly Dictionary<string, List<Piece[]>> s_Cache = new Dictionary<string, List<Piece[]>>();
        static readonly GUIContent s_Content = new GUIContent();
        static GUIStyle s_Plain, s_CapText;

        static readonly Color Edge = new Color(1f, 0.78f, 0.36f);
        static readonly Color Face = new Color(0.15f, 0.16f, 0.2f);
        static readonly Color Letter = new Color(1f, 0.9f, 0.68f);

        static bool IsKey(string s)
        {
            if (s.Length == 1) return !LangTable.IsHangul(s[0]) && s[0] != ' ';
            if (s_Names.Contains(s)) return true;
            foreach (var a in GameInput.Acts) if (GameInput.Label(a.act) == s) return true; // 바꾼 키
            return s == GameInput.Label(GameInput.Act.Forward) + GameInput.Label(GameInput.Act.Left) + GameInput.Label(GameInput.Act.Back) + GameInput.Label(GameInput.Act.Right); // WASD를 바꿨을 때
        }

        /// <summary>지금 언어와 바꾼 키 이름으로 고친 뒤, 키가 있으면 키 그림으로, 없으면 그냥 글로 그린다.</summary>
        public static void Label(Rect r, string text, GUIStyle style)
        {
            text = GameInput.Localize(text);
            if (!Draw(r, text, style)) Lang.Label(r, text, style);
        }

        /// <summary>
        /// 이미 번역된 글을 키 그림과 함께 그린다. 키가 없거나 한 줄에 못 넣을 만큼 길면 그리지 않고 false.
        /// active: 몇 번째 키만 밝게 할지 (나머지는 어둡게). -1이면 모두 밝게.
        /// </summary>
        public static bool Draw(Rect r, string text, GUIStyle style, int active = -1)
        {
            var lines = Parse(text);
            if (lines == null) return false;
            Styles(style);
            float width = MeasureLines(lines, style.fontSize, 1f, out float height);
            float k = Mathf.Min(1f, Mathf.Min(r.width / Mathf.Max(1f, width), r.height / Mathf.Max(1f, height)));
            if (r.width < width * 0.6f) return false;
            if (Event.current.type != EventType.Repaint) return true;
            k = Mathf.Max(0.6f, k);
            if (k < 1f) MeasureLines(lines, style.fontSize, k, out height);

            int col = (int)style.alignment % 3, row = (int)style.alignment / 3;
            float y = row == 0 ? r.y : row == 1 ? r.center.y - height / 2f : r.yMax - height;
            Color color = style.normal.textColor;
            float alpha = color.a * GUI.color.a;
            int keyIndex = 0;
            foreach (var line in lines)
            {
                float lineH = LineHeight(line, style.fontSize, k), lineW = 0f;
                foreach (var p in line) lineW += Gap(p, style.fontSize, k) + p.width;
                float x = col == 0 ? r.x : col == 1 ? r.center.x - lineW / 2f : r.xMax - lineW;
                foreach (var p in line)
                {
                    x += Gap(p, style.fontSize, k);
                    int size = Size(p, style.fontSize, k);
                    if (p.key)
                    {
                        bool lit = active < 0 || keyIndex == active;
                        keyIndex++;
                        Cap(new Rect(x, y + (lineH - size * 1.3f) / 2f, p.width, size * 1.3f), p.text, size, lit ? alpha : alpha * 0.35f);
                    }
                    else
                    {
                        s_Plain.fontSize = size;
                        s_Plain.normal.textColor = color;
                        GUI.Label(new Rect(x, y, p.width + 2f, lineH), p.text, s_Plain);
                    }
                    x += p.width;
                }
                y += lineH;
            }
            return true;
        }

        /// <summary>이미 번역된 글의 가로 길이 (가장 긴 줄). 키가 없는 글이면 -1.</summary>
        public static float Width(string text, GUIStyle style)
        {
            var lines = Parse(text);
            if (lines == null) return -1f;
            Styles(style);
            return MeasureLines(lines, style.fontSize, 1f, out _);
        }

        static void Cap(Rect r, string name, int size, float alpha)
        {
            float round = size * 0.24f, line = Mathf.Max(1f, size * 0.07f), lip = Mathf.Max(2f, size * 0.15f);
            Box(r, Edge, alpha, round);
            Box(new Rect(r.x + line, r.y + line, r.width - line * 2f, r.height - line - lip), Face, alpha, round * 0.8f);
            s_CapText.fontSize = Mathf.RoundToInt(size * 0.84f);
            s_CapText.normal.textColor = new Color(Letter.r, Letter.g, Letter.b, alpha / Mathf.Max(0.01f, GUI.color.a));
            GUI.Label(new Rect(r.x, r.y, r.width, r.height - lip + line), name, s_CapText);
        }

        static void Box(Rect r, Color c, float alpha, float round)
        {
            c.a = alpha;
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, 0f, round);
        }

        static void Styles(GUIStyle from)
        {
            if (s_Plain == null)
            {
                s_Plain = new GUIStyle { richText = true, wordWrap = false, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Overflow };
                s_CapText = new GUIStyle { wordWrap = false, alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Overflow };
            }
            s_Plain.font = from.font != null ? from.font : GUI.skin.font;
            s_Plain.fontStyle = from.fontStyle;
            s_CapText.font = UiFont.Bold != null ? UiFont.Bold : s_Plain.font;
        }

        static int Size(Piece p, int size, float k) => Mathf.Max(8, Mathf.FloorToInt((p.size > 0 ? p.size : size) * k));

        static float Gap(Piece p, int size, float k) => p.before * Size(p, size, k) * 0.3f;

        static float LineHeight(Piece[] line, int size, float k)
        {
            float h = line.Length == 0 ? size * k * 1.3f : 0f;
            foreach (var p in line) h = Mathf.Max(h, Size(p, size, k) * (p.key ? 1.5f : 1.3f));
            return h;
        }

        static float MeasureLines(List<Piece[]> lines, int size, float k, out float height)
        {
            float widest = 0f;
            height = 0f;
            foreach (var line in lines)
            {
                float w = 0f;
                for (int i = 0; i < line.Length; i++)
                {
                    int s = Size(line[i], size, k);
                    s_Content.text = line[i].text;
                    if (line[i].key)
                    {
                        s_CapText.fontSize = Mathf.RoundToInt(s * 0.84f);
                        line[i].width = Mathf.Max(s * 1.3f, s_CapText.CalcSize(s_Content).x + s * 0.7f);
                    }
                    else
                    {
                        s_Plain.fontSize = s;
                        line[i].width = s_Plain.CalcSize(s_Content).x;
                    }
                    w += Gap(line[i], size, k) + line[i].width;
                }
                widest = Mathf.Max(widest, w);
                height += LineHeight(line, size, k);
            }
            return widest;
        }

        /// <summary>글을 줄마다 [글, 키, 글 ...]로 나눈다. 키가 하나도 없으면 null.</summary>
        static List<Piece[]> Parse(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('[') < 0) return null;
            if (s_Cache.TryGetValue(text, out var done)) return done;
            if (s_Cache.Count > 500) s_Cache.Clear(); // 남은 시간처럼 계속 바뀌는 글이 쌓이지 않게
            bool any = false;
            var open = new List<Match>(); // 키 앞에서 끊어도 색이 이어지게, 열려 있는 태그를 기억한다
            var result = new List<Piece[]>();
            foreach (var line in text.Split('\n'))
            {
                var pieces = new List<Piece>();
                int pos = 0, spaces = 0;
                foreach (Match m in s_Key.Matches(line))
                {
                    if (!IsKey(m.Groups[1].Value)) continue;
                    any = true;
                    AddText(pieces, line.Substring(pos, m.Index - pos), open, ref spaces);
                    pieces.Add(new Piece { text = m.Groups[1].Value, key = true, size = OpenSize(open), before = spaces });
                    spaces = 0;
                    pos = m.Index + m.Length;
                }
                AddText(pieces, line.Substring(pos), open, ref spaces);
                result.Add(pieces.ToArray());
            }
            if (!any) result = null;
            s_Cache[text] = result;
            return result;
        }

        static void AddText(List<Piece> pieces, string raw, List<Match> open, ref int spaces)
        {
            string head = "";
            foreach (var t in open) head += t.Value;
            int size = OpenSize(open);
            foreach (Match t in s_Tag.Matches(raw))
            {
                if (t.Groups[1].Value == "") open.Add(t);
                else if (open.Count > 0) open.RemoveAt(open.Count - 1);
                if (size == 0) size = OpenSize(open);
            }
            // 앞뒤 빈칸은 글자 폭에 안 잡힐 수 있어서 따로 센다 (태그는 빼고)
            string bare = s_Tag.Replace(raw, "");
            string shown = bare.Trim(' ');
            if (shown.Length == 0) { spaces += bare.Length; return; }
            int before = bare.Length - bare.TrimStart(' ').Length, after = bare.Length - bare.TrimEnd(' ').Length;
            string body = raw;
            for (int i = 0, left = before; left > 0 && i < body.Length;)
            {
                if (body[i] == ' ') { body = body.Remove(i, 1); left--; }
                else i = body.IndexOf('>', i) + 1;
            }
            for (int i = body.Length - 1, left = after; left > 0 && i >= 0;)
            {
                if (body[i] == ' ') { body = body.Remove(i, 1); left--; i--; }
                else i = body.LastIndexOf('<', i) - 1;
            }
            string tail = "";
            for (int i = open.Count - 1; i >= 0; i--) tail += "</" + open[i].Groups[2].Value + ">";
            pieces.Add(new Piece { text = head + body + tail, size = size, before = spaces + before });
            spaces = after;
        }

        static int OpenSize(List<Match> open)
        {
            for (int i = open.Count - 1; i >= 0; i--)
                if (open[i].Groups[2].Value == "size" && int.TryParse(open[i].Groups[3].Value.TrimStart('='), out int n)) return n;
            return 0;
        }
    }
}
