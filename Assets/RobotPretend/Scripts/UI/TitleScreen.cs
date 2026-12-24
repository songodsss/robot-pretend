using Unity.Netcode;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 타이틀 화면 배경. 접속 전에는 메인 카메라가 U-07의 눈높이(1인칭)로
    /// 조립 라인 가운데 통로를 천천히 오가며 일하는 로봇들을 둘러본다.
    /// 가끔 시야가 지직거린다 (오르도의 빨간 눈은 OrdoEye가 따로 고개를 돌린다).
    /// 방에 들어가면 PlayerCamera가 카메라를 넘겨받는다.
    /// </summary>
    public class TitleScreen : MonoBehaviour
    {
        public static TitleScreen Instance { get; private set; }

        [Tooltip("카메라가 오가는 통로의 양 끝 (눈높이 포함)")]
        // 하나의 맵 조립홀(모서리 0,0)의 1번 · 2번 라인 사이 통로. 예전 값(-11 ~ 10, z 0)은 옛 챕터 1 자리라 벽 속/건물 밖을 지났다.
        public Vector3 pathStart = new Vector3(2.0f, 1.62f, 7.75f);
        public Vector3 pathEnd = new Vector3(25.5f, 1.62f, 7.75f);
        [Tooltip("통로 끝에서 끝까지 걸리는 시간 (초)")]
        public float pathSeconds = 70f;
        public float glitchMinGap = 6f;
        public float glitchMaxGap = 14f;

        float m_NextGlitch;
        float m_GlitchUntil;
        Texture2D m_Noise;
        Color32[] m_NoisePixels;
        AudioSource m_Audio;
        AudioClip m_Static;

        /// <summary>타이틀 화면이 보이는 중인가 (접속 전).</summary>
        public static bool Showing
        {
            get
            {
                if (HostMigration.Active) return false; // 이어받는 동안은 게임 화면 그대로
                var nm = NetworkManager.Singleton;
                return nm == null || !nm.IsListening || RobotPlayer.Local == null;
            }
        }

        public bool Glitching => Time.time < m_GlitchUntil;

        void Awake()
        {
            Instance = this;
            m_Noise = new Texture2D(160, 90, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            m_NoisePixels = new Color32[160 * 90];
            m_Audio = gameObject.AddComponent<AudioSource>();
            m_Audio.playOnAwake = false;
            m_Audio.volume = 0.25f;
            m_Static = ToneUtil.Static(0.35f, 5);
            m_NextGlitch = Time.time + 4f;
        }

        void LateUpdate()
        {
            if (!Showing) return;
            var cam = Camera.main;
            if (cam == null) return;

            // 통로를 천천히 오간다 (끝에서 잠깐 멈추는 느낌으로 부드럽게)
            float t = Mathf.PingPong(Time.time / Mathf.Max(5f, pathSeconds), 1f);
            float eased = t * t * (3f - 2f * t);
            Vector3 pos = Vector3.Lerp(pathStart, pathEnd, eased);
            // 로봇 걸음처럼 아주 작은 상하 흔들림
            pos.y += Mathf.Abs(Mathf.Sin(Time.time * 3.2f)) * 0.015f;

            // 걸어가는 방향을 보되, 작업대 쪽으로 천천히 고개를 돌린다
            bool forward = Mathf.Repeat(Time.time / Mathf.Max(5f, pathSeconds), 2f) < 1f;
            float baseYaw = forward ? 90f : -90f;
            float look = Mathf.Sin(Time.time * 0.23f) * 55f;
            float pitch = 6f + Mathf.Sin(Time.time * 0.31f) * 4f;
            cam.transform.SetPositionAndRotation(pos, Quaternion.Euler(pitch, baseYaw + look, 0f));

            if (Time.time >= m_NextGlitch)
            {
                m_GlitchUntil = Time.time + Random.Range(0.15f, 0.45f);
                m_NextGlitch = Time.time + Random.Range(glitchMinGap, glitchMaxGap);
                m_Audio.PlayOneShot(m_Static, AudioMix.S(1f));
            }
        }

        void OnGUI()
        {
            if (!Showing || CutscenePlayer.Playing) return;
            GUI.depth = 10; // 메뉴보다 뒤에

            // 화면 가장자리를 어둡게 (U-07 시야)
            if (Glitching)
            {
                for (int i = 0; i < m_NoisePixels.Length; i++)
                {
                    byte v = (byte)Random.Range(0, 255);
                    m_NoisePixels[i] = new Color32(v, v, v, (byte)Random.Range(40, 160));
                }
                m_Noise.SetPixels32(m_NoisePixels);
                m_Noise.Apply();
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), m_Noise);
            }
        }
    }
}
