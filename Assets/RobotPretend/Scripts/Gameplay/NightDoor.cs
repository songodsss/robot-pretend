using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 밤(절전 시간)에만 열리는 문. 전기로 잠그는 문이라 공장이 절전에 들어가면 풀리고, 아침 벨이 울리면 다시 잠긴다.
    /// 안쪽에서는 언제든 열린다 (안에 있던 사람이 갇히지 않게). 시각과 위치만 보므로 모든 화면에서 같다.
    /// 경비는 이 방을 순찰하지 않는다. 들어가는 모습을 봤거나 안에서 큰 소리가 났을 때만 확인하러 들어온다.
    /// 물체의 앞(+Z)이 방 안쪽을 향한다.
    /// </summary>
    public class NightDoor : MonoBehaviour
    {
        [Tooltip("이 챕터부터 밤에 열린다")]
        public int chapter = 2;
        public Transform door;
        public Collider blocker;
        public float openHeight = 2.35f;
        public float speed = 2.6f;
        [Tooltip("문 위 불빛: 잠기면 빨강, 열리면 초록")]
        public Light lamp;
        [Tooltip("방 크기 (가로, 깊이). 안에 사람이 있는지 볼 때 쓴다")]
        public Vector2 room = new Vector2(4f, 3.6f);

        const float HandleRange = 1.7f, LookSeconds = 5f;

        Vector3 m_Closed;
        float m_Open;
        readonly HashSet<ulong> m_Inside = new HashSet<ulong>();

        void Start()
        {
            if (door != null) m_Closed = door.localPosition;
        }

        /// <summary>문에서 안쪽으로 들어온 거리 (방 옆이나 위아래로 벗어나면 -1).</summary>
        float Depth(Vector3 pos)
        {
            var p = transform.InverseTransformPoint(pos);
            return Mathf.Abs(p.x) <= room.x / 2f && p.y > -1f && p.y < 3f && p.z <= room.y + 0.3f ? p.z : -1f;
        }

        bool HandleUsed()
        {
            foreach (var p in RobotPlayer.All)
            {
                if (p == null) continue;
                float z = Depth(p.transform.position);
                if (z > -0.45f && z < HandleRange && Mathf.Abs(transform.InverseTransformPoint(p.transform.position).x) < 1.3f && (z > 0f || m_Open > 0.5f)) return true;
            }
            foreach (var g in GuardRobot.All)
                if (g != null && Depth(g.transform.position) is float d && d > -0.45f && (d > 0f || m_Open > 0.5f)) return true;
            return false;
        }

        void Update()
        {
            bool night = ChapterDirector.IsNight && ChapterDirector.Current >= chapter;
            bool open = night || HandleUsed();
            m_Open = Mathf.MoveTowards(m_Open, open ? 1f : 0f, Time.deltaTime * speed / Mathf.Max(0.1f, openHeight));
            if (door != null) door.localPosition = m_Closed + Vector3.up * openHeight * m_Open;
            if (blocker != null) blocker.enabled = m_Open < 0.75f;
            if (lamp != null) lamp.color = open ? new Color(0.3f, 1f, 0.45f) : new Color(1f, 0.2f, 0.12f);
            ServerWatchEntry(night);
        }

        /// <summary>서버: 들어가는 순간을 경비가 봤으면 안까지 확인하러 온다.</summary>
        void ServerWatchEntry(bool night)
        {
            var d = ChapterDirector.Instance;
            if (d == null || !d.IsSpawned || !d.IsServer) return;
            if (!night) { m_Inside.Clear(); return; }
            foreach (var p in RobotPlayer.All)
            {
                if (p == null) continue;
                if (Depth(p.transform.position) < 0.2f) { m_Inside.Remove(p.PlayerId); continue; }
                if (!m_Inside.Add(p.PlayerId) || !p.CanAct) continue;
                foreach (var g in GuardRobot.All)
                    if (g != null && g.eye != null && g.IsActiveChapter && g.eye.CanSee(p))
                        g.ServerInvestigate(transform.TransformPoint(0f, 0f, room.y * 0.5f), LookSeconds);
            }
        }
    }
}
