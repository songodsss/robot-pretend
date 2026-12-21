using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 이어진 공장의 승강기 케이지를 챕터에 맞는 층에 세워 둔다 (타고 움직이지는 않는다).
    /// fromChapter 이상이면 lowLocal, 아니면 highLocal.
    /// </summary>
    public class ParkedLift : MonoBehaviour
    {
        public int fromChapter = 8;
        public Vector3 highLocal;
        public Vector3 lowLocal;

        void Update()
        {
            var dir = ChapterDirector.Instance;
            bool low = dir != null && dir.Chapter >= fromChapter && dir.Chapter != ChapterDirector.TestChapter;
            Vector3 target = low ? lowLocal : highLocal;
            if (transform.localPosition != target) transform.localPosition = target;
        }
    }
}
