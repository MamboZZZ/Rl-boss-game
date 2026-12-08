// Cel ("toon") shading for the samurai skin (D-027 addendum, human play only).
// Two tones per light (lit / shadow tint) with a narrow soft edge, ambient from the scene probes, a thin rim,
// emission (FighterView sets _BaseColor and _EmissionColor at run time), and an inverted-hull outline pass that
// pushes back faces out along a smoothed normal stored in the mesh tangents (set by FighterView, so the outline does
// not split at hard edges). Additional lights follow URP 17.3's own Forward+ loop (ShaderLibrary/Lighting.hlsl).
// All numbers are (proposed), picked by eye.
// Ronin skin: an optional texture (_BaseMap, white = none) multiplies the base colour, and _ToonAlphaClip > 0 cuts out
// pixels whose texture alpha is below it (the drawn face overlay). Cut-out parts get no outline and cast no shadow.
Shader "ArenaRL/Toon"
{
    Properties
    {
        _BaseColor ("Base colour", Color) = (1, 1, 1, 1)
        _BaseMap ("Texture (multiplies the base colour)", 2D) = "white" {}
        _ToonAlphaClip ("Alpha cut-out (0 = off)", Range(0, 1)) = 0
        [HDR] _EmissionColor ("Emission", Color) = (0, 0, 0, 1)
        _ShadowTint ("Shadow tint (multiplies the base colour)", Color) = (0.62, 0.6, 0.75, 1)
        _ShadowThreshold ("Shadow threshold (N.L)", Range(-1, 1)) = 0.05
        _ShadowSoftness ("Shadow edge softness", Range(0.001, 0.5)) = 0.04
        _AmbientStrength ("Ambient strength", Range(0, 2)) = 0.7
        _RimColor ("Rim colour", Color) = (1, 1, 1, 1)
        _RimStrength ("Rim strength", Range(0, 1)) = 0.18
        _RimPower ("Rim power", Range(1, 16)) = 5
        _OutlineColor ("Outline colour", Color) = (0.05, 0.04, 0.06, 1)
        _OutlineWidth ("Outline width (pixels at 1080p)", Range(0, 6)) = 1.8
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor; half4 _EmissionColor; half4 _ShadowTint;
            half _ShadowThreshold; half _ShadowSoftness; half _AmbientStrength;
            half4 _RimColor; half _RimStrength; half _RimPower;
            half4 _OutlineColor; half _OutlineWidth;
            float4 _BaseMap_ST; half _ToonAlphaClip;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        half4 ToonTex(float2 uv) { return SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv * _BaseMap_ST.xy + _BaseMap_ST.zw); }
        void ToonClip(float2 uv) { if (_ToonAlphaClip > 0) clip(ToonTex(uv).a - _ToonAlphaClip); }
        ENDHLSL

        Pass
        {
            Name "ToonForward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; half fog : TEXCOORD2; float2 uv : TEXCOORD3; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS; o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.fog = ComputeFogFactor(p.positionCS.z);
                o.uv = i.uv;
                return o;
            }

            half Band(half ndl, half shadow)
            {
                half lit = smoothstep(_ShadowThreshold - _ShadowSoftness, _ShadowThreshold + _ShadowSoftness, ndl);
                return lit * shadow;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half4 tex = ToonTex(i.uv);
                if (_ToonAlphaClip > 0) clip(tex.a - _ToonAlphaClip);
                half3 baseCol = _BaseColor.rgb * tex.rgb;
                Light ml = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half mainLit = Band(dot(n, ml.direction), ml.shadowAttenuation);
                half3 col = baseCol * ml.color * lerp(_ShadowTint.rgb, 1.0h, mainLit);
                col += baseCol * SampleSH(n) * _AmbientStrength;

                #if defined(_ADDITIONAL_LIGHTS)
                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS; inputData.normalWS = n; inputData.viewDirectionWS = v;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                uint pixelLightCount = GetAdditionalLightsCount();
                #if USE_CLUSTER_LIGHT_LOOP
                [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
                {
                    CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK
                    Light l = GetAdditionalLight(lightIndex, i.positionWS, half4(1, 1, 1, 1));
                    col += baseCol * l.color * l.distanceAttenuation * Band(dot(n, l.direction), l.shadowAttenuation);
                }
                #endif
                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light l = GetAdditionalLight(lightIndex, i.positionWS, half4(1, 1, 1, 1));
                    // point lights (torches): only the lit side adds light, so the shadow side does not glow
                    col += baseCol * l.color * l.distanceAttenuation * Band(dot(n, l.direction), l.shadowAttenuation);
                LIGHT_LOOP_END
                #endif

                half rim = pow(saturate(1.0h - dot(n, v)), _RimPower) * _RimStrength * (0.35h + 0.65h * mainLit);
                col += _RimColor.rgb * ml.color * rim;
                col += _EmissionColor.rgb;
                col = MixFog(col, i.fog);
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; };
            struct Varyings { float4 positionCS : SV_POSITION; half fog : TEXCOORD0; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                // smoothed normal from the tangents if FighterView stored one (w = 1), else the vertex normal
                float3 nOS = i.tangentOS.w > 0.5 && dot(i.tangentOS.xyz, i.tangentOS.xyz) > 0.01 ? i.tangentOS.xyz : i.normalOS;
                float4 pos = TransformObjectToHClip(i.positionOS.xyz);
                float3 nCS = mul((float3x3)UNITY_MATRIX_VP, TransformObjectToWorldNormal(nOS));
                float2 dir = normalize(nCS.xy + 1e-5);
                // constant pixel width, thinner when far away so a small figure is not all outline
                float px = _OutlineWidth * clamp(8.0 / max(pos.w, 0.01), 0.5, 1.0);
                float2 off = dir * px * 2.0 / 1080.0 * pos.w;
                off.x *= _ScreenParams.y / _ScreenParams.x;
                pos.xy += off;
                if (_ToonAlphaClip > 0) pos = float4(0, 0, 0, -1);   // cut-out parts (face overlay): no outline
                o.positionCS = pos;
                o.fog = ComputeFogFactor(pos.z);
                return o;
            }
            half4 frag(Varyings i) : SV_Target { return half4(MixFog(_OutlineColor.rgb, i.fog), 1); }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection; float3 _LightPosition;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            float4 vert(Attributes i) : SV_POSITION
            {
                float3 ws = TransformObjectToWorld(i.positionOS.xyz);
                float3 nw = TransformObjectToWorldNormal(i.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 ld = normalize(_LightPosition - ws);
                #else
                    float3 ld = _LightDirection;
                #endif
                float4 c = TransformWorldToHClip(ApplyShadowBias(ws, nw, ld));
                if (_ToonAlphaClip > 0) return float4(0, 0, 0, -1);   // cut-out parts cast no shadow
                #if UNITY_REVERSED_Z
                    c.z = min(c.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    c.z = max(c.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return c;
            }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings vert(Attributes i) { Varyings o; o.positionCS = TransformObjectToHClip(i.positionOS.xyz); o.uv = i.uv; return o; }
            half frag(Varyings i) : SV_Target { ToonClip(i.uv); return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float2 uv : TEXCOORD1; };
            Varyings vert(Attributes i)
            {
                Varyings o; o.positionCS = TransformObjectToHClip(i.positionOS.xyz); o.normalWS = TransformObjectToWorldNormal(i.normalOS); o.uv = i.uv; return o;
            }
            half4 frag(Varyings i) : SV_Target { ToonClip(i.uv); return half4(NormalizeNormalPerPixel(i.normalWS), 0); }
            ENDHLSL
        }
    }
}
