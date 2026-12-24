using UnityEngine;

namespace RobotPretend
{
    /// <summary>공장 단말기 화면처럼 보이는 IMGUI 그리기 도우미 (검은 화면, 녹색/호박색 글자, 주사선).</summary>
    public static class TerminalStyle
    {
        public static readonly Color Green = new Color(0.45f, 1f, 0.62f);
        public static readonly Color Amber = new Color(1f, 0.74f, 0.28f);
        public static readonly Color Dim = new Color(0.35f, 0.45f, 0.4f);
        public static readonly Color Red = new Color(1f, 0.35f, 0.3f);

        static Texture2D s_Bg, s_Line, s_Border, s_Hover;
        static GUIStyle s_Text, s_Button;

        static Texture2D Tex(Color c)
        {
            var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        static void Init()
        {
            if (s_Bg != null) return;
            s_Bg = Tex(new Color(0.02f, 0.05f, 0.035f, 0.93f));
            s_Line = Tex(new Color(0f, 0f, 0f, 0.22f));
            s_Border = Tex(new Color(0.3f, 0.85f, 0.5f, 0.6f));
            s_Hover = Tex(new Color(0.3f, 1f, 0.55f, 0.16f));
            s_Text = new GUIStyle(GUI.skin.label) { richText = true, wordWrap = true };
            s_Button = new GUIStyle(GUI.skin.label) { richText = true, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(16, 8, 0, 0) };
            s_Button.hover.background = s_Hover;
            s_Button.active.background = s_Hover;
        }

        /// <summary>테두리 + 주사선이 있는 단말기 패널.</summary>
        public static void Panel(Rect r)
        {
            Init();
            GUI.DrawTexture(r, s_Bg);
            for (float y = r.y; y < r.yMax; y += 4f) GUI.DrawTexture(new Rect(r.x, y, r.width, 1f), s_Line);
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, 2), s_Border);
            GUI.DrawTexture(new Rect(r.x, r.yMax - 2, r.width, 2), s_Border);
            GUI.DrawTexture(new Rect(r.x, r.y, 2, r.height), s_Border);
            GUI.DrawTexture(new Rect(r.xMax - 2, r.y, 2, r.height), s_Border);
        }

        /// <summary>translate = false: 지금 언어로 바꾸지 않고 적힌 그대로 (언어 고르기 화면).</summary>
        public static void Text(Rect r, string text, int size, Color color, TextAnchor anchor = TextAnchor.MiddleLeft, bool translate = true)
        {
            Init();
            if (translate) text = GameInput.Localize(text);
            s_Text.fontSize = size;
            s_Text.alignment = anchor;
            s_Text.normal.textColor = color;
            if (translate && KeyCap.Draw(r, text, s_Text)) return; // [F] 같은 키는 키 그림으로
            s_Text.fontSize = Lang.FitSize(r, text, s_Text);
            s_Text.alignment = anchor;
            // 글자 그림자: 밝은 배경이나 지직거림 위에서도 잘 읽히게 (색 태그는 빼고 검게 한 번 먼저)
            if (!string.IsNullOrEmpty(text))
            {
                s_Text.normal.textColor = new Color(0f, 0f, 0f, 0.75f * color.a);
                string plain = System.Text.RegularExpressions.Regex.Replace(text, "</?color[^>]*>", "");
                GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), plain, s_Text);
            }
            s_Text.normal.textColor = color;
            GUI.Label(r, text, s_Text);
        }

        /// <summary>단말기 메뉴 한 줄. 마우스를 올리면 밝아지고 "▶"가 붙는다.</summary>
        public static bool Item(Rect r, string text, bool enabled = true, string note = null, bool translate = true)
        {
            Init();
            if (translate) { text = Lang.T(text); note = Lang.T(note); }
            s_Button.fontSize = 28;
            bool hover = enabled && r.Contains(Event.current.mousePosition);
            Color c = !enabled ? Dim : hover ? Amber : Green;
            s_Button.normal.textColor = c;
            s_Button.hover.textColor = c;
            string label = (hover ? "▶ " : "   ") + text + (note != null ? $"  <size=18><color=#{ColorUtility.ToHtmlStringRGB(Dim)}>{note}</color></size>" : "");
            s_Button.fontSize = Lang.FitSize(new Rect(r.x, r.y, r.width - 24f, r.height), label, s_Button);
            bool was = GUI.enabled;
            GUI.enabled = enabled;
            bool clicked = GUI.Button(r, label, s_Button);
            GUI.enabled = was;
            return clicked && enabled;
        }
    }
}
