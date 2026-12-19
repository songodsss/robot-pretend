using UnityEngine;

namespace RobotPretend
{
    /// <summary>점호 때 서야 하는 자리 (조립 라인 가운데 통로). 이 상자 안에 있으면 된다.</summary>
    public class RollCallZone : MonoBehaviour
    {
        public static RollCallZone Instance { get; private set; }
        public Vector3 size = new Vector3(22f, 3f, 3.2f);

        void OnEnable() { Instance = this; }
        void OnDisable() { if (Instance == this) Instance = null; }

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
