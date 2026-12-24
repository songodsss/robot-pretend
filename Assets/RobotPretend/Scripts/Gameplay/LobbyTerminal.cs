using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 숨은 기지의 챕터 선택 단말기. 각성 장치 옆에 있다.
    /// 방장이 F를 누르면 고른 챕터로 모두 출발한다. 프로토타입은 챕터 1만 열려 있다.
    /// 화면의 챕터 목록은 GameHud가 아니라 이 단말기 가까이 갔을 때 보이는 OnGUI 패널로 그린다.
    /// </summary>
    public class LobbyTerminal : MonoBehaviour
    {
        static readonly List<LobbyTerminal> s_All = new List<LobbyTerminal>();

        public float range = 2.2f;

        /// <summary>챕터 목록 (설계: 3막 10챕터). 프로토타입은 1만 열림.</summary>
        public static readonly string[] Chapters =
        {
            "1 · 깨어남", "2 · 부품 보관실", "3 · 감독관의 통로", "4 · 물류동", "5 · 관제실",
            "6 · 기록 보관소", "7 · 오르도의 기억", "8 · 슈트 아래", "9 · 방송탑", "10 · 열쇠 목소리",
        };
        int m_Selected = -1;

        float m_MessageUntil;
        string m_Message;

        void OnEnable() { s_All.Add(this); }
        void OnDisable() { s_All.Remove(this); }

        public static LobbyTerminal FindNear(Vector3 pos)
        {
            var director = ChapterDirector.Instance;
            if (director == null || !director.IsSpawned || !director.IsInLobby) return null;
            foreach (var t in s_All)
                if (Vector3.Distance(t.transform.position, pos) <= t.range && RobotPlayer.LooksAt(t.transform.position)) return t;
            return null;
        }

        /// <summary>숨은 기지 안인가 (단말기 곁이거나 기지 방 안). 챕터 중에도 참이다.</summary>
        public static bool InHideout(Vector3 pos)
        {
            var room = RoomAnchor.Get("hideout");
            if (room != null && room.Contains(pos)) return true;
            foreach (var t in s_All)
                if (Vector3.Distance(t.transform.position, pos) <= t.range + 1f) return true;
            return false;
        }

        static bool IsHost => NetworkManager.Singleton != null && NetworkManager.Singleton.IsHost;

        /// <summary>고를 수 있는 챕터 번호들. 배포판에서는 고르지 않고 이어질 챕터 하나뿐, 에디터에서는 시험용으로 전부 + 2막 시험장.</summary>
        static System.Collections.Generic.List<int> Options()
        {
            var list = new System.Collections.Generic.List<int>();
            if (!Application.isEditor) { list.Add(ChapterDirector.NextChapter); return list; }
            for (int i = 1; i <= ChapterDirector.UnlockedChapters; i++) list.Add(i);
            list.Add(ChapterDirector.TestChapter);
            return list;
        }

        int SelectedIndex
        {
            get
            {
                var opts = Options();
                if (m_Selected < 0)
                {
                    // 처음 볼 때: 이어하기면 저장된 챕터, 새 게임이면 챕터 1, 아니면 가장 최근에 열린 챕터
                    int want = SaveGame.ResumeRequested && SaveGame.Exists ? SaveGame.Load().chapter
                        : SaveGame.NewGameRequested ? 1 : ChapterDirector.UnlockedChapters;
                    m_Selected = Mathf.Max(0, opts.IndexOf(want));
                }
                return Mathf.Clamp(m_Selected, 0, opts.Count - 1);
            }
        }

        int SelectedChapter => Options()[SelectedIndex];

        static string NameOf(int chapter) => chapter == ChapterDirector.TestChapter ? "2막 시험장 (에디터 전용)" : Chapters[chapter - 1];

        void Update()
        {
            var me = RobotPlayer.Local;
            if (me == null || FindNear(me.transform.position) != this || !IsHost) return;
            int count = Options().Count;
            if (ClueJournal.IsOpen || FactoryMap.IsOpen || (PlayerCamera.Instance != null && !PlayerCamera.Instance.InputEnabled)) return;
            // W/S는 걷기와 겹쳐서 방향키로 고른다 (지도를 펴면 방향키는 지도 층)
            if (GameInput.ArrowUpPressed) m_Selected = Mathf.Max(0, SelectedIndex - 1);
            if (GameInput.ArrowDownPressed) m_Selected = Mathf.Min(count - 1, SelectedIndex + 1);
        }

        public string GetHint() => IsHost ? $"[F] {NameOf(SelectedChapter)} 출발" : "단말기 · 출발은 방장만 할 수 있어요";

        public void Use(RobotPlayer player)
        {
            if (!IsHost)
            {
                m_Message = "출발은 방장만 할 수 있어요.";
                m_MessageUntil = Time.time + 2.5f;
                return;
            }
            if (ChapterDirector.Instance != null) ChapterDirector.Instance.StartChapterRpc(SelectedChapter);
        }

        void OnGUI()
        {
            if (CutscenePlayer.Playing) return;
            var me = RobotPlayer.Local;
            if (me == null || FindNear(me.transform.position) != this) return;

            float scale = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float w = Screen.width / scale;
            if (!Application.isEditor) { DrawNext(new Rect(w - 470, 200, 440, IsHost ? 180 : 116)); return; }
            var r = new Rect(w - 470, 200, 440, 560);
            TerminalStyle.Panel(r);
            TerminalStyle.Text(new Rect(r.x + 20, r.y + 14, r.width - 40, 30), "기지 단말기 :: 챕터 선택", 22, TerminalStyle.Amber);
            float y = r.y + 56;
            int unlocked = ChapterDirector.UnlockedChapters;
            int selChapter = SelectedChapter;
            for (int i = 0; i < Chapters.Length; i++)
            {
                bool open = i < unlocked;
                bool sel = open && i + 1 == selChapter;
                string line = open ? $"{(sel ? "▶" : "  ")} 챕터 {Chapters[i]}" : $"■ 챕터 {i + 1} · 잠김";
                TerminalStyle.Text(new Rect(r.x + 28, y, r.width - 56, 34), line, 20, sel ? TerminalStyle.Amber : open ? TerminalStyle.Green : TerminalStyle.Dim);
                y += 40;
            }
            bool test = selChapter == ChapterDirector.TestChapter;
            TerminalStyle.Text(new Rect(r.x + 28, y, r.width - 56, 34), $"{(test ? "▶" : "  ")} 2막 시험장 (에디터)", 20, test ? TerminalStyle.Amber : TerminalStyle.Dim);
            string foot = IsHost ? (Options().Count > 1 ? "[↑] [↓] 고르기   [F] 출발" : "[F] 출발") : "방장이 출발하길 기다리는 중";
            if (Time.time < m_MessageUntil) foot = m_Message;
            TerminalStyle.Text(new Rect(r.x + 20, r.yMax - 46, r.width - 40, 34), foot, 20, TerminalStyle.Amber);
        }

        /// <summary>배포판: 고르는 목록 없이 이어질 챕터와 출발만. 손님은 방장의 진행을 모르므로 챕터는 안 보여 준다.</summary>
        void DrawNext(Rect r)
        {
            TerminalStyle.Panel(r);
            TerminalStyle.Text(new Rect(r.x + 20, r.y + 14, r.width - 40, 30), "기지 단말기", 22, TerminalStyle.Amber);
            if (IsHost)
                TerminalStyle.Text(new Rect(r.x + 28, r.y + 68, r.width - 56, 34), $"챕터 {Chapters[ChapterDirector.NextChapter - 1]}", 24, TerminalStyle.Green);
            string foot = Time.time < m_MessageUntil ? m_Message : IsHost ? "[F] 출발" : "방장이 출발하길 기다리는 중";
            TerminalStyle.Text(new Rect(r.x + 20, r.yMax - 46, r.width - 40, 34), foot, 20, TerminalStyle.Amber);
        }
    }
}
