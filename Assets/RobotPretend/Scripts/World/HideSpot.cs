using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 들어가 숨는 칸 (사물함, 청소 도구함, 빈 충전 칸, 배관 점검구). 맵 스레드가 rooms.json의 "hide" 항목으로 세운다.
    /// 앞쪽은 이 물체의 +Z. 칸 전체를 막는 BoxCollider가 루트에 있다 (들어가기는 규칙 코드가 inside로 옮겨서 한다).
    /// 숨을 수 있다는 표시는 화면의 로봇 시야 표시로 한다 (tell은 비어 있다). 들어가기 · 들키기 규칙은 코드 스레드 몫.
    /// </summary>
    public class HideSpot : MonoBehaviour
    {
        public enum Kind { Locker, Closet, Stall, Hatch }

        public Kind kind = Kind.Locker;
        [Tooltip("칸 크기: 폭(X) · 높이(Y) · 깊이(Z), 미터")]
        public Vector3 size = new Vector3(0.85f, 2f, 0.6f);
        [Tooltip("문 경첩 (왼쪽 끝, Y축으로 돌리면 문이 열린다). 이름에 door를 안 쓰는 건 ArtPass가 팩 문을 씌우지 않게.")]
        public Transform hinge;
        [Tooltip("숨은 사람이 서는 자리 (칸 안, 바닥 높이)")]
        public Transform inside;
        [Tooltip("나올 때 서는 자리 (칸 앞, 바닥 높이)")]
        public Transform exit;
        [Tooltip("예전 문틈 불빛 (지금은 비어 있음, 화면 표시로 바뀜)")]
        public Renderer tell;
        [Tooltip("한 번에 들어갈 수 있는 사람 수")]
        public int capacity = 1;
        [Tooltip("들어가면 앉은 자세가 되는 낮은 칸 (배관 점검구)")]
        public bool crouch;
    }
}
