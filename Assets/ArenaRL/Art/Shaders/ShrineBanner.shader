Shader "ArenaRL/ShrineBanner"
{
    Properties
    {
        [MainColor] _BaseColor("Dye", Color)=(.14,.22,.46,1)
        [HideInInspector] _Cull("Cull",Float)=0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Clearing.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
        CBUFFER_END
        float _ForestWind;
        struct Varyings
        {
            float4 pos:SV_POSITION;
            float3 world:TEXCOORD0;
            float2 st:TEXCOORD1;
            half fog:TEXCOORD2;
        };
        Varyings Vert(float3 vertex:POSITION)
        {
            Varyings o;
            float3 p=TransformObjectToWorld(vertex);
            float t=saturate((4.4-p.y)/2.52);
            float u=(abs(p.z)-2.807-.037*sin(6*t))/.675;
            o.st=float2(u,t);
            float swell=.66*sin(p.z*5+_Time.y*1.91-3*t)+.34*sin(p.z*11+_Time.y*2.5-5*t);
            p.x+=sign(p.x)*t*_ForestWind*.069*swell;
            p.y+=.014*t*t*_ForestWind*swell;
            o.world=p;
            o.pos=TransformWorldToHClip(p);
            o.fog=ComputeFogFactor(o.pos.z);
            return o;
        }
        float Band(float d,float thickness,float aa)
        {
            return 1-smoothstep(thickness-aa,thickness+aa,abs(d));
        }
        // Two offset rows of overlapping concentric arcs in the weave.
        float Waves(float2 p,float aa)
        {
            float2 f=float2(frac(p.x+.5*floor(p.y))-.5,frac(p.y)*.28);
            float d=length(f);
            if (d > .53) d=length(float2(.5-abs(f.x),f.y+.28));
            return Band(frac(d*7.5)-.5,.108,min(.45,aa*5));
        }

        half4 Dye(Varyings i):SV_Target
        {
            float2 st=saturate(i.st);
            float2 p=(st-float2(.5,.294))*float2(1,3.733);
            float a=atan2(p.y,p.x);
            float r=length(p);
            float aa=clamp(fwidth(p.x)+fwidth(p.y),.001,.043)*.62;
            float d=min(st.x,1-st.x);
            float rim=Band(d-.044,.014,aa)+.67*Band(d-.086,.005,aa);
            float hem=Band(st.y-.918,.009,aa*.27)+Band(st.y-.896,.004,aa*.27)+Band(st.y-.084,.005,aa*.27);
            float motif=Band(r-.309,.012,aa)+Band(r-.276,.005,aa);
            float2 petal=float2(.162-.08*cos(8*a),.112-.052*cos(8*a));
            motif+=Band(r-petal.x,.021,aa)+Band(r-petal.y,.011,aa);
            motif+=1-smoothstep(.034,.051+aa,r);
            float feather=WoodlandNoise(float2(st.x*58,st.y*77));
            float wear=WoodlandNoise(float2(st.x*8,st.y*23));
            float weave=Waves(float2(st.x*4.,st.y*26.),aa*4);
            float stroke=saturate(hem+rim+motif)*(.80+.19*feather);
            half3 thread=lerp(half3(.53,.289,.092),half3(.79,.62,.31),saturate(.29+wear*.6));
            half3 dye=_BaseColor.rgb*(.75+.39*wear+.25*feather)+weave*half3(.034,.032,.019);
            half3 albedo=lerp(dye,thread,stroke);
            half3 n=normalize(cross(ddy(i.world),ddx(i.world)));
            half3 V=GetWorldSpaceNormalizeViewDir(i.world);
            if (dot(n,V)<0)n=-n;
            Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
            half folded=.83+.17*sin(15.5*st.x+2*st.y+.4*sin(2*st.y));
            half3 fill=max(.08,SampleSH(n))+.31;
            half transmission=saturate(dot(-n,sun.direction))*.24;
            half3 c=albedo*folded*(fill+sun.color*sun.shadowAttenuation*(transmission+.51*saturate(dot(n,sun.direction))));
            c+=.062*stroke*pow(saturate(dot(n,normalize(V+sun.direction))),16);
            return half4(MixFog(c,i.fog),1);
        }
        half4 Depth(Varyings i):SV_Target {return 0;}
        half4 PaperNormal(Varyings i):SV_Target
        {
            half3 n=normalize(cross(ddy(i.world),ddx(i.world)));
            return half4(n,0);
        }
        ENDHLSL
        Pass
        {
            Name "Jacquard"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Dye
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
            #pragma vertex Vert
            #pragma fragment Depth
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment PaperNormal
            ENDHLSL
        }
        Pass
        {
            Name "Caster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Depth
            ENDHLSL
        }
    }
}
