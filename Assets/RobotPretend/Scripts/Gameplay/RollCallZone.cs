using UnityEngine;

namespace RobotPretend
{
    /// <summary>점호 때 서야 하는 자리 (챕터 1은 조립홀 북쪽 빈터의 노란 줄). 이 상자 안에 있으면 된다.</summary>
    public class RollCallZone : MonoBehaviour
    {
        static readonly System.Collections.Generic.List<RollCallZone> s_List = new System.Collections.Generic.List<RollCallZone>();
        [Tooltip("어느 챕터의 것인가 (1부터)")]
        public int chapter = 1;
        /// <summary>지금 챕터의 것 (없으면 null).</summary>
        public static RollCallZone Instance
        {
            get
            {
                int ch = ChapterDirector.Current;
                foreach (var x in s_List) if (x.chapter == ch) return x;
                return null; // 이 챕터에 없으면 없음
            }
        }
        public Vector3 size = new Vector3(22f, 3f, 3.2f);
        [Tooltip("0이 아니면: 이 챕터부터 계속 쓰는 추가 점호 자리 (트램 정류장 옆 작업 구역)")]
        public int fromChapter;

        /// <summary>지금 챕터에서 점호로 인정되는 자리 중 가장 가까운 것 (없으면 null).</summary>
        public static RollCallZone Nearest(Vector3 p)
        {
            int ch = ChapterDirector.Current;
            RollCallZone best = null; float bd = float.MaxValue;
            foreach (var x in s_List)
            {
                if (x == null || !(x.chapter == ch || (x.fromChapter > 0 && ch >= x.fromChapter))) continue;
                float d = (x.transform.position - p).sqrMagnitude + Mathf.Abs(x.transform.position.y - p.y) * 400f; // 다른 층은 멀게
                if (d < bd) { bd = d; best = x; }
            }
            return best;
        }

        /// <summary>지금 챕터에서 점호로 인정되는 자리 어디든 안에 있는가.</summary>
        public static bool AnyContains(Vector3 p)
        {
            int ch = ChapterDirector.Current;
            foreach (var x in s_List)
                if ((x.chapter == ch || (x.fromChapter > 0 && ch >= x.fromChapter)) && x.Contains(p)) return true;
            return false;
        }

        /// <summary>지금 챕터에 점호 자리가 하나라도 있는가.</summary>
        public static bool AnyActive
        {
            get
            {
                int ch = ChapterDirector.Current;
                foreach (var x in s_List) if (x.chapter == ch || (x.fromChapter > 0 && ch >= x.fromChapter)) return true;
                return false;
            }
        }

        /// <summary>이 자리 안에서 p에 가장 가까운 바닥 점 (가장자리에서 조금 안쪽).</summary>
        public Vector3 ClosestPoint(Vector3 p)
        {
            Vector3 l = transform.InverseTransformPoint(p);
            float hx = Mathf.Max(0f, size.x / 2f - 0.6f), hz = Mathf.Max(0f, size.z / 2f - 0.6f);
            return transform.TransformPoint(new Vector3(Mathf.Clamp(l.x, -hx, hx), 0f, Mathf.Clamp(l.z, -hz, hz)));
        }

        void OnEnable() { s_List.Add(this); }
        void OnDisable() { s_List.Remove(this); }

        public bool Contains(Vector3 p)
        {
            Vector3 local = transform.InverseTransformPoint(p);
            return Mathf.Abs(local.x) <= size.x / 2 && Mathf.Abs(local.z) <= size.z / 2 && local.y > -1f && local.y < size.y;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.3f, 0.3f, 0.6f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(Vector3.up * size.y / 2, size);
        }
    }
}
