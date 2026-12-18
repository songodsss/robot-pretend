using UnityEngine;
using UnityEngine.Rendering;

namespace RobotPretend
{
    /// <summary>
    /// 색깔 머티리얼을 코드로 만드는 도우미.
    /// 기본 렌더 파이프라인(Standard)과 URP 둘 다 지원한다.
    /// </summary>
    public static class MaterialUtil
    {
        static bool IsUrp => GraphicsSettings.currentRenderPipeline != null;

        static Shader LitShader()
        {
            Shader s = null;
            if (IsUrp) s = Shader.Find("Universal Render Pipeline/Lit");
            if (s == null) s = Shader.Find("Standard");
            if (s == null) s = Shader.Find("Diffuse");
            return s;
        }

        public static Material CreateLit(Color color, float smoothness = 0.3f, float metallic = 0f)
        {
            var m = new Material(LitShader());
            SetBaseColor(m, color);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            return m;
        }

        /// <summary>스스로 빛나는 머티리얼 (청록 발광, 경고등 등).</summary>
        public static Material CreateEmissive(Color color, float intensity = 2f)
        {
            var m = CreateLit(color);
            m.EnableKeyword("_EMISSION");
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", color * intensity);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            return m;
        }

        public static Material CreateTransparent(Color color, float alpha)
        {
            var m = new Material(LitShader());
            color.a = alpha;
            if (IsUrp && m.HasProperty("_Surface"))
            {
                m.SetFloat("_Surface", 1f); // Transparent
                m.SetFloat("_Blend", 0f);
                m.SetFloat("_Cull", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
            else
            {
                m.SetFloat("_Mode", 2f); // Fade
                m.EnableKeyword("_ALPHABLEND_ON");
                m.DisableKeyword("_ALPHATEST_ON");
                m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                m.SetOverrideTag("RenderType", "Transparent");
            }
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.renderQueue = (int)RenderQueue.Transparent;
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0f);
            SetBaseColor(m, color);
            return m;
        }

        public static void SetBaseColor(Material m, Color c)
        {
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }
    }
}
