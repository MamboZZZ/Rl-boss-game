// Eroding effect shader for the sword smear (human play only). Vertex colour rgb tints the texture; vertex colour alpha is
// the life left (1 = just made, 0 = gone): a texel shows while its alpha is above (1 - life), so the stroke dissolves from
// its thin, ragged parts first instead of fading evenly ("erosion", as in the slash breakdowns cited in decisions.md).
// _SrcBlend/_DstBlend: alpha blend (5, 10) for the body of the stroke, additive (1, 1) for the bright core.
// Unlit, no depth write, both faces. Values are (proposed), picked by eye.
Shader "ArenaRL/FxErode"
{
    Properties
    {
        _MainTex ("Stroke (alpha = shape and erosion order)", 2D) = "white" {}
        [HDR] _Color ("Tint", Color) = (1, 1, 1, 1)
        _Soft ("Erosion edge softness", Range(0.01, 0.5)) = 0.12
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst blend", Float) = 10
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "FxErode"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST; half4 _Color; half _Soft; half _SrcBlend; half _DstBlend;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; half fog : TEXCOORD1; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.uv = TRANSFORM_TEX(i.uv, _MainTex);
                o.color = i.color;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 t = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                half cut = 1.0h - i.color.a;
                half a = saturate((t.a - cut) / _Soft) * _Color.a;
                half3 c = t.rgb * i.color.rgb * _Color.rgb;
                c = MixFog(c, i.fog);
                // additive: premultiply so the same alpha works for both blend modes
                return _DstBlend < 2 ? half4(c * a, a) : half4(c, a);
            }
            ENDHLSL
        }
    }
}
