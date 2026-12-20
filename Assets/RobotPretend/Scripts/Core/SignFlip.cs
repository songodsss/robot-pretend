using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 글자 판을 카메라 쪽으로 돌린다 (좌우로만).
    /// 글자 재질은 앞뒤 면을 다 그려서, 앞뒤로 두 장을 두면 겹쳐 보였다. 그래서 한 장만 두고
    /// 카메라가 뒤에 있으면 180도 뒤집는다. 판이 서 있는 방향(앞/뒤)은 그대로라 벽에 붙은 글자도 자연스럽다.
    /// </summary>
    public class SignFlip : MonoBehaviour
    {
        Quaternion m_Base;

        void Awake() { m_Base = transform.localRotation; }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 toCam = cam.transform.position - transform.position;
            bool behind = Vector3.Dot(toCam, transform.parent != null ? transform.parent.forward : Vector3.forward) > 0f;
            // TextMesh는 -Z 쪽에서 바르게 읽힌다. 카메라가 +Z 쪽이면 뒤집는다.
            transform.localRotation = behind ? m_Base * Quaternion.Euler(0, 180f, 0) : m_Base;
        }
    }
}
