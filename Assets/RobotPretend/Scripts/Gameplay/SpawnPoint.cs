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

        void OnEnable() { s_All.Add(this); }
        void OnDisable() { s_All.Remove(this); }

        public static Transform Get(int playerIndex, bool lobby = false)
        {
            SpawnPoint fallback = null;
            int count = 0;
            foreach (var s in s_All) if (s.lobby == lobby) { count++; if (fallback == null) fallback = s; }
            if (count == 0) return lobby ? Get(playerIndex, false) : null;
            int wanted = playerIndex % count;
            foreach (var s in s_All)
                if (s.lobby == lobby && s.index == wanted) return s.transform;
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
