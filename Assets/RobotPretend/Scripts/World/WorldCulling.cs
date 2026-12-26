using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 최적화: 공장 전체가 한 씬이라 멀리 있는 방의 벽, 소품, 불빛까지 매 프레임 그리고 있었다.
    /// 시작할 때 움직이지 않는 렌더러와 불빛을 모아 두고, 카메라에서 먼 것은 끈다.
    /// - 렌더러는 forceRenderingOff만 쓴다 (다른 스크립트가 쓰는 enabled는 건드리지 않음)
    /// - 불빛은 이 스크립트가 끈 것만 다시 켠다. 컷신 중엔 손대지 않는다
    /// - 로봇, 부품, 문처럼 움직이는 것(스크립트가 달린 것)은 빼고, 처음 위치의 경계 상자로 판단한다
    /// 한 번에 일부씩 나눠서 검사해서 한 프레임에 몰리지 않는다.
    /// </summary>
    public class WorldCulling : MonoBehaviour
    {
        [Tooltip("이보다 수평으로 멀면 끈다 (m)")] public float horizontal = 48f;
        [Tooltip("이보다 위아래로 멀면 끈다 (m). 높은 곳(옥상, 방송탑)에선 위아래 기준을 쓰지 않는다")] public float vertical = 15f;
        public float highViewY = 26f;
        [Tooltip("불빛은 이 거리 안에서만 켠다 (m)")] public float lightRange = 36f;
        public int checksPerFrame = 1500;

        struct Item { public Renderer r; public Bounds b; }
        struct LightItem { public Light l; public Vector3 p; public float range; }

        readonly List<Item> m_Items = new List<Item>();
        readonly List<LightItem> m_Lights = new List<LightItem>();
        readonly HashSet<Light> m_CulledLights = new HashSet<Light>();
        int m_Cursor, m_LightCursor;

        void Start()
        {
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r is SkinnedMeshRenderer) continue;
                if (IsDynamic(r.transform)) continue;
                m_Items.Add(new Item { r = r, b = r.bounds });
            }
            foreach (var l in GetComponentsInChildren<Light>(true))
            {
                if (l.type == LightType.Directional || IsDynamic(l.transform)) continue;
                m_Lights.Add(new LightItem { l = l, p = l.transform.position, range = l.range });
            }
            Debug.Log($"[최적화] 거리로 끄는 렌더러 {m_Items.Count}개, 불빛 {m_Lights.Count}개");
        }

        static bool IsDynamic(Transform t)
        {
            for (var p = t; p != null; p = p.parent)
            {
                if (p.name == "Backdrop") return true; // 바깥 풍경은 원래 멀리 있다 (맵 스레드)
                if (p.GetComponent<Rigidbody>() != null) return true;
                if (p.GetComponent<Unity.Netcode.NetworkObject>() != null) return true;
                if (p.GetComponent<NpcWorker>() != null || p.GetComponent<Part>() != null) return true;
                if (p.GetComponent<StairLock>() != null || p.GetComponent<TimedShutter>() != null || p.GetComponent<NightDoor>() != null || p.GetComponent<KeyDoor>() != null || p.GetComponent<SealedUntil>() != null || p.GetComponent<RepairSpot>() != null || p.GetComponent<ParkedLift>() != null || p.GetComponent<TramCar>() != null) return true;
                if (p.GetComponent<SecurityCamera>() != null || p.GetComponent<SearchLight>() != null || p.GetComponent<LateFixture>() != null || p.GetComponent<OrdoCore>() != null) return true;
                if (p.GetComponent<PaintMist>() != null || p.GetComponent<ScanBeam>() != null || p.GetComponent<GuardRobot>() != null) return true;
                if (p.GetComponent<RoomAnchor>() != null || p.GetComponent<WorldCulling>() != null) return false; // 방 뿌리까지 왔으면 고정물
            }
            return false;
        }

        bool Far(Vector3 cam, Bounds b, float h)
        {
            Vector3 c = b.ClosestPoint(cam);
            float dx = c.x - cam.x, dz = c.z - cam.z;
            if (dx * dx + dz * dz > h * h) return true;
            if (cam.y < highViewY && Mathf.Abs(c.y - cam.y) > vertical) return true;
            return false;
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 p = cam.transform.position;

            int n = Mathf.Min(checksPerFrame, m_Items.Count);
            for (int i = 0; i < n; i++)
            {
                if (m_Cursor >= m_Items.Count) m_Cursor = 0;
                var it = m_Items[m_Cursor++];
                if (it.r == null) continue;
                bool off = Far(p, it.b, horizontal);
                if (it.r.forceRenderingOff != off) it.r.forceRenderingOff = off;
            }

            if (CutscenePlayer.Playing) return;
            int ln = Mathf.Min(200, m_Lights.Count);
            for (int i = 0; i < ln; i++)
            {
                if (m_LightCursor >= m_Lights.Count) m_LightCursor = 0;
                var li = m_Lights[m_LightCursor++];
                if (li.l == null) continue;
                var b = new Bounds(li.p, Vector3.one * (li.range * 0.5f));
                bool off = Far(p, b, lightRange);
                if (off && li.l.enabled) { li.l.enabled = false; m_CulledLights.Add(li.l); }
                else if (!off && m_CulledLights.Remove(li.l)) li.l.enabled = true;
            }
        }
    }
}
