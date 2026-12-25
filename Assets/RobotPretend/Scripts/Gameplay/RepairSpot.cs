using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 정비 신호 녹음의 자리. 녹음은 하나이고, 지금 챕터에서 쓰는 정비실로 옮겨 다닌다
    /// (어느 정비실에 가든 못 들은 사람이 들을 수 있게). 지하 재세뇌실을 쓰는 동안에는 마지막 자리에 그대로 있다.
    /// </summary>
    public class RepairSpot : MonoBehaviour
    {
        [Tooltip("이 챕터부터 두 번째 자리를 쓴다")]
        public int secondFromChapter = 4;
        public Vector3 first, second;

        void Update()
        {
            Vector3 to = ChapterDirector.Current >= secondFromChapter ? second : first;
            if (transform.position != to) transform.position = to;
        }
    }
}
