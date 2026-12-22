using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 네 사람의 기억 (design/dialogue/player-memories-2026-12-22.md).
    /// - 자리(Slot) 0~3 = U-07 · U-11 · U-15 · U-19. 이름은 챕터 10까지 화면에 나오지 않는다 (유닛 번호로만).
    /// - 내 자리의 기억은 정해진 장소에서 내 화면에만 자막으로. 사람이 맡지 않은 자리(빈 자리, AI 자리)의 기억은
    ///   같은 장소의 녹음기로 누구나 듣는다.
    /// - 단서 칸(64개)과 따로, 이 컴퓨터에 저장한다 (PlayerPrefs). 재세뇌로 번호판이 바뀌어도 자리는 그대로라 기억도 따라간다.
    /// - 1막 끝(챕터 4)부터 챕터 8 기지 습격 전까지, 비밀기지 무전기에서 내 기억을 모두에게 틀 수 있다.
    /// - 챕터 7: 반전 뒤 기지에 모이면 "그날 밤" 장면을 모두가 본다.
    /// </summary>
    public static class PlayerMemories
    {
        public static readonly string[] Units = { "U-07", "U-11", "U-15", "U-19" };
        public static readonly string[] Names = { "정유진", "김도하", "강태오", "문하람" };
        public const int Haram = 3, Doha = 1;

        struct Memory
        {
            public int slot, chapter;
            public string anchor;      // 단서 id, "log6"(챕터 6 음성 기록), "room:방이름"(그 방에 들어서면)
            public string[] lines;
            public bool afterTwist;
        }

        static readonly Memory[] All =
        {
            M(0, 2, "ch2_a_label", "사진 찍을 때 웃지 말랬는데 웃었다. 옆에서 선배가 웃겨서."),
            M(0, 4, "ch4_f_confiscated", "이수연 선배 거다. 아침마다 커피를 두 잔 뽑아 왔다. 하나는 내 거."),
            M(0, 5, "ch5_b_schedule", "어느 날 커피가 한 잔도 없었다. 선배는 나한테 유닛 번호를 물었다."),
            M(0, 6, "ch6_a_checkpoint", "네 명이면 된다. 방은 내가 골랐다. 안에서 잠그면 아무도 못 연다고 했다."),

            M(1, 2, "ch2_a_label", "(사원증 옆에 방문증 반쪽이 있다.)", "금방 나올 거라고 했다. 차에 시동도 안 껐다."),
            M(1, 3, "ch3_d_sky", "목이 저렇게 꺾이는 애를 안다. 별 보다가 맨날 넘어졌다."),
            M(1, 4, "ch4_a_yard", "담 밑에 개구멍이 있다. 들어올 때 봐 뒀다. 둘이 나가려고."),
            M(1, 6, "ch6_f_visitors", "(명부에 새 줄이 보인다. \"용무: 동생 김도윤 만나러 옴.\" 이름 칸은 번져 있다.)", "10분만 달라고 했다. 도윤이는 끝까지 나를 유닛이라고 불렀다."),

            M(2, 2, "ch2_a_label", "모자를 벗고 찍으라고 했다. 안 벗었다. 머리가 눌려서."),
            M(2, 4, "ch4_f_confiscated", "이 이름표들, 내 글씨다."),
            M(2, 5, "ch5_d_card", "열쇠가 하나 빈다. 내가 가져갔다. 처음으로 시킨 일을 안 했다."),
            M(2, 6, "log6", "정호 선배 자리. 선배 이름표도 내가 걷었다. 웃으면서 주더라."),
            new Memory { slot = 2, chapter = 7, anchor = "room:crawl_hideout", afterTwist = true, lines = new[] { "모퉁이를 돌자 빨간 불빛이 있었다. 나는 그 방으로 돌아간 적이 없다." } },

            M(3, 2, "ch2_a_label", "엄마가 한 장 더 뽑아 달라고 했다. 냉장고에 붙인다고."),
            M(3, 3, "ch3_a_logbook", "Q, E, Q. 잊어버릴까 봐 작업대 밑에 적어 놨다."),
            M(3, 5, "ch5_c_ordolog", "야간 근무 때마다 무전이 왔다. 신입, 밥은 먹었어? 그 목소리만 들리면 마음이 놓였다."),
            M(3, 6, "ch6_a_checkpoint", "밖에서 그 목소리가 불렀다. 두드린다고 했는데, 안 두드렸다. 그래도 열었다. ...그 사람은 돌아온 적이 없다."),
        };

        static Memory M(int slot, int ch, string anchor, params string[] lines) => new Memory { slot = slot, chapter = ch, anchor = anchor, lines = lines };

        static readonly string[] Night =
        {
            "(불 꺼진 보급실. 선반 뒤에 네 사람이 웅크리고 있다.)",
            "U-07 · 여기면 돼. 안에서 잠그면 아무도 못 열어.",
            "U-11 · 미안해. 나 때문에 늦었어.",
            "U-15 · 길 보고 올게. 나 나가면 바로 잠가. 돌아오면 두 번 두드릴게.",
            "(문이 잠긴다. 한참 뒤, 발소리가 문 앞에서 멈춘다.)",
            "U-15의 목소리 · 나야. 길 비었어. 문 좀 열어 줘.",
            "U-19 · ...두드린다고 했는데. 급한가 봐. 내가 열게.",
            "(잠금쇠가 풀린다. 문밖에 빨간 불빛이 줄지어 서 있다.)",
            "U-15의 목소리 · 협조해 주셔서 감사합니다.",
            "(기지 무전기 옆에 오르도의 기록이 한 줄 뜬다) \"보관 음성: U-15. 사용 1회. 효과 좋음.\"",
        };
        const int NightVoiceLine = 5;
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
        static void MarkSeen(int i) { Seen(i); s_Seen |= 1 << i; PlayerPrefs.SetInt("memories_seen", s_Seen); PlayerPrefs.Save(); }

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
        static bool s_NightDone;
        static float s_FirstInHideout = -1f;

        public static void ServerTick()
        {
            int ch = ChapterDirector.Current;
            if (ch != s_LastCh) { s_LastCh = ch; s_NightDone = false; s_FirstInHideout = -1f; }
            if (ch != 7 || s_NightDone || !Ch7Control.TwistDone || ClueDirector.Instance == null) return;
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
                s_NightDone = true;
                ClueDirector.Instance.ServerScene(1);
            }
        }

        /// <summary>모든 컴퓨터: 서버가 고른 장면을 튼다.</summary>
        public static void PlayScene(int id)
        {
            if (id != 1 || ClueDirector.Instance == null) return;
            Runner.Instance.Flash();
            ClueDirector.Instance.ReplayLocally("그날 밤", Night, NightLineSeconds, false);
            StoryLines.Runner.Instance.After(NightVoiceLine * NightLineSeconds + 0.2f, () => VoiceFiles.Play("ch7_night_voice"));
        }

        /// <summary>챕터 7 반전 직후 오르도의 귓속말 (이 컴퓨터만).</summary>
        public static string Whisper()
        {
            var me = RobotPlayer.Local;
            if (me != null && !me.IsBot && me.Slot == Haram) return "당신이 열었습니다. 말하지 않겠습니다. 어디 숨었는지만 알려 주십시오.";
            return HumanInSlot(Haram) ? "그날 밤 문을 연 유닛이 옆에 있습니다. 물어보십시오." : "그날 밤 문을 연 유닛은 지금 제 라인에서 일합니다.";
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

            Vector3? AnchorPos(Memory m)
            {
                if (m.anchor == "log6") { var l = VoiceLog.ForChapter(6); return l != null ? l.transform.position : (Vector3?)null; }
                if (m.anchor.StartsWith("room:")) return null;
                foreach (var c in ClueTrigger.All) if (c != null && c.id == m.anchor) return c.Position;
                return null;
            }

            void Update()
            {
                var d = ChapterDirector.Instance;
                var me = RobotPlayer.Local;
                if (d == null || me == null || !d.IsPlaying) return;
                int ch = ChapterDirector.Current;
                if (ch != m_RecorderChapter) ClearRecorders(ch);

                if (Time.time >= m_NextScan)
                {
                    m_NextScan = Time.time + 0.3f;
                    Scan(me, ch);
                }
                UpdateRadio(me, ch);
            }

            void Scan(RobotPlayer me, int ch)
            {
                if (me.Suspicion != null && (me.Suspicion.IsCaptured || me.Suspicion.IsDetained || me.Suspicion.IsBrainwashed)) return;
                for (int i = 0; i < All.Length; i++)
                {
                    var m = All[i];
                    if (m.chapter != ch || (m.afterTwist && !Ch7Control.TwistDone)) continue;
                    bool mine = !me.IsBot && me.Slot == m.slot;
                    bool empty = !HumanInSlot(m.slot);
                    if (!mine && !empty) continue;

                    Vector3? at = AnchorPos(m);
                    if (empty && at.HasValue) EnsureRecorder(i, at.Value);
                    if (Seen(i) || Time.time < m_BusyUntil) continue;

                    bool near;
                    if (m.anchor.StartsWith("room:")) { var r = RoomAnchor.Get(m.anchor.Substring(5)); near = r != null && r.Contains(me.transform.position); }
                    else near = at.HasValue && Vector3.Distance(me.transform.position, RecorderPos(i, at.Value, empty)) < (empty ? 2.2f : 4f);
                    if (!near) continue;

                    MarkSeen(i);
                    m_BusyUntil = Time.time + m.lines.Length * 4f + 1.5f;
                    if (mine) Flash();
                    if (ClueDirector.Instance != null)
                        ClueDirector.Instance.ReplayLocally(mine ? $"기억 · {Units[m.slot]}" : $"녹음기 · {Units[m.slot]}의 기억", m.lines, 4f, !mine);
                }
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
                    m_BusyUntil = Time.time + lines.Count * 4f + 1f;
                    ClueDirector.Instance.Share($"무전기 · {Units[me.Slot]}의 기억", lines.ToArray());
                }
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
                if (m_NearRadio)
                {
                    var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 18, richText = true };
                    style.normal.textColor = Color.white;
                    GUI.Label(new Rect(0, Screen.height * 0.62f, Screen.width, 30), GameInput.Localize("[F] 무전기로 내 기억 틀기 (기지에 있는 모두가 들어요)"), style);
                }
            }
        }
    }
}
