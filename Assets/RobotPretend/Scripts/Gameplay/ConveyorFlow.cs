using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 컨베이어가 돌아가는 모습: 벨트 줄무늬가 흐르고, 부품 상자들이 벨트 위를 지나가다 끝에서 다시 처음으로 돌아온다.
    /// 겉모습만 바꾼다 (충돌 없음, 네트워크 동기화 필요 없음).
    /// 펌웨어 업데이트로 모두 멈추는 동안에는 벨트도 멈춘다.
    /// </summary>
    public class ConveyorFlow : MonoBehaviour
    {
        public Renderer belt;
        /// <summary>벨트 무늬가 텍스처 세로(v) 방향으로 흐르면 true (Z 방향 벨트).</summary>
        public bool stripesAlongV;
        [Tooltip("벨트 길이 방향 (월드)")] public Vector3 axis = Vector3.right;
        public Vector3 start;          // 벨트 시작점 (월드), 부품 높이 포함
        public float length = 9f;
        public float speed = 0.6f;     // m/s
        public float stripeLength = 0.5f;
        public Transform[] items;

        MaterialPropertyBlock m_Mpb;
        float m_Offset;
        float[] m_Pos;

        void Start()
        {
            m_Mpb = new MaterialPropertyBlock();
            if (items == null) items = new Transform[0];
            m_Pos = new float[items.Length];
            for (int i = 0; i < items.Length; i++) m_Pos[i] = length * (i + Random.Range(0.1f, 0.6f)) / Mathf.Max(1, items.Length);
        }

        void Update()
        {
            float v = speed;
            if ((FirmwareUpdate.Instance != null && FirmwareUpdate.Instance.IsFrozen) || ChapterDirector.IsNight) v = 0f;
            float dt = Time.deltaTime * v;

            if (belt != null)
            {
                m_Offset = (m_Offset - dt / Mathf.Max(0.05f, stripeLength)) % 1f;
                belt.GetPropertyBlock(m_Mpb);
                float tiles = length / Mathf.Max(0.05f, stripeLength);
                var st = stripesAlongV ? new Vector4(1f, tiles, 0f, m_Offset) : new Vector4(tiles, 1f, m_Offset, 0f);
                m_Mpb.SetVector("_BaseMap_ST", st);
                m_Mpb.SetVector("_MainTex_ST", st);
                belt.SetPropertyBlock(m_Mpb);
            }
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i] == null) continue;
                m_Pos[i] += dt;
                if (m_Pos[i] > length) m_Pos[i] -= length;
                items[i].position = start + axis * m_Pos[i];
            }
        }
    }
}
