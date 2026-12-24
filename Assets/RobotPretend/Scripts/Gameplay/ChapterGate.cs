using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 이어진 공장에서 다음 구역으로 가는 문. 챕터 N의 목표(부품 조립)를 끝내면 위로 열리고,
    /// 문 너머 trigger 상자 안에 들어가면 챕터 N이 끝난다 (ChapterDirector가 저장하고 다음 챕터로 이어 간다).
    /// 지난 챕터의 문은 계속 열려 있다. (열림 여부는 ChapterDirector가 정하고, 이 컴포넌트는 모습만 바꾼다)
    /// </summary>
    public class ChapterGate : MonoBehaviour
    {
        static readonly List<ChapterGate> s_All = new List<ChapterGate>();

        [Tooltip("이 챕터를 끝내면 열리는 문")]
        public int chapter = 1;
        public Transform door;
        public float openHeight = 3.2f;
        public Light lamp;
        [Tooltip("문 너머 (월드 좌표 가운데): 여기 들어가면 챕터가 끝난다")]
        public Vector3 triggerCenter;
        public Vector3 triggerSize = new Vector3(3f, 2.6f, 2f);

        [Tooltip("있으면: 조립이 끝난 뒤 이 카드 리더에 F로 해킹기를 꽂아야 문이 열린다")]
        public Transform keyReader;
        public GameObject keyInsertedVisual;

        public bool NeedsKey => keyReader != null;
        public bool IsNearReader(Vector3 pos) => keyReader != null && Vector3.Distance(pos, keyReader.position) < 2.2f && RobotPlayer.LooksAt(keyReader.position);

        public static ChapterGate ReaderNear(Vector3 pos)
        {
            foreach (var g in s_All) if (g != null && g.IsNearReader(pos)) return g;
            return null;
        }

        Vector3 m_DoorClosed;
        bool m_WasOpen;
        static AudioClip s_Open;

        public static ChapterGate For(int chapter)
        {
            foreach (var g in s_All) if (g != null && g.chapter == chapter) return g;
            return null;
        }

        void OnEnable() { s_All.Add(this); if (door != null) m_DoorClosed = door.localPosition; }
        void OnDisable() { s_All.Remove(this); }

        public bool InTrigger(Vector3 pos)
        {
            Vector3 d = pos - triggerCenter;
            return Mathf.Abs(d.x) <= triggerSize.x / 2f && Mathf.Abs(d.y) <= triggerSize.y / 2f + 0.5f && Mathf.Abs(d.z) <= triggerSize.z / 2f;
        }

        public bool IsOpen
        {
            get
            {
                var dir = ChapterDirector.Instance;
                if (dir == null) return false;
                if (dir.Chapter > chapter && dir.Chapter != ChapterDirector.TestChapter) return true;
                return dir.Chapter == chapter && dir.HatchOpen && (!NeedsKey || dir.GateKeyUsed);
            }
        }

        void Update()
        {
            bool open = IsOpen;
            if (door != null)
            {
                Vector3 target = m_DoorClosed + (open ? Vector3.up * openHeight : Vector3.zero);
                door.localPosition = Vector3.MoveTowards(door.localPosition, target, Time.deltaTime * 1.6f);
            }
            if (keyInsertedVisual != null && keyInsertedVisual.activeSelf != open) keyInsertedVisual.SetActive(open);
            if (lamp != null) lamp.color = open ? new Color(0.3f, 1f, 0.45f) : new Color(1f, 0.25f, 0.15f);
            if (open && !m_WasOpen && Time.timeSinceLevelLoad > 1f)
            {
                if (s_Open == null) s_Open = ToneUtil.Sweep(70f, 140f, 1.2f);
                AudioMix.PlayAt(s_Open, transform.position, 0.6f);
            }
            m_WasOpen = open;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.3f, 1f, 0.5f, 0.5f);
            Gizmos.DrawWireCube(triggerCenter, triggerSize);
        }
    }
}
