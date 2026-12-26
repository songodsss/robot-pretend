using UnityEngine;
using UnityEngine.Rendering;

namespace RobotPretend
{
    /// <summary>
    /// 챕터 8 오르도 코어의 눈과 빛 효과 (컷신 "오르도의 기억"과 같은 모습). 몸통 모델은 방(ordo_core)이 놓는다.
    /// - 잠듦: 빨간 테 안에 작은 점 하나
    /// - 오르도가 말을 걸면(단서 ch8_d_ordo): 빨간 번개가 몸통을 타고 오른다 → 눈이 켜지고 동공이 열린다 →
    ///   빛 고리가 방으로 퍼지고 방이 붉어진다 (지나갈 때 서버 랙 불도 깜빡인다)
    /// - 깨어남: 눈동자가 보는 사람을 따라오고, 말하는 동안 눈에 가로줄이 지직거리고, 가끔 짧은 번개가 튄다
    /// 보이기만 하는 효과라 의심이나 피해는 없다. 컴퓨터마다 따로 그린다.
    /// 원점 = 코어 가운데 바닥, 눈 = -z 쪽. 자리는 Tools/OrdoCore/build.py의 EYE와 같아야 한다.
    /// </summary>
    public class OrdoCore : MonoBehaviour
    {
        const string ClueId = "ch8_d_ordo";
        const float EyeY = 5.5f, EyeZ = -2.52f, EyeRadius = 1f;
        const float ClimbSeconds = 2.4f, OpenSeconds = 0.9f, WaveSeconds = 2.2f;
        const float ShowDistance = 45f, PlayDistance = 24f;
        const int Bolts = 5, BoltPoints = 26;

        static readonly Color Red = new Color(1f, 0.16f, 0.1f);

        Material m_EyeMat, m_BoltMat, m_HaloMat, m_WaveMat;
        Mesh m_Quad;
        Renderer m_Eye, m_Wave;
        Light m_EyeLight, m_ClimbLight;
        readonly LineRenderer[] m_Bolt = new LineRenderer[Bolts], m_Halo = new LineRenderer[Bolts];
        readonly Vector3[] m_Points = new Vector3[BoltPoints];
        readonly float[] m_BoltAngle = new float[Bolts];

        bool m_Known, m_Found;
        float m_NextCheck, m_Start = -1f; // 깨어나는 장면이 시작된 때 (-1 = 안 하는 중)
        float m_Open, m_NextJitter, m_ArcUntil, m_NextArc;
        int m_ArcBolt;
        bool m_Boomed;
        Vector2 m_Look;
        static AudioClip s_Crackle, s_Boom, s_Rise;

        void Awake()
        {
            var eyeShader = Resources.Load<Shader>("Shaders/OrdoEye");
            var glowShader = Resources.Load<Shader>("Shaders/OrdoGlow");
            if (eyeShader == null || glowShader == null) { Debug.LogWarning("[오르도 코어] 셰이더가 없어요."); enabled = false; return; }

            m_Quad = new Mesh { name = "OrdoQuad" };
            m_Quad.vertices = new[] { new Vector3(-1, -1), new Vector3(1, -1), new Vector3(1, 1), new Vector3(-1, 1) };
            m_Quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            m_Quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m_Quad.RecalculateBounds();

            m_EyeMat = new Material(eyeShader);
            m_BoltMat = Glow(glowShader, new Color(1f, 0.55f, 0.45f), 2.2f, 1f, 0f);
            m_HaloMat = Glow(glowShader, Red, 1.1f, 2.5f, 0f);
            m_WaveMat = Glow(glowShader, Red, 1f, 2f, 1f);

            m_Eye = Quad("OrdoCoreEye", m_EyeMat, new Vector3(0f, EyeY, EyeZ), EyeRadius);
            m_Wave = Quad("OrdoCoreWave", m_WaveMat, new Vector3(0f, EyeY, EyeZ - 0.4f), 1f);
            m_Wave.enabled = false;
            for (int i = 0; i < Bolts; i++)
            {
                m_Halo[i] = Line("OrdoCoreHalo", m_HaloMat, 0.42f);
                m_Bolt[i] = Line("OrdoCoreBolt", m_BoltMat, 0.07f);
                m_BoltAngle[i] = Mathf.Lerp(-58f, 58f, i / (Bolts - 1f));
            }
            m_EyeLight = PointLight("OrdoCoreLight", new Vector3(0f, EyeY, EyeZ - 1.6f), 16f);
            m_ClimbLight = PointLight("OrdoCoreClimbLight", new Vector3(0f, 1.5f, -3.4f), 9f);
            m_ClimbLight.enabled = false;
        }

        void OnDestroy()
        {
            Destroy(m_EyeMat); Destroy(m_BoltMat); Destroy(m_HaloMat); Destroy(m_WaveMat); Destroy(m_Quad);
            Ch8Control.RackFlicker = 1f;
        }

        static Material Glow(Shader s, Color c, float power, float soft, float ring)
        {
            var m = new Material(s);
            m.SetColor("_Color", c); m.SetFloat("_Power", power); m.SetFloat("_Soft", soft); m.SetFloat("_Ring", ring);
            return m;
        }

        Renderer Quad(string name, Material m, Vector3 pos, float radius)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = pos;
            go.transform.localScale = Vector3.one * radius;
            go.AddComponent<MeshFilter>().sharedMesh = m_Quad;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }

        LineRenderer Line(string name, Material m, float width)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var l = go.AddComponent<LineRenderer>();
            l.useWorldSpace = false;
            l.sharedMaterial = m;
            l.widthMultiplier = width;
            l.shadowCastingMode = ShadowCastingMode.Off;
            l.receiveShadows = false;
            l.enabled = false;
            return l;
        }

        Light PointLight(string name, Vector3 pos, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = Red;
            l.range = range;
            l.shadows = LightShadows.None;
            return l;
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            float dist = cam != null ? Vector3.Distance(cam.transform.position, transform.TransformPoint(0f, EyeY, EyeZ)) : float.MaxValue;
            CheckClue(dist);

            bool show = dist < ShowDistance;
            m_Eye.enabled = show;
            m_EyeLight.enabled = show;
            if (!show)
            {
                if (m_Start >= 0f) EndScene();
                HideBolts();
                return;
            }

            float t = m_Start >= 0f ? Time.time - m_Start : -1f;
            float flash = 0f;
            if (t >= 0f) flash = PlayScene(t);
            else if (m_Open > 0f) IdleArc();

            // 눈동자가 보는 사람을 따라온다
            Vector2 look = Vector2.zero;
            if (m_Open > 0f)
            {
                Vector3 d = (transform.InverseTransformPoint(cam.transform.position) - new Vector3(0f, EyeY, EyeZ)).normalized;
                look = Vector2.ClampMagnitude(new Vector2(d.x, d.y) * 0.34f, 0.26f) * m_Open;
            }
            m_Look = Vector2.Lerp(m_Look, look, 1f - Mathf.Exp(-Time.deltaTime * 3.5f));

            // 가까울수록 밝게 숨 쉰다. 말하는 동안은 목소리처럼 흔들린다
            float near = Mathf.InverseLerp(30f, 6f, dist);
            float breath = 0.5f + 0.5f * Mathf.Sin(Time.time * 2.2f);
            bool talking = m_Open > 0.5f && dist < PlayDistance && ClueDirector.Instance != null && ClueDirector.Instance.LinesPlaying;
            float voice = talking ? Mathf.PerlinNoise(Time.time * 7f, 0.3f) : 0f;
            m_EyeMat.SetFloat("_Open", m_Open);
            m_EyeMat.SetFloat("_Pupil", Mathf.Lerp(0.36f, 0.26f, near) - flash * 0.08f);
            m_EyeMat.SetVector("_Look", m_Look);
            m_EyeMat.SetFloat("_Glow", 0.85f + 0.15f * breath + 0.35f * voice + flash * 1.3f);
            m_EyeMat.SetFloat("_Glitch", talking ? Mathf.Clamp01(voice * 1.5f - 0.35f) : 0f);
            m_EyeLight.intensity = (1.2f + near * (0.8f + breath) + m_Open * 1.2f + voice * 1.2f + flash * 7f) * NightShift.Brightness;
            m_EyeLight.range = 16f + flash * 8f;
        }

        /// <summary>오르도가 말을 걸었는지 가끔 확인한다. 이미 걸었던 저장이면 장면 없이 깨어 있는 모습으로.</summary>
        void CheckClue(float dist)
        {
            if (Time.time < m_NextCheck) return;
            m_NextCheck = Time.time + 0.15f;
            var dir = ClueDirector.Instance;
            if (dir == null || !dir.IsSpawned) { m_Known = false; return; }
            bool found = ClueDirector.IsFoundId(ClueId);
            if (m_Known && found == m_Found) return;
            bool justNow = m_Known && found;
            m_Known = true;
            m_Found = found;
            if (justNow && dist < PlayDistance && !CutscenePlayer.Playing) { m_Start = Time.time; m_Open = 0f; m_Boomed = false; Sound(ref s_Rise, () => ToneUtil.Servo(ClimbSeconds, 45f, 160f), 0.6f); }
            else { EndScene(); m_Open = found ? 1f : 0f; }
        }

        /// <summary>깨어나는 장면. 돌려주는 값 = 번쩍임 (0~1).</summary>
        float PlayScene(float t)
        {
            if (t < ClimbSeconds)
            {
                float k = t / ClimbSeconds, head = k * k * (3f - 2f * k);
                bool jitter = Jitter();
                for (int i = 0; i < Bolts; i++)
                {
                    float mine = Mathf.Clamp01(head * 1.25f - Mathf.Abs(i - Bolts / 2) * 0.08f); // 가운데가 먼저
                    if (jitter) SetBolt(i, mine, Random.value < 0.85f);
                }
                if (jitter && Random.value < 0.18f) Sound(ref s_Crackle, () => ToneUtil.Static(0.12f, 31), 0.35f);
                m_ClimbLight.enabled = true;
                m_ClimbLight.transform.localPosition = new Vector3(0f, Mathf.Lerp(1.2f, 4.2f, head), -3.4f);
                m_ClimbLight.intensity = 2f + 2.5f * Random.value;
                return 0f;
            }

            float after = t - ClimbSeconds;
            if (!m_Boomed)
            {
                m_Boomed = true;
                HideBolts();
                Sound(ref s_Boom, ToneUtil.Thud, 0.9f);
            }
            float o = Mathf.Clamp01(after / OpenSeconds);
            m_Open = 1f - (1f - o) * (1f - o);

            float w = Mathf.Clamp01(after / WaveSeconds);
            m_Wave.enabled = w < 1f;
            if (w < 1f)
            {
                float grow = 1f - (1f - w) * (1f - w);
                m_Wave.transform.localScale = Vector3.one * Mathf.Lerp(1.2f, 11.5f, grow);
                m_Wave.transform.localPosition = new Vector3(0f, EyeY, EyeZ - 0.4f - 4.5f * grow); // 다가오며 퍼진다
                m_WaveMat.SetFloat("_Power", 1.6f * (1f - w) * (1f - w) + 0.25f * (1f - w));
            }
            // 고리가 서버실까지 닿으면 랙 불이 깜빡인다
            Ch8Control.RackFlicker = after > 0.5f && after < 2.4f ? (Mathf.PerlinNoise(Time.time * 14f, 0.7f) > 0.5f ? 1f : 0.12f) : 1f;

            if (after > 3.2f) { EndScene(); m_Open = 1f; }
            return Mathf.Clamp01(1f - after / 3.2f) * Mathf.Clamp01(after / 0.12f);
        }

        void EndScene()
        {
            m_Start = -1f;
            HideBolts();
            m_Wave.enabled = false;
            Ch8Control.RackFlicker = 1f;
            m_NextArc = Time.time + Random.Range(5f, 9f);
        }

        /// <summary>깨어난 뒤 가끔 한 줄기만 짧게 튄다.</summary>
        void IdleArc()
        {
            if (Time.time >= m_NextArc)
            {
                m_NextArc = Time.time + Random.Range(7f, 14f);
                m_ArcUntil = Time.time + 0.4f;
                m_ArcBolt = Random.Range(0, Bolts);
                Sound(ref s_Crackle, () => ToneUtil.Static(0.12f, 31), 0.25f);
            }
            if (Time.time < m_ArcUntil) { if (Jitter()) SetBolt(m_ArcBolt, 1f, Random.value < 0.75f); }
            else if (m_Bolt[m_ArcBolt].enabled) HideBolts();
        }

        bool Jitter()
        {
            if (Time.time < m_NextJitter) return false;
            m_NextJitter = Time.time + 0.055f;
            return true;
        }

        /// <summary>받침(1 m)에서 눈 테두리 아래까지 몸통 겉을 따라 꺾이며 올라가는 번개. head = 올라간 정도.</summary>
        void SetBolt(int i, float head, bool on)
        {
            on &= head > 0.04f;
            m_Bolt[i].enabled = m_Halo[i].enabled = on;
            if (!on) return;
            float wander = 0f;
            for (int p = 0; p < BoltPoints; p++)
            {
                float k = p / (BoltPoints - 1f) * head;
                wander = Mathf.Clamp(wander + Random.Range(-4.5f, 4.5f), -12f, 12f);
                float ang = (m_BoltAngle[i] * Mathf.Lerp(1f, 0.45f, k * k) + wander) * Mathf.Deg2Rad;
                float r = Mathf.Lerp(2.26f, 2.6f, Mathf.InverseLerp(0.85f, 1f, k)) + Random.Range(0f, 0.06f);
                m_Points[p] = new Vector3(Mathf.Sin(ang) * r, Mathf.Lerp(1.02f, 4.15f, k), -Mathf.Cos(ang) * r);
            }
            m_Bolt[i].positionCount = BoltPoints; m_Bolt[i].SetPositions(m_Points);
            m_Halo[i].positionCount = BoltPoints; m_Halo[i].SetPositions(m_Points);
        }

        void HideBolts()
        {
            for (int i = 0; i < Bolts; i++) m_Bolt[i].enabled = m_Halo[i].enabled = false;
            m_ClimbLight.enabled = false;
        }

        void Sound(ref AudioClip clip, System.Func<AudioClip> make, float volume)
        {
            if (clip == null) clip = make();
            AudioMix.PlayAt(clip, transform.TransformPoint(0f, 3f, EyeZ), volume);
        }
    }
}
