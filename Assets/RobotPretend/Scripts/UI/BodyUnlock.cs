using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 단서 수첩의 첫 쪽 "몸": 가운데에 내 로봇 몸, 부위마다 잠금 표시.
    /// 녹음에서 암호를 들으면 그 부위에 "암호 입력 가능"이 뜨고, 골라서 들은 암호를 넣으면 풀린다 (팀 전체 몸).
    /// 입력 방식(숫자 / 글자 / 음 / 박자)은 플레이어가 직접 고른다. 어느 방식인지 알려 주지 않아서 찍어서 맞출 수 없다.
    /// 숫자와 글자는 키보드로 치고(띄어쓰기, 쉼표는 봐준다), 음은 도~시 일곱 음을 골라 순서대로, 박자는 Space로 두드린다.
    /// </summary>
    public static class BodyUnlock
    {
        public enum Kind { Digits, Words, Melody, Rhythm }
        static readonly string[] KindNames = { "숫자", "글자", "음", "박자" };
        static readonly string[] NoteNames = { "도", "레", "미", "파", "솔", "라", "시" };
        static readonly float[] NoteHz = { 261.6f, 293.7f, 329.6f, 349.2f, 392f, 440f, 493.9f };

        public class Slot
        {
            public ushort bit;
            public string part, ability, how;
            public Kind kind;
            public string digits;   // 숫자 정답
            public string[] texts;  // 글자 정답: 한국어와 영어 둘 다 받는다 (띄어쓰기, 쉼표 빼고 소문자로 비교)
            public int[] notes;     // 음 정답 (0 = 도 ... 6 = 시)
            public Rect area;             // 몸 그림 안 위치 (그림 기준 좌표)
        }

        const string How = "들은 암호를 넣어요. 숫자, 글자, 음, 박자 중 어떤 방식인지는 직접 골라야 해요";
        public static readonly Slot[] Slots =
        {
            new Slot { bit = (ushort)Ability.Run, part = "다리 · 구동부", ability = "질주", how = How, kind = Kind.Digits, digits = "1800", texts = new[] { "일팔공공" }, area = new Rect(150, 330, 100, 70) },
            new Slot { bit = (ushort)Ability.Jump, part = "다리 · 무릎 스프링", ability = "높이 뛰기", how = How, kind = Kind.Words, texts = new[] { "꼬마야꼬마야뒤를돌아라", "teddybearteddybearturnaround" }, area = new Rect(150, 405, 100, 50) },
            new Slot { bit = (ushort)Ability.SuperJump, part = "다리 · 추진 실린더", ability = "슈퍼점프", how = How, kind = Kind.Melody, notes = new[] { 0, 2, 4, 2, 1, 3 }, area = new Rect(150, 460, 100, 40) },
            new Slot { bit = ChapterDirector.QuietLand, part = "관절 · 완충 패드", ability = "숨죽이기", how = How, kind = Kind.Words, texts = new[] { "꼭꼭숨어라머리카락보일라", "readyornothereicome" }, area = new Rect(130, 505, 140, 28) },
            new Slot { bit = (ushort)Ability.Dash, part = "등 · 분사구", ability = "대시", how = How, kind = Kind.Words, texts = new[] { "준비땅", "readysetgo" }, area = new Rect(270, 180, 60, 120) },
            new Slot { bit = (ushort)Ability.Jam, part = "머리 · 안테나", ability = "통신 방해", how = How, kind = Kind.Rhythm, area = new Rect(185, 20, 30, 50) },
            new Slot { bit = (ushort)Ability.Disguise, part = "가슴 · 식별 표시판", ability = "스캔 위장", how = How, kind = Kind.Words, texts = new[] { "오늘도수고많으십니다", "thankyouforyourhardworktoday", "thankyouforyourhardwork" }, area = new Rect(165, 200, 70, 55) },
            // 암호를 치지 않는다: 재세뇌 의자 뒤의 녹음을 직접 들으면 들은 사람의 몸에서 바로 풀린다
            new Slot { bit = RepairHand, part = "손 · 인식판", ability = "정비 신호", how = How, area = new Rect(70, 290, 60, 50) },
        };

        const ushort RepairHand = ChapterDirector.RepairSignal;

        static ChapterDirector D => ChapterDirector.Instance;
        /// <summary>방금 풀린 능력과 그 키. 숨죽이기는 누르는 키가 없다.</summary>
        static string UnlockHint(Slot s)
        {
            switch ((Ability)s.bit)
            {
                case Ability.Run: return "[Shift] 질주 해제 · 카메라 조심";
                case Ability.Jump: return "[Space] 높이 뛰기 해제 · 카메라 조심";
                case Ability.Dash: return "[Ctrl] 대시 해제 · 카메라 조심";
                case Ability.SuperJump: return "[Shift] + [Space] 슈퍼점프 해제 · 카메라 조심";
                case Ability.Jam: return "[G] 통신 방해 해제 · 카메라 조심";
                case Ability.Disguise: return "[X] 스캔 위장 해제";
                case (Ability)RepairHand: return "정비 신호 해제 · 수용 칸 제어판에서 [F]";
                default: return "숨죽이기 해제";
            }
        }

        public static bool Heard(Slot s) => s.bit != RepairHand && D != null && (D.HeardCodes & s.bit) != 0;
        public static bool Open(Slot s) => D != null && D.BodyUnlocked(s.bit);

        /// <summary>들었는데 아직 안 푼 부위가 있다 (HUD 알림용).</summary>
        public static bool AnyWaiting
        {
            get { foreach (var s in Slots) if (Heard(s) && !Open(s)) return true; return false; }
        }

        // ---------------- 상태 (이 컴퓨터) ----------------
        static int s_Sel;
        static bool s_Input;
        static string s_Typed = "";
        static int s_Mode = -1; // -1 = 방식 고르는 중
        static bool s_Focus;
        static readonly List<int> s_Notes = new List<int>();
        static readonly List<float> s_Taps = new List<float>();
        static string s_Msg; static float s_MsgUntil;

        /// <summary>암호 입력 중 (수첩이 A/D, W/S, J를 먹지 않게).</summary>
        public static bool Typing => s_Input;

        public static void OnUnlocked(ushort bits)
        {
            if (bits == 0) return;
            s_Input = false;
        }

        /// <summary>수첩 Update에서 (몸 쪽일 때).</summary>
        public static void Tick()
        {
            if (s_Input)
            {
                if (GameInput.EscapePressed) { if (s_Mode >= 0) s_Mode = -1; else s_Input = false; return; }
                var s = Slots[s_Sel];
                if (s_Mode == (int)Kind.Rhythm && s_Taps.Count > 0 && Time.unscaledTime - s_Taps[s_Taps.Count - 1] > 1.6f)
                {
                    bool ok = s.kind == Kind.Rhythm && RhythmOk(s_Taps);
                    s_Taps.Clear();
                    Submit(ok);
                }
                return;
            }
            if (GameInput.ReplayPressed) { var rs = Slots[s_Sel]; if (Heard(rs)) Replay(rs); else Say(rs.bit == RepairHand ? RepairHelp : "아직 이 부위의 암호를 듣지 못했어요."); }
            if (GameInput.MenuUpPressed) s_Sel = (s_Sel - 1 + Slots.Length) % Slots.Length;
            if (GameInput.MenuDownPressed) s_Sel = (s_Sel + 1) % Slots.Length;
            if (GameInput.InteractPressed || GameInput.SkipPressed)
            {
                var s = Slots[s_Sel];
                if (Open(s)) Say("이미 풀린 부위예요.");
                else if (!Heard(s)) Say(s.bit == RepairHand ? RepairHelp : "아직 이 부위의 암호를 듣지 못했어요.");
                else { s_Input = true; s_Mode = -1; ResetEntry(); }
            }
        }

        // ---- 녹음 다시 듣기 (기록을 놓쳤거나 기지에 갈 수 없을 때도) ----
        static string[] s_ReplayLines; static float s_ReplayStart, s_ReplaySeconds = 30f; static int s_ReplayBit;

        static void Replay(Slot s)
        {
            string[] lines = null; string file = null;
            if (s.bit == ChapterDirector.QuietLand)
            {
                foreach (var c in Object.FindObjectsByType<ClueTrigger>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if ((c.upgrade & ClueUpgrade.SuperJumpQuiet) != 0) { lines = c.lines; file = c.id; break; }
            }
            else
            {
                foreach (var v in Object.FindObjectsByType<VoiceLog>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if ((ushort)v.unlocks == s.bit) { lines = v.lines; file = v.voiceFile; break; }
                if (lines == null)
                    foreach (var c in Object.FindObjectsByType<ClueTrigger>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                        if (c.lines != null && c.unlocks == (Ability)s.bit) { lines = c.lines; file = c.id; break; }
            }
            s_ReplayLines = lines; s_ReplayStart = Time.unscaledTime; s_ReplaySeconds = Mathf.Max(30f, VoiceFiles.Seconds(file) + 2f); s_ReplayBit = s.bit;
            var clip = VoiceFiles.Find(file);
            if (clip != null) Runner.Play(clip);
            else if (s.kind == Kind.Melody) Runner.Play(StoryLines.HumHalf);
            else if (s.kind == Kind.Rhythm) Runner.Play(ToneUtil.KnockCode());
            if (lines == null) Say("녹음 기록을 찾지 못했어요.");
        }

        static void ResetEntry() { s_Typed = ""; s_Notes.Clear(); s_Taps.Clear(); s_Focus = false; }

        static string Norm(string t)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char ch in t ?? "") if (!char.IsWhiteSpace(ch) && !char.IsPunctuation(ch) && ch != '…' && ch != '~') sb.Append(char.ToLowerInvariant(ch));
            return sb.ToString();
        }

        static bool TextOk(Slot s, string typed)
        {
            if (s.texts == null) return false;
            string n = Norm(typed);
            foreach (var t in s.texts) if (n == t) return true;
            return false;
        }

        static void Say(string m) { s_Msg = m; s_MsgUntil = Time.unscaledTime + 2.5f; }

        static void Submit(bool ok)
        {
            var s = Slots[s_Sel];
            if (!ok) { Say("맞지 않아요. 방식이나 암호를 다시 떠올려 보세요."); Runner.Play(Runner.Wrong); ResetEntry(); return; }
            s_Input = false;
            Say($"{s.part} 제한 해제 · {s.ability}");
            Runner.Play(Runner.Right);
            if (D != null) D.UnlockBodyRpc(s.bit);
        }

        /// <summary>톡톡, 톡, 톡톡: 두드림 5번, 간격이 짧게 · 길게 · 길게 · 짧게.</summary>
        static bool RhythmOk(List<float> t)
        {
            if (t.Count != 5) return false;
            float[] g = new float[4];
            float max = 0f;
            for (int i = 0; i < 4; i++) { g[i] = t[i + 1] - t[i]; max = Mathf.Max(max, g[i]); }
            if (max <= 0.05f) return false;
            bool[] longGap = { false, true, true, false };
            for (int i = 0; i < 4; i++) if ((g[i] / max >= 0.6f) != longGap[i]) return false;
            return true;
        }

        // ---------------- 그리기 (수첩 OnGUI 안, 1080p 좌표) ----------------

        public static void Draw(Rect r)
        {
            TerminalStyle.Text(new Rect(r.x + 28, r.y + 16, 900, 40), "단서 수첩  ::  몸 (제한 해제)", 28, TerminalStyle.Amber);
            TerminalStyle.Text(new Rect(r.x + 20, r.y + 62, r.width - 40, 34), "◀  몸  ▶", 22, TerminalStyle.Amber, TextAnchor.MiddleCenter);

            // 가운데 로봇 몸
            var fig = new Rect(r.x + 120, r.y + 120, 400, 560);
            DrawRobot(fig);
            for (int i = 0; i < Slots.Length; i++)
            {
                var s = Slots[i];
                var a = new Rect(fig.x + s.area.x, fig.y + s.area.y, s.area.width, s.area.height);
                Color c = Open(s) ? new Color(0.4f, 1f, 1f, 0.55f) : Heard(s) ? new Color(1f, 0.74f, 0.28f, 0.6f) : new Color(0.4f, 0.4f, 0.4f, 0.45f);
                Outline(a, c, i == s_Sel ? 4 : 2);
                if (!Open(s)) Lock(new Vector2(a.xMax - 6, a.y + 6), c);
            }

            // 오른쪽: 부위 목록
            float lx = r.x + 640, ly = r.y + 120;
            for (int i = 0; i < Slots.Length; i++)
            {
                var s = Slots[i];
                bool sel = i == s_Sel;
                string state = Open(s) ? "<color=#66ffff>풀림</color>" : Heard(s) ? "<color=#ffbd47>암호 입력 가능</color>" : "<color=#6a7a72>잠김</color>";
                string name = Open(s) || Heard(s) ? $"{s.part} · {s.ability}" : $"{s.part} · ???";
                TerminalStyle.Text(new Rect(lx, ly, 820, 40), (sel ? "▶ " : "   ") + name + "   " + state, 23, sel ? TerminalStyle.Amber : TerminalStyle.Green);
                ly += 44;
            }

            var cur = Slots[s_Sel];
            var box = new Rect(lx, r.y + 480, 820, 240);
            ConnectionMenu.PanelBox(box);
            if (s_Input) DrawInput(cur, box);
            else
            {
                string t = Open(cur) ? $"{cur.ability} 사용 중. {AbilityHelp(cur)}"
                    : Heard(cur) ? $"F 또는 Enter: 암호 넣기 · R: 녹음 다시 듣기\n{cur.how}"
                    : cur.bit == RepairHand ? RepairHelp
                    : "이 부위의 암호는 아직 아무도 듣지 못했어요. 녹음을 찾아 보세요.";
                if (s_ReplayLines != null && s_ReplayBit == cur.bit && Time.unscaledTime - s_ReplayStart < s_ReplaySeconds)
                    t = "<color=#ffbd47>[녹음 다시 듣기]</color>\n" + Lang.T(string.Join("\n", s_ReplayLines));
                TerminalStyle.Text(new Rect(box.x + 24, box.y + 20, box.width - 48, box.height - 40), t, 22, TerminalStyle.Green, TextAnchor.UpperLeft);
            }
            if (Time.unscaledTime < s_MsgUntil && s_Msg != null)
                TerminalStyle.Text(new Rect(lx, box.yMax + 8, 820, 34), s_Msg, 21, TerminalStyle.Amber);

            string foot = s_Input ? (s_Mode >= 0 ? "Esc: 방식 다시 고르기" : "Esc: 그만두기") : "A/D 쪽 넘기기  ·  W/S 부위 고르기  ·  F 암호 넣기  ·  R 녹음 다시 듣기  ·  J 닫기";
            TerminalStyle.Text(new Rect(r.x + 28, r.yMax - 50, r.width - 56, 36), foot + "  ·  몸은 각자 풀어요. 동료에게 암호를 알려 주세요", 19, TerminalStyle.Dim);
        }

        const string RepairHelp = "암호를 치지 않는 부위예요. 한서진의 녹음을 직접 들으면 바로 풀려요.";

        static string AbilityHelp(Slot s)
        {
            if (s.bit == RepairHand) return "수용 칸 제어판에 F로 손을 대면 동료가 바로 풀려나요.";
            if (s.bit == ChapterDirector.QuietLand) return "숨은 곳에서 두 배 오래 버텨요. 착지 소리와 배터리도 줄어요.";
            return AbilityNames.Korean((Ability)s.bit);
        }

        static bool EnterKey(Event e) => e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter);
        static int NumKey(Event e, int max)
        {
            if (e.type != EventType.KeyDown) return -1;
            int n = e.keyCode >= KeyCode.Alpha1 && e.keyCode <= KeyCode.Alpha9 ? e.keyCode - KeyCode.Alpha1
                  : e.keyCode >= KeyCode.Keypad1 && e.keyCode <= KeyCode.Keypad9 ? e.keyCode - KeyCode.Keypad1 : -1;
            return n < max ? n : -1;
        }

        static void DrawInput(Slot s, Rect box)
        {
            var e = Event.current;
            Rect Line(float y, float h) => new Rect(box.x + 24, box.y + y, box.width - 48, h);
            if (s_Mode < 0)
            {
                TerminalStyle.Text(Line(14, 34), $"{s.part} · 어떤 방식으로 넣을까요?", 22, TerminalStyle.Amber);
                int n = NumKey(e, 4);
                if (n >= 0) { e.Use(); s_Mode = n; ResetEntry(); }
                TerminalStyle.Text(Line(70, 60), "[1] 숫자     [2] 글자     [3] 음     [4] 박자", 28, TerminalStyle.Green, TextAnchor.MiddleCenter);
                TerminalStyle.Text(Line(160, 30), "녹음에서 들은 암호가 어떤 것이었는지 떠올려서 고르세요", 19, TerminalStyle.Dim, TextAnchor.MiddleCenter);
                return;
            }
            TerminalStyle.Text(Line(14, 34), $"{s.part} · {KindNames[s_Mode]}로 넣기", 22, TerminalStyle.Amber);
            switch ((Kind)s_Mode)
            {
                case Kind.Digits:
                    if (e.type == EventType.KeyDown)
                    {
                        char ch = e.character;
                        if (ch >= '0' && ch <= '9' && s_Typed.Length < 8) { s_Typed += ch; e.Use(); }
                        else if (e.keyCode == KeyCode.Backspace && s_Typed.Length > 0) { s_Typed = s_Typed.Substring(0, s_Typed.Length - 1); e.Use(); }
                        else if (EnterKey(e)) { e.Use(); Submit(s.kind == Kind.Digits && s_Typed == s.digits); }
                    }
                    TerminalStyle.Text(Line(62, 70), s_Typed.Length > 0 ? s_Typed : "_", 48, TerminalStyle.Green, TextAnchor.MiddleCenter);
                    TerminalStyle.Text(Line(160, 30), "숫자 키로 입력 · Backspace 지우기 · Enter 확인", 19, TerminalStyle.Dim, TextAnchor.MiddleCenter);
                    break;

                case Kind.Words:
                    if (EnterKey(e)) { e.Use(); Submit(TextOk(s, s_Typed)); break; }
                    var field = new GUIStyle(GUI.skin.textField) { fontSize = 30, alignment = TextAnchor.MiddleCenter };
                    GUI.SetNextControlName("body_code");
                    s_Typed = GUI.TextField(new Rect(box.x + 80, box.y + 66, box.width - 160, 56), s_Typed ?? "", 64, field);
                    if (!s_Focus) { GUI.FocusControl("body_code"); s_Focus = true; }
                    TerminalStyle.Text(Line(160, 30), "들은 말을 그대로 쳐요 · 띄어쓰기와 쉼표는 상관없어요 · Enter 확인", 19, TerminalStyle.Dim, TextAnchor.MiddleCenter);
                    break;

                case Kind.Melody:
                    int k = NumKey(e, 7);
                    if (k >= 0 && s_Notes.Count < 10) { e.Use(); s_Notes.Add(k); Runner.Play(Runner.Note(k)); }
                    else if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Backspace && s_Notes.Count > 0) { e.Use(); s_Notes.RemoveAt(s_Notes.Count - 1); }
                    else if (e.type == EventType.KeyDown && e.keyCode == KeyCode.P) { e.Use(); Runner.PlaySequence(s_Notes); }
                    else if (EnterKey(e))
                    {
                        e.Use();
                        bool ok = s.kind == Kind.Melody && s.notes != null && s_Notes.Count == s.notes.Length;
                        for (int i = 0; ok && i < s.notes.Length; i++) ok = s_Notes[i] == s.notes[i];
                        Submit(ok);
                        break;
                    }
                    // 건반
                    float kw = 74, kx = box.x + (box.width - kw * 7) / 2;
                    for (int i = 0; i < 7; i++)
                    {
                        var key = new Rect(kx + i * kw + 3, box.y + 58, kw - 6, 64);
                        Fill(key, new Color(0.9f, 0.9f, 0.85f, 0.9f));
                        TerminalStyle.Text(key, $"<color=#222222>{i + 1}\n{NoteNames[i]}</color>", 18, Color.black, TextAnchor.MiddleCenter);
                    }
                    var seq = new System.Text.StringBuilder();
                    foreach (int n2 in s_Notes) seq.Append(NoteNames[n2]).Append(' ');
                    TerminalStyle.Text(Line(128, 32), seq.Length > 0 ? seq.ToString() : "...", 24, TerminalStyle.Green, TextAnchor.MiddleCenter);
                    TerminalStyle.Text(Line(168, 30), "숫자 키 1~7로 음 고르기 · P 들어 보기 · Backspace 지우기 · Enter 확인", 18, TerminalStyle.Dim, TextAnchor.MiddleCenter);
                    break;

                case Kind.Rhythm:
                    if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Space || e.keyCode == KeyCode.K))
                    {
                        e.Use();
                        if (s_Taps.Count < 10) { s_Taps.Add(Time.unscaledTime); Runner.Play(Runner.Tap); }
                    }
                    // 두드린 점을 시간 간격대로
                    if (s_Taps.Count > 0)
                    {
                        float span = Mathf.Max(0.5f, s_Taps[s_Taps.Count - 1] - s_Taps[0]);
                        float w = box.width - 160;
                        for (int i = 0; i < s_Taps.Count; i++)
                        {
                            float x = box.x + 80 + (s_Taps[i] - s_Taps[0]) / span * w;
                            Fill(new Rect(x - 9, box.y + 82, 18, 18), TerminalStyle.Green);
                        }
                    }
                    else TerminalStyle.Text(Line(70, 40), "(Space로 두드리기)", 26, TerminalStyle.Dim, TextAnchor.MiddleCenter);
                    TerminalStyle.Text(Line(160, 30), "들은 박자대로 Space를 두드려요 · 빠르기는 상관없어요 · 멈추면 바로 확인해요", 18, TerminalStyle.Dim, TextAnchor.MiddleCenter);
                    break;
            }
        }

        // ---- 로봇 그림 (상자 모양, 400 x 560) ----
        static void DrawRobot(Rect f)
        {
            Color body = new Color(0.85f, 0.83f, 0.76f, 0.9f), dark = new Color(0.25f, 0.27f, 0.3f, 0.95f), visor = new Color(0.3f, 0.9f, 1f, 0.9f);
            Fill(new Rect(f.x + 197, f.y + 22, 6, 46), dark);                 // 안테나
            Fill(new Rect(f.x + 140, f.y + 66, 120, 100), body);              // 머리
            Fill(new Rect(f.x + 155, f.y + 96, 90, 28), visor);              // 눈
            Fill(new Rect(f.x + 180, f.y + 166, 40, 14), dark);              // 목
            Fill(new Rect(f.x + 120, f.y + 180, 160, 150), body);             // 몸통
            Fill(new Rect(f.x + 165, f.y + 200, 70, 55), dark);               // 가슴 표시판
            Fill(new Rect(f.x + 280, f.y + 190, 40, 100), dark);              // 등 분사구 (옆으로 보이게)
            Fill(new Rect(f.x + 70, f.y + 186, 48, 130), body);               // 왼팔
            Fill(new Rect(f.x + 282, f.y + 296, 36, 0), body);
            Fill(new Rect(f.x + 150, f.y + 330, 42, 170), body);              // 다리
            Fill(new Rect(f.x + 208, f.y + 330, 42, 170), body);
            Fill(new Rect(f.x + 136, f.y + 500, 62, 26), dark);               // 발
            Fill(new Rect(f.x + 202, f.y + 500, 62, 26), dark);
        }

        static void Fill(Rect r, Color c)
        {
            var old = GUI.color; GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        static void Outline(Rect r, Color c, int w)
        {
            Fill(new Rect(r.x, r.y, r.width, w), c); Fill(new Rect(r.x, r.yMax - w, r.width, w), c);
            Fill(new Rect(r.x, r.y, w, r.height), c); Fill(new Rect(r.xMax - w, r.y, w, r.height), c);
        }

        static void Lock(Vector2 p, Color c)
        {
            var solid = new Color(c.r, c.g, c.b, 1f);
            Outline(new Rect(p.x - 7, p.y - 14, 14, 12), solid, 3); // 고리
            Fill(new Rect(p.x - 10, p.y - 4, 20, 16), solid);        // 몸통
        }

        // ---------------- 소리 + 알림 ----------------
        public class Runner : MonoBehaviour
        {
            static Runner s_I;
            AudioSource m_Src;
            public static AudioClip Right, Wrong, Tap;
            ushort m_LastHeard;
            float m_HintUntil;
            string m_Hint;
            ushort m_LastBody; bool m_BodyKnown;

            [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
            static void Boot()
            {
                if (s_I != null) return;
                var go = new GameObject("BodyUnlock");
                DontDestroyOnLoad(go);
                s_I = go.AddComponent<Runner>();
            }

            void Awake()
            {
                m_Src = gameObject.AddComponent<AudioSource>();
                m_Src.playOnAwake = false; m_Src.spatialBlend = 0f;
                Right = ToneUtil.Sweep(520f, 1040f, 0.35f);
                Wrong = ToneUtil.Beeps(180f, 2, 0.12f, 0.08f);
                Tap = ToneUtil.Knocks(1);
            }

            static AudioClip[] s_Notes;
            public static AudioClip Note(int i)
            {
                if (s_Notes == null)
                {
                    s_Notes = new AudioClip[7];
                    for (int n = 0; n < 7; n++) s_Notes[n] = ToneUtil.Tune(new[] { NoteHz[n] }, new[] { 0.45f }, "Note" + n);
                }
                return s_Notes[Mathf.Clamp(i, 0, 6)];
            }

            public static void PlaySequence(List<int> notes)
            {
                if (s_I == null || notes == null || notes.Count == 0) return;
                var hz = new float[notes.Count]; var len = new float[notes.Count];
                for (int i = 0; i < notes.Count; i++) { hz[i] = NoteHz[Mathf.Clamp(notes[i], 0, 6)]; len[i] = 0.5f; }
                Play(ToneUtil.Tune(hz, len, "MySeq"));
            }

            public static void Play(AudioClip c)
            {
                if (s_I == null || c == null) return;
                s_I.m_Src.Stop();
                s_I.m_Src.PlayOneShot(c, AudioMix.S(0.8f));
            }

            void Update()
            {
                var d = ChapterDirector.Instance;
                if (d == null || !d.IsSpawned) return;
                ushort heard = d.HeardCodes;
                ushort added = (ushort)(heard & ~m_LastHeard);
                if (m_LastHeard != 0 || added != 0)
                {
                    // 새로 들은 암호 (이어하기로 한꺼번에 돌아온 것은 알리지 않는다)
                    if (added != 0 && (added & (added - 1)) == 0 && m_LastHeard != 0 || (m_LastHeard == 0 && added != 0 && (added & (added - 1)) == 0))
                        foreach (var s in Slots)
                            if ((added & s.bit) != 0 && !Open(s)) { m_Hint = $"새 암호를 들었어요 · [J] 몸 → {s.part}"; m_HintUntil = Time.time + 8f; }
                }
                m_LastHeard = heard;
                // 내 몸에서 새로 풀린 부위
                var me = RobotPlayer.Local;
                ushort body = me != null ? me.Body : (ushort)0;
                ushort got = (ushort)(body & ~m_LastBody);
                if (m_BodyKnown && got != 0 && (got & (got - 1)) == 0)
                    foreach (var s in Slots)
                        if ((got & s.bit) != 0) { m_Hint = UnlockHint(s); m_HintUntil = Time.time + 6f; }
                if (me != null) { m_LastBody = body; m_BodyKnown = true; }
                if (got != 0) OnUnlocked(got);
            }

            void OnGUI()
            {
                if (Time.time >= m_HintUntil || ClueJournal.IsOpen || m_Hint == null) return;
                var st = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(20 * Screen.height / 1080f), richText = true };
                st.normal.textColor = new Color(1f, 0.8f, 0.35f);
                KeyCap.Label(new Rect(0, Screen.height * 0.22f, Screen.width, 40), m_Hint, st);
            }
        }
    }
}
