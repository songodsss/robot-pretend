using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace RobotPretend
{
    /// <summary>
    /// 찾은 물건으로 여는 지름길 (마당 문, 유리 다리 점검구). 한 번 열면 계속 열려 있다.
    /// 여는 자리는 ClueTrigger(use)라서 발견 표시처럼 모두에게 동기화되고 저장된다. 이 컴포넌트는 그 표시를 보고 모습만 바꾼다.
    /// </summary>
    public class KeyDoor : MonoBehaviour
    {
        [Tooltip("물건을 쓰는 자리. 찾은 것으로 표시되면 열린다")]
        public ClueTrigger use;
        [Tooltip("경첩을 중심으로 도는 문짝")]
        public Transform leaf;
        public Vector3 openAngles = new Vector3(0f, 90f, 0f);
        public float openSeconds = 0.9f;
        [Tooltip("닫혀 있을 때 막는 충돌체")]
        public Collider closedBlock;
        [Tooltip("열려 있을 때 막는 충돌체 (선 뚜껑). 없으면 비운다")]
        public Collider openBlock;
        [Tooltip("바닥 점검구: 닫혀 있으면 밟고 지나가고, 열리면 구멍이라 AI가 돌아간다. 끄면 벽의 문: 열려야 AI가 지나간다")]
        public bool floorHatch;
        [Tooltip("바닥 점검구를 위에서 여는가 (끄면 아래에서)")]
        public bool fromAbove;
        [Tooltip("로봇 시야 표시의 가운데 (이 물체 기준)와 크기")]
        public Vector3 markOffset;
        public Vector3 markSize = new Vector3(1.8f, 2.4f, 0.4f);
        [Tooltip("AI 길을 막는 상자 (이 물체 기준)")]
        public Vector3 pathBlockCenter;
        public Vector3 pathBlockSize = Vector3.one;

        static readonly List<KeyDoor> s_All = new List<KeyDoor>();
        public static List<KeyDoor> All => s_All;
        static AudioClip s_Sound;

        float m_Open;
        Quaternion m_Closed;
        NavMeshObstacle m_PathBlock;

        public bool IsOpen => use != null && ClueDirector.IsFoundId(use.id);
        /// <summary>로봇 시야에 표시할 것인가: 이 챕터에 쓸 수 있는 자리이고 아직 안 열렸다.</summary>
        public bool Shown => use != null && use.InChapter && !IsOpen;
        public Vector3 MarkCenter => transform.TransformPoint(markOffset);

        /// <summary>길 지도에서 뺄 충돌체인가: 벽의 문은 빼 두고, 닫혀 있는 동안은 NavMeshObstacle이 막는다.</summary>
        public static bool LeavesPath(Component c)
        {
            var d = c.GetComponentInParent<KeyDoor>();
            return d != null && !d.floorHatch;
        }

        void OnEnable() { s_All.Add(this); }
        void OnDisable() { s_All.Remove(this); }

        void Awake()
        {
            if (leaf != null) m_Closed = leaf.localRotation;
            m_PathBlock = gameObject.AddComponent<NavMeshObstacle>();
            m_PathBlock.shape = NavMeshObstacleShape.Box;
            m_PathBlock.center = pathBlockCenter;
            m_PathBlock.size = pathBlockSize;
            m_PathBlock.carving = true;
            Apply(false);
        }

        void Update()
        {
            bool open = IsOpen;
            float target = open ? 1f : 0f;
            if (Mathf.Approximately(m_Open, target)) return;
            if (open && m_Open <= 0f)
            {
                if (s_Sound == null) s_Sound = ToneUtil.Sweep(180f, 90f, 0.7f);
                AudioMix.PlayAt(s_Sound, transform.position, 0.6f);
            }
            m_Open = Mathf.MoveTowards(m_Open, target, Time.deltaTime / Mathf.Max(0.05f, openSeconds));
            Apply(open);
        }

        void Apply(bool open)
        {
            if (leaf != null) leaf.localRotation = m_Closed * Quaternion.Euler(openAngles * Mathf.SmoothStep(0f, 1f, m_Open));
            if (closedBlock != null) closedBlock.enabled = m_Open < 0.5f;
            if (openBlock != null) openBlock.enabled = m_Open >= 1f;
            m_PathBlock.enabled = floorHatch == open;
        }
    }
}
