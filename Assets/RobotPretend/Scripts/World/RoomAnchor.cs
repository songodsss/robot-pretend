using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 한 장의 연결된 공장 맵에서 방 하나의 기준점.
    /// 이 컴포넌트가 붙은 "Room_&lt;id&gt;" 물체는 방 바닥 한가운데에 있다 (RoomLayoutBuilder.BuildInto 가 만든다).
    /// 게임 요소(부품, 카메라, 단서, 출구 등)는 이 기준점을 기준으로 놓는다.
    /// size: x = 가로, y = 높이, z = 세로 (미터).
    /// </summary>
    public class RoomAnchor : MonoBehaviour
    {
        public string id;
        public string displayName;
        public string floor;   // "B2", "B1", "1F", "2F", "3F", "R"
        public int act;        // 0 = 복도/계단 같은 통로
        public Vector3 size;
        public bool passage;   // 복도, 계단실, 승강기 같은 통로

        static readonly Dictionary<string, RoomAnchor> s_All = new Dictionary<string, RoomAnchor>();

        /// <summary>방 바닥 한가운데 (월드 좌표).</summary>
        public Vector3 Center => transform.position;

        /// <summary>방 바닥의 x, z 가 가장 작은 모서리 (월드 좌표). rooms.json 의 origin 과 같다.</summary>
        public Vector3 Corner => transform.position - new Vector3(size.x / 2f, 0f, size.z / 2f);

        /// <summary>가운데에서 (x, y, z) 만큼 떨어진 월드 좌표.</summary>
        public Vector3 Local(float x, float z, float y = 0f) => transform.position + new Vector3(x, y, z);

        /// <summary>모서리(rooms.json 좌표)에서 (x, y, z) 만큼 떨어진 월드 좌표.</summary>
        public Vector3 FromCorner(float x, float z, float y = 0f) => Corner + new Vector3(x, y, z);

        public bool Contains(Vector3 world, float margin = 0f)
        {
            var d = world - transform.position;
            return Mathf.Abs(d.x) <= size.x / 2f + margin && Mathf.Abs(d.z) <= size.z / 2f + margin
                   && d.y >= -margin && d.y <= size.y + margin;
        }

        void OnEnable() { if (!string.IsNullOrEmpty(id)) s_All[id] = this; }
        void OnDisable() { if (!string.IsNullOrEmpty(id) && s_All.TryGetValue(id, out var a) && a == this) s_All.Remove(id); }

        /// <summary>id 로 방 찾기. 실행 중이 아니어도(에디터) 씬을 뒤져서 찾는다.</summary>
        public static RoomAnchor Get(string id)
        {
            if (s_All.TryGetValue(id, out var a) && a != null) return a;
            foreach (var r in FindObjectsByType<RoomAnchor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (r.id == id) { s_All[id] = r; return r; }
            return null;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.6f);
            Gizmos.DrawWireCube(transform.position + Vector3.up * size.y / 2f, size);
        }
    }
}
