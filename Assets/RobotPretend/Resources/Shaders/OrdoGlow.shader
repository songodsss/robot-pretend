// 오르도 코어의 빛 효과 (더하기). _Ring = 0: 번개 줄 (LineRenderer), 1: 퍼지는 빛 고리 (사각형 판).
Shader "RobotPretend/OrdoGlow"
{
    Properties
    {
        _Color ("빛 색", Color) = (1, 0.2, 0.14, 1)
        _Power ("세기", Float) = 1
        _Soft ("가장자리 부드러움", Float) = 2
        _Ring ("고리 모양", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "IgnoreProjector" = "True" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Color;
            float _Power, _Soft, _Ring;
            struct a2v { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            v2f vert (a2v v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.color = v.color; o.uv = v.uv; return o; }
            float4 frag (v2f i) : SV_Target
            {
                float k;
                if (_Ring > 0.5)
                {
                    float2 p = i.uv * 2 - 1;
                    float r = length(p), a = atan2(p.y, p.x), t = _Time.y;
                    // 고리 안쪽으로 불꽃처럼 흩날리는 결
                    float flame = 0.5 + 0.5 * sin(a * 9 + t * 5 + 2 * sin(a * 4 - t * 3)) * sin(a * 23 - t * 7);
                    float edge = smoothstep(0.86, 0.92, r) * (1 - smoothstep(0.93, 0.98, r));
                    float inner = smoothstep(0.62 + 0.18 * flame, 0.93, r) * (1 - smoothstep(0.93, 0.97, r));
                    k = edge * 1.4 + inner * inner * 0.7;
                }
                else k = pow(saturate(1 - abs(i.uv.y * 2 - 1)), _Soft) * i.color.a;
                return float4(_Color.rgb * k * _Power, 1);
            }
            ENDCG
        }
    }
}
