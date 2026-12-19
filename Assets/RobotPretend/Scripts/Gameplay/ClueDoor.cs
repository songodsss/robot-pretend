using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 단서를 찾으면 열리는 문 (출입 카드 등). 단서 발견은 모든 컴퓨터에 같이 알려지니 문도 같이 열린다.
    /// </summary>
    public class ClueDoor : MonoBehaviour
    {
        public string clueId = "ch5_f_card";
        public Transform door;
        public Collider blocker;
        public Light statusLight;
        public float openHeight = 3f;

        float m_BaseY;

        void Start() { if (door != null) m_BaseY = door.localPosition.y; }

        void Update()
        {
            bool open = ClueDirector.IsFoundId(clueId);
            if (blocker != null && blocker.enabled == open) blocker.enabled = !open;
            if (door != null)
            {
                var lp = door.localPosition;
                lp.y = Mathf.MoveTowards(lp.y, m_BaseY + (open ? openHeight : 0f), Time.deltaTime * 2.5f);
                door.localPosition = lp;
            }
            if (statusLight != null) statusLight.color = open ? new Color(0.2f, 1f, 0.4f) : new Color(1f, 0.6f, 0.1f);
        }
    }
}
