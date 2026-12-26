using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 마당의 탐조등 (2막). 기둥 위에서 좌우로 크게 훑는다. 빛 안에 들어가면 "보인다".
    /// 펌웨어 업데이트 중에는 탐조등도 멈추고 어두워져서 아무것도 못 본다 → 그 틈에 마당을 건넌다.
    /// 각도는 공용 시계로 계산하므로 모든 화면에서 같다.
    /// </summary>
    public class SearchLight : SurveillanceEye
    {
        public int chapter = 4;
        public Transform head;
        public Light spot;
        public float pitch = 50f;
        public float sweepAngle = 55f;
        public float sweepPeriod = 9f;
        [Range(0f, 1f)] public float phaseOffset;
        public float brightIntensity = 9f;
        public Color idleColor = new Color(1f, 0.95f, 0.8f);
        public Color seeingColor = new Color(1f, 0.3f, 0.2f);

        float m_BaseYaw;

        public override Transform EyeTransform => head != null ? head : transform;
        protected override Transform OwnBody => transform;

        static bool Frozen => FirmwareUpdate.Instance != null && FirmwareUpdate.Instance.IsFrozen || ChapterDirector.IsNight; // 밤에도 꺼진다

        public override bool IsActive => base.IsActive && ChapterDirector.Current == chapter && !Frozen;

        void Start()
        {
            if (head == null) head = transform;
            m_BaseYaw = head.eulerAngles.y;
        }

        void Update()
        {
            bool frozen = Frozen;
            if (!frozen)
            {
                float t = (float)(GameClock.Now / sweepPeriod) + phaseOffset;
                float yaw = m_BaseYaw + Mathf.Sin(t * Mathf.PI * 2f) * sweepAngle;
                head.rotation = Quaternion.Euler(pitch, yaw, 0f);
            }
            if (spot != null)
            {
                var me = RobotPlayer.Local;
                bool seeingMe = me != null && CanSee(me);
                spot.intensity = Mathf.MoveTowards(spot.intensity, frozen ? 0.4f : brightIntensity, Time.deltaTime * 20f);
                spot.color = Color.Lerp(spot.color, seeingMe ? seeingColor : idleColor, Time.deltaTime * 8f);
            }
        }
    }
}
