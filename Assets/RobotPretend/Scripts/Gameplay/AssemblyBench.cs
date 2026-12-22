using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 조합대 (부품을 모아 올려놓는 작업대). 조립 중이면 양쪽 팔이 움직이고, 화면이 빨강 → 초록으로 차오른다.
    /// 다 끝나면 화면이 초록으로 켜져 있다.
    /// </summary>
    public class AssemblyBench : MonoBehaviour
    {
        public int chapter = 1;
        public Renderer screen;
        public Transform armL, armR;
        public Light lamp;

        Quaternion m_ArmLBase, m_ArmRBase;
        MaterialPropertyBlock m_Block;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int Emission = Shader.PropertyToID("_EmissionColor");

        void Start()
        {
            if (armL != null) m_ArmLBase = armL.localRotation;
            if (armR != null) m_ArmRBase = armR.localRotation;
            m_Block = new MaterialPropertyBlock();
        }

        void Update()
        {
            var d = ChapterDirector.Instance;
            if (d == null || !d.IsSpawned) return;
            bool mine = d.Chapter == chapter;
            bool assembling = mine && d.IsAssembling;
            bool done = d.Chapter > chapter || (mine && (d.HatchOpen || d.CurrentState == ChapterDirector.State.Escaped));
            float p = done ? 1f : assembling ? d.Assembly01 : 0f;

            float swing = assembling ? Mathf.Sin(Time.time * 7f) * 28f : 0f;
            if (armL != null) armL.localRotation = m_ArmLBase * Quaternion.Euler(swing, 0f, 0f);
            if (armR != null) armR.localRotation = m_ArmRBase * Quaternion.Euler(-swing, 0f, 0f);

            Color c = done ? new Color(0.25f, 1f, 0.45f)
                    : assembling ? Color.Lerp(new Color(1f, 0.25f, 0.2f), new Color(0.25f, 1f, 0.45f), p) * (0.75f + 0.25f * Mathf.Sin(Time.time * 10f))
                    : new Color(0.15f, 0.55f, 0.7f);
            if (screen != null)
            {
                screen.GetPropertyBlock(m_Block);
                m_Block.SetColor(BaseColor, c);
                m_Block.SetColor(ColorId, c);
                m_Block.SetColor(Emission, c * 2f);
                screen.SetPropertyBlock(m_Block);
            }
            if (lamp != null)
            {
                lamp.color = c;
                lamp.intensity = assembling ? 2.2f + Mathf.Sin(Time.time * 14f) * 0.8f : 1.2f;
            }
        }
    }
}
