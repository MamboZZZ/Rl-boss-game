Shader "ArenaRL/FoldedSteel"
{
    Properties
    {
        [MainColor] _BaseColor("Blade and guard cue",Color)=(.8,.82,.86,1)
        [HDR] _EmissionColor("Strike cue",Color)=(0,0,0,0)
        [HideInInspector] _Cull("Cull",Float)=2
        [HideInInspector] _Surface("Surface",Float)=0
        [HideInInspector] _ZWrite("ZWrite",Float)=1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "UniversalMaterialType"="Lit" }
        Pass
        {
            Name "FoldedSteel"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Clearing.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _EmissionColor;
            CBUFFER_END
            struct Attributes {float3 p:POSITION; float3 n:NORMAL; float4 t:TANGENT; float2 uv:TEXCOORD0;};
            struct Varyings
            {
                float4 positionCS:SV_POSITION;
                float3 world:TEXCOORD0;
                half3 n:TEXCOORD1;
                half3 across:TEXCOORD2;
                float2 uv:TEXCOORD3;
                half fog:TEXCOORD4;
            };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.world=TransformObjectToWorld(v.p);
                o.positionCS=TransformWorldToHClip(o.world);
                o.n=TransformObjectToWorldNormal(v.n);
                o.across=TransformObjectToWorldDir(v.t.xyz);
                o.uv=v.uv;
                o.fog=ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                // The blade has its own parameterization. Pixel footprint filters the
                // thin temper line and grind marks when the sword is only a few pixels wide.
                float u=i.uv.x, v=i.uv.y;
                float w=clamp(fwidth(u),.002,.39);
                float wave=.243+.047*sin(43*v+.93*sin(37*v))+.019*sin(139*v)+.009*sin(214*v);
                half hardened=1-smoothstep(wave-.61*w,wave+.61*w,u);
                half boundary=1-smoothstep(.006,.021+w*.58,abs(u-wave));
                half edge=1-smoothstep(.053-.49*w,.086+.48*w,u);
                half ridge=smoothstep(.60-.57*w,.67+.51*w,u);
                half bevel=1-smoothstep(.006,.021+w*.60,abs(u-.65));
                half spine=smoothstep(.937-w*.52,.98+w*.31,u);
                float fiber=WoodlandNoise(float2(u*127+2*sin(v*43),v*11))-.5;
                float wavelet=WoodlandNoise(float2(u*28+.83*sin(v*22),v*4))-.5;
                half striation=lerp(wavelet,fiber,1-smoothstep(.004,.03,w))*(1-smoothstep(.065,.21,w));
                half3 N=normalize(i.n+(.075*(u-.45)-.112*edge+.018*striation)*i.across);
                half3 V=GetWorldSpaceNormalizeViewDir(i.world);
                half3 R=reflect(-V,N);
                half3 strip=normalize(UNITY_MATRIX_V[1].xyz*.91+UNITY_MATRIX_V[0].xyz*.14);
                half key=pow(saturate(1-abs(dot(R,strip)-.52)),7);
                half sky=saturate(.52+.73*R.y);
                half fresnel=pow(1-saturate(dot(N,V)),3);
                half rough=.213+.029*striation-.095*hardened-.06*ridge;
                half3 local=GlossyEnvironmentReflection(R,i.world,rough,1,GetNormalizedScreenSpaceUV(i.positionCS));
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                half spec=pow(saturate(dot(R,sun.direction)),70);
                half3 steel=lerp(half3(.14,.147,.153),half3(.32,.414,.52),sky);
                steel+=half3(.84,.89,1)*key*.72+sun.color*sun.shadowAttenuation*(3.26*spec+.071*saturate(dot(N,sun.direction)));
                steel+=min(local,3.2)*.94;
                steel*=1.04+.23*hardened-.26*ridge+.12*striation;
                steel+=half3(.52,.63,.74)*(.37*boundary+.22*bevel+.17*fresnel+.24*spine);
                steel+=edge*(.86+sky*.77)*half3(.92,.98,1);
                // FighterView writes the same wind-up, counter, guard and hit signals as before.
                half heat=.016h+.60h*edge+.11h*boundary+.03h*ridge+.17h*smoothstep(.74h,1.h,v);
                half3 result=_BaseColor.rgb*steel+_EmissionColor.rgb*heat;
                return half4(MixFog(result,i.fog),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
