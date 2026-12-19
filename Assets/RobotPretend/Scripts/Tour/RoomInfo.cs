using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 방 디자인 씬에서 방 하나의 정보. 방 생성 메뉴가 붙인다.
    /// 둘러보기(RoomTour)가 지금 어느 방에 있는지 알아내서 이름, 설명, 분위기(안개/주변광)를 바꾼다.
    /// </summary>
    public class RoomInfo : MonoBehaviour
    {
        public string roomId;
        public string displayName;
        public int act = 1;
        public string floorLabel;
        [TextArea] public string note;
        public Vector3 size = new Vector3(10, 5, 10);   // x 폭, y 높이, z 깊이 (로컬 0..size)
        public Vector3 spawnLocal = new Vector3(1, 0.1f, 1);
        public bool outdoor;
        public bool showInList = true;   // 복도·계단실은 목록에 안 보인다
        public bool hasFog;
        public Color fogColor = Color.gray;
        public bool hasAmbient;
        public Color ambient = new Color(0.4f, 0.4f, 0.45f);

        public bool Contains(Vector3 world)
        {
            Vector3 p = world - transform.position;
            return p.x >= -0.5f && p.x <= size.x + 0.5f && p.z >= -0.5f && p.z <= size.z + 0.5f && p.y >= -1f && p.y <= size.y + 1f;
        }

        public Vector3 SpawnWorld => transform.position + spawnLocal;

        void OnDrawGizmos()
        {
            Gizmos.color = outdoor ? new Color(0.4f, 0.6f, 1f, 0.6f) : new Color(1f, 0.8f, 0.2f, 0.6f);
            Gizmos.DrawWireCube(transform.position + size * 0.5f, size);
        }
    }
}
