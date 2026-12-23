Shader "ArenaRL/Cedar"
{
    Properties
    {
        [MainTexture] _BaseMap("Needles",2D)="white" {}
        [MainColor] _BaseColor("Season",Color)=(1,1,1,1)
        _Cutoff("Cutout",Range(0,1))=.39
        [HideInInspector] _Cull("Cull",Float)=0
        [HideInInspector] _AlphaClip("Clip",Float)=1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Cull Off
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Clearing.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Cutoff;
        CBUFFER_END
        float3 _LightDirection;
        float3 _LightPosition;
        struct Vertex { float3 p:POSITION; half3 n:NORMAL; float2 uv:TEXCOORD0; };
        struct Spray
        {
            float4 pos:SV_POSITION;
            float3 world:TEXCOORD0;
            float2 uv:TEXCOORD1;
            half3 normal:TEXCOORD2;
            half fog:TEXCOORD3;
            half sun:TEXCOORD4;
        };

        // V runs out from the woody stem. Anchor the base and bend the soft tips.
        // All four passes use the same position and cutout, including the sun shadow.
        Spray Branch(Vertex v)
        {
            Spray o;
            float3 p=TransformObjectToWorld(v.p);
            float root=saturate(v.uv.y);
            float phase=dot(p.xz,float2(1.05,.714));
            float gust=.43+.57*sin(_Time.y*1.72-phase);
            float flutter=sin(_Time.y*2.91-phase*1.21+p.y*.83);
            float bend=(gust+.32*flutter)*root*root*_ForestWind;
            p.xz+=float2(.104,.058)*bend;
            p.y+=.056*bend;
            o.world=p;
            o.pos=TransformWorldToHClip(p);
            o.normal=TransformObjectToWorldNormal(v.n);
            o.uv=TRANSFORM_TEX(v.uv,_BaseMap);
            o.fog=ComputeFogFactor(o.pos.z);
            o.sun=.52+.48*sin(dot(p,float3(.58,.84,.43)));
            return o;
        }
        Spray Caster(Vertex v)
        {
            Spray o=Branch(v);
            #ifdef _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 L=normalize(_LightPosition-o.world);
            #else
                float3 L=_LightDirection;
            #endif
            float3 N=dot(o.normal,L)<0 ? -o.normal : o.normal;
            o.pos=ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(o.world,N,L)));
            return o;
        }
        half4 Needles(Spray i)
        {
            half4 t=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv);
            clip(t.a-_Cutoff);
            return t;
        }
        half4 Foliage(Spray i):SV_Target
        {
            // Let multisampling soften the outline of the needles. A hard cutout crawls when the camera pans.
            half4 spray=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv);
            half cover=saturate((spray.a-_Cutoff)/max(fwidth(spray.a),.09h)+.5h);
            clip(cover-.04h);
            half3 leaf=spray.rgb*_BaseColor.rgb;
            Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
            half3 V=GetWorldSpaceNormalizeViewDir(i.world);
            half3 N=normalize(i.normal);
            half sunward=abs(dot(N,sun.direction));
            half tip=saturate(.68h*i.uv.y+.35h*abs(i.uv.x*2-1));
            half rim=pow(saturate(dot(-V,sun.direction)),4);
            half3 sky=SampleSH(half3(0,1,0));
            half3 fill=sky*(.37h+.57h*tip)+half3(.07h,.093h,.108h);
            half3 direct=sun.color*sun.shadowAttenuation*(.46h+.42h*i.sun);
            // Needles near the trunk stay cooler and denser. Back-lit ends show warm transmission.
            half3 light=fill+direct*((.22h+.56h*sunward)+(.14h+.86h*rim)*tip*half3(1.39h,1.13h,.46h));
            leaf*=lerp(half3(.63h,.71h,.84h),half3(1.22h,1.07h,.79h),i.sun*.51h+tip*.49h);
            return half4(MixFog(leaf*light,i.fog),cover);
        }
        half4 Mask(Spray i):SV_Target { Needles(i); return 0; }
        half4 Normal(Spray i):SV_Target
        {
            Needles(i);
            half3 n=normalize(i.normal);
            if (dot(n,GetWorldSpaceNormalizeViewDir(i.world))<0) n=-n;
            return half4(n,0);
        }
        ENDHLSL
        Pass
        {
            Name "Cedar sprays"
            Tags { "LightMode"="UniversalForwardOnly" }
            AlphaToMask On
            HLSLPROGRAM
            #pragma vertex Branch
            #pragma fragment Foliage
            #pragma target 3.5
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Branch
            #pragma fragment Mask
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex Branch
            #pragma fragment Normal
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Caster
            #pragma fragment Mask
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            ENDHLSL
        }
    }
}
