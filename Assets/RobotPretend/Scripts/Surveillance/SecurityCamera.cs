using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 좌우로 천천히 도는 감시 카메라.
    /// 회전은 서버 시간으로 계산하므로 모든 플레이어 화면에서 똑같이 돈다 (따로 동기화할 필요 없음).
    ///
    /// 시야는 "바닥에 비치는 은은한 부채꼴"로 보여준다 (공중에 원뿔을 띄우면 1인칭에서 화면을 가려서).
    /// 평소엔 연한 노랑, 다른 사람을 보면 주황, 나를 보면 빨강.
    /// </summary>
    public class SecurityCamera : SurveillanceEye
    {
        [Header("회전")]
        [Tooltip("끄면 한 방향만 보는 고정 카메라 (챕터 1 초반용). 켜면 좌우로 고개를 돌린다")]
        public bool sweeping = true;
        [Tooltip("좌우로 도는 기둥 (비우면 자기 자신)")]
        public Transform head;
        [Tooltip("좌우로 도는 전체 각도 (도)")]
        public float sweepAngle = 70f;
        [Tooltip("한 번 왕복하는 데 걸리는 시간 (초)")]
        public float sweepPeriod = 10f;
        [Range(0f, 1f)] public float phaseOffset;
        [Tooltip("아래로 숙인 각도 (도)")]
        public float pitch = 30f;
        [Tooltip("챕터 5 관제실 콘솔로 카메라를 멈춰도 이 카메라는 안 멈춘다 (관제실 안 카메라)")]
        public bool ignoreFreeze;
        [Tooltip("이 챕터부터 달려 있다 (앞 챕터에선 카메라가 없는 것처럼 숨긴다). 0 = 처음부터")]
        public int fromChapter;

        /// <summary>앞쪽 챕터에선 카메라를 줄인다 (은률 2026-12-23): fromChapter 전에는 안 보이고 감시도 안 한다.</summary>
        bool Installed
        {
            get
            {
                if (fromChapter <= 0) return true;
                var d = ChapterDirector.Instance;
                return d == null || d.Chapter >= fromChapter;
            }
        }

        public override bool IsActive => base.IsActive && Installed && (ignoreFreeze || (!Ch5Control.CamerasFrozen && !CoopControl.CamerasOff));

        Renderer[] m_Body;
        bool m_Shown = true;

        void ShowBody(bool on)
        {
            if (m_Shown == on) return;
            m_Shown = on;
            if (m_Body == null) m_Body = GetComponentsInChildren<Renderer>(true);
            foreach (var r in m_Body) if (r != null && r != m_FloorRenderer) r.forceRenderingOff = !on;
        }

        [Header("보이는 효과")]
        public Light spotLight;
        public Color idleColor = new Color(1f, 0.92f, 0.55f, 1f);
        public Color seeingOtherColor = new Color(1f, 0.6f, 0.15f, 1f);
        public Color seeingMeColor = new Color(1f, 0.15f, 0.1f, 1f);
        [Tooltip("바닥 시야 표시의 진하기 (0 = 안 보임)")]
        [Range(0f, 1f)] public float floorAlpha = 0.16f;
        [Tooltip("바닥 시야 표시 가장자리 선의 진하기")]
        [Range(0f, 1f)] public float edgeAlpha = 0.5f;
        [Tooltip("스포트라이트 밝기")]
        public float spotIntensity = 2.5f;
        [Tooltip("(예전 원뿔용, 지금은 안 씀)")]
        public Material coneMaterialTemplate;

        const int Segments = 28;
        // 바닥 높이: 카메라 바로 아래 바닥을 찾아 정한다 (예전엔 0으로 고정이라 3층 카메라의 시야가 1층 바닥에 그려지거나 안 보였다)
        float m_FloorY = float.NaN;
        float FloorY
        {
            get
            {
                if (float.IsNaN(m_FloorY)) m_FloorY = FindFloorY();
                return m_FloorY;
            }
        }

        float FindFloorY()
        {
            Vector3 from = EyeTransform.position;
            float best = float.MaxValue, y = from.y - 5f;
            foreach (var h in Physics.RaycastAll(from, Vector3.down, 40f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (h.collider.GetComponentInParent<RobotPlayer>() != null || h.collider.GetComponentInParent<NpcWorker>() != null || h.collider.GetComponentInParent<Part>() != null) continue;
                if (h.distance < best) { best = h.distance; y = h.point.y; }
            }
            return y + 0.03f;
        }

        float m_BaseYaw;
        Mesh m_FloorMesh;
        Material m_FloorMat;
        Vector3[] m_Verts;
        Color[] m_Colors;

        public override Transform EyeTransform => head != null ? head : transform;

        void Awake()
        {
            if (head == null) head = transform;
            m_BaseYaw = head.eulerAngles.y;
            if (spotLight != null) spotLight.intensity = spotIntensity;
            BuildFloorMarker();
        }

        void Update()
        {
            bool installed = Installed;
            ShowBody(installed);
            if (!installed || ChapterDirector.IsNight) // 밤에는 꺼진다
            {
                if (m_FloorRenderer != null && m_FloorRenderer.enabled) m_FloorRenderer.enabled = false;
                if (spotLight != null && spotLight.enabled) spotLight.enabled = false;
                return;
            }
            float period = sweepPeriod;
            var director = ChapterDirector.Instance;
            if (director != null && director.IsAssembling) period *= 0.6f; // 조립 중엔 더 빨리 돈다

            double t = GameClock.Now / period + phaseOffset;
            float yaw = sweeping ? m_BaseYaw + Mathf.Sin((float)(t % 1.0) * Mathf.PI * 2f) * sweepAngle * 0.5f : m_BaseYaw;
            head.rotation = Quaternion.Euler(pitch, yaw, 0f);

            // 최적화: 멀리 있는 카메라(다른 챕터 등)는 바닥 표시와 색 계산을 건너뛴다
            var view = Camera.main;
            bool near = view == null || (view.transform.position - transform.position).sqrMagnitude < 60f * 60f;
            if (m_FloorRenderer != null && m_FloorRenderer.enabled != near) m_FloorRenderer.enabled = near;
            if (spotLight != null && spotLight.enabled != near) spotLight.enabled = near;
            if (!near) return;

            Color c = CurrentColor();
            if (spotLight != null) spotLight.color = c;
            // 바닥 시야 표시는 광선을 28개 쏜다: 가까우면 매 프레임, 조금 멀면 3프레임에 한 번
            bool close = view == null || (view.transform.position - transform.position).sqrMagnitude < 22f * 22f;
            if (close || (Time.frameCount + (GetHashCode() & 3)) % 3 == 0) UpdateFloorMarker(c);
        }

        Color CurrentColor()
        {
            var local = RobotPlayer.Local;
            if (local != null && CanSee(local)) return seeingMeColor;
            foreach (var p in RobotPlayer.All)
                if (p != local && CanSee(p)) return seeingOtherColor;
            return idleColor;
        }

        // ---------------- 바닥 시야 표시 ----------------

        /// <summary>바닥에 깔리는 부채꼴 메쉬 (세계 좌표 그대로, 매 프레임 갱신).</summary>
        MeshRenderer m_FloorRenderer;

        void BuildFloorMarker()
        {
            var go = new GameObject($"{name}_FloorView");
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            m_FloorRenderer = mr;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            // 칸마다 꼭짓점 3개: 가까운 끝, 먼 끝, 테두리 선
            int vCount = (Segments + 1) * 3;
            m_Verts = new Vector3[vCount];
            m_Colors = new Color[vCount];
            var tris = new System.Collections.Generic.List<int>();
            for (int i = 0; i < Segments; i++)
            {
                int a = i * 3, b = (i + 1) * 3;
                tris.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });             // 안쪽 면
                tris.AddRange(new[] { a + 1, b + 1, a + 2, a + 2, b + 1, b + 2 }); // 테두리
            }
            m_FloorMesh = new Mesh { name = "CameraFloorView" };
            m_FloorMesh.MarkDynamic();
            m_FloorMesh.vertices = m_Verts;
            m_FloorMesh.colors = m_Colors;
            m_FloorMesh.SetTriangles(tris, 0);
            mf.sharedMesh = m_FloorMesh;

            // Sprites/Default: 빛을 안 받고 반투명이 확실하게 되는 기본 셰이더 (기본/URP 둘 다 동작)
            Shader sh = Shader.Find("Sprites/Default");
            if (sh == null) sh = Shader.Find("UI/Default");
            m_FloorMat = new Material(sh) { renderQueue = 3000 };
            mr.sharedMaterial = m_FloorMat;
        }

        void UpdateFloorMarker(Color c)
        {
            if (m_FloorMesh == null) return;
            Transform eye = EyeTransform;
            Vector3 origin = eye.position;
            float half = fieldOfView * 0.5f;
            float h = Mathf.Max(0.1f, origin.y - FloorY);
            float maxGround = Mathf.Sqrt(Mathf.Max(0f, range * range - h * h)); // 이보다 멀면 못 본다
            float near = GroundDistance(origin.y, pitch + half, maxGround);
            float far = GroundDistance(origin.y, pitch - half, maxGround);

            Color fill = c; fill.a = floorAlpha;
            Color edge = c; edge.a = edgeAlpha;
            Vector3 ground = new Vector3(origin.x, FloorY, origin.z);

            for (int i = 0; i <= Segments; i++)
            {
                float yawOff = Mathf.Lerp(-half, half, i / (float)Segments);
                Vector3 dir = Quaternion.Euler(0f, eye.eulerAngles.y + yawOff, 0f) * Vector3.forward;
                // 벽이나 물건에 가린 곳은 표시하지 않는다: 먼 끝의 가슴 높이를 겨눠 쏴서, 막힌 곳까지만 그린다
                float farI = OccludedFar(origin, ground, dir, near, far);
                float nearI = Mathf.Min(near, farI);
                m_Verts[i * 3] = ground + dir * nearI;
                m_Verts[i * 3 + 1] = ground + dir * farI;
                m_Verts[i * 3 + 2] = ground + dir * (farI + 0.18f);
                m_Colors[i * 3] = fill;
                m_Colors[i * 3 + 1] = fill;
                m_Colors[i * 3 + 2] = edge;
            }
            // 양 옆 끝도 진하게
            m_Colors[0] = m_Colors[1] = edge;
            m_Colors[Segments * 3] = m_Colors[Segments * 3 + 1] = edge;

            m_FloorMesh.vertices = m_Verts;
            m_FloorMesh.colors = m_Colors;
            m_FloorMesh.RecalculateBounds();
        }

        static readonly RaycastHit[] s_ViewHits = new RaycastHit[12];

        /// <summary>이 방향으로 카메라 시선이 실제로 닿는 바닥 거리 (가려지면 가림막까지).</summary>
        float OccludedFar(Vector3 origin, Vector3 ground, Vector3 dir, float near, float far)
        {
            Vector3 aim = ground + dir * far + Vector3.up * 1.0f;
            Vector3 to = aim - origin;
            float dist = to.magnitude;
            if (dist < 0.01f) return far;
            int n = Physics.RaycastNonAlloc(origin, to / dist, s_ViewHits, dist, ~0, QueryTriggerInteraction.Ignore);
            float best = far;
            for (int k = 0; k < n; k++)
            {
                var col = s_ViewHits[k].collider;
                if (col == null || col.transform.IsChildOf(OwnBody)) continue;
                if (col.GetComponentInParent<RobotPlayer>() != null || col.GetComponentInParent<NpcWorker>() != null || col.GetComponentInParent<Part>() != null) continue;
                Vector3 hp = s_ViewHits[k].point; hp.y = ground.y;
                float d = Vector3.Distance(ground, hp);
                if (d < best) best = d;
            }
            return Mathf.Max(0f, best);
        }

        /// <summary>아래로 angleDown도 기울어진 시선이 바닥에 닿는 수평 거리.</summary>
        static float GroundDistance(float height, float angleDown, float maxGround)
        {
            if (angleDown <= 1f) return maxGround;
            return Mathf.Min(height / Mathf.Tan(angleDown * Mathf.Deg2Rad), maxGround);
        }

        void OnDestroy()
        {
            if (m_FloorMesh != null) Destroy(m_FloorMesh);
            if (m_FloorMat != null) Destroy(m_FloorMat);
        }

        void OnDrawGizmosSelected()
        {
            Transform eye = head != null ? head : transform;
            Gizmos.color = Color.yellow;
            Gizmos.DrawLine(eye.position, eye.position + eye.forward * range);
        }
    }
}
