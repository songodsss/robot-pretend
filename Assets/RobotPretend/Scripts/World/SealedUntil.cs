using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 이 챕터까지 닫혀 있는 덮개 (지하 2층으로 떨어지는 구멍들). 때가 되면 덮개가 치워진 채로 있다.
    /// 덮개 모양과 충돌체는 cover 아래에 둔다.
    /// </summary>
    public class SealedUntil : MonoBehaviour
    {
        public int fromChapter = 8;
        public GameObject cover;
        [Tooltip("덮개가 치워진 뒤에만 있는 것 (구멍 속 도르래 판 등)")]
        public GameObject revealed;

        void Update()
        {
            int ch = ChapterDirector.Current;
            bool closed = ch < fromChapter || ch == ChapterDirector.TestChapter;
            if (cover != null && cover.activeSelf != closed) cover.SetActive(closed);
            if (revealed != null && revealed.activeSelf == closed) revealed.SetActive(!closed);
        }
    }
}
