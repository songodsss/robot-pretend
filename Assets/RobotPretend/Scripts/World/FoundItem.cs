using UnityEngine;

namespace RobotPretend
{
    /// <summary>주울 수 있는 물건의 모습: 팀이 찾으면 사라진다 (새 게임이면 다시 나타난다).</summary>
    public class FoundItem : MonoBehaviour
    {
        public ClueTrigger item;
        public GameObject visual;

        void Update()
        {
            bool show = item != null && !ClueDirector.IsFoundId(item.id);
            if (visual != null && visual.activeSelf != show) visual.SetActive(show);
        }
    }
}
