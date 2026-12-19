using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 컷신 배우: 정해진 시간에 길(path)을 따라 걷는다. 걸음 모양은 RobotVisual이 움직임을 보고 저절로 만든다.
    /// 컷이 아닐 때는 처음 자리에 서 있다 (무대는 멀리 있어서 게임 중엔 안 보인다).
    /// </summary>
    public class CutsceneMover : MonoBehaviour
    {
        public int cut;
        [Tooltip("무대 기준이 아니라 월드 좌표")]
        public Vector3[] path;
        public float startTime;
        public float speed = 1.3f;
        [Tooltip("길 끝에 닿으면 사라진다 (문 안으로 들어간 사람들)")]
        public bool hideAtEnd;
        [Tooltip("이 시간 전에는 안 보인다 (포드에서 나오는 로봇)")]
        public bool hiddenBeforeStart;

        Vector3 m_StartPos;
        Quaternion m_StartRot;
        Renderer[] m_Renderers;

        void Awake()
        {
            m_StartPos = transform.position;
            m_StartRot = transform.rotation;
            m_Renderers = GetComponentsInChildren<Renderer>(true);
        }

        void OnEnable() { CutscenePlayer.Finished += OnFinished; CutscenePlayer.Started += OnStarted; }
        void OnDisable() { CutscenePlayer.Finished -= OnFinished; CutscenePlayer.Started -= OnStarted; }

        void OnStarted(int id) { if (id == cut) ResetPose(); }
        void OnFinished(int id) { if (id == cut) ResetPose(); }

        void ResetPose()
        {
            transform.SetPositionAndRotation(m_StartPos, m_StartRot);
            SetVisible(!hiddenBeforeStart);
        }

        void SetVisible(bool v) { foreach (var r in m_Renderers) if (r != null) r.enabled = v; }

        void Update()
        {
            if (!CutscenePlayer.IsPlaying(cut) || path == null || path.Length < 2) return;
            float t = CutscenePlayer.T - startTime;
            if (t < 0f) { SetVisible(!hiddenBeforeStart); return; }
            float dist = t * speed;
            for (int i = 0; i < path.Length - 1; i++)
            {
                float seg = Vector3.Distance(path[i], path[i + 1]);
                if (dist <= seg)
                {
                    Vector3 p = Vector3.Lerp(path[i], path[i + 1], seg > 0.001f ? dist / seg : 1f);
                    Vector3 dir = path[i + 1] - path[i]; dir.y = 0f;
                    transform.position = p;
                    if (dir.sqrMagnitude > 0.001f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), 360f * Time.deltaTime);
                    SetVisible(true);
                    return;
                }
                dist -= seg;
            }
            transform.position = path[path.Length - 1];
            SetVisible(!hideAtEnd);
        }
    }

    /// <summary>
    /// 컷신 배우의 자세: 앉기, 팔 뻗기, 올려다보기, 리모컨 들기. RobotVisual 다음에 뼈를 돌린다.
    /// 고개 돌리기(turnHeadAt)도 할 수 있다.
    /// </summary>
    [DefaultExecutionOrder(1001)]
    public class CutscenePose : MonoBehaviour
    {
        public enum Pose { None, Sit, Reach, LookUp, Hold }

        public int cut;
        public Pose pose = Pose.None;
        [Tooltip("이 시간(초)에 고개를 돌린다. 음수면 안 돌림")]
        public float turnHeadAt = -1f;
        public float turnHeadDegrees = 0f;
        [Tooltip("이 시간부터 팔을 뻗는다 (Reach 자세)")]
        public float reachAt = 0f;

        Transform m_LUp, m_RUp, m_LLow, m_RLow, m_LArm, m_RArm, m_Head;
        Quaternion m_LLowBase, m_RLowBase;
        float m_Sign = 1f;
        bool m_Ready;

        void Start()
        {
            var model = transform.childCount > 0 ? transform.GetChild(0) : transform;
            m_LUp = RobotVisual.FindDeep(model, "LeftUpperLeg");
            m_RUp = RobotVisual.FindDeep(model, "RightUpperLeg");
            m_LLow = RobotVisual.FindDeep(model, "LeftLowerLeg");
            m_RLow = RobotVisual.FindDeep(model, "RightLowerLeg");
            m_LArm = RobotVisual.FindDeep(model, "LeftUpperArm");
            m_RArm = RobotVisual.FindDeep(model, "RightUpperArm");
            m_Head = RobotVisual.FindDeep(model, "Head");
            if (m_LLow) m_LLowBase = m_LLow.localRotation;
            if (m_RLow) m_RLowBase = m_RLow.localRotation;
            Vector3 test = Quaternion.AngleAxis(30f, transform.right) * Vector3.down;
            m_Sign = Vector3.Dot(test, transform.forward) > 0f ? 1f : -1f;
            m_Ready = true;
        }

        void Rot(Transform b, float deg, Vector3 axis) { if (b) b.rotation = Quaternion.AngleAxis(deg * m_Sign, axis) * b.rotation; }

        void LateUpdate()
        {
            if (!m_Ready) return;
            Vector3 right = transform.right;
            if (m_LLow) m_LLow.localRotation = m_LLowBase;
            if (m_RLow) m_RLow.localRotation = m_RLowBase;
            float t = CutscenePlayer.IsPlaying(cut) ? CutscenePlayer.T : 0f;

            switch (pose)
            {
                case Pose.Sit:
                    Rot(m_LUp, 80f, right); Rot(m_RUp, 80f, right);
                    Rot(m_LLow, -80f, right); Rot(m_RLow, -80f, right);
                    Rot(m_LArm, 35f, right); Rot(m_RArm, 35f, right);
                    break;
                case Pose.Reach:
                {
                    float k = Mathf.Clamp01((t - reachAt) / 1.5f);
                    Rot(m_RArm, 150f * k, right);
                    break;
                }
                case Pose.LookUp:
                    if (m_Head) m_Head.rotation = Quaternion.AngleAxis(-25f * m_Sign, right) * m_Head.rotation;
                    break;
                case Pose.Hold:
                    Rot(m_LArm, 60f, right); Rot(m_RArm, 60f, right);
                    break;
            }

            if (turnHeadAt >= 0f && m_Head)
            {
                float k = Mathf.Clamp01((t - turnHeadAt) / 0.6f);
                m_Head.rotation = Quaternion.AngleAxis(turnHeadDegrees * k, Vector3.up) * m_Head.rotation;
            }
        }
    }

    /// <summary>
    /// 컷신 효과: 돌기(녹음기 릴), 깜빡임, 숨쉬듯 밝아지기, 흔들리는 전등, 커지며 나타나기, 퍼지는 음파 고리, 서서히 꺼지기.
    /// </summary>
    public class CutsceneFx : MonoBehaviour
    {
        public enum Kind { Spin, Blink, Pulse, Swing, GrowIn, Ripple, FadeOut, Glitch }

        public int cut;
        public Kind kind;
        public float start;
        public float duration = 2f;
        public float speed = 1f;
        public float amount = 1f;
        public Light targetLight;

        Vector3 m_Scale;
        Vector3 m_Pos;
        Quaternion m_Rot;
        float m_Intensity;
        Renderer[] m_Renderers;

        void Awake()
        {
            m_Scale = transform.localScale;
            m_Pos = transform.localPosition;
            m_Rot = transform.localRotation;
            if (targetLight == null) targetLight = GetComponent<Light>();
            if (targetLight != null) m_Intensity = targetLight.intensity;
            m_Renderers = GetComponentsInChildren<Renderer>(true);
            Apply(0f, false);
        }

        void Update()
        {
            bool on = CutscenePlayer.IsPlaying(cut);
            Apply(on ? CutscenePlayer.T : 0f, on);
        }

        void SetVisible(bool v) { foreach (var r in m_Renderers) if (r != null) r.enabled = v; }

        void Apply(float t, bool playing)
        {
            float local = t - start;
            switch (kind)
            {
                case Kind.Spin:
                    transform.localRotation = m_Rot * Quaternion.Euler(0f, playing ? t * 180f * speed : 0f, 0f); // 원판(원기둥)의 축 = 자기 Y축
                    break;
                case Kind.Blink:
                    bool vis = !playing || local < 0f || local > duration || Mathf.Repeat(local * speed, 1f) < 0.5f;
                    SetVisible(vis);
                    if (targetLight) targetLight.enabled = vis;
                    break;
                case Kind.Pulse:
                    if (targetLight) targetLight.intensity = m_Intensity * (1f + amount * Mathf.Sin(t * speed * 2f * Mathf.PI));
                    break;
                case Kind.Swing:
                    transform.localRotation = m_Rot * Quaternion.Euler(Mathf.Sin(t * speed) * amount, 0f, Mathf.Cos(t * speed * 0.7f) * amount * 0.5f);
                    break;
                case Kind.GrowIn:
                {
                    float k = playing ? Mathf.Clamp01(local / Mathf.Max(0.01f, duration)) : 0f;
                    transform.localScale = m_Scale * k;
                    SetVisible(k > 0.01f);
                    if (targetLight) targetLight.intensity = m_Intensity * k;
                    break;
                }
                case Kind.Ripple:
                {
                    // 음파 고리: start부터 계속 퍼졌다 사라짐을 반복
                    if (!playing || local < 0f) { SetVisible(false); break; }
                    float k = Mathf.Repeat(local * speed, 1f);
                    transform.localScale = m_Scale * (0.3f + k * amount);
                    SetVisible(k < 0.85f);
                    break;
                }
                case Kind.Glitch:
                {
                    // 지직거림: start부터 duration 동안 옆으로 튀고 잠깐씩 사라진다 (amount = 튀는 거리)
                    bool on = playing && local >= 0f && local <= duration;
                    if (!on) { transform.localPosition = m_Pos; break; }
                    float n = Mathf.PerlinNoise(t * speed * 7f, 0.37f);
                    float jump = n > 0.72f ? (n - 0.72f) * 3.5f * amount : 0f;
                    transform.localPosition = m_Pos + new Vector3(Mathf.Sin(t * 91f) * jump, 0f, 0f);
                    SetVisible(Mathf.PerlinNoise(t * speed * 5f, 2.1f) > 0.18f);
                    break;
                }
                case Kind.FadeOut:
                {
                    float k = playing ? 1f - Mathf.Clamp01(local / Mathf.Max(0.01f, duration)) : 1f;
                    if (targetLight) targetLight.intensity = m_Intensity * k;
                    SetVisible(k > 0.05f);
                    break;
                }
            }
        }
    }

    /// <summary>
    /// 컷신의 사람: 움직이면 팔다리를 흔들며 걷는다. 고개는 살짝 숙이고 있다 (체념한 느낌).
    /// </summary>
    public class CutsceneHuman : MonoBehaviour
    {
        public Transform legL, legR, armL, armR, head;
        public float headDown = 12f;

        Vector3 m_Last;
        float m_Phase, m_Speed;

        void Start() { m_Last = transform.position; }

        void LateUpdate()
        {
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector3 d = transform.position - m_Last; d.y = 0f;
            m_Last = transform.position;
            float inst = d.magnitude / dt;
            if (inst > 20f) inst = 0f;
            m_Speed = Mathf.Lerp(m_Speed, inst, 1f - Mathf.Exp(-10f * dt));
            m_Phase += m_Speed * 1.7f * Mathf.PI * dt;
            float sw = Mathf.Sin(m_Phase) * 26f * Mathf.Clamp01(m_Speed / 0.9f);
            if (legL) legL.localRotation = Quaternion.Euler(sw, 0, 0);
            if (legR) legR.localRotation = Quaternion.Euler(-sw, 0, 0);
            if (armL) armL.localRotation = Quaternion.Euler(-sw * 0.7f, 0, 4f);
            if (armR) armR.localRotation = Quaternion.Euler(sw * 0.7f, 0, -4f);
            if (head) head.localRotation = Quaternion.Euler(headDown, 0, 0);
        }
    }
}
