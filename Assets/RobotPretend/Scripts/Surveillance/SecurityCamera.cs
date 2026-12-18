using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 좌우로 천천히 도는 감시 카메라.
    /// 회전은 서버 시간으로 계산하므로 모든 플레이어 화면에서 똑같이 돈다 (따로 동기화할 필요 없음).
    /// 시야 범위가 반투명 원뿔과 스포트라이트로 보이고, 나를 보고 있으면 빨갛게 변한다.
    /// </summary>
    public class SecurityCamera : SurveillanceEye
    {
        [Header("회전")]
        [Tooltip("좌우로 도는 기둥 (비우면 자기 자신)")]
        public Transform head;
        [Tooltip("좌우로 도는 전체 각도 (도)")]
        public float sweepAngle = 70f;
        [Tooltip("한 번 왕복하는 데 걸리는 시간 (초)")]
        public float sweepPeriod = 10f;
        [Range(0f, 1f)] public float phaseOffset;
        [Tooltip("아래로 숙인 각도 (도)")]
        public float pitch = 30f;

        [Header("보이는 효과")]
        public Light spotLight;
        public Color idleColor = new Color(1f, 0.92f, 0.55f, 1f);
        public Color seeingOtherColor = new Color(1f, 0.6f, 0.15f, 1f);
        public Color seeingMeColor = new Color(1f, 0.15f, 0.1f, 1f);
        [Range(0f, 1f)] public float coneAlpha = 0.12f;
        [Tooltip("원뿔에 쓸 반투명 머티리얼 (씬 생성기가 넣어준다). 비우면 코드로 만든다.")]
        public Material coneMaterialTemplate;

        float m_BaseYaw;
        MeshRenderer m_Cone;
        Material m_ConeMat;

        public override Transform EyeTransform => head != null ? head : transform;

        void Awake()
        {
            if (head == null) head = transform;
            m_BaseYaw = head.eulerAngles.y;
            BuildCone();
        }

        void Update()
        {
            float period = sweepPeriod;
            var director = ChapterDirector.Instance;
            if (director != null && director.IsAssembling) period *= 0.6f; // 조립 중엔 더 빨리 돈다

            double t = GameClock.Now / period + phaseOffset;
            float yaw = m_BaseYaw + Mathf.Sin((float)(t % 1.0) * Mathf.PI * 2f) * sweepAngle * 0.5f;
            head.rotation = Quaternion.Euler(pitch, yaw, 0f);

            UpdateColor();
        }

        void UpdateColor()
        {
            Color c = idleColor;
            var local = RobotPlayer.Local;
            if (local != null && CanSee(local)) c = seeingMeColor;
            else
            {
                foreach (var p in RobotPlayer.All)
                {
                    if (p != local && CanSee(p)) { c = seeingOtherColor; break; }
                }
            }

            if (spotLight != null) spotLight.color = c;
            if (m_ConeMat != null)
            {
                Color cc = c; cc.a = coneAlpha;
                if (m_ConeMat.HasProperty("_BaseColor")) m_ConeMat.SetColor("_BaseColor", cc);
                if (m_ConeMat.HasProperty("_Color")) m_ConeMat.SetColor("_Color", cc);
            }
        }

        /// <summary>시야를 보여주는 반투명 원뿔을 코드로 만든다.</summary>
        void BuildCone()
        {
            var go = new GameObject("ViewCone");
            go.transform.SetParent(head, false);
            var mf = go.AddComponent<MeshFilter>();
            m_Cone = go.AddComponent<MeshRenderer>();
            m_Cone.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            m_Cone.receiveShadows = false;

            const int segments = 24;
            float len = range;
            float radius = Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad) * len;
            var verts = new Vector3[segments + 1];
            var tris = new int[segments * 6]; // 앞뒷면 모두 (안쪽에서도 보이게)
            verts[0] = Vector3.zero;
            for (int i = 0; i < segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                verts[i + 1] = new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, len);
                tris[i * 3] = 0;
                tris[i * 3 + 1] = i + 1;
                tris[i * 3 + 2] = (i + 1) % segments + 1;
                int b = segments * 3 + i * 3;
                tris[b] = 0;
                tris[b + 1] = (i + 1) % segments + 1;
                tris[b + 2] = i + 1;
            }
            var mesh = new Mesh { name = "ViewConeMesh", vertices = verts, triangles = tris };
            mesh.RecalculateNormals();
            mf.sharedMesh = mesh;

            m_ConeMat = coneMaterialTemplate != null
                ? new Material(coneMaterialTemplate)
                : MaterialUtil.CreateTransparent(idleColor, coneAlpha);
            m_Cone.sharedMaterial = m_ConeMat;
        }

        void OnDrawGizmosSelected()
        {
            Transform eye = head != null ? head : transform;
            Gizmos.color = Color.yellow;
            Gizmos.DrawLine(eye.position, eye.position + eye.forward * range);
        }
    }
}
