using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 숨는 칸의 규칙 쪽. 지도 스레드가 세운 HideSpot(모양, inside/exit/hinge)마다 실행 중에 붙는다.
    /// 챕터 2부터 F로 들어가고 나온다. 한 칸에 한 명. 안에서는 문틈으로 밖이 보인다.
    /// 번호는 HideSpot 이름 순서라 모든 컴퓨터에서 같다. 누가 들어 있나는 플레이어의 SuspicionMeter가 들고 있다.
    /// </summary>
    public class HideLocker : MonoBehaviour
    {
        public static readonly List<HideLocker> All = new List<HideLocker>();
        public const int FromChapter = 4; // 은률 님: 챕터 2는 너무 빠르다 → 챕터 4 시작부터 (그 전엔 평범한 사물함)
        [Tooltip("씬 만들기가 매기는 번호 (모든 컴퓨터에서 같다)")]
        public int id;

        public HideSpot spot;

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() { All.Remove(this); }

        static int s_InitFrame = -1000;
        /// <summary>HideSpot마다 HideLocker를 붙이고 이름 순서로 번호를 매긴다 (한 번, 씬이 바뀌면 다시).</summary>
        public static void EnsureInit()
        {
            if (All.Count > 0 || Time.frameCount - s_InitFrame < 60) return;
            s_InitFrame = Time.frameCount;
            var spots = new List<HideSpot>(FindObjectsByType<HideSpot>(FindObjectsInactive.Exclude, FindObjectsSortMode.None));
            spots.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            for (int i = 0; i < spots.Count; i++)
            {
                var l = spots[i].GetComponent<HideLocker>();
                if (l == null) l = spots[i].gameObject.AddComponent<HideLocker>();
                l.spot = spots[i];
                l.id = i;
                if (spots[i].tell != null) spots[i].tell.enabled = false; // 빛 대신 로봇 시야 표시로 보인다
            }
        }

        public Vector3 InsidePosition => spot != null && spot.inside != null ? spot.inside.position + Vector3.up * 0.05f : transform.position + Vector3.up * 0.05f;
        public Vector3 FrontPosition => (spot != null && spot.exit != null ? spot.exit.position : transform.position + transform.forward * 0.9f) + Vector3.up * 0.1f;
        public float Yaw => transform.eulerAngles.y;

        public static HideLocker ById(int id)
        {
            EnsureInit();
            foreach (var l in All) if (l != null && l.id == id) return l;
            return null;
        }

        /// <summary>그 칸에 누가 들어 있나 (서버와 모든 컴퓨터).</summary>
        public RobotPlayer Occupant
        {
            get
            {
                foreach (var p in RobotPlayer.All)
                    if (p != null && p.Suspicion != null && p.Suspicion.HiddenIn == id) return p;
                return null;
            }
        }

        public static HideLocker FreeNear(Vector3 pos, float range = 1.8f)
        {
            if (ChapterDirector.Current < FromChapter) return null;
            EnsureInit();
            HideLocker best = null; float bd = range * range;
            foreach (var l in All)
            {
                if (l == null) continue;
                float d = (l.FrontPosition - pos).sqrMagnitude;
                if (d < bd && l.Occupant == null && !NightDoor.Sealed(l.transform.position, pos) && RobotPlayer.LooksAt(l.transform.position)) { bd = d; best = l; }
            }
            return best;
        }

        // ---- 경비가 열러 오는 칸 표시 (모든 컴퓨터): 문 위 빨간 불이 깜빡인다 ----
        GameObject m_Warn;
        void Update()
        {
            bool targeted = false;
            foreach (var g in GuardRobot.All) if (g != null && g.SearchLockerId == id) { targeted = true; break; }
            if (targeted && m_Warn == null)
            {
                m_Warn = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(m_Warn.GetComponent<Collider>());
                m_Warn.name = "SearchWarn";
                m_Warn.transform.SetParent(transform, false);
                m_Warn.transform.localPosition = new Vector3(0f, 2.3f, 0.3f);
                m_Warn.transform.localScale = Vector3.one * 0.22f;
                var r = m_Warn.GetComponent<Renderer>();
                r.material = new Material(r.sharedMaterial) { color = new Color(1f, 0.1f, 0.05f) };
                var l = m_Warn.AddComponent<Light>();
                l.color = new Color(1f, 0.15f, 0.1f); l.range = 4f; l.intensity = 2f;
            }
            if (!targeted && m_Warn != null) { Destroy(m_Warn); m_Warn = null; }
            if (m_Warn != null) m_Warn.SetActive(Mathf.Repeat(Time.time, 0.6f) < 0.35f);

            // 경비가 문 앞에 와 있으면 문이 열린다 (모든 컴퓨터)
            if (spot != null && spot.hinge != null)
            {
                bool open = false;
                foreach (var g in GuardRobot.All)
                    if (g != null && g.SearchLockerId == id && Vector3.Distance(g.transform.position, FrontPosition) < 1.6f) { open = true; break; }
                float target = open ? -105f : 0f;
                var e = spot.hinge.localEulerAngles;
                float cur = Mathf.DeltaAngle(0f, e.y);
                spot.hinge.localEulerAngles = new Vector3(e.x, Mathf.MoveTowards(cur, target, 260f * Time.deltaTime), e.z);
            }
        }
    }
}
