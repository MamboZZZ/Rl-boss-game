Shader "ArenaRL/BoundStraw"
{
    Properties
    {
        [HideInInspector] _Cull("Cull",Float)=2
        [HideInInspector] _Surface("Surface",Float)=0
        [HideInInspector] _ZWrite("ZWrite",Float)=1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Name "Shimenawa"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Clearing.hlsl"
            struct Varyings { float4 positionCS:SV_POSITION; float3 world:TEXCOORD0; half fog:TEXCOORD1; };
            Varyings Vert(float3 positionOS:POSITION)
            {
                Varyings o;
                o.world=TransformObjectToWorld(positionOS);
                o.positionCS=TransformWorldToHClip(o.world);
                o.fog=ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float a=atan2(i.world.z,i.world.x);
                float r=length(i.world.xz);
                if (r>8.7) return half4(MixFog(half3(.73,.495,.173),i.fog),1);
                float u=frac(a*(12/PI)-.5);
                float dy=i.world.y-(.8-.12*sin(u*PI));
                half3 radial=normalize(float3(i.world.x,0,i.world.z));
                float angle=atan2(dy,r-8.45);
                float theta=3*angle+314*a;
                float cycle=.5+.5*cos(theta);
                float fibre=.5+.5*sin(38*angle-852*a+.53*sin(5*theta));
                float shade=lerp(.57,1,pow(cycle,.32))*(.77+.225*fibre);
                float facing=angle+.44*sin(theta);
                half3 n=radial*cos(facing)+half3(0,sin(facing),0);
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 diffuse=max(SampleSH(n),0) + half3(.31,.285,.25) + sun.color*sun.shadowAttenuation*saturate(.1+dot(n,sun.direction));
                half3 c=half3(.54,.372,.161)*diffuse*shade;
                return half4(MixFog(c,i.fog),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
