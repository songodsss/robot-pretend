using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 통신 방해(G) 구역. 한서진의 기록 #5를 들으면 풀리는 로봇 능력.
    /// 켜진 곳 반경 안에서는 카메라·드론·탐조등이 못 보고, 오르도가 목소리를 녹음하지 못한다.
    /// 경비 로봇의 맨눈은 끊기지 않는다. 모든 컴퓨터에서 같은 구역을 계산한다 (서버가 RPC로 알려 줌).
    /// </summary>
    public static class JamField
    {
        struct Zone { public Vector3 pos; public float radius; public double until; }
        static readonly List<Zone> s_Zones = new List<Zone>();
        static AudioClip s_Clip;

        public const float Radius = 10f;

        public static void Add(Vector3 pos, float seconds)
        {
            s_Zones.Add(new Zone { pos = pos, radius = Radius, until = GameClock.Now + seconds });
            if (s_Clip == null) s_Clip = ToneUtil.Static(0.9f, 31);
            AudioSource.PlayClipAtPoint(s_Clip, pos + Vector3.up * 1.2f, 0.7f);
            JamPulse.Spawn(pos, Radius, seconds);
        }

        public static bool Covers(Vector3 p)
        {
            double now = GameClock.Now;
            for (int i = s_Zones.Count - 1; i >= 0; i--)
            {
                var z = s_Zones[i];
                if (now >= z.until) { s_Zones.RemoveAt(i); continue; }
                if ((p - z.pos).sqrMagnitude <= z.radius * z.radius) return true;
            }
            return false;
        }

        /// <summary>남은 시간이 가장 긴 구역의 남은 초 (HUD용, 내 위치를 덮는 것만).</summary>
        public static float SecondsLeftAt(Vector3 p)
        {
            double now = GameClock.Now, best = 0;
            foreach (var z in s_Zones)
                if (z.until > now && (p - z.pos).sqrMagnitude <= z.radius * z.radius && z.until - now > best) best = z.until - now;
            return (float)best;
        }

        public static void Clear() { s_Zones.Clear(); }
    }

    /// <summary>통신 방해 구역이 보이도록 바닥에 깜빡이는 청록 원판을 띄운다.</summary>
    public class JamPulse : MonoBehaviour
    {
        float m_End, m_Start;
        Material m_Mat;

        public static void Spawn(Vector3 pos, float radius, float seconds)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "JamPulse";
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.position = pos + Vector3.up * 0.05f;
            go.transform.localScale = new Vector3(radius * 2f, 0.01f, radius * 2f);
            var pulse = go.AddComponent<JamPulse>();
            pulse.m_Mat = MaterialUtil.CreateTransparent(new Color(0.2f, 0.95f, 1f), 0.12f);
            go.GetComponent<Renderer>().sharedMaterial = pulse.m_Mat;
            pulse.m_Start = Time.time;
            pulse.m_End = Time.time + seconds;
        }

        void Update()
        {
            if (Time.time >= m_End) { Destroy(gameObject); return; }
            float a = 0.06f + 0.06f * Mathf.PerlinNoise(Time.time * 9f, 0f);
            if (m_End - Time.time < 1.5f) a *= Mathf.Repeat(Time.time * 6f, 1f) > 0.5f ? 1f : 0.2f; // 끝날 때 깜빡
            var c = new Color(0.2f, 0.95f, 1f, a);
            if (m_Mat.HasProperty("_BaseColor")) m_Mat.SetColor("_BaseColor", c);
            if (m_Mat.HasProperty("_Color")) m_Mat.SetColor("_Color", c);
        }

        void OnDestroy() { if (m_Mat != null) Destroy(m_Mat); }
    }
}
