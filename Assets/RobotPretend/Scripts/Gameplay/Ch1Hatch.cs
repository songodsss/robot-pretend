using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 챕터 1의 끝: 정비실 바닥의 정비 해치.
    /// 탈출 장치 조립이 끝나면 덮개가 옆으로 밀려 열리고, 해치 안으로 들어가야 챕터가 끝난다.
    /// (열림 여부는 ChapterDirector.HatchOpen이 정하고, 이 컴포넌트는 모습만 바꾼다)
    /// </summary>
    public class Ch1Hatch : MonoBehaviour
    {
        public static Ch1Hatch Instance { get; private set; }

        public Transform lid;
        public Light glow;
        public Vector3 size = new Vector3(1.6f, 2.5f, 1.6f);

        Vector3 m_LidClosed;
        bool m_WasOpen;
        static AudioClip s_Open;

        void Awake() { Instance = this; if (lid != null) m_LidClosed = lid.localPosition; }
        void OnDestroy() { if (Instance == this) Instance = null; }

        public bool Contains(Vector3 pos)
        {
            Vector3 d = pos - transform.position;
            return Mathf.Abs(d.x) <= size.x / 2f && d.y > -1f && d.y < size.y && Mathf.Abs(d.z) <= size.z / 2f;
        }

        void Update()
        {
            var dir = ChapterDirector.Instance;
            bool open = dir != null && dir.Chapter == 1 && dir.HatchOpen;
            if (lid != null)
            {
                Vector3 target = m_LidClosed + (open ? new Vector3(0f, 0.05f, size.z + 0.2f) : Vector3.zero);
                lid.localPosition = Vector3.MoveTowards(lid.localPosition, target, Time.deltaTime * 1.2f);
            }
            if (glow != null) glow.enabled = open;
            if (open && !m_WasOpen)
            {
                if (s_Open == null) s_Open = ToneUtil.Sweep(90f, 50f, 1.4f);
                AudioSource.PlayClipAtPoint(s_Open, transform.position, 0.9f);
            }
            m_WasOpen = open;
        }
    }
}
