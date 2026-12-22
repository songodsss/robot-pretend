using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RobotPretend
{
    /// <summary>
    /// URP일 때 모든 카메라의 후처리(빛 번짐, 색 보정)를 켠다.
    /// 카메라는 코드 여기저기서 만들어지니(플레이어, 타이틀, 컷신) 그려지기 직전에 한 번씩 챙긴다.
    /// URP가 없어도 컴파일되게 타입을 이름으로 찾는다.
    /// </summary>
    public static class UrpCamera
    {
        static Type s_DataType;
        static System.Reflection.PropertyInfo s_PostProp;
        static readonly HashSet<int> s_Done = new HashSet<int>();
        static int s_Version = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            s_Done.Clear();
            s_DataType = Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime");
            if (s_DataType == null) return;
            s_PostProp = s_DataType.GetProperty("renderPostProcessing");
            RenderPipelineManager.beginCameraRendering -= OnBegin;
            RenderPipelineManager.beginCameraRendering += OnBegin;
        }

        static void OnBegin(ScriptableRenderContext ctx, Camera cam)
        {
            if (cam == null || cam.cameraType != CameraType.Game) return;
            if (s_Version != GraphicsQuality.Version) { s_Version = GraphicsQuality.Version; s_Done.Clear(); } // 화면 품질이 바뀌면 다시
            if (!s_Done.Add(cam.GetHashCode())) return;
            var data = cam.GetComponent(s_DataType);
            if (data == null) data = cam.gameObject.AddComponent(s_DataType);
            s_PostProp?.SetValue(data, GraphicsQuality.PostProcessing && cam.targetTexture == null); // 거울 같은 보조 카메라는 후처리 없이
        }
    }
}
