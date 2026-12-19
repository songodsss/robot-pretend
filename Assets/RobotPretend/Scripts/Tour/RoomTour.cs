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
        static bool s_Dash, s_Jam, s_Scan, s_Act3;

        /// <summary>방 안 글자 판(표시 이름, 설명)을 보일지. H 로 켜고 끈다. 처음엔 꺼짐.</summary>
        public static bool ShowLabels { get; private set; }

        /// <summary>둘러보기에서 켠 능력 (능력 문 TourGate 가 읽는다)</summary>
        public static bool Has(TourGate.Need n) => n == TourGate.Need.Dash ? s_Dash : n == TourGate.Need.Jam ? s_Jam : n == TourGate.Need.Locked ? s_Act3 : s_Scan;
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
            RenderSettings.fogStartDistance = found.hasFog ? 8f : 30f;
            RenderSettings.fogEndDistance = found.hasFog ? 45f : 120f;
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
            DrawMinimap();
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
            s_Act3 = GUILayout.Toggle(s_Act3, " 3막 · 변환실 문 열기", tg);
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

        /// <summary>오른쪽 아래 작은 지도: 지금 층의 방들(이름)과 내 위치·바라보는 방향.</summary>
        void DrawMinimap()
        {
            if (m_Rooms == null || m_Rooms.Length == 0) return;
            float py = transform.position.y + 1f;
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            var onFloor = new System.Collections.Generic.List<RoomInfo>();
            foreach (var r in m_Rooms)
            {
                if (r == null) continue;
                float y0 = r.transform.position.y - 0.5f, y1 = r.transform.position.y + Mathf.Min(r.size.y, 7f);
                if (py < y0 || py > y1) continue;
                onFloor.Add(r);
                Vector3 o = r.transform.position;
                minX = Mathf.Min(minX, o.x); maxX = Mathf.Max(maxX, o.x + r.size.x);
                minZ = Mathf.Min(minZ, o.z); maxZ = Mathf.Max(maxZ, o.z + r.size.z);
            }
            if (onFloor.Count == 0) return;
            float W = 320f, H = 150f, pad = 8f;
            var panel = new Rect(Screen.width - W - 12, Screen.height - H - 12, W, H);
            Color old = GUI.color;
            GUI.color = new Color(0, 0, 0, 0.55f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            float sx = (W - pad * 2) / Mathf.Max(1f, maxX - minX), sz = (H - pad * 2) / Mathf.Max(1f, maxZ - minZ);
            float k = Mathf.Min(sx, sz);
            float ox = panel.x + pad + ((W - pad * 2) - (maxX - minX) * k) / 2, oz = panel.y + pad + ((H - pad * 2) - (maxZ - minZ) * k) / 2;
            Rect ToGui(float x0, float z0, float x1, float z1) => new Rect(ox + (x0 - minX) * k, oz + (maxZ - z1) * k, (x1 - x0) * k, (z1 - z0) * k);
            var tiny = new GUIStyle(m_Small) { fontSize = 10, alignment = TextAnchor.MiddleCenter, wordWrap = false, clipping = TextClipping.Clip };
            foreach (var r in onFloor)
            {
                Vector3 o = r.transform.position;
                var rr = ToGui(o.x, o.z, o.x + r.size.x, o.z + r.size.z);
                bool cur = r == m_Current;
                GUI.color = cur ? new Color(1f, 0.8f, 0.3f, 0.9f) : r.showInList ? new Color(0.75f, 0.78f, 0.85f, 0.55f) : new Color(0.5f, 0.52f, 0.58f, 0.45f);
                GUI.DrawTexture(rr, Texture2D.whiteTexture);
                if (r.showInList)
                {
                    GUI.color = Color.white;
                    GUI.Label(rr, r.displayName, tiny);
                }
            }
            // 나
            Vector3 p = transform.position;
            var me = ToGui(p.x - 1.2f, p.z - 1.2f, p.x + 1.2f, p.z + 1.2f);
            GUI.color = new Color(0.2f, 1f, 0.9f);
            GUI.DrawTexture(new Rect(me.center.x - 3, me.center.y - 3, 6, 6), Texture2D.whiteTexture);
            Vector3 f = transform.forward;
            GUI.DrawTexture(new Rect(me.center.x + f.x * 7 - 2, me.center.y - f.z * 7 - 2, 4, 4), Texture2D.whiteTexture);
            GUI.color = old;
            string fl = m_Current != null ? m_Current.floorLabel : "";
            GUI.Label(new Rect(panel.x + 6, panel.y - 20, 200, 20), $"지도 · {fl}", new GUIStyle(m_Small) { fontSize = 12 });
        }

        static GUIStyle WithRich(GUIStyle s) { s.richText = true; return s; }
    }
}
