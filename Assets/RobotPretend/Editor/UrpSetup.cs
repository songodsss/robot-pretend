using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;
using UnityEngine.Rendering;

namespace RobotPretend.EditorTools
{
    /// <summary>
    /// 메뉴 "Robot Pretend/0. 그래픽 업그레이드 (URP)".
    /// 1) URP 패키지를 설치하고 (에디터 버전에 맞는 걸 Unity가 고른다)
    /// 2) 설치가 끝나 스크립트가 다시 읽히면 파이프라인 에셋, 렌더러(Forward+ · SSAO), 후처리 프로필을 만들어 켠다.
    /// URP가 없어도 이 파일은 컴파일되도록 URP 타입은 전부 이름으로 찾는다(리플렉션).
    /// 다 끝나면 "1. 챕터 1 프로토타입 씬 만들기"를 다시 눌러야 머티리얼과 후처리 볼륨이 씬에 들어간다.
    /// </summary>
    [InitializeOnLoad]
    public static class UrpSetup
    {
        public const string SettingsDir = "Assets/RobotPretend/Settings";
        public const string PipelinePath = SettingsDir + "/URP_Pipeline.asset";
        public const string RendererPath = SettingsDir + "/URP_Renderer.asset";
        public const string ProfilePath = SettingsDir + "/PostFX_Factory.asset";
        const string PendingKey = "RobotPretend.UrpSetupPending";
        const string UrpRuntime = ", Unity.RenderPipelines.Universal.Runtime";
        const string CoreRuntime = ", Unity.RenderPipelines.Core.Runtime";

        static AddRequest s_Add;

        static UrpSetup()
        {
            // 패키지 설치 뒤 스크립트가 다시 읽히면 이어서 설정한다
            if (EditorPrefs.GetBool(PendingKey, false) && UrpType("UniversalRenderPipelineAsset") != null)
                EditorApplication.delayCall += () => { EditorPrefs.SetBool(PendingKey, false); Configure(); };
        }

        static Type UrpType(string name) => Type.GetType("UnityEngine.Rendering.Universal." + name + UrpRuntime);
        static Type CoreType(string name) => Type.GetType("UnityEngine.Rendering." + name + CoreRuntime);

        public static bool UrpInstalled => UrpType("UniversalRenderPipelineAsset") != null;

        [MenuItem("Robot Pretend/0. 그래픽 업그레이드 (URP)", priority = 0)]
        static void Run()
        {
            if (UrpInstalled) { Configure(); return; }
            if (!EditorUtility.DisplayDialog("그래픽 업그레이드",
                "URP(유니버설 렌더 파이프라인) 패키지를 설치하고 빛 번짐, 그림자 깊이, 색 보정을 켭니다.\n설치에 1~3분 걸려요. 끝나면 자동으로 설정까지 이어서 해요.",
                "설치", "취소")) return;
            EditorPrefs.SetBool(PendingKey, true);
            s_Add = Client.Add("com.unity.render-pipelines.universal");
            EditorApplication.update += WaitForAdd;
        }

        static void WaitForAdd()
        {
            if (s_Add == null || !s_Add.IsCompleted) return;
            EditorApplication.update -= WaitForAdd;
            if (s_Add.Status == StatusCode.Success)
                Debug.Log("[RobotPretend] URP 설치 완료: " + s_Add.Result.version + ". 스크립트를 다시 읽은 뒤 설정을 이어서 해요.");
            else
            {
                EditorPrefs.SetBool(PendingKey, false);
                Debug.LogError("[RobotPretend] URP 설치 실패: " + s_Add.Error?.message);
            }
            s_Add = null;
        }

        // =====================================================================
        // 설정
        // =====================================================================

        static void Configure()
        {
            try
            {
                if (!AssetDatabase.IsValidFolder(SettingsDir)) AssetDatabase.CreateFolder("Assets/RobotPretend", "Settings");

                var pipeline = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(PipelinePath);
                if (pipeline == null) pipeline = CreatePipeline();
                if (pipeline == null) return;

                Set(pipeline, "shadowDistance", 45f);       // 실내 공장: 그림자는 가까이만
                Set(pipeline, "supportsHDR", true);         // 빛 번짐(bloom)에 필요
                Set(pipeline, "maxAdditionalLightsCount", 8);
                Set(pipeline, "msaaSampleCount", 4);
                EditorUtility.SetDirty(pipeline);

                GraphicsSettings.defaultRenderPipeline = pipeline;
                int current = QualitySettings.GetQualityLevel();
                for (int i = 0; i < QualitySettings.names.Length; i++)
                {
                    QualitySettings.SetQualityLevel(i, false);
                    QualitySettings.renderPipeline = pipeline;
                }
                QualitySettings.SetQualityLevel(current, false);

                CreateProfile();

                // 공장 키트, U-07 FBX를 다시 읽어 URP 머티리얼로 바꾼다
                foreach (var dir in new[] { "Assets/RobotPretend/Art/Models" })
                    if (AssetDatabase.IsValidFolder(dir))
                        AssetDatabase.ImportAsset(dir, ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);

                AssetDatabase.SaveAssets();
                EditorUtility.DisplayDialog("그래픽 업그레이드",
                    "URP 설정이 끝났어요.\n이제 \"Robot Pretend → 1. 챕터 1 프로토타입 씬 만들기\"를 다시 눌러 주세요.\n(머티리얼과 후처리 볼륨이 새로 들어가요)", "좋아요");
            }
            catch (Exception e)
            {
                Debug.LogError("[RobotPretend] URP 설정 중 오류: " + e);
            }
        }

        static RenderPipelineAsset CreatePipeline()
        {
            var tRenderer = UrpType("UniversalRendererData");
            var tAsset = UrpType("UniversalRenderPipelineAsset");
            var renderer = ScriptableObject.CreateInstance(tRenderer);
            AssetDatabase.CreateAsset(renderer, RendererPath);

            // 기본 후처리 데이터 (버전에 따라 이름이 달라서 있으면 쓴다)
            var tPost = UrpType("PostProcessData");
            var getDefault = tPost?.GetMethod("GetDefaultPostProcessData", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (getDefault != null && Get(renderer, "postProcessData") == null)
                Set(renderer, "postProcessData", getDefault.Invoke(null, null));

            // 불빛이 많은 공장이라 Forward+ (한 물체에 비치는 불빛 수 제한이 없다)
            var tMode = UrpType("RenderingMode");
            if (tMode != null)
            {
                try { Set(renderer, "renderingMode", Enum.Parse(tMode, "ForwardPlus")); } catch { }
            }

            AddFeature(renderer, "ScreenSpaceAmbientOcclusion", "SSAO");
            EditorUtility.SetDirty(renderer);

            var create = tAsset.GetMethod("Create", BindingFlags.Static | BindingFlags.Public);
            var asset = (RenderPipelineAsset)create.Invoke(null, new object[] { renderer });
            AssetDatabase.CreateAsset(asset, PipelinePath);
            return asset;
        }

        /// <summary>렌더러에 기능(예: SSAO)을 붙인다. 실패해도 나머지는 계속.</summary>
        static void AddFeature(ScriptableObject renderer, string typeName, string name)
        {
            try
            {
                var t = UrpType(typeName);
                if (t == null) { Debug.LogWarning("[RobotPretend] " + typeName + " 기능을 못 찾아 건너뜀"); return; }
                var feature = ScriptableObject.CreateInstance(t);
                feature.name = name;
                AssetDatabase.AddObjectToAsset(feature, renderer);
                var list = Get(renderer, "rendererFeatures") as IList;
                list?.Add(feature);
                if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string _, out long id))
                {
                    var map = renderer.GetType().GetField("m_RendererFeatureMap", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    (map?.GetValue(renderer) as System.Collections.Generic.List<long>)?.Add(id);
                }
            }
            catch (Exception e) { Debug.LogWarning("[RobotPretend] " + name + " 추가 실패: " + e.Message); }
        }

        /// <summary>공장 분위기 후처리: ACES 톤매핑, 빛 번짐, 대비, 비네트.</summary>
        static void CreateProfile()
        {
            var tProfile = CoreType("VolumeProfile");
            if (tProfile == null) return;
            var profile = AssetDatabase.LoadAssetAtPath(ProfilePath, tProfile) as ScriptableObject;
            if (profile != null) return; // 이미 있으면 사람이 만진 값을 지킨다
            profile = ScriptableObject.CreateInstance(tProfile);
            AssetDatabase.CreateAsset(profile, ProfilePath);

            var tone = AddOverride(profile, "Tonemapping");
            SetParam(tone, "mode", Enum.Parse(UrpType("TonemappingMode"), "ACES"));
            var bloom = AddOverride(profile, "Bloom");
            SetParam(bloom, "intensity", 0.7f);
            SetParam(bloom, "threshold", 1.0f);
            SetParam(bloom, "scatter", 0.65f);
            var color = AddOverride(profile, "ColorAdjustments");
            SetParam(color, "postExposure", 0.25f);
            SetParam(color, "contrast", 14f);
            SetParam(color, "saturation", -6f);
            var vignette = AddOverride(profile, "Vignette");
            SetParam(vignette, "intensity", 0.28f);
            SetParam(vignette, "smoothness", 0.4f);
            EditorUtility.SetDirty(profile);
        }

        static ScriptableObject AddOverride(ScriptableObject profile, string typeName)
        {
            var t = UrpType(typeName);
            if (t == null) return null;
            var add = profile.GetType().GetMethod("Add", new[] { typeof(Type), typeof(bool) });
            var comp = add?.Invoke(profile, new object[] { t, false }) as ScriptableObject;
            if (comp != null)
            {
                comp.name = typeName;
                comp.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(comp, profile);
            }
            return comp;
        }

        static void SetParam(object comp, string field, object value)
        {
            if (comp == null) return;
            try
            {
                var f = comp.GetType().GetField(field, BindingFlags.Instance | BindingFlags.Public);
                var p = f?.GetValue(comp);
                var m = p?.GetType().GetMethod("Override", BindingFlags.Instance | BindingFlags.Public);
                m?.Invoke(p, new[] { value });
            }
            catch (Exception e) { Debug.LogWarning($"[RobotPretend] 후처리 값 {field} 설정 실패: {e.Message}"); }
        }

        // =====================================================================
        // 씬 만들기에서 부른다: 전체 후처리 볼륨
        // =====================================================================

        public static void AddGlobalVolume(Transform parent)
        {
            var tVolume = CoreType("Volume");
            var tProfile = CoreType("VolumeProfile");
            if (tVolume == null || tProfile == null || GraphicsSettings.currentRenderPipeline == null) return;
            var profile = AssetDatabase.LoadAssetAtPath(ProfilePath, tProfile);
            if (profile == null) return;
            var go = new GameObject("Global Volume (PostFX)");
            if (parent != null) go.transform.SetParent(parent, false);
            var vol = go.AddComponent(tVolume);
            Set(vol, "isGlobal", true);
            Set(vol, "sharedProfile", profile);
        }

        // =====================================================================

        static object Get(object o, string name)
        {
            var t = o.GetType();
            var p = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (p != null && p.CanRead) return p.GetValue(o);
            return t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(o);
        }

        static void Set(object o, string name, object value)
        {
            try
            {
                var t = o.GetType();
                var p = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (p != null && p.CanWrite) { p.SetValue(o, value); return; }
                var f = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                     ?? t.GetField("m_" + char.ToUpper(name[0]) + name.Substring(1), BindingFlags.Instance | BindingFlags.NonPublic);
                f?.SetValue(o, value);
            }
            catch (Exception e) { Debug.LogWarning($"[RobotPretend] {name} 설정 실패: {e.Message}"); }
        }
    }
}
