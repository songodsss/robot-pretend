using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 튜토리얼 "뭐든 집어 봐" 연습용 나사 통. 내 작업대 위에 잠깐 생기고, F로 집었다가 F로 내려놓는다.
    /// 이 컴퓨터에만 있다 (네트워크 없음). 진짜 탈출 부품(Part)과 달라서 개수나 의심에 영향을 주지 않고, 튜토리얼이 끝나면 사라진다.
    /// </summary>
    public class TutorialItem : MonoBehaviour
    {
        static TutorialItem s_Instance;

        public static bool IsHeld => s_Instance != null && s_Instance.m_Held;
        /// <summary>한 번 집었다가 다시 내려놓았는가.</summary>
        public static bool WasPutDown => s_Instance != null && s_Instance.m_PutDown;
        public static Vector3? Position => s_Instance != null ? s_Instance.transform.position : (Vector3?)null;

        bool m_Held, m_PutDown;
        Vector3 m_Home;

        /// <summary>작업대 위, 서는 자리에서 손이 닿는 쪽에 놓는다.</summary>
        public static void Spawn(Workstation bench)
        {
            Remove();
            if (bench == null) return;
            Vector3 toStand = bench.StandPosition - bench.transform.position; toStand.y = 0f;
            Vector3 side = Vector3.Cross(Vector3.up, toStand.normalized);
            Vector3 at = bench.StandPosition - toStand * 0.8f - side * 0.12f;
            float floor = bench.transform.position.y;
            // 작업대 윗면을 찾는다. 윗선반이나 다른 물건에 걸리면 보통 작업대 높이로
            float top = floor + 0.95f;
            if (Physics.Raycast(new Vector3(at.x, floor + 1.35f, at.z), Vector3.down, out var hit, 0.85f, ~0, QueryTriggerInteraction.Ignore) && hit.point.y > floor + 0.75f) top = hit.point.y;

            var go = new GameObject("TutorialItem");
            s_Instance = go.AddComponent<TutorialItem>();
            s_Instance.m_Home = new Vector3(at.x, top + 0.07f, at.z);
            go.transform.position = s_Instance.m_Home;
            Shape(go.transform, PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.14f, 0.07f, 0.14f), MaterialUtil.CreateLit(new Color(0.72f, 0.47f, 0.1f), 0.35f));
            Shape(go.transform, PrimitiveType.Cylinder, new Vector3(0f, 0.062f, 0f), new Vector3(0.15f, 0.01f, 0.15f), MaterialUtil.CreateLit(new Color(0.3f, 0.3f, 0.32f), 0.5f, 0.6f));
            Shape(go.transform, PrimitiveType.Cylinder, new Vector3(0f, -0.02f, 0f), new Vector3(0.144f, 0.012f, 0.144f), MaterialUtil.CreateEmissive(new Color(0.3f, 0.85f, 1f), 1.6f));
        }

        static void Shape(Transform parent, PrimitiveType type, Vector3 pos, Vector3 size, Material mat)
        {
            var g = GameObject.CreatePrimitive(type);
            var col = g.GetComponent<Collider>();
            col.enabled = false;
            Destroy(col);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localScale = size;
            g.GetComponent<Renderer>().sharedMaterial = mat;
        }

        public static void Remove()
        {
            if (s_Instance != null) Destroy(s_Instance.gameObject);
            s_Instance = null;
        }

        void OnDestroy() { if (s_Instance == this) s_Instance = null; }

        static bool InReach(RobotPlayer who)
        {
            if (s_Instance == null || who == null || who.IsBot || who != RobotPlayer.Local) return false;
            Vector3 d = s_Instance.m_Home - who.transform.position; d.y = 0f;
            return d.magnitude <= who.interactRange && who.IsFacing(s_Instance.m_Home);
        }

        /// <summary>F: 집거나 내려놓는다. 이 통을 만졌으면 true.</summary>
        public static bool TryUse(RobotPlayer who)
        {
            if (s_Instance == null || who == null || who.IsBot || who != RobotPlayer.Local) return false;
            if (s_Instance.m_Held)
            {
                s_Instance.m_Held = false;
                s_Instance.m_PutDown = true;
                s_Instance.transform.SetPositionAndRotation(s_Instance.m_Home, Quaternion.identity);
                return true;
            }
            if (!InReach(who)) return false;
            s_Instance.m_Held = true;
            return true;
        }

        /// <summary>화면 가운데 안내. 할 말이 없으면 null.</summary>
        public static string Hint(RobotPlayer who)
        {
            if (s_Instance == null || who == null || who.IsBot) return null;
            if (s_Instance.m_Held) return "[F] 내려놓기";
            return InReach(who) ? "[F] 나사 통 집기" : null;
        }

        void LateUpdate()
        {
            if (!m_Held) return;
            var cam = Camera.main;
            if (cam == null) return;
            transform.SetPositionAndRotation(cam.transform.TransformPoint(0f, -0.23f, 0.66f), Quaternion.Euler(0f, cam.transform.eulerAngles.y, 0f));
        }
    }
}
