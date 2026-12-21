using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 계단에서 아래층으로 내려가는 길을 막는 철망. 1막(챕터 1~3)에는 잠겨 있다.
    /// 동료가 잡혀서 아래층 수용 칸에 갇히면 구하러 갈 수 있게 열린다.
    /// </summary>
    public class StairLock : MonoBehaviour
    {
        public int openFromChapter = 4;
        public Transform grille;
        public float openDrop = 2.9f;

        Vector3 m_Closed;
        bool m_Init;

        void Start()
        {
            if (grille == null) grille = transform;
            m_Closed = grille.localPosition;
            m_Init = true;
        }

        void Update()
        {
            if (!m_Init) return;
            bool open = ShouldOpen();
            Vector3 target = open ? m_Closed + Vector3.down * openDrop : m_Closed;
            grille.localPosition = Vector3.MoveTowards(grille.localPosition, target, 1.8f * Time.deltaTime);
        }

        bool ShouldOpen()
        {
            var dir = ChapterDirector.Instance;
            if (dir == null) return false;
            if (dir.Chapter >= openFromChapter && dir.Chapter != ChapterDirector.TestChapter) return true;
            foreach (var p in RobotPlayer.All)
                if (p != null && p.Suspicion != null && (p.Suspicion.IsDetained)) return true;
            return false;
        }
    }
}
