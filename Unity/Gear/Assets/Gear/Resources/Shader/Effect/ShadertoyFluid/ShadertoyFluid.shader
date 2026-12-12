// Shadertoy : https://www.shadertoy.com/view/sc2yDK
// Unity port : original GLSL -> HLSL. Unlit, works in the Built-in pipeline and in URP (SRPDefaultUnlit).
//   iTime                -> _Time.y (x _Speed + _TimeOffset)
//   iResolution.xy       -> _ScreenParams.xy
//   mainImage(I) pixel   -> i.pos.xy (SV_POSITION in the pixel shader)
Shader "ReunionMovement/ShadertoyFluid"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.2, 0.3, 0.6, 1)
        _Glow ("Glow Power", Range(0, 3)) = 0.7
        _GlowColor ("Glow Color", Color) = (1, 1, 1, 1)
        _Speed ("Time Speed", Float) = 1
        _TimeOffset ("Time Offset", Float) = 0
        _Scale ("UV Scale", Float) = 8
        _Spread ("Chromatic Spread", Range(0, 2)) = 0.1
        _Aspect ("Mesh Aspect (XY, mesh mode)", Float) = 1.777778
        // Default (keyword off) = screen space, so a freshly created material is already correct.
        [Toggle(_MESHSPACE_ON)] _MeshSpace ("Mesh Space UV", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        LOD 100
        Cull Off

        Pass
        {
            Name "SHADERTOY_FLUID"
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

            float4 _BaseColor;
            float4 _GlowColor;
            float _Glow;
            float _Speed;
            float _TimeOffset;
            float _Scale;
            float _Spread;
            float _Aspect;
            float _MeshSpace;   // keyword carrier only (see _MESHSPACE_ON)

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            // ------------------------------------------------------------------
            // Shadertoy helpers
            // ------------------------------------------------------------------

            // GLSL mat2(c, s, -s, c) builds the matrix from COLUMNS, which is
            //     | c  -s |
            //     | s   c |
            // HLSL float2x2 takes ROWS, so the equivalent matrix is (c, -s)(s, c).
            float2x2 Rotate2D(float a)
            {
                float c = cos(a);
                float s = sin(a);
                return float2x2(c, -s, s, c);
            }

            // 14 step fractal accumulation. `t` replaces the iTime global.
            float Map(float2 p, float t)
            {
                float res = 0.0;
                float freq = 1.0;
                float2x2 rot = Rotate2D(5.0);
                float2 offset = float2(0.0, 0.0);   // "magic" - accumulate the rotation here
                float2 q = p * 1.2;
                float dist = length(p);

                for (int i = 0; i < 14; i++)
                {
                    q = mul(rot, q);
                    offset = mul(rot, offset);
                    p = q * freq - offset;

                    // GLSL: p += sin(dist * .8 - T) * 1.2;  (scalar broadcasts to float2)
                    float wobble = sin(dist * 0.8 - t) * 1.2;
                    p += float2(wobble, wobble);

                    // GLSL: dot(cos(p), vec2(1.)) == cos(p.x) + cos(p.y)
                    float n = dot(cos(p), float2(1.0, 1.0));

                    res += n * 0.2 / freq;

                    freq *= 1.2;
                    offset -= sin(p);
                }

                return smoothstep(-0.8, 0.8, res);
            }

            // ------------------------------------------------------------------
            // Fragment : same body as mainImage()
            // ------------------------------------------------------------------
            float4 frag (v2f i) : SV_Target
            {
                float t = (_Time.y + _TimeOffset) * _Speed;

                // uv0 == the centered, aspect corrected coordinate range of Shadertoy.
                float2 uv0;
            #if defined(_MESHSPACE_ON)
                // Mesh mode: map the mesh UV to the same [-aspect, aspect] x [-1, 1] range.
                uv0 = i.uv * 2.0 - 1.0;
                uv0.x *= _Aspect;
            #else
                float2 screenRes = _ScreenParams.xy;
                // Shadertoy: uv = (I * 2 - R) / R.y, with I = pixel position
                uv0 = (i.pos.xy * 2.0 - screenRes) / screenRes.y;
            #endif

                float2 uv = uv0 * _Scale;

                // float e = .1 * dot(cos(uv0 * 11. + 2. + T * 3.), vec2(2.2));
                float e = _Spread * dot(cos(uv0 * 11.0 + 2.0 + t * 3.0), float2(2.2, 2.2));

                float r = Map(uv + e, t);
                float g = Map(uv, t);
                float b = Map(uv - e, t);

                float3 col = _BaseColor.rgb + float3(r, g, b) * _Glow * _GlowColor.rgb;

                return float4(col, 1.0);
            }
            ENDCG
        }
    }
    FallBack Off
}
