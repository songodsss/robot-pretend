using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 1인칭 로봇 손. 내 몸은 내 화면에서 숨기기 때문에(PlayerCamera), 손이 필요한 순간에만 카메라 앞에 두 손을 따로 보여 준다.
    /// - 튜토리얼 시작: 몸이 저절로 일하는 동안, "손이 이상하지?"에서는 손을 들어 보여 준다
    /// - 작업대에서 Q / E로 일하는 동안
    /// - 튜토리얼 나사 통을 들고 있는 동안
    /// 모양은 U-07 모델의 팔(네모 팔뚝, 동그란 손목, 집게 손가락)을 닮은 상자로 만들고, 색은 내 로봇 모델의 재질을 그대로 쓴다.
    /// PlayerCamera가 알아서 붙인다 (씬을 다시 만들 필요 없음). 내 화면에만 보인다.
    /// </summary>
    public class ViewHands : MonoBehaviour
    {
        /// <summary>손이 쓰는 레이어 (Unity 기본 4번 Water). 거울 카메라는 이 레이어를 빼고 그린다.</summary>
        public const int Layer = 4;

        public static ViewHands Instance { get; private set; }

        class Hand { public Transform root, wrist; public readonly Transform[] fingers = new Transform[2]; public float side; }
        readonly Hand[] m_Hands = new Hand[2];
        Transform m_Root;
        float m_Show, m_Work, m_Raise, m_Hold;
        Camera m_Camera;

        void Awake()
        {
            Instance = this;
            m_Camera = GetComponent<Camera>();
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        void Build(RobotPlayer me)
        {
            m_Root = new GameObject("ViewHands").transform;
            m_Root.SetParent(transform, false);
            Material white = null, joint = null, steel = null;
            var visual = me.GetComponent<RobotVisual>();
            if (visual != null && visual.model != null)
                foreach (var r in visual.model.GetComponentsInChildren<Renderer>(true))
                    foreach (var m in r.sharedMaterials)
                    {
                        if (m == null) continue;
                        if (white == null && m.name.Contains("OffWhite")) white = m;
                        else if (joint == null && m.name.Contains("Joint")) joint = m;
                        else if (steel == null && m.name.Contains("Steel")) steel = m;
                    }
            if (white == null) white = MaterialUtil.CreateLit(new Color(0.76f, 0.74f, 0.69f), 0.25f);
            if (joint == null) joint = MaterialUtil.CreateLit(new Color(0.18f, 0.18f, 0.2f), 0.4f);
            if (steel == null) steel = MaterialUtil.CreateLit(new Color(0.38f, 0.38f, 0.4f), 0.55f, 0.6f);

            for (int i = 0; i < 2; i++)
            {
                var h = m_Hands[i] = new Hand { side = i == 0 ? -1f : 1f };
                h.root = Pivot("Arm", m_Root, Vector3.zero);
                // 팔뚝은 +Z(화면 안쪽)로 뻗는다. 모델 그대로면 팔뚝이 손을 가려서, 팔뚝은 조금 가늘게 손은 조금 크게
                Piece(PrimitiveType.Cube, h.root, new Vector3(0f, 0f, -0.01f), new Vector3(0.1f, 0.1f, 0.30f), white);
                Piece(PrimitiveType.Cube, h.root, new Vector3(0f, 0f, 0.15f), new Vector3(0.085f, 0.085f, 0.03f), joint); // 소매 끝
                Piece(PrimitiveType.Cylinder, h.root, new Vector3(0f, 0f, 0.19f), new Vector3(0.09f, 0.025f, 0.09f), joint).localRotation = Quaternion.Euler(90f, 0f, 0f);
                h.wrist = Pivot("Hand", h.root, new Vector3(0f, 0f, 0.22f));
                h.wrist.localScale = Vector3.one * 1.4f;
                Piece(PrimitiveType.Cube, h.wrist, new Vector3(0f, 0f, 0.02f), new Vector3(0.085f, 0.07f, 0.05f), steel);
                for (int f = 0; f < 2; f++)
                {
                    float up = f == 0 ? 1f : -1f;
                    var finger = h.fingers[f] = Pivot("Finger", h.wrist, new Vector3(up * 0.03f, 0f, 0.045f));
                    Piece(PrimitiveType.Cube, finger, new Vector3(0f, 0f, 0.04f), new Vector3(0.022f, 0.028f, 0.09f), steel);
                    Piece(PrimitiveType.Cylinder, finger, Vector3.zero, new Vector3(0.03f, 0.018f, 0.03f), joint);
                    var tip = Pivot("Tip", finger, new Vector3(0f, 0f, 0.085f));
                    tip.localRotation = Quaternion.Euler(0f, -up * 38f, 0f);
                    Piece(PrimitiveType.Cube, tip, new Vector3(0f, 0f, 0.022f), new Vector3(0.02f, 0.026f, 0.05f), steel);
                }
            }
            m_Root.gameObject.SetActive(false);
        }

        static Transform Pivot(string name, Transform parent, Vector3 pos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            t.gameObject.layer = Layer;
            return t;
        }

        static Transform Piece(PrimitiveType type, Transform parent, Vector3 pos, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            var col = go.GetComponent<Collider>();
            col.enabled = false; // Destroy는 프레임 끝에 되니까 그 전에 몸에 걸리지 않게
            Destroy(col);
            go.layer = Layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        void LateUpdate()
        {
            var me = RobotPlayer.Local;
            var tut = TutorialDirector.Instance;
            var sus = me != null ? me.Suspicion : null;
            bool can = me != null && me.IsSpawned && (m_Camera == null || m_Camera.enabled) && !CutscenePlayer.Playing && !me.IsBrainwashed
                       && (sus == null || (!sus.IsHidden && !sus.IsCaptured));
            bool raise = can && tut != null && tut.ShowHands;
            bool hold = can && TutorialItem.IsHeld;
            bool work = can && !raise && !hold && me.Has(RobotPlayer.Flag.Working);
            bool show = raise || hold || work;
            if (m_Root == null)
            {
                if (!show) return;
                Build(me);
            }
            float dt = Time.deltaTime;
            m_Show = can ? Mathf.MoveTowards(m_Show, show ? 1f : 0f, dt * 3f) : 0f;
            m_Work = Mathf.MoveTowards(m_Work, work ? 1f : 0f, dt * 4f);
            m_Raise = Mathf.MoveTowards(m_Raise, raise ? 1f : 0f, dt * 1.6f);
            m_Hold = Mathf.MoveTowards(m_Hold, hold ? 1f : 0f, dt * 5f);
            bool on = m_Show > 0.001f;
            if (m_Root.gameObject.activeSelf != on) m_Root.gameObject.SetActive(on);
            if (!on) return;

            float t = Time.time;
            float ease = Mathf.SmoothStep(0f, 1f, m_Show), up = Mathf.SmoothStep(0f, 1f, m_Raise);
            foreach (var h in m_Hands)
            {
                float s = h.side;
                // 일하는 박자는 몸 동작(RobotVisual)과 같은 빠르기. 두 손이 번갈아 조인다
                float beat = Mathf.Sin(t * 9f + (s > 0f ? 0f : Mathf.PI)) * m_Work;
                Vector3 pos = new Vector3(s * 0.21f, -0.25f + beat * 0.012f, 0.36f + beat * 0.03f);
                Vector3 raised = new Vector3(s * 0.2f, -0.24f + Mathf.Sin(t * 1.3f + s) * 0.006f, 0.46f);
                Vector3 holding = new Vector3(s * 0.25f, -0.25f, 0.36f);
                pos = Vector3.Lerp(Vector3.Lerp(pos, raised, up), holding, m_Hold);
                pos.y -= (1f - ease) * 0.4f;
                h.root.localPosition = pos;
                h.root.localRotation = Quaternion.Euler(Mathf.Lerp(-8f, -52f, up), Mathf.Lerp(-s * 16f, -s * 10f, up), 0f);
                // 손목: 일할 땐 나사를 돌리고, 손을 보여 줄 땐 천천히 뒤집어 본다
                float roll = beat * 35f + up * (Mathf.Sin(t * 1.6f) * 50f) * s;
                h.wrist.localRotation = Quaternion.Euler(0f, 0f, roll * (1f - m_Hold));
                float open = Mathf.Lerp(12f, 8f + 20f * (0.5f + 0.5f * Mathf.Sin(t * 3.2f)), up);
                open = Mathf.Lerp(open, 20f, m_Hold);
                h.fingers[0].localRotation = Quaternion.Euler(0f, open, 0f);
                h.fingers[1].localRotation = Quaternion.Euler(0f, -open, 0f);
            }
        }
    }
}
