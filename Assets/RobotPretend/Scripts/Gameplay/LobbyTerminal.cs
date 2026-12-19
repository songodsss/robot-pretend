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
            "6 · 검문소", "7 · 오르도의 기억", "8 · 슈트 아래", "9 · 방송탑", "10 · 열쇠 목소리",
        };
        public int unlockedChapters = 1;

        float m_MessageUntil;
        string m_Message;

        void OnEnable() { s_All.Add(this); }
        void OnDisable() { s_All.Remove(this); }

        public static LobbyTerminal FindNear(Vector3 pos)
        {
            var director = ChapterDirector.Instance;
            if (director == null || !director.IsSpawned || !director.IsInLobby) return null;
            foreach (var t in s_All)
                if (Vector3.Distance(t.transform.position, pos) <= t.range) return t;
            return null;
        }

        static bool IsHost => NetworkManager.Singleton != null && NetworkManager.Singleton.IsHost;

        public string GetHint() => IsHost ? "[F] 챕터 1 · 깨어남 출발" : "[F] 단말기 보기 (출발은 방장만)";

        public void Use(RobotPlayer player)
        {
            if (!IsHost)
            {
                m_Message = "출발은 방장만 할 수 있어요.";
                m_MessageUntil = Time.time + 2.5f;
                return;
            }
            if (ChapterDirector.Instance != null) ChapterDirector.Instance.StartChapterRpc(1);
        }

        void OnGUI()
        {
            var me = RobotPlayer.Local;
            if (me == null || FindNear(me.transform.position) != this) return;

            float scale = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float w = Screen.width / scale;
            var r = new Rect(w - 470, 200, 440, 520);
            TerminalStyle.Panel(r);
            TerminalStyle.Text(new Rect(r.x + 20, r.y + 14, r.width - 40, 30), "기지 단말기 :: 챕터 선택", 22, TerminalStyle.Amber);
            float y = r.y + 56;
            for (int i = 0; i < Chapters.Length; i++)
            {
                bool open = i < unlockedChapters;
                string line = open ? $"▶ 챕터 {Chapters[i]}" : $"■ 챕터 {i + 1} · 잠김";
                TerminalStyle.Text(new Rect(r.x + 28, y, r.width - 56, 34), line, 20, open ? TerminalStyle.Green : TerminalStyle.Dim);
                y += 40;
            }
            string foot = IsHost ? "[F] 출발" : "방장이 출발하길 기다리는 중";
            if (Time.time < m_MessageUntil) foot = m_Message;
            TerminalStyle.Text(new Rect(r.x + 20, r.yMax - 46, r.width - 40, 34), foot, 20, TerminalStyle.Amber);
        }
    }
}
