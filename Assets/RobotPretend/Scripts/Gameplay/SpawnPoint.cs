using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>플레이어 시작 위치. index 0이 호스트, 1이 첫 번째 손님 ...</summary>
    public class SpawnPoint : MonoBehaviour
    {
        static readonly List<SpawnPoint> s_All = new List<SpawnPoint>();

        public int index;
        [Tooltip("숨은 기지(로비)의 시작 위치인가")]
        public bool lobby;
        [Tooltip("어느 챕터의 시작 위치인가 (로비는 무시)")]
        public int chapter = 1;

        void OnEnable() { s_All.Add(this); }
        void OnDisable() { s_All.Remove(this); }

        public static Transform Get(int playerIndex, bool lobby = false)
        {
            int ch = ChapterDirector.Current;
            bool Match(SpawnPoint s) => s.lobby == lobby && (lobby || s.chapter == ch);
            SpawnPoint fallback = null;
            int count = 0;
            foreach (var s in s_All) if (Match(s)) { count++; if (fallback == null) fallback = s; }
            if (count == 0)
            {
                if (lobby) return Get(playerIndex, false);
                foreach (var s in s_All) if (!s.lobby) return s.transform; // 이 챕터 자리가 없으면 아무 데나
                return null;
            }
            int wanted = playerIndex % count;
            foreach (var s in s_All)
                if (Match(s) && s.index == wanted) return s.transform;
            return fallback.transform;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireCube(transform.position + Vector3.up * 0.9f, new Vector3(0.6f, 1.8f, 0.6f));
            Gizmos.DrawLine(transform.position + Vector3.up, transform.position + Vector3.up + transform.forward);
        }
    }
}
