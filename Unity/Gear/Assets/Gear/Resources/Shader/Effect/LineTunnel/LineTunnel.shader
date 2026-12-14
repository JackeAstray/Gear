// Shadertoy : Line tunnel by Jan Mroz (jaszunio15), CC BY 3.0
// Unity port : original GLSL -> HLSL. Unlit raymarching pass.
//   iTime              -> _Time.y (* _Speed) + _TimeOffset     (内部的 TIME = iTime * 0.4)
//   iResolution.xy     -> _ScreenParams.xy
//   mainImage(I) pixel -> i.uv * 分辨率（网格空间，默认）/ i.pos.xy（屏幕空间）
Shader "ReunionMovement/LineTunnel"
{
    Properties
    {
        [HDR] _FirstColor ("First Color", Color) = (1.44, 0.6, 0.24, 1)
        [HDR] _SecondColor ("Second Color", Color) = (0.2, 0.8, 1.1, 1)
        _Speed ("Time Speed", Float) = 1
        _TimeOffset ("Time Offset", Float) = 0
        _Exposure ("Exposure", Range(0, 3)) = 1
        _Samples ("Anti-aliasing Samples", Range(1, 4)) = 2
        _GammaFix ("sRGB -> Linear (Linear 色彩空间用)", Range(0, 1)) = 1
        _Iterations ("Raymarch Iterations", Range(8, 60)) = 60
        _FogDistance ("Fog Distance", Float) = 30
        _BoundingCylinder ("Bounding Cylinder", Float) = 1.8
        _InsideCylinder ("Inside Cylinder", Float) = 0.32
        _LineLength ("Line Length", Float) = 1
        _LineSpace ("Line Space", Float) = 1
        _LineWidth ("Line Width", Float) = 0.007
        // 默认开网格空间：材质球预览、任意面片都能直接看到效果；
        // 全屏 Quad / Blit 的 UV 也是 0..1，结果与屏幕空间等价。
        [Toggle(_MESHSPACE_ON)] _MeshSpace ("Mesh Space UV", Float) = 1
    }

    SubShader
    {
        // Overlay + ZTest Always / ZWrite Off：当全屏特效 Quad 用时不会挡住场景，
        // 也不会和已有几何体做深度争夺。
        Tags { "RenderType" = "Overlay" "Queue" = "Overlay" "IgnoreProjector" = "True" }
        LOD 100
        Cull Off
        ZTest Always
        ZWrite Off
        Blend Off

        Pass
        {
            Name "LINETUNNEL"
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

            float4 _FirstColor;
            float4 _SecondColor;
            float _Speed;
            float _TimeOffset;
            float _Exposure;
            float _Samples;
            float _GammaFix;
            float _Iterations;
            float _FogDistance;
            float _BoundingCylinder;
            float _InsideCylinder;
            float _LineLength;
            float _LineSpace;
            float _LineWidth;

            // 原脚本中的宏常量，保留为宏以贴近原文；需要调节的已提升为材质属性。
            #define TIME_SCALE   0.4
            #define HASH_SCALE   342.324234
            #define MAX_ITER     60
            #define MAX_SAMPLES  4

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            // ------------------------------------------------------------------
            // Shadertoy 哈希：frac(sin(x * mat) * 342.324234)
            // GLSL 的 v * mat（向量在左、按列构造）等价于 HLSL 的 mul(mat, v)。
            // ------------------------------------------------------------------
            float Hash12 (float2 x)
            {
                return frac(sin(dot(x, float2(42.2347, 43.4271))) * HASH_SCALE);
            }

            float3 Hash33 (float3 x)
            {
                return frac(sin(mul(float3x3(
                    23.421, 24.4217, 25.3271,
                    27.2412, 32.21731, 21.27641,
                    20.421, 27.4217, 22.3271), x)) * HASH_SCALE);
            }

            // ------------------------------------------------------------------
            // SDF
            // ------------------------------------------------------------------
            // 注意：HLSL 里 point 是保留字（图元类型），参数不能叫 point。
            float BoxSDF (float3 pos, float3 bounds)
            {
                float3 q = abs(pos) - bounds;
                return length(max(q, float3(0.0, 0.0, 0.0)))
                     + min(max(q.x, max(q.y, q.z)), 0.0);
            }

            float CylinderSDF (float3 pos, float radius)
            {
                return length(pos.xy) - radius;
            }

            // 沿 z 轴的蛇形轨道偏移
            float3 SpaceBounding (float3 pos)
            {
                return float3(sin(pos.z * 0.15) * 5.0,
                              cos(pos.z * 0.131) * 5.0,
                              0.0);
            }

            // rgb = 颜色，a = SDF。27 邻域内找最近的一根线段
            float4 RepeatBoxSDF (float3 pos)
            {
                float3 rootPoint = floor(float3(pos.x / _LineSpace,
                                                pos.y / _LineSpace,
                                                pos.z / _LineLength));
                rootPoint.z  *= _LineLength;
                rootPoint.xy *= _LineSpace;

                float minSDF = 10000.0;
                float3 mainColor = float3(0.0, 0.0, 0.0);

                // 原脚本用 float 循环 -1.0..1.1 步长 1，等价于整数 -1..1。
                for (int x = -1; x <= 1; x++)
                {
                    for (int y = -1; y <= 1; y++)
                    {
                        for (int z = -1; z <= 1; z++)
                        {
                            float3 tempRootPoint = rootPoint
                                + float3(x * _LineSpace, y * _LineSpace, z * _LineLength);

                            float3 lineHash = Hash33(tempRootPoint);
                            lineHash.z = pow(lineHash.z, 10.0);

                            float hash = Hash12(tempRootPoint.xy) - 0.5;
                            tempRootPoint.z += hash * _LineLength;

                            float3 boxCenter = tempRootPoint
                                + float3(0.5 * _LineSpace, 0.5 * _LineSpace, 0.5 * _LineLength);
                            boxCenter.xy += (lineHash.xy - 0.5) * _LineSpace;

                            float3 boxSize = float3(_LineWidth, _LineWidth,
                                                    _LineLength * (1.0 - lineHash.z));

                            float3 color = _FirstColor.rgb;
                            if (lineHash.x < 0.5) color = _SecondColor.rgb;

                            float sdf = BoxSDF(pos - boxCenter, boxSize);
                            if (sdf < minSDF)
                            {
                                mainColor = color;
                                minSDF = sdf;
                            }
                        }
                    }
                }

                return float4(mainColor, minSDF);
            }

            // rgb = 颜色，a = SDF
            float4 ObjectSDF (float3 pos)
            {
                // 注意：偏移量按原始坐标计算，与原脚本一致（不是迭代后的坐标）
                pos += SpaceBounding(pos);

                float4 lines = RepeatBoxSDF(pos);
                float cylinder = CylinderSDF(pos, _BoundingCylinder);
                float insideCylinder = -CylinderSDF(pos, _InsideCylinder);

                // multiplyObjects = max
                float object = max(lines.a, cylinder);
                object = max(object, insideCylinder);

                return float4(lines.rgb, object);
            }

            // ------------------------------------------------------------------
            // 光线步进：返回命中点，累积颜色写入 color
            // ------------------------------------------------------------------
            float3 RayMarch (float3 rayOrigin, float3 rayDirection, out float3 color, float iterations)
            {
                color = float3(0.0, 0.0, 0.0);
                float dist = 0.0;
                int count = (int)clamp(iterations, 1.0, (float)MAX_ITER);

                // [loop]：阻止编译器把 60 次步进 × 27 邻域完全展开。
                [loop]
                for (int i = 0; i < MAX_ITER; i++)
                {
                    if (i >= count) break;

                    float4 sdfData = ObjectSDF(rayOrigin);
                    color += sdfData.rgb
                           * sqrt(smoothstep(0.8, 0.0, sdfData.a))
                           * pow(smoothstep(_FogDistance * 0.6, 0.0, dist), 3.0)
                           * 0.2;

                    rayOrigin += rayDirection * sdfData.a * 0.7;
                    dist += sdfData.a;

                    if (length(rayOrigin.xy) > _BoundingCylinder + 10.0) break;
                }

                return rayOrigin;
            }

            // 屏幕像素 -> 归一化成像平面（z = -1 表示朝前的平面）
            float3 CastPlanePoint (float2 fragCoord)
            {
                float2 uv = (2.0 * fragCoord - _ScreenParams.xy) / _ScreenParams.x;
                return float3(uv.x, uv.y, -1.0);
            }

            // ------------------------------------------------------------------
            // 单条光线：与原 mainImage() 的着色部分一致
            // ------------------------------------------------------------------
            float3 ShadeRay (float2 fragCoord, float3 camCenter, float3x3 camRotation)
            {
                // 原脚本：#define TIME (iTime * 0.4)
                float t = ((_Time.y + _TimeOffset) * _Speed) * TIME_SCALE;

                float3 rayDirection = mul(normalize(CastPlanePoint(fragCoord)), camRotation);
                float3 color = float3(0.0, 0.0, 0.0);
                float3 hitPoint = RayMarch(camCenter, rayDirection, color, _Iterations);

                float4 sdf = ObjectSDF(hitPoint);
                float vision = smoothstep(0.01, 0.0, sdf.a);
                float fog = sqrt(smoothstep(_FogDistance, 0.0, distance(camCenter, hitPoint)));

                float3 ambient = lerp(_SecondColor.rgb, _FirstColor.rgb,
                                      pow(sin(t) * 0.5 + 0.5, 2.0) * 0.6);
                // 原脚本：ambient *= sqrt((sin(TIME) + sin(TIME * 3.0)) * 0.25 + 1.0);
                ambient *= sqrt((sin(t) + sin(t * 3.0)) * 0.25 + 1.0);

                float3 bloom = smoothstep(0.0, 15.0, color);

                float3 c = color * vision * 0.07 * fog + bloom + ambient * 0.3;
                return smoothstep(-0.01, 1.5, c * 1.1);
            }

            // Linear 色彩空间下帧缓冲是线性的，最后统一做 linear -> sRGB。
            // 原脚本写的是"最终显示值"，所以这里先做 sRGB -> Linear 才能复现 Shadertoy 的亮度。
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

            // ------------------------------------------------------------------
            // Fragment : 摄像机基向量只算一次，再按 _Samples 做亚像素采样抗锯齿
            // ------------------------------------------------------------------
            float4 frag (v2f i) : SV_Target
            {
                float t = ((_Time.y + _TimeOffset) * _Speed) * TIME_SCALE;

                #if defined(_MESHSPACE_ON)
                    // 网格模式：把 UV 当作归一化屏幕坐标，材质球/面片/全屏 Quad 都适用。
                    float2 fragCoord = i.uv * _ScreenParams.xy;
                #else
                    // 屏幕模式：Shadertoy 原点在左下；D3D 的 SV_Position 原点在左上，这里翻转 Y。
                    float2 fragCoord = float2(i.pos.x, _ScreenParams.y - i.pos.y);
                #endif

                float3 cameraCenter = float3(0.0, 0.0, -t * 10.0);
                cameraCenter -= SpaceBounding(cameraCenter);

                float3 prevCameraCenter = float3(0.0, 0.0, -(t - 0.01) * 10.0);
                prevCameraCenter -= SpaceBounding(prevCameraCenter);

                float3 nextCameraCenter = float3(0.0, 0.0, -(t + 0.4) * 10.0);
                nextCameraCenter -= SpaceBounding(nextCameraCenter);

                float3 velocityVector = -normalize(nextCameraCenter - prevCameraCenter);
                float3 cameraUp      = -normalize(cross(velocityVector, float3(1.0, 0.0, 0.0)));
                float3 cameraRight   = -(cross(velocityVector, cameraUp));

                // GLSL mat3(col0, col1, col2) * vec  ==  HLSL mul(vec, float3x3(rows))
                float3x3 cameraRotation = float3x3(cameraRight, cameraUp, velocityVector);

                // 细线在 1px 上会闪烁/摩尔纹，用 RGSS 亚像素抖动叠加几倍采样求平均。
                static const float2 kJitter[MAX_SAMPLES] = {
                    float2(0.375, 0.125),
                    float2(0.875, 0.375),
                    float2(0.125, 0.625),
                    float2(0.625, 0.875),
                };

                int sampleCount = (int)clamp(_Samples, 1.0, (float)MAX_SAMPLES);
                float3 accum = float3(0.0, 0.0, 0.0);

                [loop]
                for (int s = 0; s < MAX_SAMPLES; s++)
                {
                    if (s >= sampleCount) break;
                    accum += ShadeRay(fragCoord + kJitter[s], cameraCenter, cameraRotation);
                }

                float3 result = accum / (float)sampleCount;
                result *= _Exposure;

                if (_GammaFix > 0.5) result = SrgbToLinear(result);

                return float4(result, 1.0);
            }
            ENDCG
        }
    }
    FallBack Off
}
