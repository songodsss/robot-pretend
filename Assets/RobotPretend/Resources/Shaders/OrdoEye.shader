// 오르도 코어의 눈 유리. 잠든 렌즈(빨간 테 + 작은 점)에서 홍채와 동공이 있는 눈으로 열린다.
// Scripts/World/OrdoCore.cs가 값을 넣는다. URP와 기본 렌더러 모두에서 그려진다 (LightMode 없는 패스).
Shader "RobotPretend/OrdoEye"
{
    Properties
    {
        _Open ("열린 정도", Range(0, 1)) = 0
        _Pupil ("동공 크기", Range(0.05, 0.6)) = 0.34
        _Look ("시선 (x, y)", Vector) = (0, 0, 0, 0)
        _Glow ("밝기", Float) = 1
        _Glitch ("지직거림 (말할 때)", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+5" }
        Pass
        {
            Cull Off
            ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Open, _Pupil, _Glow, _Glitch;
            float4 _Look;
            struct a2v { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert (a2v v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv * 2 - 1; return o; }
            float hash (float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float4 frag (v2f i) : SV_Target
            {
                // 가로로 잘린 띠가 옆으로 튀고, 얇은 밝은 줄이 지나간다
                float tick = floor(_Time.y * 14), band = floor(i.uv.y * 16), row = floor(i.uv.y * 56);
                float cut = step(1 - 0.35 * _Glitch, hash(float2(band, tick)));
                float scan = step(1 - 0.14 * _Glitch, hash(float2(row, tick + 7))) * step(0.25, hash(float2(floor(i.uv.x * 5), row + tick)));
                float r = length(i.uv);
                clip(1 - r);
                float2 p = i.uv - _Look.xy + float2((hash(float2(band, tick + 3)) - 0.5) * 0.22 * cut, 0);
                float q = length(p) + 1e-4, a = atan2(p.y, p.x);
                float pupil = lerp(0.09, _Pupil, _Open);
                float rim = smoothstep(0.80, 0.87, r) * (1 - smoothstep(0.94, 0.99, r));
                float fiber = 0.72 + 0.28 * sin(a * 46 + 5 * sin(a * 7) + _Time.y * 0.6) * sin(a * 17 + q * 9);
                float iris = smoothstep(pupil - 0.02, pupil + 0.1, q) * (1 - smoothstep(0.72, 0.86, r)) * fiber * _Open;
                float dotGlow = (1 - smoothstep(0.0, 0.16, q)) * (1 - _Open);
                float haze = (1 - smoothstep(0.1, 0.95, r)) * 0.10;
                float shine = (1 - smoothstep(0.0, 0.2, length((i.uv - float2(0.06, 0.56)) * float2(0.55, 1.5)))) * 0.25 * _Open;
                float3 c = float3(1, 0.13, 0.08) * (rim * (1.5 + _Open) + dotGlow * 2.2 + haze)
                         + float3(1, 0.30, 0.16) * (0.4 + 0.9 * smoothstep(0.25, 0.8, q)) * iris * 1.5 + shine
                         + float3(1, 0.5, 0.4) * scan * (1 - smoothstep(0.76, 0.84, r)) * 0.8;
                return float4(c * _Glow, 1);
            }
            ENDCG
        }
    }
}
