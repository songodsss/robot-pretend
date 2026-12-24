using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 반사되는 유리(거울). 1인칭이라 평소엔 내 모습이 안 보이지만, 여기서는 비친다.
    /// 유리 뒤에 작은 카메라를 두고 그 화면을 좌우 반전해서 유리에 보여주는 간단한 방식.
    /// 근처에 내 로봇이 있을 때만 그려서 성능을 아낀다.
    /// </summary>
    [RequireComponent(typeof(Renderer))]
    public class Mirror : MonoBehaviour
    {
        static readonly List<Mirror> s_All = new List<Mirror>();

        [Tooltip("이 거리 안에 내 로봇이 있을 때만 비춘다 (m)")]
        public float activeDistance = 14f;
        public int textureSize = 512;
        public float fieldOfView = 70f;

        Camera m_Cam;
        RenderTexture m_Texture;

        void OnEnable() { s_All.Add(this); }
        void OnDisable() { s_All.Remove(this); }

        public static Mirror Nearest(Vector3 pos)
        {
            Mirror best = null;
            float bestD = float.MaxValue;
            foreach (var m in s_All)
            {
                float d = Vector3.Distance(m.transform.position, pos);
                if (d < bestD) { bestD = d; best = m; }
            }
            return best;
        }

        void Start()
        {
            // 유리 면 크기에 맞춘 화면 비율
            Vector3 s = transform.lossyScale;
            float aspect = Mathf.Max(0.1f, Mathf.Abs(s.x) / Mathf.Max(0.01f, Mathf.Abs(s.y)));
            int w = Mathf.RoundToInt(textureSize * Mathf.Min(1f, aspect));
            int h = Mathf.RoundToInt(textureSize * Mathf.Min(1f, 1f / aspect));
            m_Texture = new RenderTexture(Mathf.Max(64, w), Mathf.Max(64, h), 16) { name = "MirrorTexture" };

            var go = new GameObject("MirrorCamera");
            go.transform.SetParent(transform, false);
            // 유리 앞면(-Z 쪽이 앞이 되게 Quad를 돌려 둠)에서 바깥쪽을 본다
            go.transform.position = transform.position - transform.forward * 0.05f;
            go.transform.rotation = Quaternion.LookRotation(-transform.forward, Vector3.up);
            m_Cam = go.AddComponent<Camera>();
            m_Cam.targetTexture = m_Texture;
            m_Cam.fieldOfView = fieldOfView;
            m_Cam.aspect = (float)m_Texture.width / m_Texture.height;
            m_Cam.nearClipPlane = 0.1f;
            m_Cam.farClipPlane = 40f;
            m_Cam.clearFlags = CameraClearFlags.SolidColor;
            m_Cam.backgroundColor = new Color(0.55f, 0.57f, 0.6f);
            m_Cam.allowHDR = false; // HDR 버퍼 없이 바로 그려야 렌더 텍스처가 어둡게 눌리지 않는다
            m_Cam.cullingMask = ~(1 << ViewHands.Layer); // 내 몸(TransparentFX)도 비친다. 1인칭 손은 빼고

            var mat = GetComponent<Renderer>().material;
            mat.mainTexture = m_Texture;
            mat.mainTextureScale = new Vector2(-1f, 1f); // 좌우 반전 = 거울
            mat.mainTextureOffset = new Vector2(1f, 0f);
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", m_Texture);
        }

        void LateUpdate()
        {
            if (m_Cam == null) return;
            var local = RobotPlayer.Local;
            bool on = local != null && Vector3.Distance(local.transform.position, transform.position) < activeDistance;
            // 화면 품질에 따라 몇 프레임마다 한 번만 그린다 (낮음 = 거울 끔)
            int every = GraphicsQuality.MirrorEvery;
            m_Cam.enabled = on && every > 0 && Time.frameCount % every == 0;

        }

        void OnDestroy()
        {
            if (m_Texture != null) m_Texture.Release();
        }
    }
}
