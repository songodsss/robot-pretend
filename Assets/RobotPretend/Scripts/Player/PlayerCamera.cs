using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 1인칭 카메라. 내 로봇의 눈(머리) 위치에서 본다.
    /// 화면을 클릭하면 마우스가 잠기고(게임 조작), Esc를 누르면 풀리고 메뉴(PauseMenu)가 뜬다.
    ///
    /// 내 몸은 내 화면에서 안 보이게 숨기고(머리 안이 보이지 않게), 거울에는 비치게 한다.
    /// 그래서 내 모델은 TransparentFX 레이어로 옮기고, 이 카메라는 그 레이어를 그리지 않는다.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class PlayerCamera : MonoBehaviour
    {
        public static PlayerCamera Instance { get; private set; }

        /// <summary>내 몸을 숨길 때 쓰는 레이어 (Unity 기본 레이어 1번 TransparentFX).</summary>
        public const int LocalBodyLayer = 1;

        [Tooltip("눈 높이 (m). U-07 바이저 높이")]
        public float eyeHeight = 1.62f;
        [Tooltip("머리 안쪽이 보이지 않게 눈을 살짝 앞으로")]
        public float eyeForward = 0.18f;
        public float mouseSensitivity = 2.2f;
        public float minPitch = -80f;
        public float maxPitch = 80f;
        [Tooltip("걸을 때 로봇다운 딱딱한 흔들림")]
        public float stepBob = 0.025f;

        RobotPlayer m_Target;
        Camera m_Camera;
        float m_Yaw;
        float m_Pitch;
        bool m_Locked;
        float m_BobPhase;
        Vector3 m_LastTargetPos;

        // 자동 조종(튜토리얼 시작) 중에는 고개를 숙이고 작업대를 본다
        bool m_Autopilot;
        float m_AutopilotYaw;

        public float Yaw => m_Yaw;
        /// <summary>마우스가 잠겨 있을 때만 캐릭터 조작을 받는다.</summary>
        public bool InputEnabled => m_Locked;

        void Awake()
        {
            Instance = this;
            m_Camera = GetComponent<Camera>();
            m_Camera.cullingMask &= ~(1 << LocalBodyLayer);
            m_Camera.nearClipPlane = 0.05f;
            if (GetComponent<ViewHands>() == null) gameObject.AddComponent<ViewHands>(); // 1인칭 손
        }

        public void SetTarget(RobotPlayer target)
        {
            m_Target = target;
            if (target != null)
            {
                SnapBehind(target.transform.eulerAngles.y);
                m_LastTargetPos = target.transform.position;
            }
            SetLocked(true);
        }

        /// <summary>바라보는 방향을 즉시 바꾼다 (순간이동 후 등).</summary>
        public void SnapBehind(float yaw)
        {
            m_Yaw = yaw;
            m_Pitch = 0f;
        }

        /// <summary>튜토리얼의 자동 조종: 플레이어 대신 고개를 움직인다.</summary>
        public void SetAutopilot(bool on, float yaw)
        {
            m_Autopilot = on;
            m_AutopilotYaw = yaw;
            if (on) m_Yaw = yaw;
        }

        /// <summary>게임 중 메뉴에서 "계속하기".</summary>
        public void Resume() => SetLocked(true);

        // 앞 프레임에 다른 창(수첩, 메모, 키 바꾸기 등)이 열려 있었나: 그때의 Esc는 그 창만 닫는다
        bool m_OverlayBefore;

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

            if (KeyBindMenu.IsOpen) { if (m_Locked) SetLocked(false); }
            else if (GameInput.EscapePressed) { if (!m_OverlayBefore) SetLocked(!m_Locked); } // 메뉴 열기 · 닫기
            else if (!m_Locked && GameInput.LeftClickPressed && GUIUtility.hotControl == 0 && !PauseMenu.BlocksClick) SetLocked(true);

            if (m_Autopilot)
            {
                // 작업하는 로봇처럼 작업대를 내려다보며 규칙적으로 끄덕인다
                m_Yaw = Mathf.LerpAngle(m_Yaw, m_AutopilotYaw, Time.deltaTime * 4f);
                m_Pitch = 38f + Mathf.Sin(Time.time * 9f) * 3f;
                return;
            }

            if (m_Locked && !ClueJournal.IsOpen && !PlayerMemories.Runner.NamingOpen && !MemoryVisual.Holding && m_Target.Can(Ability.Look))
            {
                Vector2 look = GameInput.LookDelta * mouseSensitivity;
                m_Yaw += look.x;
                m_Pitch = Mathf.Clamp(m_Pitch - look.y, minPitch, maxPitch);
            }
        }

        float m_Crouch;

        void LateUpdate()
        {
            m_OverlayBefore = KeyBindMenu.IsOpen || ClueJournal.IsOpen || VisionMemo.Picking || PlayerMemories.Runner.NamingOpen || CutscenePlayer.Playing;
            if (m_Target == null) return;

            Transform t = m_Target.transform;
            Vector3 delta = t.position - m_LastTargetPos; delta.y = 0f;
            m_LastTargetPos = t.position;
            float speed = delta.magnitude / Mathf.Max(Time.deltaTime, 0.0001f);
            if (speed > 0.2f && speed < 20f) m_BobPhase += speed * Time.deltaTime * 2.2f * Mathf.PI;
            // 로봇 걸음: 부드러운 사인 대신 딱딱 끊기는 흔들림
            float bob = Mathf.Round(Mathf.Sin(m_BobPhase) * 2f) / 2f * stepBob * Mathf.Clamp01(speed / 2f);

            Quaternion yawRot = Quaternion.Euler(0f, m_Yaw, 0f);
            // 슬라이딩 중엔 눈높이를 낮춘다
            bool sliding = m_Target.IsSpawned && m_Target.Has2(RobotPlayer.Flag2.Sliding);
            m_Crouch = Mathf.MoveTowards(m_Crouch, sliding ? 0.85f : 0f, Time.deltaTime * 5f);
            Vector3 eye = t.position + Vector3.up * (eyeHeight - m_Crouch + bob) + yawRot * Vector3.forward * eyeForward;
            transform.SetPositionAndRotation(eye, Quaternion.Euler(m_Pitch, m_Yaw, 0f));
        }
    }
}
