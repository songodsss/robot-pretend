using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 도장 부스의 노란 도장 안개 (챕터 2).
    /// 일정한 박자로 뿜어졌다(spraySeconds) 걷혔다(clearSeconds) 한다.
    /// 뿜어지는 동안 이 상자 안에 있는 플레이어는 감시 카메라에 안 보인다 (경비 로봇은 아주 가까우면 본다).
    /// 박자는 게임 시계(GameClock)로 정해서 모든 컴퓨터에서 같다.
    /// </summary>
    public class PaintMist : MonoBehaviour
    {
        static readonly List<PaintMist> s_All = new List<PaintMist>();

        public Vector3 size = new Vector3(8f, 3f, 6f);
        public float spraySeconds = 12f;
        public float clearSeconds = 14f;
        [Tooltip("안개가 뿜어지기 몇 초 전부터 쉭 소리와 노란 경고등")]
        public float warnSeconds = 2f;
        public float phaseOffset;
        [Tooltip("안개 모습 (반투명 상자들)")]
        public Renderer[] visuals;
        public Light warnLight;

        AudioSource m_Audio;
        AudioClip m_Hiss;
        bool m_WasOn;
        Vector3[] m_BaseScale;

        float Period => spraySeconds + clearSeconds;
        float T => Mathf.Repeat((float)GameClock.Now + phaseOffset, Period);
        /// <summary>지금 안개가 뿜어지고 있는가.</summary>
        public bool IsOn => T < spraySeconds || CoopControl.MistForced;
        public bool IsWarning => !IsOn && T > Period - warnSeconds;

        void OnEnable() { s_All.Add(this); }
        void OnDisable() { s_All.Remove(this); }

        void Awake()
        {
            m_Audio = gameObject.AddComponent<AudioSource>();
            m_Audio.playOnAwake = false;
            m_Audio.spatialBlend = 1f;
            m_Audio.maxDistance = 18f;
            m_Audio.rolloffMode = AudioRolloffMode.Linear;
            m_Hiss = ToneUtil.Static(1.2f, 1);
            if (visuals != null)
            {
                m_BaseScale = new Vector3[visuals.Length];
                for (int i = 0; i < visuals.Length; i++) if (visuals[i] != null) m_BaseScale[i] = visuals[i].transform.localScale;
            }
        }

        public bool Contains(Vector3 p)
        {
            Vector3 local = transform.InverseTransformPoint(p);
            return Mathf.Abs(local.x) <= size.x / 2 && Mathf.Abs(local.z) <= size.z / 2 && local.y > -0.5f && local.y < size.y;
        }

        /// <summary>이 지점이 뿜어진 안개 속에 있는가.</summary>
        public static bool Hides(Vector3 p)
        {
            foreach (var m in s_All) if (m.IsOn && m.Contains(p)) return true;
            return false;
        }

        void Update()
        {
            bool on = IsOn;
            if (visuals != null)
            {
                // 뿜어질 때 서서히 짙어지고, 걷힐 때 서서히 옅어진다 (크기로 흉내)
                float t = T;
                float k = on ? Mathf.Clamp01(t / 1.2f) * Mathf.Clamp01((spraySeconds - t) / 1.5f + 0.15f) : 0f;
                for (int i = 0; i < visuals.Length; i++)
                {
                    var r = visuals[i];
                    if (r == null) continue;
                    r.enabled = k > 0.02f;
                    var b = m_BaseScale[i];
                    r.transform.localScale = new Vector3(b.x, b.y * Mathf.Lerp(0.2f, 1f, k), b.z);
                }
            }
            if (warnLight != null) warnLight.enabled = IsWarning || on;
            if (on && !m_WasOn) m_Audio.PlayOneShot(m_Hiss, AudioMix.S(0.7f));
            m_WasOn = on;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.85f, 0.3f, 0.5f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(Vector3.up * size.y / 2, size);
        }
    }
}
