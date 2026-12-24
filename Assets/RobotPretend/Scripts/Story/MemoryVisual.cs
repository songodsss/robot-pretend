using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

namespace RobotPretend
{
    /// <summary>
    /// 기억 장면과 "그날 밤" 영상을 화면 가득 보여 준다. 파일이 없으면 아무것도 하지 않는다 (자막만).
    /// 찾는 곳: Resources/Memories/{이름} 과 Resources/Cutscenes/{이름}. 같은 이름의 영상(.mp4)을 먼저,
    /// 없으면 사진(.png)을 천천히 움직이며 지직거리게. 자막은 이 그림 위에 그대로 나온다.
    /// </summary>
    public class MemoryVisual : MonoBehaviour
    {
        struct Shot { public string[] keys; public float start, dur; public bool full; }

        static MemoryVisual s_I;
        static MemoryVisual I
        {
            get
            {
                if (s_I == null)
                {
                    var go = new GameObject("MemoryVisual");
                    DontDestroyOnLoad(go);
                    s_I = go.AddComponent<MemoryVisual>();
                }
                return s_I;
            }
        }

        readonly List<Shot> m_Queue = new List<Shot>();
        Texture m_Tex;            // 지금 보여 주는 사진 또는 영상 화면
        bool m_IsVideo;
        float m_ShotStart, m_ShotEnd;
        int m_Seed;
        bool m_Covered;           // 이어지는 장면들 사이: 게임 화면이 비치지 않게 검은 바탕을 유지한다
        bool m_FromCovered;       // 지금 장면이 앞 장면에서 바로 이어졌다
        VideoPlayer m_Video;
        RenderTexture m_RT;
        Texture2D m_Noise;

        /// <summary>네 사람(U-07, 11, 15, 19)의 처음 4장이 원래 어느 챕터 기억이었나 (memory_u07.png 같은 옛 이름).</summary>
        static readonly int[] LegacyChapter = { 4, 2, 6, 3 };
        static readonly string[] Units = { "u07", "u11", "u15", "u19" };

        /// <summary>그 사람, 그 챕터의 기억 그림 이름 후보.</summary>
        public static string[] MemoryKeys(int slot, int chapter)
        {
            slot = Mathf.Clamp(slot, 0, 3);
            var k = new List<string> { $"memory_{Units[slot]}_ch{chapter}" };
            if (LegacyChapter[slot] == chapter) k.Add($"memory_{Units[slot]}");
            return k.ToArray();
        }

        /// <summary>지금 바로 보여 준다 (앞에 있던 것은 지운다).</summary>
        public static void Show(string[] keys, float seconds)
        {
            if (!Has(keys)) return;
            I.m_Queue.Clear();
            I.m_Covered = false;
            I.m_Queue.Add(new Shot { keys = keys, start = Time.time, dur = seconds, full = false }); // 플레이 중: 영상도 정한 길이만
            I.Next();
        }

        /// <summary>여러 장면을 시간표대로 (start = 지금부터 몇 초 뒤).</summary>
        public static void Schedule(List<(string[] keys, float start, float dur)> shots)
        {
            bool any = false;
            foreach (var s in shots) if (Has(s.keys)) { any = true; break; }
            if (!any) return;
            I.m_Queue.Clear();
            foreach (var s in shots)
                if (Has(s.keys)) I.m_Queue.Add(new Shot { keys = s.keys, start = Time.time + s.start, dur = s.dur, full = true });
            I.Clear(); // 앞 장면이 덮고 있었다면 검은 바탕은 그대로 둔다
            if (I.m_Queue[0].start <= Time.time) I.Next();
        }

        public static void Stop() { if (s_I != null) { s_I.m_Queue.Clear(); s_I.m_Covered = false; s_I.Clear(); } }

        static readonly Dictionary<string, Object> s_Cache = new Dictionary<string, Object>();
        static Object Load(string key)
        {
            if (s_Cache.TryGetValue(key, out var o)) return o;
            o = (Object)Resources.Load<VideoClip>("Memories/" + key) ?? Resources.Load<VideoClip>("Cutscenes/" + key);
            if (o == null) o = (Object)Resources.Load<Texture2D>("Memories/" + key) ?? Resources.Load<Texture2D>("Cutscenes/" + key);
            s_Cache[key] = o;
            return o;
        }
        static bool Has(string[] keys) { if (keys == null) return false; foreach (var k in keys) if (Load(k) != null) return true; return false; }

        void Update()
        {
            if (m_Tex != null && Time.time >= m_ShotEnd) Clear();
            if (m_Tex == null && m_Queue.Count > 0 && Time.time >= m_Queue[0].start) Next();
            if (m_Tex == null && m_Queue.Count == 0) m_Covered = false;
        }

        void Next()
        {
            Clear();
            if (m_Queue.Count == 0) return;
            var s = m_Queue[0]; m_Queue.RemoveAt(0);
            Object o = null;
            foreach (var k in s.keys) { o = Load(k); if (o != null) break; }
            if (o == null) return;
            m_FromCovered = m_Covered;
            m_Covered = s.full;
            m_ShotStart = Time.time; m_ShotEnd = Time.time + Mathf.Max(1f, s.dur); m_Seed = Random.Range(0, 1000);
            if (o is VideoClip clip)
            {
                if (m_Video == null)
                {
                    m_Video = gameObject.AddComponent<VideoPlayer>();
                    m_Video.playOnAwake = false;
                    m_Video.renderMode = VideoRenderMode.RenderTexture;
                    m_Video.audioOutputMode = VideoAudioOutputMode.None; // 대사와 녹음은 게임이 넣는다
                    m_Video.isLooping = false;
                }
                int w = (int)clip.width > 0 ? (int)clip.width : 1280, h = (int)clip.height > 0 ? (int)clip.height : 720;
                if (m_RT == null || m_RT.width != w || m_RT.height != h) { if (m_RT != null) m_RT.Release(); m_RT = new RenderTexture(w, h, 0); }
                ClearToBlack(m_RT); // 앞 영상의 마지막 장면이 잠깐 보이지 않게
                m_Video.targetTexture = m_RT;
                m_Video.clip = clip;
                m_Video.Play();
                m_Tex = m_RT; m_IsVideo = true;
                if (s.full) m_ShotEnd = Mathf.Max(m_ShotEnd, Time.time + (float)clip.length); // 장면(챕터 7 등)의 영상은 끝까지
            }
            else { m_Tex = (Texture2D)o; m_IsVideo = false; }
        }

        public static void ClearToBlack(RenderTexture rt)
        {
            var old = RenderTexture.active;
            RenderTexture.active = rt;
            GL.Clear(false, true, Color.black);
            RenderTexture.active = old;
        }

        void Clear()
        {
            m_Tex = null;
            if (m_Video != null && m_Video.isPlaying) m_Video.Stop();
        }

        void OnGUI()
        {
            if (m_Tex == null && !m_Covered) return;
            GUI.depth = 50; // 자막(단서 자막, 로봇 대화)보다 뒤
            if (m_Tex == null) // 다음 장면을 기다리는 사이
            {
                var c = GUI.color;
                GUI.color = Color.black;
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                GUI.color = c;
                return;
            }
            float t = Time.time - m_ShotStart, len = Mathf.Max(1f, m_ShotEnd - m_ShotStart);
            float fadeIn = Mathf.Clamp01(t / 0.8f), fadeOut = Mathf.Clamp01((m_ShotEnd - Time.time) / 0.8f);
            float alpha = fadeIn * fadeOut;
            // 검은 바탕은 장면 묶음의 맨 처음과 맨 끝에서만 서서히 나타나고 사라진다
            float back = (m_FromCovered ? 1f : fadeIn) * (m_Covered && m_Queue.Count > 0 ? 1f : fadeOut);
            var old = GUI.color;
            float W = Screen.width, H = Screen.height;
            GUI.color = new Color(0f, 0f, 0f, back);
            GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.whiteTexture);

            // 화면에 맞추고, 사진은 천천히 다가가며 옆으로 흐른다
            float aspect = m_Tex.width / (float)Mathf.Max(1, m_Tex.height);
            float zoom = m_IsVideo ? 1f : 1.04f + 0.08f * (t / len);
            float dw = Mathf.Max(W, H * aspect) * zoom, dh = dw / aspect;
            if (dh < H * zoom) { dh = H * zoom; dw = dh * aspect; }
            float pan = m_IsVideo ? 0f : ((m_Seed % 2 == 0 ? 1f : -1f) * (t / len - 0.5f) * (dw - W) * 0.6f);
            // 지직: 가끔 옆으로 튄다
            bool edgeIn = t < 0.5f || m_ShotEnd - Time.time < 0.5f; // 나타나고 사라질 때 지직
            bool glitch = edgeIn ? Random.value < 0.6f : !m_IsVideo && Mathf.PerlinNoise(Time.time * 3f, m_Seed) > 0.78f;
            float jx = glitch ? Random.Range(-14f, 14f) : 0f;
            GUI.color = new Color(1f, 1f, 1f, alpha * (glitch ? 0.8f : 1f));
            GUI.DrawTexture(new Rect((W - dw) / 2f + pan + jx, (H - dh) / 2f, dw, dh), m_Tex, ScaleMode.StretchToFill);

            // 지직거리는 줄과 가장자리 어둡게
            if (m_Noise == null) m_Noise = MakeNoise();
            GUI.color = new Color(1f, 1f, 1f, alpha * (glitch ? 0.22f : 0.08f));
            float off = (Time.time * 37f) % 1f;
            GUI.DrawTextureWithTexCoords(new Rect(0, 0, W, H), m_Noise, new Rect(off, off * 0.7f, W / 256f, H / 256f));
            GUI.color = new Color(0f, 0f, 0f, alpha * 0.45f);
            float edge = H * 0.12f;
            GUI.DrawTexture(new Rect(0, 0, W, edge * 0.6f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(0, H - edge, W, edge), Texture2D.whiteTexture); // 자막 자리를 조금 어둡게
            GUI.color = old;
        }

        static Texture2D MakeNoise()
        {
            var tex = new Texture2D(256, 256, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
            var px = new Color32[256 * 256];
            var rng = new System.Random(7);
            for (int y = 0; y < 256; y++)
            {
                byte line = (byte)(y % 3 == 0 ? 90 : 0);
                for (int x = 0; x < 256; x++)
                {
                    byte v = (byte)rng.Next(0, 255);
                    px[y * 256 + x] = new Color32(v, v, v, (byte)Mathf.Max(line, v / 3));
                }
            }
            tex.SetPixels32(px); tex.Apply();
            return tex;
        }
    }
}
