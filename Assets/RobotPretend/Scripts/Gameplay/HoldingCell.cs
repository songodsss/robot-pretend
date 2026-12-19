using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 수용 케이지 (재포맷 대기). 경비 로봇에게 잡히면 여기 갇힌다.
    /// 시간이 지나도 저절로 풀리지 않고, 동료가 케이지 옆 패널에서 F를 눌러야 풀려난다.
    /// 모두 잡히면 체크포인트에서 다시 시작한다 (ChapterDirector).
    /// </summary>
    public class HoldingCell : MonoBehaviour
    {
        static readonly System.Collections.Generic.List<HoldingCell> s_List = new System.Collections.Generic.List<HoldingCell>();
        [Tooltip("어느 챕터의 것인가 (1부터)")]
        public int chapter = 1;
        /// <summary>지금 챕터의 것 (없으면 아무거나 첫 번째).</summary>
        public static HoldingCell Instance
        {
            get
            {
                int ch = ChapterDirector.Current;
                foreach (var x in s_List) if (x.chapter == ch) return x;
                return s_List.Count > 0 ? s_List[0] : null;
            }
        }

        [Tooltip("갇힌 플레이어가 놓이는 곳 (비우면 자기 위치)")]
        public Transform inside;
        [Tooltip("구출 패널 위치")]
        public Transform panel;
        [Tooltip("풀려난 플레이어가 나오는 곳")]
        public Transform releasePoint;
        public float panelRange = 1.8f;

        public Vector3 InsidePosition => inside != null ? inside.position : transform.position;
        public Vector3 ReleasePosition => releasePoint != null ? releasePoint.position : transform.position + transform.forward * 3f;

        void OnEnable() { s_List.Add(this); }
        void OnDisable() { s_List.Remove(this); }

        public bool IsNearPanel(Vector3 pos)
        {
            if (panel == null) return false;
            Vector3 d = panel.position - pos; d.y = 0f;
            return d.magnitude <= panelRange;
        }

        public static bool AnyoneDetained()
        {
            foreach (var p in RobotPlayer.All)
                if (p.Suspicion != null && p.Suspicion.IsDetained) return true;
            return false;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireCube(InsidePosition + Vector3.up, new Vector3(2.5f, 2f, 2.5f));
            if (panel != null) { Gizmos.color = Color.yellow; Gizmos.DrawWireSphere(panel.position, panelRange); }
        }
    }
}
