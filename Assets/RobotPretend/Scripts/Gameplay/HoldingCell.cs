using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 수용 케이지 (재세뇌 대기). 경비 로봇에게 잡히면 여기 갇힌다.
    /// 시간이 지나도 저절로 풀리지 않고, 동료가 케이지 옆 패널에서 F를 눌러야 풀려난다.
    /// 모두 잡히면 체크포인트에서 다시 시작한다 (ChapterDirector).
    /// </summary>
    public class HoldingCell : MonoBehaviour
    {
        static readonly System.Collections.Generic.List<HoldingCell> s_List = new System.Collections.Generic.List<HoldingCell>();
        [Tooltip("어느 챕터의 것인가 (1부터)")]
        public int chapter = 1;
        [Tooltip("0보다 크면 chapter부터 이 챕터까지 같은 칸을 쓴다 (이어진 공장의 수용소)")]
        public int toChapter = 0;
        [Tooltip("이 챕터들에서도 같은 칸을 쓴다 (범위 밖)")]
        public int[] extraChapters;
        [Tooltip("반전 전: 고장 난 유닛이 재점검을 기다리는 정비실")]
        public bool beforeTwist;
        [Tooltip("반전 뒤: 사람인 걸 안 오르도가 바로 보내는 지하 재세뇌실")]
        public bool afterTwist;
        [Tooltip("재점검을 못 받은 유닛을 밤에 옮겨 오는 칸 (갇히는 곳은 아님)")]
        public bool nightReset;
        [Tooltip("화면에 보여 줄 장소 이름")]
        public string place = "정비실";
        bool Covers(int ch) => !nightReset && !(beforeTwist && ChapterDirector.Fugitive) && !(afterTwist && !ChapterDirector.Fugitive) && CoversChapter(ch);
        bool CoversChapter(int ch) => ch == chapter || (extraChapters != null && System.Array.IndexOf(extraChapters, ch) >= 0) || (toChapter > 0 && ch >= chapter && ch <= toChapter);
        /// <summary>지금 챕터의 것 (없으면 null).</summary>
        public static HoldingCell Instance
        {
            get
            {
                int ch = ChapterDirector.Current;
                foreach (var x in s_List) if (x.Covers(ch)) return x;
                return null; // 이 챕터에 없으면 없음
            }
        }

        /// <summary>밤에 재세뇌되는 칸 (없으면 null).</summary>
        public static HoldingCell NightReset { get { foreach (var x in s_List) if (x.nightReset) return x; return null; } }

        [Tooltip("갇힌 플레이어가 놓이는 곳 (비우면 자기 위치)")]
        public Transform inside;
        [Tooltip("구출 패널 위치")]
        public Transform panel;
        [Tooltip("풀려난 플레이어가 나오는 곳")]
        public Transform releasePoint;
        public float panelRange = 1.8f;
        [Tooltip("0보다 크면 재세뇌실 (2막): 이 시간(초) 안에 동료가 비상 정지를 누르지 않으면 모두 체크포인트로")]
        public float reformatSeconds = 0f;
        public bool IsReformatLine => reformatSeconds > 0f;
        /// <summary>재세뇌까지 실제 시간: 멀리 떨어진 챕터에서도 걸어서 구하러 올 수 있게 거리만큼 늘린다.</summary>
        public float LimitSeconds
        {
            get
            {
                var ex = ExitZone.Instance;
                if (ex == null) return reformatSeconds;
                return Mathf.Max(reformatSeconds, Vector3.Distance(ex.transform.position, transform.position) * 1.8f / 2.2f * 1.4f);
            }
        }

        public Vector3 InsidePosition => inside != null ? inside.position : transform.position;
        public Vector3 ReleasePosition => releasePoint != null ? releasePoint.position : transform.position + transform.forward * 3f;

        void OnEnable() { s_List.Add(this); }
        void OnDisable() { s_List.Remove(this); }

        public bool IsNearPanel(Vector3 pos)
        {
            if (panel == null) return false;
            Vector3 d = panel.position - pos;
            if (Mathf.Abs(d.y) > 3f) return false; // 다른 층
            d.y = 0f;
            return d.magnitude <= panelRange && RobotPlayer.LooksAt(panel.position);
        }

        /// <summary>어느 챕터의 것이든 수용 칸 안쪽인가.</summary>
        public static bool AnyHolds(Vector3 pos, float radius = 3.5f)
        {
            foreach (var x in s_List)
                if ((x.InsidePosition - pos).sqrMagnitude < radius * radius) return true;
            return false;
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
