using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 탈출 장치 조립 지점. 부품을 이 안에 내려놓으면 납품되고,
    /// 다 모이면 안에 서 있는 동안 조립이 진행된다 (ChapterDirector 참고).
    /// </summary>
    public class ExitZone : MonoBehaviour
    {
        static readonly System.Collections.Generic.List<ExitZone> s_List = new System.Collections.Generic.List<ExitZone>();
        [Tooltip("어느 챕터의 것인가 (1부터)")]
        public int chapter = 1;
        /// <summary>지금 챕터의 것 (없으면 아무거나 첫 번째).</summary>
        public static ExitZone Instance
        {
            get
            {
                int ch = ChapterDirector.Current;
                foreach (var x in s_List) if (x.chapter == ch) return x;
                return s_List.Count > 0 ? s_List[0] : null;
            }
        }

        public Vector3 size = new Vector3(4f, 3f, 4f);
        [Tooltip("납품된 부품이 놓일 자리 (비우면 자동 배치)")]
        public Transform[] slots;

        void OnEnable() { s_List.Add(this); }
        void OnDisable() { s_List.Remove(this); }

        public bool Contains(Vector3 worldPos)
        {
            Vector3 local = transform.InverseTransformPoint(worldPos);
            return Mathf.Abs(local.x) <= size.x * 0.5f && local.y >= -0.5f && local.y <= size.y && Mathf.Abs(local.z) <= size.z * 0.5f;
        }

        public Vector3 GetSlotPosition(int index)
        {
            if (slots != null && slots.Length > 0) return slots[Mathf.Clamp(index, 0, slots.Length - 1)].position;
            float x = (index - 1) * 1.2f;
            return transform.TransformPoint(new Vector3(x, 0f, size.z * 0.25f));
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.5f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(new Vector3(0f, size.y * 0.5f, 0f), size);
        }
    }
}
