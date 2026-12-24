using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 작업대. 앞에 서서 바라보며 화면에 뜬 순서대로 Q와 E를 누르면 "나사 조이기" 작업을 하는 척할 수 있다.
    /// 카메라 앞에서 제대로 작업하면 의심이 내려가고, 틀리면 오른다.
    /// </summary>
    public class Workstation : MonoBehaviour
    {
        public static readonly List<Workstation> All = new List<Workstation>();

        [Tooltip("작업대 앞으로 인정되는 거리 (m)")]
        public float radius = 1.5f;
        [Tooltip("작업 위치 (작업대 앞). 비우면 자기 위치")]
        public Transform standPoint;

        public Vector3 StandPosition => standPoint != null ? standPoint.position : transform.position;

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        public static Workstation FindNear(Vector3 pos)
        {
            foreach (var w in All)
            {
                Vector3 d = w.StandPosition - pos;
                if (Mathf.Abs(d.y) > 3f) continue; // 다른 층
                d.y = 0f;
                if (d.magnitude <= w.radius) return w;
            }
            return null;
        }

        /// <summary>이 플레이어가 앞에 서서 바라보고 있는 작업대 (없으면 null).</summary>
        public static Workstation FindFaced(RobotPlayer who)
        {
            foreach (var w in All)
            {
                Vector3 d = w.StandPosition - who.transform.position;
                if (Mathf.Abs(d.y) > 3f) continue; // 다른 층
                d.y = 0f;
                if (d.magnitude <= w.radius && who.IsFacing(w.transform.position)) return w;
            }
            return null;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.6f);
            Gizmos.DrawWireSphere(StandPosition, radius);
        }
    }
}
