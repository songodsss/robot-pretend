using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 경비 드론 (2막부터). 정해진 길(waypoints)을 공중에서 일정한 속도로 돈다.
    /// 아래를 비스듬히 내려다보는 빨간 불빛 원뿔이 시야다 (SurveillanceEye).
    /// 위치는 게임 시계(GameClock)로 계산해서 모든 컴퓨터에서 같다. 그래서 네트워크 동기화가 필요 없다.
    /// 펌웨어 업데이트 중에는 드론도 그 자리에 멈춰 떠 있다 (시야는 켜 둔 채).
    /// </summary>
    public class SecurityDrone : SurveillanceEye
    {
        [Tooltip("도는 길 (바닥 높이 기준). 마지막 점에서 첫 점으로 돌아온다")]
        public Vector3[] waypoints;
        public float height = 3.4f;
        public float speed = 2.2f;
        [Tooltip("점마다 멈춰서 둘러보는 시간 (초)")]
        public float dwell = 1.5f;
        public float phaseOffset;
        public int chapter = 1;

        [Header("연결")]
        public Transform eye;
        public Transform[] rotors;
        public Light spot;

        float m_TotalTime;
        float[] m_SegStart;
        double m_FrozenAt = -1;
        AudioSource m_Hum;

        public override Transform EyeTransform => eye != null ? eye : transform;
        /// <summary>지금 챕터의 드론만 본다.</summary>
        public override bool IsActive => base.IsActive && ChapterDirector.Current == chapter && !(chapter == Ch9Control.Chapter && Ch9Control.DronesAway);

        void Awake()
        {
            Precompute();
            m_Hum = gameObject.AddComponent<AudioSource>();
            m_Hum.clip = ToneUtil.Servo(1f, 180f, 180f);
            m_Hum.loop = true;
            m_Hum.spatialBlend = 1f;
            m_Hum.rolloffMode = AudioRolloffMode.Linear;
            m_Hum.maxDistance = 14f;
            m_Hum.volume = AudioMix.S(0.15f);
            m_Hum.Play();
        }

        void Precompute()
        {
            if (waypoints == null || waypoints.Length < 2) return;
            m_SegStart = new float[waypoints.Length + 1];
            float t = 0f;
            for (int i = 0; i < waypoints.Length; i++)
            {
                m_SegStart[i] = t;
                float len = Vector3.Distance(waypoints[i], waypoints[(i + 1) % waypoints.Length]);
                t += dwell + len / Mathf.Max(0.1f, speed);
            }
            m_SegStart[waypoints.Length] = t;
            m_TotalTime = t;
        }

        void Update()
        {
            if (m_SegStart == null) return;
            bool frozen = FirmwareUpdate.Instance != null && FirmwareUpdate.Instance.IsFrozen;
            if (frozen && m_FrozenAt < 0) m_FrozenAt = GameClock.Now;
            if (!frozen) m_FrozenAt = -1;
            double now = m_FrozenAt >= 0 ? m_FrozenAt : GameClock.Now;

            float t = Mathf.Repeat((float)now + phaseOffset, m_TotalTime);
            int i = 0;
            while (i < waypoints.Length - 1 && t >= m_SegStart[i + 1]) i++;
            Vector3 a = waypoints[i], b = waypoints[(i + 1) % waypoints.Length];
            float local = t - m_SegStart[i];
            Vector3 pos; Vector3 dir = (b - a); dir.y = 0f;
            if (local < dwell)
            {
                pos = a;
                // 멈춰 있는 동안 좌우로 둘러본다
                float look = Mathf.Sin(local / dwell * Mathf.PI * 2f) * 40f;
                if (dir.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(dir) * Quaternion.Euler(0, look, 0);
            }
            else
            {
                float len = Vector3.Distance(a, b);
                float k = len > 0.01f ? Mathf.Clamp01((local - dwell) * speed / len) : 1f;
                pos = Vector3.Lerp(a, b, k);
                if (dir.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), 180f * Time.deltaTime);
            }
            pos.y = a.y + height + Mathf.Sin(Time.time * 2f) * 0.06f; // 살짝 떠 있는 흔들림
            if (chapter == Ch9Control.Chapter && Ch9Control.DronesAway) pos.y += 40f; // 챕터 9: 출격 중에는 하늘 멀리
            transform.position = pos;

            if (rotors != null && !frozen)
                foreach (var r in rotors) if (r != null) r.Rotate(0f, 1440f * Time.deltaTime, 0f, Space.Self);
            m_Hum.pitch = frozen ? 0.6f : 1f;

            bool seeing = false;
            var me = RobotPlayer.Local;
            if (me != null && IsActive) seeing = CanSee(me);
            if (spot != null) spot.color = seeing ? new Color(1f, 0.1f, 0.05f) : new Color(1f, 0.55f, 0.35f);
        }

        void OnDrawGizmos()
        {
            if (waypoints == null) return;
            Gizmos.color = new Color(1f, 0.3f, 0.2f, 0.8f);
            for (int i = 0; i < waypoints.Length; i++)
                Gizmos.DrawLine(waypoints[i] + Vector3.up * height, waypoints[(i + 1) % waypoints.Length] + Vector3.up * height);
        }
    }
}
