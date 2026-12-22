using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 1층 남쪽 화물 트램 (생산동 ↔ 마당 ↔ 물류동 ↔ 관리동). 위치는 GameClock으로 계산하니 모든 컴퓨터에서 똑같다.
    /// 정류장마다 dwellSeconds 서고, 사이는 speed m/s로 오간다 (왕복). unlockChapter 전에는 생산동 정류장에 서 있다.
    /// 탄 사람은 차와 같이 움직이고 (RobotPlayer가 CarryVelocity를 더한다), 트램 위는 "운반 교대"처럼 짐을 날라도 된다.
    /// 대신 카메라에 보이는데 차 안에서 걸어 다니면 의심이 오른다 (로봇은 가만히 탄다).
    /// </summary>
    public class TramCar : MonoBehaviour
    {
        public static TramCar Instance { get; private set; }

        public float[] stopsX = { 10f, 60f, 100f, 142f };
        public float speed = 7f;
        public float dwellSeconds = 6f;
        public int unlockChapter = 4;
        [Tooltip("차 바닥 크기 (x 길이, z 폭)")]
        public Vector2 floorSize = new Vector2(6f, 2.2f);

        float m_Y, m_Z;
        Vector3 m_Velocity;

        void Awake() { Instance = this; m_Y = transform.position.y; m_Z = transform.position.z; }
        void OnDestroy() { if (Instance == this) Instance = null; }

        public bool Unlocked => ChapterDirector.Current >= unlockChapter;
        public Vector3 Velocity => m_Velocity;
        public bool Moving => m_Velocity.sqrMagnitude > 0.01f;

        /// <summary>지금 시각에 차가 있을 x (정류장에 서 있으면 그 x).</summary>
        public float XAt(double t)
        {
            if (!Unlocked || stopsX == null || stopsX.Length < 2) return stopsX != null && stopsX.Length > 0 ? stopsX[0] : transform.position.x;
            // 왕복: 0→1→…→n-1→…→1 (정류장 2n-2개 구간)
            int n = stopsX.Length;
            int legs = 2 * n - 2;
            double period = 0;
            for (int i = 0; i < legs; i++) period += dwellSeconds + Mathf.Abs(StopAt(i + 1) - StopAt(i)) / speed;
            double u = t % period;
            for (int i = 0; i < legs; i++)
            {
                float a = StopAt(i), b = StopAt(i + 1);
                if (u < dwellSeconds) return a;
                u -= dwellSeconds;
                double travel = Mathf.Abs(b - a) / speed;
                if (u < travel)
                {
                    float k = (float)(u / travel);
                    k = k * k * (3f - 2f * k); // 출발과 정차는 부드럽게
                    return Mathf.Lerp(a, b, k);
                }
                u -= travel;
            }
            return StopAt(0);
        }

        float StopAt(int leg)
        {
            int n = stopsX.Length;
            int i = leg % (2 * n - 2);
            return stopsX[i < n ? i : 2 * n - 2 - i];
        }

        void Update()
        {
            float x = XAt(GameClock.Now);
            float x2 = XAt(GameClock.Now + 0.1);
            m_Velocity = new Vector3((x2 - x) / 0.1f, 0f, 0f);
            transform.position = new Vector3(x, m_Y, m_Z);
        }

        /// <summary>이 위치가 차 바닥 위인가 (탄 사람).</summary>
        public bool OnBoard(Vector3 p)
        {
            Vector3 d = p - transform.position;
            return Mathf.Abs(d.x) <= floorSize.x / 2f && Mathf.Abs(d.z) <= floorSize.y / 2f && d.y > -0.2f && d.y < 1.2f;
        }

        public static bool Riding(Vector3 p) => Instance != null && Instance.OnBoard(p);

        /// <summary>탄 사람이 차와 같이 움직일 속도 (안 탔으면 0).</summary>
        public static Vector3 CarryVelocity(Vector3 p) => Riding(p) ? Instance.m_Velocity : Vector3.zero;
    }
}
