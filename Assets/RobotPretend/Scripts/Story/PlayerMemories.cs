using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 네 사람의 기억 (design/dialogue/player-memories-2026-12-23.md).
    /// - 자리(Slot) 0~3 = U-07 · U-11 · U-15 · U-19.
    /// - 이름: 챕터 2 사원증에서 이름이 궁금해지고(기억이 끊긴다), 챕터 3 캣워크에서 누가 부르는 소리, 챕터 4 압수품 선반의
    ///   내 번호 상자를 열면 이름을 직접 쓴다. 못 열고 지나가면 챕터 5를 시작할 때. 그 뒤 동료 화면에는 그 이름이 보인다.
    ///   오르도와 공장 로봇은 챕터 10까지 번호로 부른다. 비우면 기본 이름, AI와 빈 자리도 기본 이름.
    /// - 내 자리의 기억은 정해진 장소에서 내 화면에만 자막으로. 사람이 맡지 않은 자리(빈 자리, AI 자리)의 기억은
    ///   같은 장소의 녹음기로 누구나 듣는다.
    /// - 단서 칸(64개)과 따로, 이 컴퓨터에 저장한다 (PlayerPrefs). 재세뇌로 번호판이 바뀌어도 자리는 그대로라 기억도 따라간다.
    /// - 1막 끝(챕터 4)부터 챕터 8 기지 습격 전까지, 비밀기지 무전기에서 내 기억을 모두에게 틀 수 있다.
    /// - 챕터 7: 반전 뒤 기지에 모이면 네 사람의 기억을 차례로 모두의 화면에 틀고(모두 동의하면 건너뛰기), "그날 밤" 장면을 본다.
    /// </summary>
    public static class PlayerMemories
    {
        public static readonly string[] Units = { "U-07", "U-11", "U-15", "U-19" };
        public static readonly string[] Names = { "정유진", "김도하", "강태오", "문하람" };
        public const int Haram = 3, Doha = 1, Yujin = 0;
        public const int MaxNameChars = 8;       // 한글 이름
        public const int MaxLatinNameChars = 12; // 영문 이름은 글자가 좁아서 더 길게
        static int NameLimit(string s) => LangTable.HasHangul(s) ? MaxNameChars : MaxLatinNameChars;

        // ---------------- 이름 ----------------

        /// <summary>그 자리에 이름을 정했나 (비워서 기본 이름이 된 것도 정한 것으로 친다).</summary>
        public static bool HasName(int slot) => !string.IsNullOrEmpty(RawName(slot));

        static string RawName(int slot)
        {
            var c = ClueDirector.Instance;
            if (c == null || slot < 0 || slot > 3) return null;
            var parts = c.SlotNamesRaw.Split('\u001f');
            return slot < parts.Length ? parts[slot] : null;
        }

        /// <summary>그 자리의 이름. 정하지 않았으면 기본 이름.</summary>
        public static string NameOf(int slot)
        {
            var n = RawName(slot);
            if (!string.IsNullOrEmpty(n)) return n;
            return slot >= 0 && slot < Names.Length ? Names[slot] : "";
        }

        /// <summary>동료끼리 보이는 이름: 정했으면 이름, 사람이 없는 자리는 챕터 2부터 기본 이름, 아니면 null (번호로).</summary>
        public static string TeamName(int slot)
        {
            if (HasName(slot)) return RawName(slot);
            if (!HumanInSlot(slot) && ChapterDirector.Current >= 5 && slot >= 0 && slot < Names.Length) return Names[slot];
            return null;
        }

        /// <summary>글 속 {이름}을 그 자리 이름으로.</summary>
        public static string Fill(string text, int slot) => text == null ? null : text.Replace("{이름}", NameOf(slot));

        /// <summary>입력한 이름 다듬기: 서식 태그와 구분 글자 없애고, 한글 8자 · 영문 12자까지.</summary>
        public static string Clean(string raw)
        {
            if (raw == null) return "";
            var sb = new System.Text.StringBuilder();
            int limit = NameLimit(raw);
            foreach (char ch in raw.Trim())
            {
                if (ch == '<' || ch == '>' || ch == '{' || ch == '}' || ch == '\u001f' || char.IsControl(ch)) continue;
                sb.Append(ch);
                if (sb.Length >= limit) break;
            }
            var s = sb.ToString().Trim();
            while (System.Text.Encoding.UTF8.GetByteCount(s) > 28 && s.Length > 0) s = s.Substring(0, s.Length - 1);
            return s;
        }

        /// <summary>서버: 그 자리 이름을 바꾼 묶음 글자.</summary>
        public static string ServerWithName(string raw, int slot, string name)
        {
            var parts = (raw ?? "").Split('\u001f');
            var list = new string[4];
            for (int i = 0; i < 4; i++) list[i] = i < parts.Length ? parts[i] : "";
            if (slot >= 0 && slot < 4) list[slot] = string.IsNullOrEmpty(name) ? Names[slot] : name;
            return string.Join("\u001f", list);
        }

        struct Memory
        {
            public int slot, chapter;
            public string anchor;      // 단서 id, "log6"(챕터 6 음성 기록), "room:방이름"(그 방에 들어서면)
            public string[] lines;
            public bool afterTwist;
            public bool quiet;         // 그림 없이 자막만, 챕터 7 기억 재생에서도 뺀다
        }

        static readonly Memory[] All =
        {
            M(0, 2, "ch2_a_label", "웃지 말랬는데, 결국 웃었네. 옆에서 선배가 자꾸 웃기니까."),
            M(0, 4, "ch4_f_confiscated", "이거, 이수연 선배 건데. 맨날 아침에 커피 두 잔씩 뽑아 왔었는데. 하나는 나 준다고."),
            M(0, 5, "ch5_b_schedule", "그날은 커피가 한 잔도 없었어. 선배가 나한테 유닛 번호를 묻더라."),
            M(0, 6, "ch6_a_checkpoint", "네 명이면 된다고 했어. 방도 내가 골랐고. 안에서 잠그면 아무도 못 들어온다고, 내가 그랬는데."),

            M(1, 2, "ch2_a_label", "(사원증 옆에 방문증 반쪽이 있다.)", "금방 나올 줄 알았지. 차 시동도 안 끄고 왔는데."),
            M(1, 3, "ch3_d_sky", "목이 저렇게 꺾이는 애, 나 아는데. 별 보다가 맨날 넘어졌어."),
            M(1, 4, "ch4_a_yard", "담 밑에 개구멍이 있었어. 도윤이 데리고 거기로 나가려고 했는데."),
            M(1, 6, "ch6_f_visitors", "(명부에 새 줄이 보인다. \"용무: 조립팀 직원 김도윤(동생) 만나러 옴.\" 이름 칸은 번져 있다.)", "10분만 달라고 했어. 근데 도윤이는, 끝까지 나를 유닛이라고 부르더라."),

            M(2, 2, "ch2_a_label", "모자 벗고 찍으라는데, 끝까지 안 벗었지. 머리가 눌려서."),
            M(2, 4, "ch4_f_confiscated", "이 이름표들, 다 내 글씨잖아."),
            M(2, 5, "ch5_d_card", "마당 문 열쇠가 비네. 그거, 내가 빼돌렸어. 시킨 일을 안 한 건 그때가 처음이야."),
            M(2, 6, "log6", "박정호 선배 자리네. 선배 이름표도 내가 걷었는데. 웃으면서 주더라."),
            new Memory { slot = 2, chapter = 7, anchor = "room:crawl_hideout", afterTwist = true, lines = new[] { "모퉁이를 도니까 빨간 불빛이 있었어. 나, 그 방으로 돌아간 적 없어." } },

            M(3, 2, "ch2_a_label", "엄마가 한 장 더 뽑아 달랬는데. 냉장고에 붙인다고."),
            M(3, 3, "ch3_a_logbook", "1번 라인 작업대 밑에 그 글씨, 내 거야. 까먹을까 봐 적어 놨어. Q, E, Q."),
            M(3, 5, "ch5_c_ordolog", "야간 근무 때마다 무전이 왔어. 신입, 밥은 먹었어? 그 목소리만 들리면 마음이 놓였는데."),
            M(3, 6, "ch6_a_checkpoint", "밖에서 그 목소리가 불렀어. 두드린다고 했는데, 안 두드렸어. 그래도 내가 열었어. ...그 사람, 돌아온 적 없는데."),

            // 챕터 3, 캣워크에 처음 올라섰을 때 (네 사람 모두 저마다). 저장 비트가 밀리지 않게 맨 뒤에 둔다.
            Call(0), Call(1), Call(2), Call(3),
            // 챕터 6 음성 기록 #6 앞, 정유진만 (자막만). 저장 비트 때문에 맨 뒤.
            new Memory { slot = 0, chapter = 6, anchor = "log6", quiet = true, lines = new[] { "이 목소리, 아는데. 선배 옆자리에 앉던 사람이잖아." } },
        };

        static Memory Call(int slot) => new Memory { slot = slot, chapter = 3, anchor = "room:catwalk", lines = new[] { "(아래에서 누가 부르는 소리가 겹쳐 들린다.)", "누군가 · (지직) 씨, 퇴근 안 해요?", "내 목소리 · ...나를 불렀어. 분명히." } };

        static Memory M(int slot, int ch, string anchor, params string[] lines) => new Memory { slot = slot, chapter = ch, anchor = anchor, lines = lines };

        static readonly string[] Night =
        {
            "(불 꺼진 보급실. 네 사람이 저마다 다른 구석에 숨어 있다.)",
            "{0} · 여기면 돼. 안에서 잠그면 아무도 못 들어와.",
            "{1} · 미안해. 나 때문에 늦었어.",
            "{2} · 길 보고 올게. 나 나가면 바로 잠가. 돌아오면 두 번 두드릴게.",
            "(문이 잠긴다. 한참 뒤, 발소리가 문 앞에서 멈춘다.)",
            "{2}의 목소리 · 나야. 길 비었어. 문 좀 열어 줘.",
            "{3} · ...두드린다고 했는데. 급한가 봐. 내가 열게.",
            "(셋이 함께 문 앞에 선다. 잠금쇠가 풀린다. 문밖에 빨간 불빛이 줄지어 서 있다.)",
            "{2}의 목소리 · 협조해 주셔서 감사합니다.",
            "(기지 무전기 옆에 오르도의 기록이 한 줄 뜬다) \"보관 음성: U-15. 사용 1회. 효과 좋음.\"",
        };

        static string[] NightLines()
        {
            var o = new string[Night.Length];
            for (int i = 0; i < Night.Length; i++)
                o[i] = Night[i].Replace("{0}", NameOf(0)).Replace("{1}", NameOf(1)).Replace("{2}", NameOf(2)).Replace("{3}", NameOf(3));
            return o;
        }

        // ---------------- 목소리 (Resources/Voice/lines.txt) ----------------

        /// <summary>그 줄의 목소리를 찾는 글. "내 목소리 · ..."는 네 사람이 같은 말을 하니까 "U-07 · ..."처럼 번호를 붙인다. 괄호 설명은 null.</summary>
        static string VoiceKey(string line, int slot)
        {
            const string mine = "내 목소리 · ";
            if (string.IsNullOrEmpty(line) || line.StartsWith("(") || slot < 0 || slot >= Units.Length) return null;
            return line.StartsWith(mine) ? $"{Units[slot]} · {line.Substring(mine.Length)}" : line;
        }

        static string[] VoiceKeys(IList<string> lines, int slot)
        {
            var keys = new string[lines.Count];
            for (int i = 0; i < keys.Length; i++) keys[i] = VoiceKey(lines[i], slot);
            return keys;
        }

        /// <summary>무전기로 받은 기억: 글을 보고 누구 기억인지 알아낸다. 기억이 아니면 null (자막만).</summary>
        public static string[] SharedVoiceKeys(string[] lines)
        {
            if (lines == null) return null;
            foreach (var m in All)
                if (System.Array.IndexOf(lines, m.lines[m.lines.Length - 1]) >= 0 && !m.anchor.StartsWith("room:catwalk"))
                    return VoiceKeys(lines, m.slot);
            return null;
        }

        /// <summary>목소리 길이까지 넣은 자막 시간의 합 (ClueDirector.ReplayLocally와 같은 계산).</summary>
        static float TotalSeconds(string[] keys, float perLine)
        {
            float t = 0f;
            foreach (var k in keys) t += VoiceFiles.MemorySeconds(k, perLine);
            return t;
        }

        /// <summary>챕터 7 기억 재생: 네 사람의 기억을 U-07, 11, 15, 19 순서로 (한 사람 20초쯤, 목소리가 길면 더).</summary>
        const float ReelPerSlot = 20f;
        static string[] ReelLines(out float perLine, out string[] keys)
        {
            var list = new List<string> { "(케이블 네 개가 깨움 장치에 꽂힌다. 화면이 하나로 이어진다.)" };
            var voice = new List<string> { null };
            for (int slot = 0; slot < 4; slot++)
            {
                list.Add($"깨움 장치 · 기억 재생. {Units[slot]}, {NameOf(slot)}.");
                voice.Add(null);
                foreach (var m in All)
                    if (m.slot == slot && !m.afterTwist && !m.quiet && m.chapter >= 2 && m.chapter <= 6)
                        foreach (var l in m.lines) { list.Add($"{NameOf(slot)} · {l}"); voice.Add(VoiceKey(l, slot)); }
            }
            perLine = (ReelPerSlot * 4f + 4f) / list.Count;
            keys = voice.ToArray();
            return list.ToArray();
        }

        /// <summary>그날 밤 대화의 목소리: 이름은 플레이어가 정하니까 번호로 찾는다.</summary>
        static string[] NightKeys()
        {
            var keys = new string[Night.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                int dot = Night[i].IndexOf(" · ");
                if (Night[i][0] == '{' && dot > 0) keys[i] = Units[Night[i][1] - '0'] + Night[i].Substring(dot);
            }
            return keys;
        }
        const float NightLineSeconds = 4.2f;

        // ---------------- 누가 어느 자리를 맡았나 ----------------

        public static bool HumanInSlot(int slot)
        {
            foreach (var p in RobotPlayer.All) if (p != null && !p.IsBot && p.Slot == slot) return true;
            return false;
        }

        // ---------------- 저장 (이 컴퓨터) ----------------

        static int s_Seen = -1;
        static bool Seen(int i) { if (s_Seen < 0) s_Seen = PlayerPrefs.GetInt("memories_seen", 0); return (s_Seen & (1 << i)) != 0; }
        static void Unsee(int i) { Seen(i); s_Seen &= ~(1 << i); PlayerPrefs.SetInt("memories_seen", s_Seen); PlayerPrefs.Save(); }
        static void MarkSeen(int i) { Seen(i); s_Seen |= 1 << i; PlayerPrefs.SetInt("memories_seen", s_Seen); PlayerPrefs.Save(); }

        /// <summary>새 게임: 기억을 처음부터 다시 떠올리게.</summary>
        public static void ForgetSeen() { s_Seen = 0; PlayerPrefs.DeleteKey("memories_seen"); PlayerPrefs.Save(); }

        /// <summary>내 자리의 기억 중 본 것 (무전기로 나누기용).</summary>
        static List<string> MyLines(int slot)
        {
            var list = new List<string>();
            for (int i = 0; i < All.Length; i++)
                if (All[i].slot == slot && Seen(i)) foreach (var l in All[i].lines) list.Add(l);
            return list;
        }

        // ---------------- 서버: 그날 밤 장면 ----------------

        static int s_LastCh = -1;
        static bool s_NightDone, s_ReelOn;
        static float s_FirstInHideout = -1f, s_ReelEndAt;
        static readonly HashSet<ulong> s_SkipVotes = new HashSet<ulong>();

        /// <summary>서버: 기억 재생 건너뛰기에 한 표. 사람 모두가 동의하면 바로 그날 밤 장면으로.</summary>
        public static void ServerSkipVote(ulong playerId)
        {
            if (!s_ReelOn) return;
            s_SkipVotes.Add(playerId);
            int humans = 0, votes = 0;
            foreach (var p in RobotPlayer.All)
                if (p != null && !p.IsBot) { humans++; if (s_SkipVotes.Contains(p.PlayerId)) votes++; }
            if (humans > 0 && votes >= humans) s_ReelEndAt = 0f;
        }

        public static void ServerTick()
        {
            int ch = ChapterDirector.Current;
            if (ch != s_LastCh) { s_LastCh = ch; s_NightDone = false; s_ReelOn = false; s_FirstInHideout = -1f; s_SkipVotes.Clear(); }
            if (ch != 7 || s_NightDone || !Ch7Control.TwistDone || ClueDirector.Instance == null) return;
            if (s_ReelOn)
            {
                if (Time.time < s_ReelEndAt) return;
                s_ReelOn = false;
                s_NightDone = true;
                ClueDirector.Instance.ServerScene(1);
                return;
            }
            var h = RoomAnchor.Get("hideout");
            if (h == null) return;
            int humans = 0, inside = 0;
            foreach (var p in RobotPlayer.All)
            {
                if (p == null || p.IsBot || p.Suspicion == null || p.Suspicion.IsCaptured || p.Suspicion.IsDetained) continue;
                humans++;
                if (h.Contains(p.transform.position)) inside++;
            }
            if (inside == 0) return;
            if (s_FirstInHideout < 0f) s_FirstInHideout = Time.time;
            if (inside >= humans || Time.time - s_FirstInHideout > 20f)
            {
                // 먼저 네 사람의 기억을 차례로, 끝나면 그날 밤 장면
                ReelLines(out float per, out var reelKeys);
                s_ReelOn = true;
                s_SkipVotes.Clear();
                s_ReelEndAt = Time.time + TotalSeconds(reelKeys, per) + 0.5f;
                ClueDirector.Instance.ServerScene(2);
            }
        }

        /// <summary>모든 컴퓨터: 서버가 고른 장면을 튼다.</summary>
        public static void PlayScene(int id)
        {
            if (ClueDirector.Instance == null) return;
            if (id == 2)
            {
                Runner.Instance.Flash();
                var reel = ReelLines(out float per, out var keys);
                Runner.Instance.BeginReel(TotalSeconds(keys, per));
                float at = VoiceFiles.MemorySeconds(keys[0], per);
                // 자막과 같은 순서로 그 사람의 그 챕터 기억 그림
                var shots = new List<MemoryVisual.Shot>();
                int li = 1;
                for (int slot = 0; slot < 4; slot++)
                {
                    at += VoiceFiles.MemorySeconds(keys[li++], per); // "기억 재생. U-xx" 줄
                    foreach (var m in All)
                        if (m.slot == slot && !m.afterTwist && !m.quiet && m.chapter >= 2 && m.chapter <= 6)
                        {
                            var secs = new float[m.lines.Length];
                            float dur = 0f;
                            for (int n = 0; n < secs.Length; n++) dur += secs[n] = VoiceFiles.MemorySeconds(keys[li++], per);
                            if (HasPicture(m)) AddShots(shots, m, at, secs);
                            else if (shots.Count > 0)
                            {
                                // 그림이 없는 기억(챕터 3 캣워크)은 앞 그림을 이어서 보여 준다
                                var last = shots[shots.Count - 1];
                                last.dur = at + dur - last.start;
                                shots[shots.Count - 1] = last;
                            }
                            at += dur;
                        }
                }
                MemoryVisual.Schedule(shots, true);
                ClueDirector.Instance.ReplayLocally("기억 재생", reel, per, false, null, keys);
                return;
            }
            if (id != 1) return;
            s_LastCh = ChapterDirector.Current; s_NightDone = true; // 나중에 내가 방장을 이어받아도 다시 틀지 않게
            Runner.Instance.EndReel();
            Runner.Instance.Flash();
            // 그날 밤 영상 세 개를 자막 길이에 나눠서 (영상이 없으면 첫 장면 사진, 그것도 없으면 자막만)
            var nightKeys = NightKeys();
            float total = TotalSeconds(nightKeys, NightLineSeconds), third = total / 3f;
            MemoryVisual.Schedule(new List<MemoryVisual.Shot>
            {
                new MemoryVisual.Shot(new[] { "night_1", "night_1_start" }, 0f, third),
                new MemoryVisual.Shot(new[] { "night_2", "night_2_start" }, third, third),
                new MemoryVisual.Shot(new[] { "night_3", "night_3_start" }, third * 2f, third + 1f), // 마지막 대사가 끝난 뒤에 사라진다
            }, true);
            ClueDirector.Instance.ReplayLocally("그날 밤", NightLines(), NightLineSeconds, false, null, nightKeys);
        }

        // ---------------- 기억 그림 ----------------

        /// <summary>그림이 있는 기억인가. 챕터 3 캣워크는 같은 챕터의 다른 기억 그림을 쓰지 않게 뺀다.</summary>
        static bool HasPicture(Memory m) => !m.quiet && !m.anchor.StartsWith("room:");

        /// <summary>기억 하나의 그림들. 두 번째 그림이 있으면 마지막 줄에서(한 줄이면 가운데서) 넘어간다.</summary>
        static void AddShots(List<MemoryVisual.Shot> shots, Memory m, float at, float[] secs, bool join = false)
        {
            float total = 0f;
            foreach (var s in secs) total += s;
            var first = MemoryVisual.MemoryKeys(m.slot, m.chapter);
            var second = MemoryVisual.SecondKeys(m.slot, m.chapter);
            if (second == null) { shots.Add(new MemoryVisual.Shot(first, at, total, join)); return; }
            float cut = secs.Length > 1 ? total - secs[secs.Length - 1] : total * 0.5f;
            shots.Add(new MemoryVisual.Shot(first, at, cut, join));
            shots.Add(new MemoryVisual.Shot(second, at + cut, total - cut, true));
        }

        static float[] LineSeconds(string[] keys, int from, float perLine)
        {
            var secs = new float[keys.Length - from];
            for (int i = 0; i < secs.Length; i++) secs[i] = VoiceFiles.MemorySeconds(keys[from + i], perLine);
            return secs;
        }

        // ---------------- 이 컴퓨터: 기억 떠올리기, 녹음기, 무전기 ----------------

        public class Runner : MonoBehaviour
        {
            static Runner s_Instance;
            public static Runner Instance
            {
                get
                {
                    if (s_Instance == null)
                    {
                        var go = new GameObject("PlayerMemories");
                        DontDestroyOnLoad(go);
                        s_Instance = go.AddComponent<Runner>();
                    }
                    return s_Instance;
                }
            }

            [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
            static void Boot() { var _ = Instance; }

            float m_NextScan, m_BusyUntil, m_FlashAt = -10f;
            readonly Dictionary<int, GameObject> m_Recorders = new Dictionary<int, GameObject>();
            int m_RecorderChapter = -1;

            public void Flash() => m_FlashAt = Time.time;

            // ---- 챕터 7 기억 재생 (건너뛰기 동의) ----
            float m_ReelUntil;
            bool m_Voted;
            public void BeginReel(float seconds) { m_ReelUntil = Time.time + seconds; m_Voted = false; }
            public void EndReel() { m_ReelUntil = 0f; }
            bool ReelOn => Time.time < m_ReelUntil;

            // ---- 챕터 2 사원증: 이름 쓰기 ----
            public static bool NamingOpen { get; private set; }
            string m_Typed = "";
            bool m_FocusSet, m_NameAsked;
            int m_NameMemory = -1;

            /// <summary>챕터 2 사원증: 이름이 궁금해지고 기억이 끊긴다 (입력 없음).</summary>
            static string[] CardIntro(int slot) => new[]
            {
                slot == Doha ? "(화면이 흐려진다. 방문증 발급 창구. 플래시가 한 번 터진다.)" : "(화면이 흐려진다. 사원증 발급 창구. 플래시가 한 번 터진다.)",
                "창구 직원 · 다 됐습니다. (지직) 씨. 환영합니다.",
                "내 목소리 · ...방금 뭐라고 불렀지? 내 이름이... 뭐였지?",
                "(기억이 끊긴다.)",
            };

            /// <summary>챕터 4 압수품 선반의 내 상자: 이번에는 끊기지 않고 이름을 쓴다.</summary>
            static string[] BoxIntro(int slot) => new[]
            {
                "(상자에 내 번호가 적혀 있다. 안쪽에 떼어 낸 이름표가 하나 있다.)",
                slot == Doha ? "(방문증 발급 창구. 이번에는 기억이 끊기지 않는다.)" : "(사원증 발급 창구. 이번에는 기억이 끊기지 않는다.)",
                "내 목소리 · 내 이름은...",
            };
            const float CardLine = 3.6f;

            /// <summary>사원증 기억을 틀고, 끝나면 이름 칸을 연다. memoryIndex = 이어서 틀 내 챕터 2 기억 (없으면 -1).</summary>
            void BeginNaming(RobotPlayer me, int memoryIndex, bool fromBox = true)
            {
                m_NameAsked = true;
                m_NameMemory = memoryIndex;
                Flash();
                var intro = fromBox ? BoxIntro(me.Slot) : new[] { "(사원증 발급 창구. 기억이 다시 떠오른다.)", "내 목소리 · 내 이름은..." };
                var introKeys = VoiceKeys(intro, me.Slot);
                m_BusyUntil = Time.time + 9999f;
                if (ClueDirector.Instance != null) ClueDirector.Instance.ReplayLocally("기억", intro, CardLine, false, null, introKeys);
                StoryLines.Runner.Instance.After(TotalSeconds(introKeys, CardLine) + 0.3f, () =>
                {
                    NamingOpen = true;
                    m_Typed = PlayerPrefs.GetString("my_name", "");
                    m_FocusSet = false;
                });
            }

            static bool LinesPlaying => ClueDirector.Instance != null && ClueDirector.Instance.LinesPlaying;

            // ---- 챕터 4 압수품 선반: 번호 상자 네 개 ----
            readonly GameObject[] m_Boxes = new GameObject[4];
            int m_BoxChapter = -1;
            bool m_NearBox;

            static Vector3? ShelfPos()
            {
                foreach (var c in ClueTrigger.All) if (c != null && c.id == "ch4_f_confiscated") return c.Position;
                return null;
            }

            /// <summary>상자 자리: 선반 단서에서 서쪽으로 2~3.5 m (단서 조사 F와 겹치지 않게).</summary>
            static Vector3 BoxPos(Vector3 shelf, int slot) => shelf + new Vector3(-2.0f - slot * 0.5f, 0f, 0f);

            void UpdateNameBox(RobotPlayer me, int ch)
            {
                m_NearBox = false;
                if (ch != m_BoxChapter)
                {
                    for (int i = 0; i < 4; i++) if (m_Boxes[i] != null) { Destroy(m_Boxes[i]); m_Boxes[i] = null; }
                    m_BoxChapter = ch;
                }
                if (ch != 4) return;
                var shelf = ShelfPos();
                if (!shelf.HasValue) return;
                for (int i = 0; i < 4; i++)
                    if (m_Boxes[i] == null)
                    {
                        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        go.name = "NameBox_" + Units[i];
                        Destroy(go.GetComponent<Collider>());
                        go.transform.localScale = new Vector3(0.38f, 0.26f, 0.3f);
                        Vector3 p = BoxPos(shelf.Value, i);
                        if (Physics.Raycast(p + Vector3.up * 0.8f, Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore)) p = hit.point;
                        go.transform.position = p + Vector3.up * 0.13f;
                        var r = go.GetComponent<Renderer>();
                        if (r != null) r.material.color = new Color(0.55f, 0.42f, 0.28f);
                        var label = new GameObject("Label");
                        label.transform.SetParent(go.transform, false);
                        label.transform.localPosition = new Vector3(0, 0, -0.51f);
                        label.transform.localScale = new Vector3(1f / 0.38f, 1f / 0.26f, 1f / 0.3f) * 0.02f;
                        var tm = label.AddComponent<TextMesh>();
                        tm.text = Units[i];
                        tm.anchor = TextAnchor.MiddleCenter;
                        tm.fontSize = 48;
                        tm.characterSize = 1f;
                        tm.color = new Color(0.1f, 0.1f, 0.1f);
                        SignText.Apply(tm);
                        m_Boxes[i] = go;
                    }
                if (me.IsBot || HasName(me.Slot) || NamingOpen || m_Boxes[me.Slot] == null) return;
                if (Vector3.Distance(me.transform.position, m_Boxes[me.Slot].transform.position) > 1.5f) return;
                if (ClueDirector.Instance != null && ClueDirector.Instance.GetInteractHint(me) != null) return; // 선반 조사가 먼저
                m_NearBox = true;
                if (GameInput.InteractPressed && Time.time >= m_BusyUntil && !LinesPlaying) BeginNaming(me, -1, true);
            }

            const string ClerkNoName = "창구 직원 · 다 됐습니다. 환영합니다."; // 자막에는 안 나오고 목소리를 찾을 때만 쓴다

            void FinishNaming()
            {
                NamingOpen = false;
                string name = Clean(m_Typed);
                var me = RobotPlayer.Local;
                int slot = me != null ? me.Slot : 0;
                if (string.IsNullOrEmpty(name)) name = Names[Mathf.Clamp(slot, 0, 3)];
                PlayerPrefs.SetString("my_name", name);
                PlayerPrefs.Save();
                if (ClueDirector.Instance != null) ClueDirector.Instance.SendMyName(name);
                var after = new List<string> { $"창구 직원 · 다 됐습니다. {name} 씨. 환영합니다.", "내 목소리 · ...맞아. 그 이름이었어." };
                if (m_NameMemory >= 0) foreach (var l in All[m_NameMemory].lines) after.Add(l);
                var afterKeys = VoiceKeys(after, slot);
                if (VoiceFiles.ClipFor(afterKeys[0]) == null) afterKeys[0] = ClerkNoName; // 직접 지은 이름이면 이름을 뺀 목소리로
                m_BusyUntil = Time.time + TotalSeconds(afterKeys, 4f) + 1f;
                if (ClueDirector.Instance != null) ClueDirector.Instance.ReplayLocally($"기억 · {name}", after.ToArray(), 4f, false, null, afterKeys);
            }

            Vector3? AnchorPos(Memory m)
            {
                if (m.anchor == "log6") { var l = VoiceLog.ForChapter(6); return l != null ? l.transform.position : (Vector3?)null; }
                if (m.anchor.StartsWith("room:")) return null;
                foreach (var c in ClueTrigger.All) if (c != null && c.id == m.anchor) return c.Position;
                return null;
            }

            // ---- 그림을 보는 중인 기억 ----
            int m_Held = -1, m_HeldTicket;
            float m_HeldLinesEnd;

            /// <summary>기억 그림을 대사가 끝날 때까지 띄운다. 끝나면 다음 기억이 바로 이어지지 않게 잠깐 쉰다.</summary>
            void HoldPicture(int index, List<MemoryVisual.Shot> shots, float seconds)
            {
                if (!MemoryVisual.Show(shots)) return;
                m_Held = index;
                m_HeldLinesEnd = Time.time + seconds;
                m_BusyUntil = m_HeldLinesEnd + MemoryVisual.EndFade + 3f;
            }

            /// <summary>대사가 도중에 끊기면(다른 녹음이 끼어들거나 붙잡히면) 그림도 거두고, 나중에 처음부터 다시 떠오르게 한다.</summary>
            void WatchHeld(RobotPlayer me)
            {
                if (m_Held < 0) return;
                if (Time.time >= m_HeldLinesEnd) { m_Held = -1; return; }
                bool cut = ClueDirector.Instance == null || ClueDirector.Instance.LinesTicket != m_HeldTicket || !MemoryVisual.Holding;
                if (!cut && me != null && me.CanAct) return;
                Unsee(m_Held);
                m_Held = -1;
                m_BusyUntil = Time.time + 1.5f;
                MemoryVisual.FadeAway();
            }

            void Update()
            {
                WatchHeld(RobotPlayer.Local);
                var d = ChapterDirector.Instance;
                var me = RobotPlayer.Local;
                if (d == null || me == null || !d.IsPlaying) return;
                int ch = ChapterDirector.Current;
                if (ch != m_RecorderChapter) ClearRecorders(ch);

                if (Time.time >= m_NextScan)
                {
                    m_NextScan = Time.time + 0.3f;
                    Scan(me, ch);
                    // 챕터 4 상자를 못 열고 지나갔다: 챕터 5부터 바로 (전에 이 컴퓨터에서 정한 이름이 있으면 그걸 보낸다)
                    if (!me.IsBot && ch >= 5 && !m_NameAsked && !NamingOpen && ClueDirector.Instance != null && ClueDirector.Instance.IsSpawned && !HasName(me.Slot)
                        && me.Suspicion != null && !me.Suspicion.IsCaptured && !me.Suspicion.IsDetained)
                    {
                        string saved = PlayerPrefs.GetString("my_name", "");
                        if (!string.IsNullOrEmpty(saved)) { m_NameAsked = true; ClueDirector.Instance.SendMyName(saved); }
                        else if (Time.time >= m_BusyUntil && !LinesPlaying) BeginNaming(me, -1, false);
                    }
                }
                UpdateNameBox(me, ch);
                if (ReelOn && !m_Voted && GameInput.SkipPressed && ClueDirector.Instance != null)
                {
                    m_Voted = true;
                    ClueDirector.Instance.SkipReelVote();
                }
                UpdateRadio(me, ch);
            }

            void Scan(RobotPlayer me, int ch)
            {
                if (me.Suspicion != null && (me.Suspicion.IsCaptured || me.Suspicion.IsDetained || me.Suspicion.IsBrainwashed)) return;
                if (!SafeForMemory(me)) return; // 보이거나 쫓기는 중이면 미룬다 (본 것으로 치지 않아서, 안전해지면 다시 뜬다)
                for (int i = 0; i < All.Length; i++)
                {
                    var m = All[i];
                    if (m.chapter != ch || (m.afterTwist && !Ch7Control.TwistDone)) continue;
                    bool mine = !me.IsBot && me.Slot == m.slot;
                    bool empty = !HumanInSlot(m.slot);
                    if (!mine && !empty) continue;

                    Vector3? at = AnchorPos(m);
                    if (empty && at.HasValue) EnsureRecorder(i, at.Value);
                    if (Seen(i) || Time.time < m_BusyUntil || LinesPlaying) continue; // 단서 자막이 나오는 중이면 겹치지 않게 기다린다

                    bool near;
                    if (m.anchor.StartsWith("room:")) { var r = RoomAnchor.Get(m.anchor.Substring(5)); near = r != null && r.Contains(me.transform.position); }
                    else near = at.HasValue && Vector3.Distance(me.transform.position, RecorderPos(i, at.Value, empty)) < (empty ? 2.2f : 4f);
                    if (!near) continue;
                    bool card = mine && m.anchor == "ch2_a_label";
                    var keys = VoiceKeys(m.lines, m.slot);
                    if (HasPicture(m) && !TimeFor(TotalSeconds(keys, 4f) + (card ? 4f * CardLine + 4f : 0f))) continue; // 점호나 검사 전에 끝나지 않으면 미룬다

                    MarkSeen(i);
                    if (card)
                    {
                        // 사원증 기억(끊김) + 내 사진 기억
                        var l2 = new List<string>(CardIntro(me.Slot));
                        l2.AddRange(m.lines);
                        var keys2 = VoiceKeys(l2, me.Slot);
                        float total2 = TotalSeconds(keys2, 3.8f);
                        m_BusyUntil = Time.time + total2 + 1.5f;
                        Flash();
                        // 발급 창구 그림으로 시작해서 내 사진 기억에서 내 그림으로. 창구 그림이 없으면 내 그림을 처음부터
                        var own = LineSeconds(keys2, l2.Count - m.lines.Length, 3.8f);
                        float ownTotal = 0f;
                        foreach (var s in own) ownTotal += s;
                        var shots2 = new List<MemoryVisual.Shot>();
                        var counter = MemoryVisual.CounterKeys();
                        if (counter != null)
                        {
                            shots2.Add(new MemoryVisual.Shot(counter, 0f, total2 - ownTotal));
                            AddShots(shots2, m, total2 - ownTotal, own, true);
                        }
                        else AddShots(shots2, m, 0f, LineSeconds(keys2, 0, 3.8f));
                        HoldPicture(i, shots2, total2);
                        ClueDirector.Instance?.ReplayLocally($"기억 · {TeamName(me.Slot) ?? Units[me.Slot]}", l2.ToArray(), 3.8f, false, null, keys2);
                        if (ClueDirector.Instance != null) m_HeldTicket = ClueDirector.Instance.LinesTicket;
                        continue;
                    }
                    float total = TotalSeconds(keys, 4f);
                    m_BusyUntil = Time.time + total + 1.5f;
                    if (mine) Flash();
                    if (HasPicture(m))
                    {
                        var shots = new List<MemoryVisual.Shot>();
                        AddShots(shots, m, 0f, LineSeconds(keys, 0, 4f));
                        HoldPicture(i, shots, total);
                    }
                    if (ClueDirector.Instance != null)
                        ClueDirector.Instance.ReplayLocally(mine ? $"기억 · {TeamName(m.slot) ?? Units[m.slot]}" : $"녹음기 · {TeamName(m.slot) ?? Units[m.slot]}의 기억", m.lines, 4f, !mine, null, keys);
                    if (ClueDirector.Instance != null) m_HeldTicket = ClueDirector.Instance.LinesTicket;
                }
            }

            /// <summary>기억이 끝나고 작업대나 점호 줄까지 걸어갈 시간이 남나 (보는 동안 움직일 수 없으니까). 쫓기는 몸은 점호도 검사도 없다.</summary>
            static bool TimeFor(float seconds)
            {
                var d = ChapterDirector.Instance;
                if (d == null || ChapterDirector.Fugitive) return true;
                if (d.CurrentBlock == WorkSchedule.Block.RollCall || d.CurrentBlock == WorkSchedule.Block.FullScan) return false;
                float now = d.CycleElapsed, end = now + seconds + MemoryVisual.EndFade + 25f;
                foreach (var s in WorkSchedule.Slots)
                    if ((s.block == WorkSchedule.Block.RollCall || s.block == WorkSchedule.Block.FullScan) && now < s.start * 60f && end > s.start * 60f) return false;
                return true;
            }

            /// <summary>기억을 띄워도 어색하지 않은가: 카메라나 경비에게 보이지 않고, 쫓기지 않고, 의심이 높지 않을 때.</summary>
            static bool SafeForMemory(RobotPlayer me)
            {
                // 공중, 트램 위, 무거운 부품을 든 채로 멈춰 서지 않게. 다른 화면을 보는 중에도 기다린다
                if (me.Has(RobotPlayer.Flag.Airborne) || me.IsSliding || TramCar.Riding(me.transform.position)) return false;
                if (me.Carry == CarryKind.HeavyAlone || me.Carry == CarryKind.HeavyPair) return false;
                if (ClueJournal.IsOpen || FactoryMap.IsOpen || VisionMemo.Picking || Ch5Control.Typing || NamingOpen || CutscenePlayer.Playing) return false;
                if (RobotTalk.Instance != null && RobotTalk.Instance.IsAsking) return false;
                if (PlayerCamera.Instance != null && !PlayerCamera.Instance.InputEnabled) return false;
                var s = me.Suspicion;
                if (s != null && (s.IsSeen || s.Value01 > 0.6f)) return false;
                foreach (var g in GuardRobot.All)
                    if (g != null && g.IsChasing && (g.transform.position - me.transform.position).sqrMagnitude < 30f * 30f) return false;
                return true;
            }

            static Vector3 RecorderPos(int i, Vector3 at, bool empty)
            {
                if (!empty) return at;
                // 같은 자리에 녹음기가 여럿이면 옆으로 조금씩
                float a = (i % 4) * 1.57f;
                return at + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.9f;
            }

            void EnsureRecorder(int i, Vector3 at)
            {
                if (m_Recorders.ContainsKey(i)) return;
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "MemoryRecorder_" + Units[All[i].slot];
                Destroy(go.GetComponent<Collider>());
                go.transform.localScale = new Vector3(0.22f, 0.08f, 0.14f);
                Vector3 p = RecorderPos(i, at, true);
                if (Physics.Raycast(p + Vector3.up * 1.5f, Vector3.down, out var hit, 4f, ~0, QueryTriggerInteraction.Ignore)) p = hit.point;
                go.transform.position = p + Vector3.up * 0.04f;
                var r = go.GetComponent<Renderer>();
                if (r != null) r.material.color = Seen(i) ? new Color(0.25f, 0.25f, 0.25f) : new Color(0.75f, 0.45f, 0.15f);
                m_Recorders[i] = go;
            }

            void ClearRecorders(int ch)
            {
                foreach (var kv in m_Recorders) if (kv.Value != null) Destroy(kv.Value);
                m_Recorders.Clear();
                m_RecorderChapter = ch;
            }

            // ---- 비밀기지 무전기: 내 기억을 모두에게 ----

            bool m_NearRadio;
            Vector3 RadioPos()
            {
                foreach (var t in Object.FindObjectsByType<LobbyTerminal>(FindObjectsSortMode.None))
                    return t.transform.position + t.transform.right * 2.2f;
                var h = RoomAnchor.Get("hideout");
                return h != null ? h.Center : Vector3.one * 99999f;
            }
            Vector3 m_Radio; float m_RadioAt = -99f;

            void UpdateRadio(RobotPlayer me, int ch)
            {
                m_NearRadio = false;
                if (me.IsBot || ch < 4 || Ch8Raid.HideoutLost || (Ch8Raid.Instance != null && Ch8Raid.DeviceFree)) return;
                if (Time.time - m_RadioAt > 5f) { m_Radio = RadioPos(); m_RadioAt = Time.time; }
                if (Vector3.Distance(me.transform.position, m_Radio) > 1.8f) return;
                var lines = MyLines(me.Slot);
                if (lines.Count == 0) return;
                m_NearRadio = true;
                if (GameInput.InteractPressed && Time.time >= m_BusyUntil && ClueDirector.Instance != null)
                {
                    m_BusyUntil = Time.time + TotalSeconds(VoiceKeys(lines, me.Slot), 4f) + 1f;
                    ClueDirector.Instance.Share($"무전기 · {TeamName(me.Slot) ?? Units[me.Slot]}의 기억", lines.ToArray());
                }
            }

            void DrawNaming()
            {
                float sc = Screen.height / 1080f;
                var old = GUI.matrix;
                GUI.matrix = Matrix4x4.Scale(new Vector3(sc, sc, 1f));
                float w = Screen.width / sc;
                var r = new Rect(w / 2 - 330, 360, 660, 250);
                TerminalStyle.Panel(r);
                TerminalStyle.Text(new Rect(r.x + 30, r.y + 22, r.width - 60, 40), "내 이름이... 뭐였지?", 30, TerminalStyle.Amber, TextAnchor.MiddleCenter);
                var e = Event.current;
                if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)) { e.Use(); FinishNaming(); GUI.matrix = old; return; }
                var field = new GUIStyle(GUI.skin.textField) { fontSize = 34, alignment = TextAnchor.MiddleCenter };
                GUI.SetNextControlName("player_name");
                m_Typed = GUI.TextField(new Rect(r.x + 120, r.y + 86, r.width - 240, 62), m_Typed ?? "", NameLimit(m_Typed), field);
                if (!m_FocusSet) { GUI.FocusControl("player_name"); m_FocusSet = true; }
                TerminalStyle.Text(new Rect(r.x + 30, r.y + 164, r.width - 60, 30), $"이름을 쓰고 Enter · {(Lang.IsEnglish ? MaxLatinNameChars : MaxNameChars)}자까지 · 비우면 기본 이름", 19, TerminalStyle.Dim, TextAnchor.MiddleCenter);
                TerminalStyle.Text(new Rect(r.x + 30, r.y + 196, r.width - 60, 30), "동료에게만 보여요. 오르도는 계속 번호로 불러요.", 17, TerminalStyle.Dim, TextAnchor.MiddleCenter);
                GUI.matrix = old;
            }

            void OnGUI()
            {
                float f = 1f - (Time.time - m_FlashAt) / 1.6f;
                if (f > 0f)
                {
                    var old = GUI.color;
                    GUI.color = new Color(0.85f, 0.9f, 1f, 0.35f * f);
                    GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                    GUI.color = old;
                }
                if (NamingOpen) DrawNaming();
                float sc = Screen.height / 1080f; // 아래 안내는 세로 1080 기준 좌표로 그린다
                GUI.matrix = Matrix4x4.Scale(new Vector3(sc, sc, 1f));
                float sw = Screen.width / sc;
                if (m_NearBox && !NamingOpen)
                {
                    var bs = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 18, richText = true };
                    bs.normal.textColor = Color.white;
                    var me2 = RobotPlayer.Local;
                    KeyCap.Label(new Rect(0, 1080f * 0.62f, sw, 30), $"[F] {(me2 != null ? Units[me2.Slot] : "")} 상자 열기", bs);
                }
                if (ReelOn)
                {
                    var st = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 18, richText = true };
                    st.normal.textColor = new Color(1f, 1f, 1f, 0.85f);
                    string t = m_Voted ? "건너뛰기에 동의했어요 · 모두 동의하면 넘어가요" : "[Enter] 건너뛰기 · 모두 동의하면 넘어가요";
                    KeyCap.Label(new Rect(0, 1080f * 0.08f, sw, 30), t, st);
                }
                if (m_NearRadio)
                {
                    var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 18, richText = true };
                    style.normal.textColor = Color.white;
                    KeyCap.Label(new Rect(0, 1080f * 0.62f, sw, 30), "[F] 무전기로 내 기억 틀기 · 모두가 들어요", style);
                }
            }
        }
    }
}
