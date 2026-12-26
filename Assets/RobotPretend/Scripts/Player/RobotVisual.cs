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
        // 습관 동작 (NpcHabit이 매 프레임 넣는다, 도)
        [HideInInspector] public float habitHeadNod;   // + 숙이기 / - 올려다보기
        [HideInInspector] public float habitHeadTilt;  // 갸웃
        [HideInInspector] public float habitArmRight;  // 오른팔 들기

        [Header("움직임 다듬기")]
        [Tooltip("걸을 때 몸이 위아래로 흔들리는 정도 (m)")]
        public float stepBob = 0.035f;
        [Tooltip("달릴 때 앞으로 기우는 각도")]
        public float runLean = 9f;
        [Tooltip("NPC가 가끔 고개를 돌려 둘러보는가")]
        public bool idleLookAround = true;

        [Header("소리")]
        public bool footsteps = true;
        [Tooltip("발소리 크기. 경비 로봇은 더 크고 낮게")]
        public float footstepVolume = 0.2f;

        static AudioClip[] s_Clanks;
        static AudioClip s_Thud, s_JumpServo, s_DashServo;
        AudioSource m_Audio;
        int m_LastStep;
        bool m_WasAirborne, m_WasDashing;
        Transform m_Model;
        Vector3 m_ModelPos;
        Quaternion m_ModelRot;
        float m_Lean;
        float m_LookYaw, m_LookTarget, m_NextLook;
        float m_Land;

        Transform m_LArm, m_RArm, m_LLeg, m_RLeg, m_Head;
        Quaternion m_LArmBase, m_RArmBase, m_LLegBase, m_RLegBase, m_HeadBase;
        Vector3 m_LastPos;
        float m_Phase;
        float m_Speed;
        float m_Work;
        float m_ForwardSign = 1f;
        RobotPlayer m_Player;
        bool m_Ready;
        // Mixamo 동작이 연결돼 있으면 팔다리는 Animator가 움직이고, 코드는 값만 넘긴다
        Animator m_Anim;
        bool m_WasCarrying, m_WasPressing;
        static readonly int P_Speed = Animator.StringToHash("Speed"), P_Air = Animator.StringToHash("Air"),
            P_Slide = Animator.StringToHash("Slide"), P_Look = Animator.StringToHash("Look"), P_Carry = Animator.StringToHash("Carry"),
            P_Work = Animator.StringToHash("Work"), P_Pickup = Animator.StringToHash("Pickup"), P_Button = Animator.StringToHash("Button");
        public bool Animated => m_Anim != null;

        // ---------------- 공중 자세 ----------------
        // Mixamo "fall"은 사람이 허우적대며 떨어지는 동작이라 로봇에게 어색했다 (은률 님).
        // 공중에서는 서 있는 동작 위에 각도를 더해서: 솟을 때 다리를 뻗고, 꼭대기에서 무릎을 접고, 내려올 때 발을 내린다.
        struct AirPose
        {
            public float thighL, thighR, kneeL, kneeR, toe, armOut, armSwing, elbow; // 도. thigh · armSwing은 앞이 +
            public static AirPose Lerp(AirPose a, AirPose b, float k) => new AirPose
            {
                thighL = Mathf.Lerp(a.thighL, b.thighL, k), thighR = Mathf.Lerp(a.thighR, b.thighR, k),
                kneeL = Mathf.Lerp(a.kneeL, b.kneeL, k), kneeR = Mathf.Lerp(a.kneeR, b.kneeR, k), toe = Mathf.Lerp(a.toe, b.toe, k),
                armOut = Mathf.Lerp(a.armOut, b.armOut, k), armSwing = Mathf.Lerp(a.armSwing, b.armSwing, k), elbow = Mathf.Lerp(a.elbow, b.elbow, k),
            };
        }
        static readonly AirPose Rise = new AirPose { thighL = 4f, thighR = 20f, kneeL = 10f, kneeR = 38f, toe = 28f, armOut = 10f, armSwing = -22f, elbow = 18f };
        static readonly AirPose Apex = new AirPose { thighL = 48f, thighR = 34f, kneeL = 78f, kneeR = 64f, toe = 12f, armOut = 24f, armSwing = 14f, elbow = 42f };
        static readonly AirPose Drop = new AirPose { thighL = 20f, thighR = 10f, kneeL = 30f, kneeR = 18f, toe = 8f, armOut = 34f, armSwing = 8f, elbow = 34f };
        const float AirFullSpeed = 5f;    // 이 속도로 솟거나 떨어지면 뻗은 자세, 0이면 꼭대기 자세
        const float AirDelay = 0.1f;      // 계단이나 턱에서 잠깐 뜬 것은 무시한다
        const float LandBend = 36f;       // 착지할 때 허벅지를 굽히는 각도
        Transform m_LShin, m_RShin, m_LFoot, m_RFoot, m_LFore, m_RFore;
        float m_LegLength, m_LastY, m_VelY, m_AirTime, m_AirWeight, m_ArmWeight;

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
            m_LShin = FindDeep(model, "LeftLowerLeg");
            m_RShin = FindDeep(model, "RightLowerLeg");
            m_LFoot = FindDeep(model, "LeftFoot");
            m_RFoot = FindDeep(model, "RightFoot");
            m_LFore = FindDeep(model, "LeftLowerArm");
            m_RFore = FindDeep(model, "RightLowerArm");
            if (m_LLeg && m_LShin && m_LFoot)
                m_LegLength = (Vector3.Distance(m_LLeg.position, m_LShin.position) + Vector3.Distance(m_LShin.position, m_LFoot.position)) / Mathf.Max(0.01f, transform.lossyScale.y);

            var anim = model.GetComponentInChildren<Animator>();
            if (anim != null && anim.runtimeAnimatorController != null && anim.avatar != null && anim.avatar.isHuman) m_Anim = anim;

            if (m_Anim == null)
            {
                LowerArm(m_LArm);
                LowerArm(m_RArm);
            }

            if (m_LArm) m_LArmBase = m_LArm.localRotation;
            if (m_RArm) m_RArmBase = m_RArm.localRotation;
            if (m_LLeg) m_LLegBase = m_LLeg.localRotation;
            if (m_RLeg) m_RLegBase = m_RLeg.localRotation;
            if (m_Head) m_HeadBase = m_Head.localRotation;

            // 오른쪽 축으로 + 회전했을 때 아래 방향이 앞으로 가는지 확인 (모델 축이 달라도 동작하게)
            Vector3 test = Quaternion.AngleAxis(30f, transform.right) * Vector3.down;
            m_ForwardSign = Vector3.Dot(test, transform.forward) > 0f ? 1f : -1f;

            m_Model = model;
            m_ModelPos = model.localPosition;
            m_ModelRot = model.localRotation;

            if (footsteps)
            {
                if (s_Clanks == null)
                {
                    s_Clanks = new AudioClip[4];
                    for (int i = 0; i < 4; i++) s_Clanks[i] = ToneUtil.Clank(i + 1);
                    s_Thud = ToneUtil.Thud();
                    s_JumpServo = ToneUtil.Servo(0.35f, 300f, 900f);
                    s_DashServo = ToneUtil.Servo(0.22f, 500f, 1400f);
                }
                m_Audio = gameObject.AddComponent<AudioSource>();
                m_Audio.playOnAwake = false;
                m_Audio.spatialBlend = 1f;
                m_Audio.rolloffMode = AudioRolloffMode.Linear;
                m_Audio.minDistance = 1.5f;
                m_Audio.maxDistance = m_Player != null ? 14f : 9f; // 일하는 로봇들의 발소리는 가까이서만
                float scale = transform.lossyScale.y * (model != null ? model.localScale.y : 1f);
                m_Audio.pitch = scale > 1.05f ? 0.75f : 1f; // 큰 로봇은 낮은 소리
            }
            m_NextLook = Time.time + Random.Range(3f, 8f);

            m_LastPos = transform.position;
            m_LastY = m_LastPos.y;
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

            if (m_Anim != null) { UpdateAnimator(working); PoseInAir(dt, working); goto AfterLimbs; }

            if (m_LLeg) { m_LLeg.localRotation = m_LLegBase; m_LLeg.rotation = Quaternion.AngleAxis(swing * s, right) * m_LLeg.rotation; }
            if (m_RLeg) { m_RLeg.localRotation = m_RLegBase; m_RLeg.rotation = Quaternion.AngleAxis(-swing * s, right) * m_RLeg.rotation; }

            float armWork = (workArmRaise * m_Work + workBob) * s;
            if (m_LArm) { m_LArm.localRotation = m_LArmBase; m_LArm.rotation = Quaternion.AngleAxis(-swing * s + armWork, right) * m_LArm.rotation; }
            if (m_RArm) { m_RArm.localRotation = m_RArmBase; m_RArm.rotation = Quaternion.AngleAxis(swing * s + armWork - workBob * 2f * s + habitArmRight * s, right) * m_RArm.rotation; }

            AfterLimbs:
            // NPC: 가끔 고개를 돌려 둘러본다 (일하거나 멈춘 동안은 안 함)
            if (idleLookAround && m_Player == null && !frozen)
            {
                if (Time.time > m_NextLook)
                {
                    m_LookTarget = Mathf.Abs(m_LookTarget) > 1f ? 0f : Random.Range(-35f, 35f);
                    m_NextLook = Time.time + (m_LookTarget == 0f ? Random.Range(4f, 9f) : Random.Range(1f, 2f));
                }
                // 로봇답게 뚝뚝 끊어서 돌린다
                m_LookYaw = Mathf.MoveTowards(m_LookYaw, m_LookTarget, 140f * dt);
            }
            else m_LookYaw = Mathf.MoveTowards(m_LookYaw, 0f, 140f * dt);

            if (m_Head)
            {
                if (m_Anim == null) m_Head.localRotation = m_HeadBase;
                if (working && m_Anim == null) m_Head.rotation = Quaternion.AngleAxis(18f * s * m_Work, right) * m_Head.rotation; // 작업대를 내려다본다
                if (Mathf.Abs(m_LookYaw) > 0.1f) m_Head.rotation = Quaternion.AngleAxis(m_LookYaw, Vector3.up) * m_Head.rotation;
                if (Mathf.Abs(habitHeadNod) > 0.1f) m_Head.rotation = Quaternion.AngleAxis(habitHeadNod * s, right) * m_Head.rotation;
                if (Mathf.Abs(habitHeadTilt) > 0.1f) m_Head.rotation = Quaternion.AngleAxis(habitHeadTilt, transform.forward) * m_Head.rotation;
            }

            // 몸 전체: 걸음마다 위아래, 달리면 앞으로 기울기, 착지하면 살짝 주저앉기
            bool airborne = m_Player != null && m_Player.IsSpawned && m_Player.Has(RobotPlayer.Flag.Airborne);
            bool dashing = m_Player != null && m_Player.IsSpawned && m_Player.Has(RobotPlayer.Flag.Dashing);
            float speed01 = Mathf.Clamp01(m_Speed / 2f);
            float bob = airborne || m_Anim != null ? 0f : Mathf.Abs(Mathf.Sin(m_Phase)) * stepBob * speed01;
            float leanTarget = dashing ? runLean * 2f : (m_Anim != null ? 0f : runLean * Mathf.Clamp01((m_Speed - 2.2f) / 3f));
            m_Lean = Mathf.Lerp(m_Lean, leanTarget, 1f - Mathf.Exp(-8f * dt));
            m_Land = Mathf.MoveTowards(m_Land, 0f, dt * 4f);
            if (m_Model != null)
            {
                m_Model.localPosition = m_ModelPos + Vector3.up * (bob - LandDrop());
                m_Model.localRotation = Quaternion.AngleAxis(m_Lean, Vector3.right) * m_ModelRot;
            }

            // 소리: 발소리, 뛰기/대시 모터, 착지
            if (m_Audio != null)
            {
                int step = Mathf.FloorToInt(m_Phase / Mathf.PI);
                if (step != m_LastStep && !airborne && m_Speed > 0.4f && !frozen)
                {
                    float v = footstepVolume * Mathf.Lerp(0.6f, 1.3f, Mathf.Clamp01(m_Speed / 6f)) * (m_Player != null ? 1f : 0.35f); // 공장 로봇(작업 소리)은 훨씬 작게
                    m_Audio.PlayOneShot(s_Clanks[Mathf.Abs(step) % s_Clanks.Length], AudioMix.S(v));
                }
                m_LastStep = step;
                if (airborne && !m_WasAirborne) m_Audio.PlayOneShot(s_JumpServo, AudioMix.S(0.16f));
                if (!airborne && m_WasAirborne) { m_Audio.PlayOneShot(s_Thud, AudioMix.S(m_Player != null && m_Player.QuietLanding ? 0.08f : 0.25f)); m_Land = m_Anim != null ? m_AirWeight : 1f; }
                if (dashing && !m_WasDashing) m_Audio.PlayOneShot(s_DashServo, AudioMix.S(0.28f));
            }
            m_WasAirborne = airborne;
            m_WasDashing = dashing;
        }

        void UpdateAnimator(bool working)
        {
            bool spawned = m_Player != null && m_Player.IsSpawned;
            bool carrying = spawned && m_Player.Carry != CarryKind.None;
            bool pressing = spawned && m_Player.Has2(RobotPlayer.Flag2.Pressing);
            m_Anim.speed = frozen ? 0f : 1f; // 펌웨어 업데이트: 그 자세 그대로 멈춘다
            // 공중에서는 발을 구르지 않게 서 있는 동작으로 두고, 자세는 PoseInAir가 더한다 (컨트롤러의 Fall은 쓰지 않는다)
            m_Anim.SetFloat(P_Speed, m_AirTime > AirDelay ? 0f : m_Speed, 0.08f, Time.deltaTime);
            m_Anim.SetBool(P_Air, false);
            m_Anim.SetBool(P_Slide, spawned && m_Player.Has2(RobotPlayer.Flag2.Sliding));
            m_Anim.SetBool(P_Carry, carrying);
            m_Anim.SetBool(P_Work, working);
            m_Anim.SetBool(P_Look, m_Player == null && (Mathf.Abs(habitHeadTilt) > 1f || Mathf.Abs(habitHeadNod) > 1f || Mathf.Abs(habitArmRight) > 1f));
            if (carrying && !m_WasCarrying) m_Anim.SetTrigger(P_Pickup);
            if (pressing && !m_WasPressing) m_Anim.SetTrigger(P_Button);
            m_WasCarrying = carrying;
            m_WasPressing = pressing;
        }

        /// <summary>공중 자세와 착지할 때 무릎 굽히기. Animator가 이번 프레임에 놓은 팔다리에 각도를 더한다.</summary>
        void PoseInAir(float dt, bool working)
        {
            float y = transform.position.y, vel = (y - m_LastY) / dt;
            m_LastY = y;
            if (frozen || m_Player == null || !m_Player.IsSpawned) { m_AirTime = 0f; m_AirWeight = Mathf.MoveTowards(m_AirWeight, 0f, dt * 8f); return; }
            if (Mathf.Abs(vel) > 40f) vel = 0f; // 순간이동은 무시
            m_VelY = Mathf.Lerp(m_VelY, vel, 1f - Mathf.Exp(-14f * dt));

            bool air = m_Player.Has(RobotPlayer.Flag.Airborne) && !m_Player.Has2(RobotPlayer.Flag2.Sliding);
            m_AirTime = air ? m_AirTime + dt : 0f;
            m_AirWeight = Mathf.MoveTowards(m_AirWeight, m_AirTime > AirDelay || (air && m_VelY > 2f) ? 1f : 0f, dt * 7f);
            // 물건을 들거나 일하는 팔은 그대로 둔다
            m_ArmWeight = Mathf.MoveTowards(m_ArmWeight, working || m_Player.Carry != CarryKind.None ? 0f : 1f, dt * 6f);

            float w = Mathf.SmoothStep(0f, 1f, m_AirWeight), land = LandBend * m_Land * (1f - w);
            if (w < 0.001f && land < 0.1f) return;
            float k = Mathf.Clamp(m_VelY / AirFullSpeed, -1f, 1f);
            var p = AirPose.Lerp(Apex, k > 0f ? Rise : Drop, Mathf.Abs(k));
            Leg(m_LLeg, m_LShin, m_LFoot, p.thighL * w + land, p.kneeL * w + land * 2f, p.toe * w);
            Leg(m_RLeg, m_RShin, m_RFoot, p.thighR * w + land, p.kneeR * w + land * 2f, p.toe * w);
            float a = w * m_ArmWeight;
            Arm(m_LArm, m_LFore, -p.armOut * a, p.armSwing * a, p.elbow * a);
            Arm(m_RArm, m_RFore, p.armOut * a, p.armSwing * a, p.elbow * a);
        }

        /// <summary>착지할 때 몸이 내려가는 높이. 무릎을 굽힌 만큼이라 발이 바닥에 남는다.</summary>
        float LandDrop()
        {
            if (m_Anim == null || m_Player == null) return m_Land * 0.12f;
            float bend = LandBend * m_Land * (1f - Mathf.SmoothStep(0f, 1f, m_AirWeight));
            return m_LegLength * (1f - Mathf.Cos(bend * Mathf.Deg2Rad));
        }

        void Leg(Transform thigh, Transform shin, Transform foot, float forward, float knee, float toeDown)
        {
            Swing(thigh, forward);
            Swing(shin, -knee);
            Swing(foot, knee - forward - toeDown); // 발바닥은 바닥과 나란히, 거기서 발끝만 내린다
        }

        void Arm(Transform upper, Transform fore, float side, float swing, float elbow)
        {
            if (upper) upper.rotation = Quaternion.AngleAxis(side, transform.forward) * upper.rotation;
            Swing(upper, swing);
            Swing(fore, elbow);
        }

        /// <summary>아래로 늘어진 팔다리를 앞으로(+) 돌린다.</summary>
        void Swing(Transform bone, float degrees)
        {
            if (bone) bone.rotation = Quaternion.AngleAxis(degrees * m_ForwardSign, transform.right) * bone.rotation;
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
