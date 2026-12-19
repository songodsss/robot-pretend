using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 방 디자인 씬 둘러보기 (혼자, 네트워크 없음).
    /// WASD 이동, Shift 달리기, Space 점프, 마우스로 둘러보기.
    /// Esc: 방 목록 열기/닫기 (목록에서 누르면 그 방으로 순간이동, 슈퍼점프 켜기/끄기).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class RoomTour : MonoBehaviour
    {
        public Camera viewCamera;
        public float walkSpeed = 3.2f;
        public float runSpeed = 6f;
        public float jumpHeight = 1.1f;
        public float superJumpHeight = 6.5f;
        public float lookSensitivity = 2.2f;
        public float eyeHeight = 1.6f;

        CharacterController m_Cc;
        RoomInfo[] m_Rooms;
        RoomInfo m_Current;
        float m_Yaw, m_Pitch, m_VelY;
        bool m_Menu;
        bool m_SuperJump;
        static bool s_Dash, s_Jam, s_Scan;

        /// <summary>방 안 글자 판(표시 이름, 설명)을 보일지. H 로 켜고 끈다. 처음엔 꺼짐.</summary>
        public static bool ShowLabels { get; private set; }

        /// <summary>둘러보기에서 켠 능력 (능력 문 TourGate 가 읽는다)</summary>
        public static bool Has(TourGate.Need n) => n == TourGate.Need.Dash ? s_Dash : n == TourGate.Need.Jam ? s_Jam : s_Scan;
        Vector2 m_Scroll;
        Color m_DefaultAmbient;
        Color m_DefaultFog;
        Color m_DefaultBg;
        string m_Toast;
        float m_ToastUntil;

        void Start()
        {
            m_Cc = GetComponent<CharacterController>();
            m_Rooms = FindObjectsByType<RoomInfo>(FindObjectsSortMode.None);
            System.Array.Sort(m_Rooms, (a, b) => a.act != b.act ? a.act.CompareTo(b.act) : a.transform.GetSiblingIndex().CompareTo(b.transform.GetSiblingIndex()));
            if (viewCamera == null) viewCamera = GetComponentInChildren<Camera>();
            m_DefaultAmbient = RenderSettings.ambientLight;
            m_DefaultFog = RenderSettings.fogColor;
            m_DefaultBg = viewCamera != null ? viewCamera.backgroundColor : Color.black;
            m_Yaw = transform.eulerAngles.y;
            SetCursor(true);
            ShowLabels = false;
            Toast("Esc 방 목록 · H 표시 켜기");
        }

        void Update()
        {
            if (GameInput.EscapePressed) { m_Menu = !m_Menu; SetCursor(!m_Menu); }
            if (GameInput.HelpPressed) { ShowLabels = !ShowLabels; Toast(ShowLabels ? "표시 켜짐 (H)" : "표시 꺼짐 (H)"); }

            if (!m_Menu)
            {
                Vector2 look = GameInput.LookDelta * lookSensitivity;
                m_Yaw += look.x;
                m_Pitch = Mathf.Clamp(m_Pitch - look.y, -85f, 85f);
            }
            transform.rotation = Quaternion.Euler(0, m_Yaw, 0);
            if (viewCamera != null)
            {
                viewCamera.transform.localPosition = new Vector3(0, eyeHeight, 0);
                viewCamera.transform.localRotation = Quaternion.Euler(m_Pitch, 0, 0);
            }

            Vector2 mv = m_Menu ? Vector2.zero : GameInput.Move;
            float speed = GameInput.RunHeld ? runSpeed : walkSpeed;
            Vector3 move = (transform.right * mv.x + transform.forward * mv.y) * speed;

            if (m_Cc.isGrounded)
            {
                m_VelY = -1f;
                if (!m_Menu && GameInput.JumpPressed)
                    m_VelY = Mathf.Sqrt(2f * 9.81f * (m_SuperJump ? superJumpHeight : jumpHeight));
            }
            m_VelY -= 9.81f * Time.deltaTime;
            m_Cc.Move((move + Vector3.up * m_VelY) * Time.deltaTime);

            // 승강기 같은 움직이는 발판 위에 서 있으면 같이 움직인다
            if (Physics.Raycast(transform.position + Vector3.up * 0.3f, Vector3.down, out var hit, 0.6f, ~0, QueryTriggerInteraction.Ignore))
            {
                var plat = hit.collider.GetComponentInParent<TourPlatform>();
                if (plat != null && plat.Delta != Vector3.zero)
                {
                    m_Cc.Move(plat.Delta);
                    if (plat.Delta.y > 0f) m_VelY = Mathf.Max(m_VelY, -1f);
                }
            }

            if (transform.position.y < -40f && m_Current != null) Teleport(m_Current); // 떨어지면 되돌리기

            UpdateRoom();
        }

        void UpdateRoom()
        {
            RoomInfo found = null;
            foreach (var r in m_Rooms)
                if (r != null && r.showInList && r.Contains(transform.position)) { found = r; break; }
            if (found == null)
                foreach (var r in m_Rooms)
                    if (r != null && !r.showInList && r.Contains(transform.position)) { found = r; break; }
            if (found == null || found == m_Current) return;
            m_Current = found;
            RenderSettings.ambientLight = found.hasAmbient ? found.ambient : m_DefaultAmbient;
            RenderSettings.fogColor = found.hasFog ? found.fogColor : m_DefaultFog;
            RenderSettings.fogStartDistance = found.hasFog ? 2f : 25f;
            RenderSettings.fogEndDistance = found.hasFog ? 28f : 80f;
            if (viewCamera != null)
                viewCamera.backgroundColor = found.outdoor ? new Color(0.04f, 0.06f, 0.14f) : m_DefaultBg;

        }

        void Teleport(RoomInfo r)
        {
            m_Cc.enabled = false;
            transform.position = r.SpawnWorld;
            m_Cc.enabled = true;
            m_VelY = 0;
            Vector3 c = r.transform.position + r.size * 0.5f;
            Vector3 d = c - transform.position; d.y = 0;
            if (d.sqrMagnitude > 0.01f) m_Yaw = Quaternion.LookRotation(d).eulerAngles.y;
            m_Pitch = 0;
            m_Current = null;
        }

        void Toast(string text) { m_Toast = text; m_ToastUntil = Time.time + 3f; }

        static void SetCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        GUIStyle m_Big, m_Small, m_Btn;

        void OnGUI()
        {
            if (m_Big == null)
            {
                m_Big = new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold };
                m_Small = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true };
                m_Btn = new GUIStyle(GUI.skin.button) { fontSize = 15, alignment = TextAnchor.MiddleLeft };
            }

            if (m_Current != null)
            {
                // 평소엔 방 이름만 작게. H 를 누르면 설명도 보인다.
                GUI.Label(new Rect(16, 12, 600, 30), $"{m_Current.displayName}  <size=13>{m_Current.floorLabel}</size>", WithRich(new GUIStyle(m_Small) { fontSize = 18, fontStyle = FontStyle.Bold }));
                if (ShowLabels && !string.IsNullOrEmpty(m_Current.note))
                    GUI.Label(new Rect(16, 40, 460, 48), m_Current.note, m_Small);
            }
            if (Time.time < m_ToastUntil && !string.IsNullOrEmpty(m_Toast))
                GUI.Label(new Rect(Screen.width / 2 - 250, Screen.height - 60, 500, 30), m_Toast, new GUIStyle(m_Small) { alignment = TextAnchor.MiddleCenter, fontSize = 15 });
            if (!m_Menu)
            {
                GUI.Label(new Rect(Screen.width / 2 - 4, Screen.height / 2 - 10, 20, 20), "·", m_Big);
                return;
            }

            float w = 380, h = Mathf.Min(Screen.height - 40, 640);
            var area = new Rect(Screen.width - w - 20, 20, w, h);
            GUI.Box(area, GUIContent.none);
            GUILayout.BeginArea(new Rect(area.x + 10, area.y + 10, w - 20, h - 20));
            GUILayout.Label("방 목록 (누르면 순간이동)", m_Big);
            var tg = new GUIStyle(GUI.skin.toggle) { fontSize = 16 };
            GUILayout.Label("능력 (실제 게임에선 음성 기록으로 풀림)", m_Small);
            s_Dash = GUILayout.Toggle(s_Dash, " 대시 · 2장 (닫히는 셔터 통과)", tg);
            m_SuperJump = GUILayout.Toggle(m_SuperJump, " 슈퍼점프 · 3장 (6.5 m)", tg);
            s_Jam = GUILayout.Toggle(s_Jam, " 통신 방해 · 5장 (레이저 보안 문)", tg);
            s_Scan = GUILayout.Toggle(s_Scan, " 스캔 위장 · 6장 (스캔 문)", tg);
            m_Scroll = GUILayout.BeginScrollView(m_Scroll);
            int lastAct = -1;
            foreach (var r in m_Rooms)
            {
                if (r == null || !r.showInList) continue;
                if (r.act != lastAct) { GUILayout.Label($"— {r.act}막 —", m_Small); lastAct = r.act; }
                if (GUILayout.Button($"{r.displayName}   ({r.floorLabel})", m_Btn, GUILayout.Height(32)))
                {
                    Teleport(r);
                    m_Menu = false;
                    SetCursor(true);
                }
            }
            GUILayout.EndScrollView();
            GUILayout.Label("WASD 이동 · Shift 달리기 · Space 점프 · H 표시 켜기/끄기 · Esc 닫기", m_Small);
            GUILayout.EndArea();
        }

        static GUIStyle WithRich(GUIStyle s) { s.richText = true; return s; }
    }
}
