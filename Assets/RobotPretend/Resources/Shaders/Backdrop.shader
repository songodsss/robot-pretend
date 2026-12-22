// 공장 밖 풍경(갈 수 없는 배경)용 가벼운 셰이더.
// 꼭짓점 색 = 밝기까지 구워 둔 색, 꼭짓점 알파 = 먼 정도(0 가까움 ~ 1 아주 멂).
// 장면 안개를 쓰지 않고 스스로 _Haze 색으로 흐려진다 (공장 안 안개는 90 m에서 끝나서 풍경을 다 가리기 때문).
// URP와 기본 렌더러 모두에서 그려진다 (LightMode 없는 패스).
Shader "RobotPretend/Backdrop"
{
    Properties
    {
        _Tint ("빛 색", Color) = (1, 1, 1, 1)
        _Haze ("먼 곳 색", Color) = (0.82, 0.85, 0.9, 1)
        _HazeAmt ("흐림 정도", Range(0, 1)) = 0.85
        _Emit ("발광 배수", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+10" }
        Pass
        {
            Cull Back
            ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Tint, _Haze;
            half _HazeAmt, _Emit;
            struct a2v { float4 vertex : POSITION; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; };
            v2f vert (a2v v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.color = v.color; return o; }
            half4 frag (v2f i) : SV_Target
            {
                half3 c = i.color.rgb * _Tint.rgb * _Emit;
                c = lerp(c, _Haze.rgb, saturate(i.color.a * _HazeAmt));
                return half4(c, 1);
            }
            ENDCG
        }
    }
}
