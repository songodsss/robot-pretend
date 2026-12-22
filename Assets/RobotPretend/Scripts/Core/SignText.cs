using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RobotPretend
{
    /// <summary>
    /// 씬의 모든 글자판(TextMesh)에 RobotPretend/SignText 셰이더를 씌운다.
    /// 기본 글자 셰이더는 벽 너머 글자까지 다 보여서 화면이 어지러웠다. 이 셰이더는 벽에 가려지고, 9~14 m에서 흐려져 사라진다.
    /// </summary>
    public static class SignText
    {
        static Shader s_Shader;
        static readonly Dictionary<Font, Material> s_Mats = new Dictionary<Font, Material>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Font.textureRebuilt -= OnFontRebuilt;
            Font.textureRebuilt += OnFontRebuilt;
            ApplyAll();
        }

        static void OnSceneLoaded(Scene s, LoadSceneMode m) => ApplyAll();

        static void OnFontRebuilt(Font f)
        {
            if (f != null && s_Mats.TryGetValue(f, out var mat) && mat != null && f.material != null)
                mat.mainTexture = f.material.mainTexture;
        }

        public static void ApplyAll()
        {
            foreach (var tm in Object.FindObjectsByType<TextMesh>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Apply(tm);
        }

        public static void Apply(TextMesh tm)
        {
            if (tm == null) return;
            if (UiFont.Bold != null && tm.font != UiFont.Bold) tm.font = UiFont.Bold; // 벽 글자판도 또렷한 한글 글꼴로
            if (tm.font == null) return;
            var mr = tm.GetComponent<MeshRenderer>();
            if (mr == null) return;
            var mat = Get(tm.font);
            if (mat != null) mr.sharedMaterial = mat;
        }

        static Material Get(Font f)
        {
            if (s_Mats.TryGetValue(f, out var m) && m != null) return m;
            if (s_Shader == null) s_Shader = Resources.Load<Shader>("Shaders/SignText");
            if (s_Shader == null || f.material == null) return null;
            m = new Material(s_Shader) { name = "SignText_" + f.name, mainTexture = f.material.mainTexture };
            s_Mats[f] = m;
            return m;
        }
    }
}
