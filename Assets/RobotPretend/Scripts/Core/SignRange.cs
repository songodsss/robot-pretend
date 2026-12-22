using UnityEngine;

namespace RobotPretend
{
    /// <summary>큰 글자판(방 이름 판)은 더 멀리서도 보이게, 이 글자의 흐려지는 거리만 바꾼다.</summary>
    [RequireComponent(typeof(MeshRenderer))]
    public class SignRange : MonoBehaviour
    {
        public float fadeStart = 16f;
        public float fadeEnd = 24f;

        void Start()
        {
            var mr = GetComponent<MeshRenderer>();
            var mpb = new MaterialPropertyBlock();
            mr.GetPropertyBlock(mpb);
            mpb.SetFloat("_FadeStart", fadeStart);
            mpb.SetFloat("_FadeEnd", fadeEnd);
            mr.SetPropertyBlock(mpb);
        }
    }
}
