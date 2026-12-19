using UnityEngine;

namespace RobotPretend
{
    /// <summary>점호 때 서야 하는 자리 (조립 라인 가운데 통로). 이 상자 안에 있으면 된다.</summary>
    public class RollCallZone : MonoBehaviour
    {
        static readonly System.Collections.Generic.List<RollCallZone> s_List = new System.Collections.Generic.List<RollCallZone>();
        [Tooltip("어느 챕터의 것인가 (1부터)")]
        public int chapter = 1;
        /// <summary>지금 챕터의 것 (없으면 아무거나 첫 번째).</summary>
        public static RollCallZone Instance
        {
            get
            {
                int ch = ChapterDirector.Current;
                foreach (var x in s_List) if (x.chapter == ch) return x;
                return s_List.Count > 0 ? s_List[0] : null;
            }
        }
        public Vector3 size = new Vector3(22f, 3f, 3.2f);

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
