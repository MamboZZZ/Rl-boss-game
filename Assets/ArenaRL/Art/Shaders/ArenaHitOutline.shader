// D-039 hit-stun cue. Warm glints fall off away from the strike on the skinned hull.
// Pass 1: inverted hull, pushed out along a smoothed normal stored in the mesh tangents (FighterView.OutlineMesh), so the
// outline does not split at hard edges; constant width in pixels (1080p reference), thinner far away.
// Pass 2: additive fresnel rim on the front faces, at the same depth as the body (same mesh and bones).
// FighterView sets _OutlineColor, _OutlineWidth and _RimStrength every frame from the stun progress. _DepthPush (r5) keeps
// the hull out of deep folds such as the hakama pleats. Numbers (proposed).
Shader "ArenaRL/HitOutline"
{
    Properties
    {
        _OutlineColor ("Outline colour", Color) = (1, 1, 1, 1)
        _OutlineWidth ("Outline width (pixels at 1080p)", Range(0, 8)) = 4.5
        _RimColor ("Rim colour", Color) = (1, 1, 1, 1)
        _RimStrength ("Rim strength", Range(0, 2)) = 0.9
        _RimPower ("Rim power", Range(1, 16)) = 3
        _ContactWS ("Strike point", Vector) = (0,1.3,0,0)
        _DepthPush ("Outline pushed back (m), hides it inside folds", Range(0, 0.2)) = 0.05
    }

    SubShader
    {
        // After the opaque body (the rim adds on top of it); before ordinary transparents.
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _OutlineColor; half _OutlineWidth;
            half4 _RimColor; half _RimStrength; half _RimPower; float _DepthPush;
            float4 _ContactWS;
        CBUFFER_END
        half StrikeFalloff(float3 p)
        {
            float3 v = p-_ContactWS.xyz;
            return .067h + .933h * exp2(-3.39*dot(v,v));
        }
        ENDHLSL

        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite Off
            Blend One One
            ColorMask RGB

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; };
            struct Varyings { float4 positionCS : SV_POSITION; half fog : TEXCOORD0; half heat : TEXCOORD1; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                float3 nOS = i.tangentOS.w > 0.5 && dot(i.tangentOS.xyz, i.tangentOS.xyz) > 0.01 ? i.tangentOS.xyz : i.normalOS;
                // Pushed away from the camera by _DepthPush (m), so the hull's back faces that poke through deep folds
                // (hakama pleats) fail the depth test against the front surface; the silhouette against the background stays.
                float3 vs = TransformWorldToView(TransformObjectToWorld(i.positionOS.xyz));
                vs.z -= _DepthPush;                                  // view space looks down -z
                float4 pos = TransformWViewToHClip(vs);
                float3 nCS = mul((float3x3)UNITY_MATRIX_VP, TransformObjectToWorldNormal(nOS));
                float2 dir = normalize(nCS.xy + 1e-5);
                float px = _OutlineWidth * clamp(8.0 / max(pos.w, 0.01), 0.5, 1.0);
                float2 off = dir * px * 2.0 / 1080.0 * pos.w;
                off.x *= _ScreenParams.y / _ScreenParams.x;
                pos.xy += off;
                o.positionCS = pos;
                o.heat = StrikeFalloff(TransformObjectToWorld(i.positionOS.xyz));
                o.fog = ComputeFogFactor(pos.z);
                return o;
            }
            half4 frag(Varyings i) : SV_Target { return half4(MixFogColor(_OutlineColor.rgb*i.heat, 0, i.fog), 0); }
            ENDHLSL
        }

        Pass
        {
            Name "Rim"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite Off
            ZTest LEqual
            Offset -1, -1
            Blend One One

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS; o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half rim = pow(saturate(1.0h - abs(dot(n, v))), _RimPower) * _RimStrength;
                return half4(_RimColor.rgb * _OutlineColor.rgb * rim * StrikeFalloff(i.positionWS), 0);
            }
            ENDHLSL
        }
    }
}
