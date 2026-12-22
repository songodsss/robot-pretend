using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 방 디자인 씬의 능력 문. 둘러보기 메뉴(Esc)에서 그 능력을 켜면 지나갈 수 있다.
    /// Dash: 빠르게 오르내리는 셔터 / Jam: 레이저 보안 격자 / Scan: 전신 스캔 문 / Locked: 평소 잠긴 문 (3막에서 열림).
    /// (실제 게임에서는 음성 기록으로 능력이 풀린다. 여기선 길 확인용.)
    /// inGame이면 팀 능력과 챕터로 연다: Dash = 대시 해금, Jam = 통신 방해를 문 앞에서 한 번 쓰면 계속 열림,
    /// Scan = 스캔 위장 해금(챕터 7부터는 항상), Locked = 3막(챕터 7)부터.
    /// </summary>
    public class TourGate : MonoBehaviour
    {
        public enum Need { Dash, Jam, Scan, Locked }
        public Need need = Need.Dash;
        public Collider blocker;
        public Transform moving;            // Dash 셔터 판
        public GameObject[] hideWhenOpen;   // Jam 레이저
        public Renderer[] tintRenderers;    // Scan 테두리
        public float height = 2.2f;
        public bool inGame;

        bool m_Latched;

        bool IsOpen()
        {
            if (!inGame) return RoomTour.Has(need);
            var cd = ChapterDirector.Instance;
            Ability team = cd != null ? cd.TeamAbilities : Ability.None;
            int ch = ChapterDirector.Current;
            switch (need)
            {
                case Need.Dash: return (team & Ability.Dash) != 0;
                case Need.Jam:
                    if (!m_Latched && (team & Ability.Jam) != 0 && JamField.Covers(transform.position + Vector3.up * height * 0.5f)) m_Latched = true;
                    return m_Latched;
                case Need.Scan: return (team & Ability.Disguise) != 0 || ch >= 7;
                default: return ch >= 7;
            }
        }

        MaterialPropertyBlock m_Block;

        void Update()
        {
            bool open = IsOpen();
            if (blocker != null) blocker.enabled = !open;

            if (moving != null && need == Need.Locked)
            {
                // 잠긴 문: 열리면 위로 올라가 있고, 잠기면 내려와 막는다.
                float target = open ? height * 1.5f : height * 0.5f;
                var lp = moving.localPosition;
                moving.localPosition = new Vector3(0, Mathf.MoveTowards(lp.y, target, Time.deltaTime * 2f), 0);
            }
            else if (moving != null)
            {
                // 2초 주기로 닫혔다 열리는 셔터. 대시가 없으면 콜라이더가 늘 막는다.
                float t = Mathf.PingPong(Time.time, 1f);
                moving.localPosition = new Vector3(0, Mathf.Lerp(height * 0.5f, height * 1.3f, t), 0);
            }
            if (hideWhenOpen != null)
                foreach (var g in hideWhenOpen) if (g != null && g.activeSelf == open) g.SetActive(!open);
            if (tintRenderers != null)
            {
                if (m_Block == null) m_Block = new MaterialPropertyBlock();
                Color c = open ? new Color(0.3f, 1f, 0.45f) : new Color(1f, 0.15f, 0.1f);
                foreach (var r in tintRenderers)
                {
                    if (r == null) continue;
                    r.GetPropertyBlock(m_Block);
                    m_Block.SetColor("_EmissionColor", c * 2f);
                    m_Block.SetColor("_BaseColor", c);
                    m_Block.SetColor("_Color", c);
                    r.SetPropertyBlock(m_Block);
                }
            }
        }
    }
}
