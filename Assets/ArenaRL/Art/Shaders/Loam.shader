Shader "ArenaRL/Loam"
{
    Properties
    {
        _MainTex("Fallback sheet",2D)="white" {}
        _Color("Tint",Color)=(1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Name "Soil"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DustVert
            #pragma fragment DustFrag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Clearing.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
            CBUFFER_END
            struct Input { float4 position:POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            struct Varying
            {
                float4 pos:SV_POSITION;
                float2 uv:TEXCOORD0;
                half4 color:COLOR;
                half fog:TEXCOORD1;
                float depth:TEXCOORD2;
            };
            Varying DustVert(Input v)
            {
                Varying o;
                float3 world=TransformObjectToWorld(v.position.xyz);
                o.pos=TransformWorldToHClip(world);
                o.depth=-TransformWorldToView(world).z;
                o.uv=v.uv*2-1;
                o.color=v.color*_Color;
                o.fog=ComputeFogFactor(o.pos.z);
                return o;
            }
            half4 DustFrag(Varying i):SV_Target
            {
                float2 p=i.uv;
                float radius=dot(p,p);
                clip(.99-radius);
                float ground=LinearEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(i.pos)),_ZBufferParams);
                half contact=saturate((ground-i.depth)*11)*saturate((i.depth-.25)*2);
                float2 q=p*3+float2(.47,-.76)*_Time.y;
                float roll=WoodlandNoise(q);
                float detail=WoodlandNoise(q*2.94+.72*roll);
                float wisps=WoodlandNoise(q*7.2+.54*detail);
                half density=(1-smoothstep(.09,.93,radius+.42*(roll-.5)))*
                    smoothstep(.09,.92,.45*roll+.39*detail+.23*wisps);
                half3 c=i.color.rgb*(.44+.43*detail+.53*roll);
                return half4(MixFog(c,i.fog),contact*density*i.color.a);
            }
            ENDHLSL
        }
    }
}
