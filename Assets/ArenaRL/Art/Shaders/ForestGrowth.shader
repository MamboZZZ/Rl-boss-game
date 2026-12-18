Shader "ArenaRL/Understory"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+3" "RenderType"="Opaque" }
        Pass
        {
            Name "Leaves"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Clearing.hlsl"
            float _ForestDensity, _ForestWind;
            struct Attributes
            {
                float3 positionOS : POSITION;
                half3 normalOS : NORMAL;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half4 tint : TEXCOORD2;
                half2 uv : TEXCOORD3;
                half fog : TEXCOORD4;
            };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 p = TransformObjectToWorld(v.positionOS);
                float d = dot(p.xz,float2(1.05,.714));
                float pulse = .43+.57*sin(_Time.y*1.72-d);
                float swing = (pulse + .32*sin(d*3.63-_Time.y*3.8))*v.uv.y*_ForestWind;
                p.xz += swing*float2(.169,.095);
                p.y -= .033*abs(swing);
                o.positionCS = TransformWorldToHClip(p);
                o.world = p;
                o.normal = TransformObjectToWorldNormal(v.normalOS);
                o.tint = half4(SRGBToLinear(v.color.rgb),v.color.a);
                o.uv = v.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                clip(_ForestDensity-i.tint.a);
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 N=normalize(i.normal+half3(0,.002h,0));
                half wrap = .375h+.625h*abs(dot(N,sun.direction));
                half3 V=GetWorldSpaceNormalizeViewDir(i.world);
                half transmission = pow(saturate(dot(-V,sun.direction)),2)*.86h;
                half3 sky=SampleSH(half3(0,1,0));
                half vein=.83h+.136h*abs(i.uv.x)+.174h*pow(saturate(1-abs(i.uv.x)),7.0h);
                half3 key=sun.color*sun.shadowAttenuation*(wrap+transmission)*(.35+.65*Canopy(i.world,sun.direction));
                half3 c=i.tint.rgb*(sky*.94h+key+half3(.12h,.133h,.096h))*vein;
                return half4(MixFog(c,i.fog),1);
            }
            ENDHLSL
        }
    }
}
