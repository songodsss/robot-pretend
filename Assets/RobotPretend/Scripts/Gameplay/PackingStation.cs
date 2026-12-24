using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 포장대. 훔친 부품을 들고 와서 F를 누르면 운반 상자에 담긴다.
    /// 상자에 담긴 부품은 평범한 화물처럼 보여서, 운반 교대 시간엔 들고 다녀도 의심받지 않는다.
    /// </summary>
    public class PackingStation : MonoBehaviour
    {
        public static readonly List<PackingStation> All = new List<PackingStation>();
        public float range = 1.9f;

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        public static PackingStation FindNear(Vector3 pos)
        {
            PackingStation best = null;
            float bestDist = float.MaxValue;
            foreach (var s in All)
            {
                if (s == null) continue;
                Vector3 d = s.transform.position - pos;
                if (Mathf.Abs(d.y) > 1.6f) continue;
                d.y = 0f;
                float dist = d.magnitude;
                if (dist < s.range && dist < bestDist && RobotPlayer.LooksAt(s.transform.position)) { bestDist = dist; best = s; }
            }
            return best;
        }
    }
}
