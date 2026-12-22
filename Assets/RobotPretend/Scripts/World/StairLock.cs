using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 계단에서 아직 갈 일이 없는 층(지하, 옥상)으로 가는 길을 막는 철망. openFromChapter부터 열린다.
    /// 동료가 잡혀서 아래층 수용 칸에 갇히면 구하러 갈 수 있게 열린다.
    /// </summary>
    public class StairLock : MonoBehaviour
    {
        public int openFromChapter = 4;
        [Tooltip("동료가 잡혀 갇히면 구하러 갈 수 있게 연다 (지하 계단용)")]
        public bool openWhenDetained = true;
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
            if (!openWhenDetained) return false;
            foreach (var p in RobotPlayer.All)
                if (p != null && p.Suspicion != null && (p.Suspicion.IsDetained)) return true;
            return false;
        }
    }
}
