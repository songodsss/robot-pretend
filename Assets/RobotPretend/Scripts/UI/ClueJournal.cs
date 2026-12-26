using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 단서 수첩 (J 키). 지금까지 찾은 단서와 한서진의 음성 기록을 모아 보는 화면.
    /// 오르도 단말기를 몰래 고쳐 쓴 개인 기록장처럼 보이게 그린다.
    ///
    /// - A/D(←/→): 쪽 넘기기 (챕터마다 한 쪽, 많으면 여러 쪽) · W/S: 고르기 · F 또는 Enter: 음성 기록 다시 듣기 · J/Esc: 닫기
    /// - 아직 못 찾은 단서는 "???"로 개수만 보인다 (메인/숨은 구분)
    /// - 수첩을 여는 동안 몸은 멈추지만 게임은 계속 흘러간다 (카메라 앞에서 열면 어슬렁거림으로 보일 수 있다)
    /// </summary>
    public class ClueJournal : MonoBehaviour
    {
        public static bool IsOpen { get; private set; }

        struct Entry
        {
            public string title, speaker, place;
            public string[] lines;
            public float seconds;
            public bool found, main, isLog, night;
            public string reward;
            public string voiceId;
            public int chapter;
        }

        const int PerPage = 12;
        struct Page { public int chapter, start, count, part, parts; }
        readonly List<Page> m_Pages = new List<Page>();
        int m_Page = -1;

        readonly List<Entry> m_Entries = new List<Entry>();

        /// <summary>씬을 다시 만들지 않아도 수첩이 생기게 한다.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoCreate()
        {
#if UNITY_2023_1_OR_NEWER
            if (FindAnyObjectByType<ClueJournal>() != null) return;
#else
            if (FindObjectOfType<ClueJournal>() != null) return;
#endif
            if (FindObjectOfTypeSafe<GameHud>() == null) return;
            new GameObject("ClueJournal").AddComponent<ClueJournal>();
        }

        static T FindObjectOfTypeSafe<T>() where T : Object
        {
#if UNITY_2023_1_OR_NEWER
            return FindAnyObjectByType<T>();
#else
            return FindObjectOfType<T>();
#endif
        }
        int m_Selected;

        void Update()
        {
            var me = RobotPlayer.Local;
            var tutorial = TutorialDirector.Instance;
            bool allowed = me != null && me.IsSpawned && (tutorial == null || tutorial.IsComplete) && !PlayerMemories.Runner.NamingOpen && !MemoryVisual.Holding;
            if (!allowed) { IsOpen = false; return; }

            if (BodyUnlock.Typing && IsOpen) { Rebuild(); BodyUnlock.Tick(); return; } // 몸 화면에서 암호 입력 중
            if (GameInput.JournalPressed) { IsOpen = !IsOpen; if (IsOpen) m_Page = -1; }
            else if (IsOpen && GameInput.EscapePressed) IsOpen = false;
            if (!IsOpen) return;

            Rebuild();
            if (m_Pages.Count == 0) return;
            if (m_Page < 0 || m_Page >= m_Pages.Count) { m_Page = BodyUnlock.AnyWaiting ? 0 : LastPageOf(ChapterDirector.Current); m_Selected = 0; }
            if (GameInput.MenuLeftPressed) { m_Page = (m_Page - 1 + m_Pages.Count) % m_Pages.Count; m_Selected = 0; }
            if (GameInput.MenuRightPressed) { m_Page = (m_Page + 1) % m_Pages.Count; m_Selected = 0; }
            var pg = m_Pages[m_Page];
            if (pg.chapter == 0) { BodyUnlock.Tick(); return; } // 몸 쪽
            if (GameInput.MenuUpPressed) m_Selected = (m_Selected - 1 + pg.count) % pg.count;
            if (GameInput.MenuDownPressed) m_Selected = (m_Selected + 1) % pg.count;
            m_Selected = Mathf.Clamp(m_Selected, 0, pg.count - 1);

            var e = m_Entries[pg.start + m_Selected];
            if (e.found && e.isLog && (GameInput.InteractPressed || GameInput.SkipPressed) && ClueDirector.Instance != null)
                ClueDirector.Instance.ReplayLocally(e.speaker, e.lines, e.seconds, true, e.voiceId);
        }

        void Rebuild()
        {
            m_Entries.Clear();

            // 음성 기록 #1 (정비실) — 단서 시스템보다 먼저 만들어진 기록이라 따로 넣는다
            // 챕터마다 메인 음성 기록 하나. 지난 챕터 것은 들은 것으로 친다 (그 챕터를 깨야 다음이 열리니까)
            var director = ChapterDirector.Instance;
            int current = ChapterDirector.Current;
            for (int ch = 1; ch <= current; ch++)
            {
                var log = VoiceLog.ForChapter(ch);
                if (log == null) continue;
                m_Entries.Add(new Entry
                {
                    title = log.title, speaker = "한서진", place = ch == 1 ? "보급실 책상" : ch == 2 ? "보관실 안쪽 선반" : ch == 3 ? "캣워크 서쪽 벽 작은 문 안" : "",
                    lines = log.lines, seconds = log.secondsPerLine,
                    found = ch < current || (director != null && director.VoiceLogHeard), main = true, isLog = true,
                    reward = log.unlocks != Ability.None ? "능력: " + AbilityNames.Korean(log.unlocks) : null,
                    voiceId = log.voiceFile, chapter = ch,
                });
            }

            var clues = ClueDirector.Instance;
            var all = ClueTrigger.All;
            for (int i = 0; i < all.Count && i < ClueDirector.Max; i++)
            {
                var c = all[i];
                int page = Mathf.Max(1, c.anyChapter ? c.fromChapter : c.chapter);
                if (page > current || c.IsUse) continue; // 아직 안 간 챕터의 단서와 물건을 쓰는 자리(문)는 숨긴다
                string reward = null;
                if (c.unlocks != Ability.None) reward = "능력: " + AbilityNames.Korean(c.unlocks);
                else if ((c.upgrade & ClueUpgrade.BatteryPlus20) != 0) reward = "업그레이드: 배터리 용량 +20%";
                else if (c.id == ClueTrigger.RepairVoiceId) reward = "능력: 정비 신호 (직접 들은 사람만)";
                m_Entries.Add(new Entry
                {
                    title = c.title, speaker = c.speaker, place = c.place,
                    lines = c.lines, seconds = c.secondsPerLine,
                    found = clues != null && clues.IsFound(i), main = c.main,
                    isLog = c.sound == ClueTrigger.Sound.Recorder || !string.IsNullOrEmpty(c.speaker),
                    reward = reward,
                    voiceId = c.id, chapter = page, night = c.nightOnly,
                });
            }

            // 챕터 순서, 그 안에서 찾은 것 먼저, 그다음 메인 → 숨은 순서
            m_Entries.Sort((a, b) =>
            {
                if (a.chapter != b.chapter) return a.chapter.CompareTo(b.chapter);
                if (a.found != b.found) return a.found ? -1 : 1;
                if (a.main != b.main) return a.main ? -1 : 1;
                return 0;
            });

            // 쪽 나누기: 맨 앞은 "몸" (제한 해제), 그다음 챕터마다 한 쪽, 12개가 넘으면 여러 쪽
            m_Pages.Clear();
            m_Pages.Add(new Page { chapter = 0, start = 0, count = 0, part = 0, parts = 1 });
            int k = 0;
            while (k < m_Entries.Count)
            {
                int ch = m_Entries[k].chapter, end = k;
                while (end < m_Entries.Count && m_Entries[end].chapter == ch) end++;
                int n = end - k, parts = (n + PerPage - 1) / PerPage;
                for (int part = 0; part < parts; part++)
                    m_Pages.Add(new Page { chapter = ch, start = k + part * PerPage, count = Mathf.Min(PerPage, n - part * PerPage), part = part, parts = parts });
                k = end;
            }
        }

        int LastPageOf(int chapter)
        {
            int best = m_Pages.Count - 1;
            for (int i = 0; i < m_Pages.Count; i++) if (m_Pages[i].chapter == chapter) { best = i; break; }
            return Mathf.Max(0, best);
        }

        void OnDisable() { m_Page = -1; }

        void OnGUI()
        {
            if (!IsOpen || CutscenePlayer.Playing) return;
            GUI.depth = -10;
            float scale = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float w = Screen.width / scale;

            var r = new Rect(w / 2 - 760, 110, 1520, 820);
            TerminalStyle.Panel(r);

            if (m_Pages.Count == 0 || m_Page < 0 || m_Page >= m_Pages.Count) return;
            var pg = m_Pages[m_Page];
            if (pg.chapter == 0) { BodyUnlock.Draw(r); return; }
            int found = 0, total = m_Entries.Count;
            foreach (var e in m_Entries) if (e.found) found++;
            TerminalStyle.Text(new Rect(r.x + 28, r.y + 16, 900, 40), "단서 수첩  ::  U-07 개인 기록 (오르도 몰래)", 28, TerminalStyle.Amber);
            TerminalStyle.Text(new Rect(r.xMax - 420, r.y + 16, 392, 40), $"찾은 단서 {found}/{total}", 24, TerminalStyle.Green, TextAnchor.MiddleRight);

            // 쪽 표시
            int pf = 0; for (int i = 0; i < pg.count; i++) if (m_Entries[pg.start + i].found) pf++;
            string pageTitle = $"◀  챕터 {pg.chapter}" + (pg.parts > 1 ? $" ({pg.part + 1}/{pg.parts})" : "") + $"  ·  {pf}/{pg.count}  ▶";
            TerminalStyle.Text(new Rect(r.x + 20, r.y + 62, 560, 34), pageTitle, 22, TerminalStyle.Amber, TextAnchor.MiddleCenter);
            TerminalStyle.Text(new Rect(r.x + 20, r.y + 92, 560, 22), $"쪽 {m_Page + 1} / {m_Pages.Count}", 16, TerminalStyle.Dim, TextAnchor.MiddleCenter);

            // 왼쪽: 목록 (이 쪽만)
            var list = new Rect(r.x + 20, r.y + 124, 560, r.height - 184);
            float y = list.y;
            for (int i = 0; i < pg.count; i++)
            {
                var e = m_Entries[pg.start + i];
                bool sel = i == m_Selected;
                string tag = e.main ? "메인" : "숨은";
                string name = e.found ? e.title : "???";
                string icon = e.found ? (e.isLog ? "◉" : "■") : "□";
                Color col = !e.found ? TerminalStyle.Dim : sel ? TerminalStyle.Amber : TerminalStyle.Green;
                TerminalStyle.Text(new Rect(list.x + 8, y, list.width - 16, 40),
                    (sel ? "▶ " : "   ") + $"{icon} {name}  <size=16>[{tag}]</size>", 23, col);
                y += 44;
            }

            // 오른쪽: 내용
            var body = new Rect(r.x + 610, r.y + 70, r.width - 640, r.height - 130);
            {
                var e = m_Entries[pg.start + Mathf.Clamp(m_Selected, 0, pg.count - 1)];
                if (!e.found)
                {
                    TerminalStyle.Text(new Rect(body.x, body.y, body.width, 40), "??? · 아직 찾지 못한 단서", 26, TerminalStyle.Dim);
                    TerminalStyle.Text(new Rect(body.x, body.y + 56, body.width, 120),
                        e.night ? "절전 시간에만 찾을 수 있는 숨은 단서예요. 카메라가 꺼진 동안 방을 둘러보세요."
                        : e.main ? "이야기를 이어 가려면 꼭 필요한 단서예요. 공장을 더 둘러보세요."
                               : "다시 할 때 찾아도 되는 숨은 단서예요. 카메라 사각, 가만히 서 있기, 오래 바라보기를 떠올려 보세요.",
                        20, TerminalStyle.Dim, TextAnchor.UpperLeft);
                }
                else
                {
                    TerminalStyle.Text(new Rect(body.x, body.y, body.width, 40), e.title, 30, TerminalStyle.Amber);
                    float by = body.y + 48;
                    if (!string.IsNullOrEmpty(e.place))
                    {
                        TerminalStyle.Text(new Rect(body.x, by, body.width, 30), "발견 장소: " + e.place, 19, TerminalStyle.Dim);
                        by += 34;
                    }
                    if (!string.IsNullOrEmpty(e.reward))
                    {
                        TerminalStyle.Text(new Rect(body.x, by, body.width, 30), e.reward, 20, new Color(0.5f, 0.95f, 1f));
                        by += 38;
                    }
                    by += 8;
                    string who = string.IsNullOrEmpty(e.speaker) ? "" : e.speaker + ": ";
                    if (e.lines != null)
                        foreach (var l in e.lines)
                        {
                            TerminalStyle.Text(new Rect(body.x, by, body.width, 56), who + l, 21, TerminalStyle.Green, TextAnchor.UpperLeft);
                            by += 52;
                        }
                }
            }

            var sel2 = m_Entries[pg.start + Mathf.Clamp(m_Selected, 0, pg.count - 1)];
            string foot = "A/D 쪽 넘기기  ·  W/S 고르기  ·  J 닫기" + (sel2.found && sel2.isLog ? "  ·  F 다시 듣기" : "") + "  ·  수첩을 보는 동안에도 감시는 계속돼요";
            TerminalStyle.Text(new Rect(r.x + 28, r.yMax - 50, r.width - 56, 36), foot, 19, TerminalStyle.Dim);
        }
    }
}
