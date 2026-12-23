using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace RobotPretend
{
    /// <summary>
    /// 화면 품질 (설정 > 화면 품질: 낮음 / 보통 / 높음). 렉이 있으면 낮춘다.
    /// - 렌더 배율, 그림자 거리, 작은 등(점/스포트)의 그림자, 후처리, 거울 갱신 빈도, 먼 방을 끄는 거리, 바깥 연기
    /// URP가 없어도 컴파일되게 URP 설정은 이름으로 찾는다.
    /// </summary>
    public static class GraphicsQuality
    {
        public enum Level { Low = 0, Medium = 1, High = 2 }
        const string PrefKey = "gfx";
        public static readonly string[] Names = { "낮음", "보통", "높음" };

        public static Level Current
        {
            get => (Level)Mathf.Clamp(PlayerPrefs.GetInt(PrefKey, (int)Level.Medium), 0, 2);
            set { PlayerPrefs.SetInt(PrefKey, (int)value); PlayerPrefs.Save(); Apply(); }
        }

        /// <summary>후처리(빛 번짐, 색 보정)를 켤지.</summary>
        public static bool PostProcessing => true; // 색감(톤 매핑)이 빠지면 낮음 화면이 밋밋해서 늘 켠다. 무거운 건 해상도와 그림자로 줄인다
        /// <summary>거울을 몇 프레임마다 다시 그릴지 (0 = 끔).</summary>
        public static int MirrorEvery => Current == Level.Low ? 0 : Current == Level.Medium ? 3 : 1;
        /// <summary>바뀔 때마다 올라간다 (카메라 설정을 다시 챙기라는 신호).</summary>
        public static int Version { get; private set; }

        static readonly Dictionary<Light, LightShadows> s_Original = new Dictionary<Light, LightShadows>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
            Apply();
        }

        static void OnLoaded(Scene s, LoadSceneMode m) { s_Original.Clear(); Apply(); }

        public static void Apply()
        {
            var lv = Current;
            Version++;
            float scale = lv == Level.Low ? 0.85f : 1f; // 0.7은 글자와 테두리가 뭉개져 보였다
            float shadowDist = lv == Level.Low ? 14f : lv == Level.Medium ? 32f : 45f;

            // URP 설정 (있으면)
            var rp = GraphicsSettings.currentRenderPipeline;
            if (rp != null)
            {
                SetProp(rp, "renderScale", scale);
                SetProp(rp, "shadowDistance", shadowDist);
            }
            QualitySettings.shadowDistance = shadowDist;

            // 작은 등의 그림자: 높음에서만. 해(방향광) 그림자는 낮음에서 끈다
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (l == null) continue;
                if (!s_Original.TryGetValue(l, out var orig)) { orig = l.shadows; s_Original[l] = orig; }
                bool keep = l.type == LightType.Directional || lv == Level.High; // 해 그림자는 낮음에서도 가까운 곳만
                l.shadows = keep ? orig : LightShadows.None;
            }

            // 먼 방을 끄는 거리
            foreach (var wc in Object.FindObjectsByType<WorldCulling>(FindObjectsSortMode.None))
            {
                wc.horizontal = lv == Level.Low ? 34f : lv == Level.Medium ? 42f : 48f;
                wc.lightRange = lv == Level.Low ? 24f : lv == Level.Medium ? 30f : 36f;
            }

            // 바깥 풍경의 연기: 낮음에서는 끈다
            foreach (var ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None))
            {
                if (!UnderBackdrop(ps.transform)) continue;
                var em = ps.emission;
                em.enabled = lv != Level.Low;
            }
        }

        static bool UnderBackdrop(Transform t)
        {
            for (var p = t; p != null; p = p.parent) if (p.name == "Backdrop") return true;
            return false;
        }

        static void SetProp(object target, string name, float value)
        {
            var prop = target.GetType().GetProperty(name);
            if (prop != null && prop.CanWrite && prop.PropertyType == typeof(float))
            {
                try { prop.SetValue(target, value); } catch { }
            }
        }
    }
}
