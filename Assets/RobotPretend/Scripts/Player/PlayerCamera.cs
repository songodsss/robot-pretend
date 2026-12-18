using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 3인칭 카메라. 내 로봇 뒤에서 따라다니고 마우스로 돌린다.
    /// 화면을 클릭하면 마우스가 잠기고(게임 조작), Esc를 누르면 풀린다(메뉴 클릭).
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class PlayerCamera : MonoBehaviour
    {
        public static PlayerCamera Instance { get; private set; }

        public float distance = 4.2f;
        public float height = 1.7f;
        public float mouseSensitivity = 2.2f;
        public float minPitch = -25f;
        public float maxPitch = 60f;
        [Tooltip("카메라가 벽을 뚫지 않게 막는 충돌 반경")]
        public float collisionRadius = 0.25f;

        RobotPlayer m_Target;
        float m_Yaw;
        float m_Pitch = 15f;
        bool m_Locked;

        public float Yaw => m_Yaw;
        /// <summary>마우스가 잠겨 있을 때만 캐릭터 조작을 받는다.</summary>
        public bool InputEnabled => m_Locked;

        void Awake()
        {
            Instance = this;
        }

        public void SetTarget(RobotPlayer target)
        {
            m_Target = target;
            if (target != null) SnapBehind(target.transform.eulerAngles.y);
            SetLocked(true);
        }

        public void SnapBehind(float yaw)
        {
            m_Yaw = yaw;
        }

        void SetLocked(bool locked)
        {
            m_Locked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        void Update()
        {
            if (m_Target == null)
            {
                if (m_Locked) SetLocked(false);
                return;
            }

            if (GameInput.EscapePressed) SetLocked(false);
            else if (!m_Locked && GameInput.LeftClickPressed && GUIUtility.hotControl == 0) SetLocked(true);

            if (m_Locked)
            {
                Vector2 look = GameInput.LookDelta * mouseSensitivity;
                m_Yaw += look.x;
                m_Pitch = Mathf.Clamp(m_Pitch - look.y, minPitch, maxPitch);
            }
        }

        void LateUpdate()
        {
            if (m_Target == null) return;

            Vector3 pivot = m_Target.transform.position + Vector3.up * height;
            Quaternion rot = Quaternion.Euler(m_Pitch, m_Yaw, 0f);
            Vector3 desired = pivot - rot * Vector3.forward * distance;

            // 벽 뒤로 카메라가 들어가지 않게 당겨온다
            Vector3 dir = desired - pivot;
            float dist = dir.magnitude;
            if (Physics.SphereCast(pivot, collisionRadius, dir.normalized, out RaycastHit hit, dist,
                    ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<RobotPlayer>() == null)
                    desired = pivot + dir.normalized * Mathf.Max(0.3f, hit.distance);
            }

            transform.SetPositionAndRotation(desired, rot);
        }
    }
}
