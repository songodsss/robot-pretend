using UnityEngine;

namespace RobotPretend
{
    /// <summary>재포맷 대기실. 경비 로봇에게 잡히면 여기로 끌려와 잠시 갇힌다.</summary>
    public class HoldingCell : MonoBehaviour
    {
        public static HoldingCell Instance { get; private set; }

        void Awake() { Instance = this; }

        void OnDrawGizmos()
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireCube(transform.position + Vector3.up, new Vector3(2.5f, 2f, 2.5f));
        }
    }
}
