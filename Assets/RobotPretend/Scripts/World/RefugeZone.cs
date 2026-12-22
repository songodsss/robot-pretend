using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 임시 은신처 (챕터 9~10, 드론 격납고 구석 등). 반전 뒤에 비밀기지처럼 쉬는 곳:
    /// 보이지 않으면 의심과 기록이 내려가고, charger가 있으면 그 자리가 충전소가 된다. AI 동료도 그 챕터에서는 여기서 쉰다.
    /// 지도 스레드가 "Refuge_..." 물체에 붙인다. 크기는 로컬 상자 (피벗 = 바닥 가운데). 지우면 비밀기지로 돌아간다.
    /// </summary>
    public class RefugeZone : MonoBehaviour
    {
        public static readonly List<RefugeZone> All = new List<RefugeZone>();
        [Tooltip("이 챕터부터 쓴다 (그 전 챕터에서는 그냥 방 구석)")]
        public int fromChapter = 9;
        [Tooltip("폭(X) · 높이(Y) · 깊이(Z), 미터")]
        public Vector3 size = new Vector3(5f, 3f, 4f);
        [Tooltip("충전소 자리 (없으면 충전 없음)")]
        public Transform charger;

        void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
            if (charger != null && charger.GetComponent<ChargingStation>() == null) charger.gameObject.AddComponent<ChargingStation>().radius = 1.7f;
        }
        void OnDisable() { All.Remove(this); }

        public bool Active => ChapterDirector.Current >= fromChapter && ChapterDirector.Current != ChapterDirector.TestChapter;

        public bool Contains(Vector3 world)
        {
            Vector3 l = transform.InverseTransformPoint(world);
            return Mathf.Abs(l.x) <= size.x * 0.5f && Mathf.Abs(l.z) <= size.z * 0.5f && l.y >= -0.5f && l.y <= size.y;
        }

        /// <summary>지금 챕터에서 쓰는 은신처 중 가장 가까운 곳 (없으면 null).</summary>
        public static RefugeZone NearestActive(Vector3 pos)
        {
            RefugeZone best = null; float bd = float.MaxValue;
            foreach (var r in All)
            {
                if (r == null || !r.Active) continue;
                float d = (r.transform.position - pos).sqrMagnitude;
                if (d < bd) { bd = d; best = r; }
            }
            return best;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.7f, 0.3f, 0.5f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(new Vector3(0f, size.y * 0.5f, 0f), size);
        }
    }
}
