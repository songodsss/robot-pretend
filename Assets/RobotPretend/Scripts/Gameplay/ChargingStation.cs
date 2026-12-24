using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>충전소. 근처에 서 있으면 배터리가 찬다 (달리는 중에는 안 참).</summary>
    public class ChargingStation : MonoBehaviour
    {
        public static readonly List<ChargingStation> All = new List<ChargingStation>();

        public float radius = 1.6f;

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        public static bool IsNear(Vector3 pos)
        {
            foreach (var c in All)
            {
                Vector3 d = c.transform.position - pos;
                if (Mathf.Abs(d.y) > 3f) continue; // 다른 층
                d.y = 0f;
                if (d.magnitude <= c.radius) return true;
            }
            return false;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.2f, 1f, 1f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}
