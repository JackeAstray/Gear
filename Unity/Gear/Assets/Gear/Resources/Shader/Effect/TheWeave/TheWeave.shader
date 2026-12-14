// Shadertoy : The Weave by chronos (https://www.shadertoy.com/view/W3SSRm)
// Unity port : original GLSL -> HLSL. Unlit volumetric glow pass (no SDF marching, pure glow accumulation).
//   iTime              -> (_Time.y + _TimeOffset) * _Speed
//   iResolution.xy     -> _ScreenParams.xy（注意原脚本按 .y 归一化，是"按高度适配"）
//   mainImage(I) pixel -> i.uv * 分辨率（网格空间，默认）/ i.pos.xy（屏幕空间）
Shader "ReunionMovement/TheWeave"
{
    Properties
    {
        _Speed ("Time Speed", Float) = 1
        _TimeOffset ("Time Offset", Float) = 0
        _Focal ("Focal Length", Range(0.5, 6)) = 2.25
        _Exposure ("Exposure", Range(0, 3)) = 1
        _Samples ("Anti-aliasing Samples", Range(1, 4)) = 1
        _Iterations ("March Iterations", Range(16, 99)) = 99
        _GammaFix ("sRGB -> Linear (Linear 色彩空间用)", Range(0, 1)) = 1
        // 默认开网格空间：材质球预览、任意面片都能直接看到效果；
        // 全屏 Quad / Blit 的 UV 也是 0..1，结果与屏幕空间等价。
        [Toggle(_MESHSPACE_ON)] _MeshSpace ("Mesh Space UV", Float) = 1
    }

    SubShader
    {
        // Overlay + ZTest Always / ZWrite Off：当全屏特效 Quad 用时不会挡住场景，也不做深度写入。
        Tags { "RenderType" = "Overlay" "Queue" = "Overlay" "IgnoreProjector" = "True" }
        LOD 100
        Cull Off
        ZTest Always
        ZWrite Off
        Blend Off

        Pass
        {
            Name "THEWEAVE"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma shader_feature_local _MESHSPACE_ON

            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv     : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv  : TEXCOORD0;
            };

            float _Speed;
            float _TimeOffset;
            float _Focal;
            float _Exposure;
            float _Samples;
            float _Iterations;
            float _GammaFix;

            #define PI       3.14159265
            #define MAX_ITER 99
            #define MAX_SAMPLES 4
            #define TURB_LEVELS 9

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            // vec3 cmap(float x) { return pow(.5+.5*cos(PI * x + vec3(1,2,3)), vec3(2.5)); }
            float3 Cmap (float x)
            {
                float3 c = 0.5 + 0.5 * cos(PI * x + float3(1.0, 2.0, 3.0));
                return pow(c, float3(2.5, 2.5, 2.5));
            }

            // ------------------------------------------------------------------
            // 单条光线的辉光累积（原 mainImage 的主体）
            // ------------------------------------------------------------------
            float3 Weave (float2 fragCoord, float time, int iterations)
            {
                // 原脚本按 .y 归一化：x 范围 [-aspect, aspect]，y 范围 [-1, 1]
                float2 uv = (2.0 * fragCoord - _ScreenParams.xy) / _ScreenParams.y;

                float3 ro = float3(0.0, 0.0, time);
                float3 rd = normalize(float3(uv, -_Focal));

                float3 color = float3(0.0, 0.0, 0.0);
                float t = 0.0;

                [loop]
                for (int i = 0; i < MAX_ITER; i++)
                {
                    if (i >= iterations) break;

                    float3 p = t * rd + ro;

                    // p.xy = mat2(c,-s,s,c) * p.xy  （GLSL 按列构造 == HLSL mul(vec, rows)）
                    float T = (t + time) / 5.0;
                    float c = cos(T);
                    float s = sin(T);
                    p.xy = mul(p.xy, float2x2(c, -s, s, c));

                    // 9 层湍流位移：a = exp(f) / exp2(f) = (e/2)^f
                    // 原脚本是 float 循环 f = 0..8
                    for (int f = 0; f < TURB_LEVELS; f++)
                    {
                        float a = exp((float)f) / exp2((float)f);
                        p += cos(p.yzx * a + time) / a;
                    }

                    // 原式：abs((ro - p - vec3(0,1,0)).y - 1.) / 10.
                    //      = abs(ro.y - p.y - 2) / 10，ro.y 恒为 0
                    float dy = (ro.y - p.y - 1.0) - 1.0;
                    float d = 1.0 / 50.0 + abs(dy) / 10.0;

                    color += Cmap(t) * 2e-3 / d;
                    t += d;
                }

                return color;
            }

            // Linear 色彩空间下帧缓冲是线性的，最后统一做 linear -> sRGB。
            // 原脚本结尾自己做了 pow(1/2.2)，那是"显示值"；这里换成 sRGB -> Linear 才能显示一致。
            float SrgbToLinearChannel (float c)
            {
                c = saturate(c);
                return c <= 0.04045 ? c / 12.92 : pow((c + 0.055) / 1.055, 2.4);
            }

            float3 SrgbToLinear (float3 c)
            {
                return float3(SrgbToLinearChannel(c.x),
                              SrgbToLinearChannel(c.y),
                              SrgbToLinearChannel(c.z));
            }

            float3 Tonemap (float3 color)
            {
                color *= color * color;        // color = color^3
                color = 1.0 - exp(-color);
                return color;
            }

            // ------------------------------------------------------------------
            // Fragment
            // ------------------------------------------------------------------
            float4 frag (v2f i) : SV_Target
            {
                float time = (_Time.y + _TimeOffset) * _Speed;

                #if defined(_MESHSPACE_ON)
                    // 网格模式：把 UV 当作归一化屏幕坐标，材质球/面片/全屏 Quad 都适用。
                    float2 fragCoord = i.uv * _ScreenParams.xy;
                #else
                    // 屏幕模式：Shadertoy 原点在左下；D3D 的 SV_Position 原点在左上，这里翻转 Y。
                    float2 fragCoord = float2(i.pos.x, _ScreenParams.y - i.pos.y);
                #endif

                static const float2 kJitter[MAX_SAMPLES] = {
                    float2(0.375, 0.125),
                    float2(0.875, 0.375),
                    float2(0.125, 0.625),
                    float2(0.625, 0.875),
                };

                int sampleCount = (int)clamp(_Samples, 1.0, (float)MAX_SAMPLES);
                int iterationCount = (int)clamp(_Iterations, 1.0, (float)MAX_ITER);

                float3 accum = float3(0.0, 0.0, 0.0);
                [loop]
                for (int s = 0; s < MAX_SAMPLES; s++)
                {
                    if (s >= sampleCount) break;
                    accum += Tonemap(Weave(fragCoord + kJitter[s], time, iterationCount));
                }

                float3 result = accum / (float)sampleCount;
                result *= _Exposure;

                if (_GammaFix > 0.5) result = SrgbToLinear(result);
                else result = pow(result, float3(1.0 / 2.2, 1.0 / 2.2, 1.0 / 2.2));

                return float4(result, 1.0);
            }
            ENDCG
        }
    }
    FallBack Off
}
