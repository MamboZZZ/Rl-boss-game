Shader "ArenaRL/FootContact"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-30" }
        Pass
        {
            ZWrite Off
            ZTest LEqual
            Offset -1, -1
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float2 ground : TEXCOORD1; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS);
                o.uv = v.uv * 2 - 1;
                o.ground = TransformObjectToWorld(v.positionOS).xz;
                return o;
            }
            float4 _CastEnds, _CastLegs, _CastArms;
            float _CastWeight;

            half Penumbra(float2 p, float2 a, float2 b, float nearWidth, float farWidth)
            {
                float2 ray = b-a;
                float t = saturate(dot(p-a,ray) / max(.0001,dot(ray,ray)));
                float2 q = (p-a-t*ray) / lerp(nearWidth,farWidth,t);
                return exp2(-2.8*dot(q,q));
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half r2 = dot(i.uv, i.uv);
                if (_CastWeight > 0)
                {
                    half body = Penumbra(i.ground, _CastEnds.xy, _CastEnds.zw, .71, .59);
                    half shoulders = Penumbra(i.ground, _CastArms.xy, _CastArms.zw, .56, .56);
                    half left = Penumbra(i.ground, _CastLegs.xy, _CastEnds.xy, .32, .58);
                    half right = Penumbra(i.ground, _CastLegs.zw, _CastEnds.xy, .32, .58);
                    half shade = 1 - (1 - body*.86h) * (1 - shoulders*.72h) * (1-left*.92h) * (1-right*.92h);
                    return half4(.009h, .011h, .015h, shade * _CastWeight * saturate(2.4h-2.4h*r2));
                }
                half a = .52h * exp2(-8 * r2) + .29h * exp2(-3 * r2);
                return half4(.012h, .009h, .015h, a * saturate(2 - 2 * r2));
            }
            ENDHLSL
        }
    }
}
