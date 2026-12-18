using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 로봇 모델(U-07)을 코드로 움직이는 간단한 애니메이션.
    /// 애니메이션 파일 없이도 팔을 내리고, 걸을 때 팔다리를 흔들고, 작업할 때 팔을 앞으로 든다.
    /// 나중에 Mixamo 애니메이션을 넣으면 이 스크립트는 꺼도 된다.
    ///
    /// 플레이어, NPC 작업 로봇, 경비 로봇이 모두 이 스크립트를 같이 쓴다.
    /// </summary>
    public class RobotVisual : MonoBehaviour
    {
        [Tooltip("모델이 들어 있는 자식 오브젝트. 비워두면 첫 번째 자식을 쓴다.")]
        public Transform model;
        [Tooltip("T-포즈에서 팔을 얼마나 내릴지 (도)")]
        public float armDownAngle = 75f;
        public float walkSwingDegrees = 24f;
        [Tooltip("1 m 걸을 때 발걸음 주기")]
        public float stepsPerMeter = 1.4f;
        [Tooltip("작업 중일 때 팔을 앞으로 드는 각도")]
        public float workArmRaise = 55f;

        [Header("색 바꾸기 (경비 로봇 등)")]
        public bool applyTint;
        public Color tintBody = new Color(0.25f, 0.25f, 0.28f);
        public Color tintAccent = new Color(0.8f, 0.15f, 0.1f);

        /// <summary>NPC처럼 외부에서 "작업 중" 자세를 켤 때.</summary>
        [HideInInspector] public bool workingOverride;
        /// <summary>펌웨어 업데이트 같은 이유로 완전히 멈출 때.</summary>
        [HideInInspector] public bool frozen;

        Transform m_LArm, m_RArm, m_LLeg, m_RLeg, m_Head;
        Quaternion m_LArmBase, m_RArmBase, m_LLegBase, m_RLegBase, m_HeadBase;
        Vector3 m_LastPos;
        float m_Phase;
        float m_Speed;
        float m_Work;
        float m_ForwardSign = 1f;
        RobotPlayer m_Player;
        bool m_Ready;

        void Start()
        {
            m_Player = GetComponent<RobotPlayer>();
            if (applyTint) Tint(tintBody, tintAccent);
            if (model == null && transform.childCount > 0) model = transform.GetChild(0);
            if (model == null) return;

            m_LArm = FindDeep(model, "LeftUpperArm");
            m_RArm = FindDeep(model, "RightUpperArm");
            m_LLeg = FindDeep(model, "LeftUpperLeg");
            m_RLeg = FindDeep(model, "RightUpperLeg");
            m_Head = FindDeep(model, "Head");

            LowerArm(m_LArm);
            LowerArm(m_RArm);

            if (m_LArm) m_LArmBase = m_LArm.localRotation;
            if (m_RArm) m_RArmBase = m_RArm.localRotation;
            if (m_LLeg) m_LLegBase = m_LLeg.localRotation;
            if (m_RLeg) m_RLegBase = m_RLeg.localRotation;
            if (m_Head) m_HeadBase = m_Head.localRotation;

            // 오른쪽 축으로 + 회전했을 때 아래 방향이 앞으로 가는지 확인 (모델 축이 달라도 동작하게)
            Vector3 test = Quaternion.AngleAxis(30f, transform.right) * Vector3.down;
            m_ForwardSign = Vector3.Dot(test, transform.forward) > 0f ? 1f : -1f;

            m_LastPos = transform.position;
            m_Ready = true;
        }

        void LowerArm(Transform upperArm)
        {
            if (upperArm == null || upperArm.childCount == 0) return;
            Vector3 dir = (upperArm.GetChild(0).position - upperArm.position).normalized;
            Vector3 axis = Vector3.Cross(dir, Vector3.down);
            if (axis.sqrMagnitude < 0.0001f) return;
            upperArm.rotation = Quaternion.AngleAxis(armDownAngle, axis.normalized) * upperArm.rotation;
        }

        void LateUpdate()
        {
            if (!m_Ready) return;

            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector3 delta = transform.position - m_LastPos;
            delta.y = 0f;
            m_LastPos = transform.position;
            float instSpeed = delta.magnitude / dt;
            if (instSpeed > 20f) instSpeed = 0f; // 순간이동은 무시
            m_Speed = Mathf.Lerp(m_Speed, frozen ? 0f : instSpeed, 1f - Mathf.Exp(-12f * dt));

            if (!frozen) m_Phase += m_Speed * stepsPerMeter * Mathf.PI * dt;
            float swing = Mathf.Sin(m_Phase) * walkSwingDegrees * Mathf.Clamp01(m_Speed / 2f);

            bool working = workingOverride || (m_Player != null && m_Player.IsSpawned && m_Player.Has(RobotPlayer.Flag.Working));
            m_Work = Mathf.MoveTowards(m_Work, working ? 1f : 0f, dt * 4f);
            float workBob = frozen ? 0f : Mathf.Sin(Time.time * 9f) * 10f * m_Work;

            Vector3 right = transform.right;
            float s = m_ForwardSign;

            if (m_LLeg) { m_LLeg.localRotation = m_LLegBase; m_LLeg.rotation = Quaternion.AngleAxis(swing * s, right) * m_LLeg.rotation; }
            if (m_RLeg) { m_RLeg.localRotation = m_RLegBase; m_RLeg.rotation = Quaternion.AngleAxis(-swing * s, right) * m_RLeg.rotation; }

            float armWork = (workArmRaise * m_Work + workBob) * s;
            if (m_LArm) { m_LArm.localRotation = m_LArmBase; m_LArm.rotation = Quaternion.AngleAxis(-swing * s + armWork, right) * m_LArm.rotation; }
            if (m_RArm) { m_RArm.localRotation = m_RArmBase; m_RArm.rotation = Quaternion.AngleAxis(swing * s + armWork - workBob * 2f * s, right) * m_RArm.rotation; }

            if (m_Head)
            {
                m_Head.localRotation = m_HeadBase;
                if (working) m_Head.rotation = Quaternion.AngleAxis(18f * s * m_Work, right) * m_Head.rotation; // 작업대를 내려다본다
            }
        }

        /// <summary>몸통 색과 포인트 색을 바꾼다 (경비 로봇, 다른 NPC 구분용).</summary>
        public void Tint(Color body, Color accent)
        {
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                var mats = r.materials;
                foreach (var m in mats)
                {
                    string n = m.name;
                    if (n.Contains("OffWhite")) SetColor(m, body);
                    else if (n.Contains("Mustard")) SetColor(m, accent);
                }
                r.materials = mats;
            }
        }

        static void SetColor(Material m, Color c)
        {
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        public static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var t = FindDeep(root.GetChild(i), name);
                if (t != null) return t;
            }
            return null;
        }
    }
}
