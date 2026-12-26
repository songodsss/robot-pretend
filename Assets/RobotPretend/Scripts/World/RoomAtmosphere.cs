using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 방마다 다른 공기(안개 색 · 거리, 주변광). RoomAnchor 와 같은 물체에 붙인다.
    /// 화면을 그리는 카메라(Camera.main)가 이 방 안에 들어오면 안개와 주변광을 천천히 이 값으로 바꾸고,
    /// 이런 방을 모두 벗어나면 처음 값으로 한 번 되돌린다 (그 뒤로는 건드리지 않아서 컷신 설정과 싸우지 않는다).
    /// </summary>
    [RequireComponent(typeof(RoomAnchor))]
    public class RoomAtmosphere : MonoBehaviour
    {
        public Color fogColor = new Color(0.8f, 0.82f, 0.85f);
        public float fogStart = 6f, fogEnd = 60f;
        public Color ambientSky = new Color(0.78f, 0.8f, 0.84f);
        public Color ambientEquator = new Color(0.6f, 0.62f, 0.66f);
        public Color ambientGround = new Color(0.42f, 0.42f, 0.42f);
        public float blendSeconds = 1.5f;

        static readonly List<RoomAtmosphere> s_All = new List<RoomAtmosphere>();
        static RoomAtmosphere s_Current;
        static bool s_HaveDefault;
        static Color s_FogC, s_Sky, s_Eq, s_Gr;
        static float s_FogS, s_FogE;
        static int s_Frame = -1;
        static bool s_Dimmed; // 밤이라 어둡게 해 둔 상태 (방 밖에서도 되돌려야 한다)

        RoomAnchor m_Anchor;

        void OnEnable() { m_Anchor = GetComponent<RoomAnchor>(); s_All.Add(this); }
        void OnDisable() { s_All.Remove(this); if (s_Current == this) s_Current = null; }

        void LateUpdate()
        {
            if (s_Frame == Time.frameCount) return; // 한 프레임에 한 번만 (여러 방 중 하나가 대표로)
            s_Frame = Time.frameCount;
            var cam = Camera.main;
            if (cam == null || CutscenePlayer.Playing) return; // 컷신은 자기 안개를 쓴다
            if (!s_HaveDefault)
            {
                s_HaveDefault = true;
                s_FogC = RenderSettings.fogColor; s_FogS = RenderSettings.fogStartDistance; s_FogE = RenderSettings.fogEndDistance;
                s_Sky = RenderSettings.ambientSkyColor; s_Eq = RenderSettings.ambientEquatorColor; s_Gr = RenderSettings.ambientGroundColor;
            }
            float dim = NightShift.Brightness;
            RoomAtmosphere inside = null;
            var p = cam.transform.position;
            foreach (var a in s_All)
                if (a.m_Anchor != null && a.m_Anchor.Contains(p, 0.2f)) { inside = a; break; }

            float k = 1f - Mathf.Exp(-Time.deltaTime * 3f / Mathf.Max(0.1f, inside != null ? inside.blendSeconds : 1.5f));
            if (inside != null)
            {
                s_Current = inside;
                Blend(inside.fogColor, inside.fogStart, inside.fogEnd, inside.ambientSky, inside.ambientEquator, inside.ambientGround, k, dim);
                s_Dimmed |= dim < 1f;
            }
            else if (s_Current != null || dim < 1f || s_Dimmed)
            {
                // 막 나왔을 때만 기본값으로 돌아간다. 다 돌아가면 손을 뗀다.
                Blend(s_FogC, s_FogS, s_FogE, s_Sky, s_Eq, s_Gr, k, dim);
                if (dim < 1f) { s_Dimmed = true; return; }
                if (Mathf.Abs(RenderSettings.fogEndDistance - s_FogE) < 0.5f && Mathf.Abs(RenderSettings.ambientSkyColor.g - s_Sky.g) < 0.01f) { Blend(s_FogC, s_FogS, s_FogE, s_Sky, s_Eq, s_Gr, 1f, 1f); s_Current = null; s_Dimmed = false; }
            }
        }

        /// <summary>밤에 어두워진 색. 마당과 창고처럼 원래 어두운 곳은 길이 안 보일 만큼 까매지지 않게 남긴다.</summary>
        static Color Night(Color c, float dim)
        {
            float m = c.maxColorComponent;
            if (dim >= 1f || m <= 0.001f) return c;
            var n = c * (Mathf.Max(m * dim, Mathf.Min(m, 0.14f)) / m);
            n.a = c.a;
            return n;
        }

        static void Blend(Color fc, float fs, float fe, Color sky, Color eq, Color gr, float k, float dim)
        {
            fc = Night(fc, dim); sky = Night(sky, dim); eq = Night(eq, dim); gr = Night(gr, dim);
            RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, fc, k);
            RenderSettings.fogStartDistance = Mathf.Lerp(RenderSettings.fogStartDistance, fs, k);
            RenderSettings.fogEndDistance = Mathf.Lerp(RenderSettings.fogEndDistance, fe, k);
            RenderSettings.ambientSkyColor = Color.Lerp(RenderSettings.ambientSkyColor, sky, k);
            RenderSettings.ambientEquatorColor = Color.Lerp(RenderSettings.ambientEquatorColor, eq, k);
            RenderSettings.ambientGroundColor = Color.Lerp(RenderSettings.ambientGroundColor, gr, k);
        }
    }
}
