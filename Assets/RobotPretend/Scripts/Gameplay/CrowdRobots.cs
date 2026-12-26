using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RobotPretend
{
    /// <summary>
    /// 멀리서 보이는 로봇 무리 (100대 이상). 게임 규칙에는 끼지 않고 분위기만 만든다.
    /// 자식 "Template"(U-07 모델)을 한 번 굽고, 매 프레임 GPU 인스턴싱으로 한꺼번에 그린다.
    /// 그래서 로봇이 많아도 가볍다 (충돌, 소리, 네트워크 없음).
    /// - 일하는 로봇: 제자리에서 작업 동작처럼 위아래로 까딱인다
    /// - 걷는 로봇: 정해진 줄을 따라 왕복한다
    /// 펌웨어 업데이트 중에는 모두 멈춘다.
    /// 1막 조립홀·충전 숙소 무리는 12분 시간표에 맞춰 방을 옮겨 다닌다 (CrowdShifts).
    /// </summary>
    public class CrowdRobots : MonoBehaviour
    {
        [Tooltip("로봇 모델 (자식). 시작할 때 구워서 숨긴다")]
        public Transform template;
        [Tooltip("로봇 자리 (이 오브젝트 기준 로컬 좌표)")]
        public Vector3[] spots = new Vector3[0];
        public float[] yaws = new float[0];
        [Tooltip("걷는 로봇이면 왕복 거리 (m, 바라보는 방향으로). 0이면 일하는 로봇")]
        public float[] walkLengths = new float[0];
        public float walkSpeed = 1.3f;
        public float drawDistance = 90f;
        public bool castShadows = true;

        struct Part
        {
            public Mesh mesh;
            public int sub;
            public Material mat;
            public Matrix4x4 local;
        }

        readonly List<Part> m_Parts = new List<Part>();
        Matrix4x4[] m_Robots;
        Matrix4x4[] m_Batch = new Matrix4x4[1023];
        float[] m_Phase;
        float[] m_Walk;   // 걷는 로봇의 현재 위치 (0..길이)
        int[] m_Dir;
        bool m_Ready;

        public int Count => spots != null ? spots.Length : 0;

        /// <summary>씬에 있는 무리 전부 (숙소 무리가 조립홀 무리를 찾을 때 쓴다).</summary>
        public static readonly List<CrowdRobots> All = new List<CrowdRobots>();
        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() { All.Remove(this); }

        /// <summary>i번 로봇이 걷는 로봇이면 왕복 거리 (0 = 일하는 로봇). 씬에 적힌 값 그대로.</summary>
        public float WalkLength(int i) => walkLengths != null && i < walkLengths.Length ? walkLengths[i] : 0f;

        CrowdShifts.Plan m_Plan;
        bool m_PlanTried;
        int m_DrawCount;

        void Start()
        {
            if (template == null && transform.childCount > 0) template = transform.GetChild(0);
            if (template == null || Count == 0) { enabled = false; return; }
            Bake();
            template.gameObject.SetActive(false);

            ClampWalks();
            int n = Count;
            m_Robots = new Matrix4x4[n];
            m_Phase = new float[n];
            m_Walk = new float[n];
            m_Dir = new int[n];
            for (int i = 0; i < n; i++)
            {
                m_Phase[i] = Random.value * 10f;
                float len = Len(i);
                m_Walk[i] = len > 0f ? Random.value * len : 0f;
                m_Dir[i] = Random.value < 0.5f ? 1 : -1;
            }
            m_Ready = m_Parts.Count > 0;
        }

        float[] m_Len;    // 벽과 물건에 막히지 않게 줄인 걷는 길이
        float Len(int i) => m_Len != null && i < m_Len.Length ? m_Len[i] : (walkLengths != null && i < walkLengths.Length ? walkLengths[i] : 0f);

        /// <summary>걷는 길 위에 벽이나 물건이 있으면 그 앞에서 돌아서게 길이를 줄인다.</summary>
        void ClampWalks()
        {
            int n = Count;
            m_Len = new float[n];
            for (int i = 0; i < n; i++)
            {
                float len = walkLengths != null && i < walkLengths.Length ? walkLengths[i] : 0f;
                if (len > 0f)
                {
                    Vector3 start = transform.TransformPoint(spots[i]) + Vector3.up * 1.0f;
                    Vector3 dir = transform.rotation * (Quaternion.Euler(0f, Yaw(i), 0f) * Vector3.forward);
                    if (Physics.SphereCast(start, 0.3f, dir, out var hit, len + 0.4f, ~0, QueryTriggerInteraction.Ignore) && hit.distance > 0f)
                        len = Mathf.Max(0f, hit.distance - 0.4f);
                }
                m_Len[i] = len;
            }
        }
        float Yaw(int i) => yaws != null && i < yaws.Length ? yaws[i] : 0f;

        void Bake()
        {
            // Mixamo(Humanoid) 모델은 그대로 구우면 팔을 벌린 기본 자세(T자)로 나온다 → 서 있는 동작 첫 장면으로 맞춘 뒤 굽는다
            foreach (var anim in template.GetComponentsInChildren<Animator>(true))
            {
                if (anim == null || anim.runtimeAnimatorController == null || !anim.isActiveAndEnabled) continue;
                anim.Rebind();
                anim.Update(0f);
            }
            Matrix4x4 toRoot = template.worldToLocalMatrix;
            foreach (var mr in template.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                Add(mf.sharedMesh, mr.sharedMaterials, toRoot * mr.transform.localToWorldMatrix);
            }
            foreach (var smr in template.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMesh == null) continue;
                var baked = new Mesh { name = smr.sharedMesh.name + "_Crowd" };
                smr.BakeMesh(baked); // 크기는 반영되지 않으므로 아래 행렬도 크기 없이
                Add(baked, smr.sharedMaterials, toRoot * Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one));
            }
        }

        readonly Dictionary<Material, Material> m_Instanced = new Dictionary<Material, Material>();

        void Add(Mesh mesh, Material[] mats, Matrix4x4 local)
        {
            for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
            {
                var src = mats[s];
                if (src == null) continue;
                if (!m_Instanced.TryGetValue(src, out var m))
                {
                    m = new Material(src) { enableInstancing = true, name = src.name + "_Crowd" };
                    m_Instanced[src] = m;
                }
                m_Parts.Add(new Part { mesh = mesh, sub = s, mat = m, local = local });
            }
        }

        void Update()
        {
            if (!m_Ready) return;
            if (!m_PlanTried)
            {
                // 첫 프레임: 모든 무리의 Start가 끝난 뒤에 동선 계획을 만든다 (숙소 무리는 조립홀 무리를 본다)
                m_PlanTried = true;
                m_Plan = CrowdShifts.Build(this);
                if (m_Plan != null && m_Plan.extra > 0) m_Robots = new Matrix4x4[Count + m_Plan.extra];
            }
            var cam = Camera.main;
            if (cam != null && (cam.transform.position - transform.position).sqrMagnitude > drawDistance * drawDistance) return;
            if (CutscenePlayer.Playing) return;

            bool frozen = (FirmwareUpdate.Instance != null && FirmwareUpdate.Instance.IsFrozen) || ChapterDirector.IsNight;
            if (frozen && m_DrawCount > 0) { Draw(); return; } // 모두 그 자리에서 멈춘다
            float dt = frozen ? 0f : Time.deltaTime;
            Matrix4x4 root = transform.localToWorldMatrix;
            float tNow = 0f;
            bool shifts = m_Plan != null && CrowdShifts.Active(out tNow);
            float hold = shifts ? CrowdShifts.PacerHold(this, tNow) : 0f;
            int draw = 0;

            for (int i = 0; i < Count; i++)
            {
                m_Phase[i] += dt;
                if (shifts && m_Plan.Moves(i))
                {
                    var mode = m_Plan.Pose(i, tNow, out var sp, out var sy);
                    if (mode == CrowdShifts.Mode.Hidden) continue;
                    if (mode != CrowdShifts.Mode.Home)
                    {
                        float b = mode == CrowdShifts.Mode.Walk ? Mathf.Abs(Mathf.Sin(m_Phase[i] * 6.5f)) * 0.04f : 0f;
                        m_Robots[draw++] = root * Matrix4x4.TRS(sp + Vector3.up * b, Quaternion.Euler(0f, sy, 0f), Vector3.one);
                        continue;
                    }
                }
                Quaternion rot = Quaternion.Euler(0f, Yaw(i), 0f);
                Vector3 pos = spots[i];
                float len = Len(i);
                float bob;
                if (len > 0f)
                {
                    // 걷는 로봇: 왕복. 끝에서 뒤로 돈다 (로봇답게 뚝)
                    if (hold <= 0f) m_Walk[i] += m_Dir[i] * walkSpeed * dt;
                    if (m_Walk[i] > len) { m_Walk[i] = len; m_Dir[i] = -1; }
                    if (m_Walk[i] < 0f) { m_Walk[i] = 0f; m_Dir[i] = 1; }
                    pos += rot * Vector3.forward * m_Walk[i];
                    if (m_Dir[i] < 0) rot *= Quaternion.Euler(0f, 180f, 0f);
                    bob = hold >= 1f ? 0f : Mathf.Abs(Mathf.Sin(m_Phase[i] * 6.5f)) * 0.04f;
                    if (hold > 0f)
                    {
                        // 점호: 서성이던 로봇도 줄 뒤로 물러나 북쪽(오르도 눈)을 보고 선다
                        pos = CrowdShifts.PacerSpot(this, pos, hold);
                        rot = Quaternion.Slerp(rot, Quaternion.Inverse(transform.rotation), hold);
                    }
                }
                else
                {
                    // 일하는 로봇: 작업 박자로 까딱
                    bob = Mathf.Sin(m_Phase[i] * 4.5f) * 0.015f;
                    rot *= Quaternion.Euler(Mathf.Max(0f, Mathf.Sin(m_Phase[i] * 4.5f)) * 4f, 0f, 0f);
                }
                m_Robots[draw++] = root * Matrix4x4.TRS(pos + Vector3.up * bob, rot, Vector3.one);
            }

            // 숙소에 잠깐 들르는 손님 로봇 (시간표가 돌 때만 보인다)
            if (shifts && m_Plan.extra > 0)
                for (int g = 0; g < m_Plan.extra; g++)
                {
                    int i = Count + g;
                    var mode = m_Plan.Pose(i, tNow, out var sp, out var sy);
                    if (mode == CrowdShifts.Mode.Hidden || mode == CrowdShifts.Mode.Home) continue;
                    float b = mode == CrowdShifts.Mode.Walk ? Mathf.Abs(Mathf.Sin((Time.time + g) * 6.5f)) * 0.04f : 0f;
                    m_Robots[draw++] = root * Matrix4x4.TRS(sp + Vector3.up * b, Quaternion.Euler(0f, sy, 0f), Vector3.one);
                }

            m_DrawCount = draw;
            Draw();
        }

        void Draw()
        {
            var shadows = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            foreach (var part in m_Parts)
            {
                int done = 0;
                while (done < m_DrawCount)
                {
                    int count = Mathf.Min(1023, m_DrawCount - done);
                    for (int k = 0; k < count; k++) m_Batch[k] = m_Robots[done + k] * part.local;
                    Graphics.DrawMeshInstanced(part.mesh, part.sub, part.mat, m_Batch, count, null, shadows, true);
                    done += count;
                }
            }
        }

        void OnDrawGizmosSelected()
        {
            if (spots == null) return;
            Gizmos.color = new Color(1f, 0.8f, 0.3f, 0.6f);
            foreach (var s in spots) Gizmos.DrawWireCube(transform.TransformPoint(s) + Vector3.up * 0.9f, new Vector3(0.5f, 1.8f, 0.4f));
        }
    }
}
