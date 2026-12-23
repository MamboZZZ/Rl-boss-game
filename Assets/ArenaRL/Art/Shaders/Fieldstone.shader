// Field stones and the stone lantern bases. The scenery model has no rock texture of its own (it shared the bark map, so
// the stones showed wood grain). Grain, cracks, lichen and moss come from noise in world space, which needs no UVs and
// no new image. The stones never move, so the pattern stays put. Values are (proposed), picked by eye.
Shader "ArenaRL/Fieldstone"
{
    Properties
    {
        [MainColor] _BaseColor("Stone", Color)=(.79,.78,.75,1)
        _Moss("Moss on top", Range(0,1))=.62
        [HideInInspector] _BaseMap("Unused",2D)="white" {}
        [HideInInspector] _Cull("Cull",Float)=2
        [HideInInspector] _Cutoff("Cutoff",Float)=.5
        [HideInInspector] _Surface("Surface",Float)=0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "Weathered granite"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex StoneVert
            #pragma fragment StoneFrag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Clearing.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _Moss;
            CBUFFER_END
            struct Vertex { float3 p:POSITION; half3 n:NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Interp { float4 pos:SV_POSITION; float3 world:TEXCOORD0; half3 n:TEXCOORD1; half fog:TEXCOORD2; };

            Interp StoneVert(Vertex v)
            {
                Interp o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.world=TransformObjectToWorld(v.p);
                o.pos=TransformWorldToHClip(o.world);
                o.n=TransformObjectToWorldNormal(v.n);
                o.fog=ComputeFogFactor(o.pos.z);
                return o;
            }

            float Hash3(float3 p)
            {
                p=frac(p*.1031);
                p+=dot(p,p.zyx+31.32);
                return frac((p.x+p.y)*p.z);
            }
            float Grain(float3 p)
            {
                float3 a=floor(p), u=frac(p);
                u=u*u*(3-2*u);
                float2 k=float2(0,1);
                return lerp(lerp(lerp(Hash3(a),Hash3(a+k.yxx),u.x),lerp(Hash3(a+k.xyx),Hash3(a+k.yyx),u.x),u.y),
                    lerp(lerp(Hash3(a+k.xxy),Hash3(a+k.yxy),u.x),lerp(Hash3(a+k.xyy),Hash3(a+1),u.x),u.y),u.z);
            }

            half4 StoneFrag(Interp i):SV_Target
            {
                float3 p=i.world;
                float footprint=length(fwidth(p));
                float broad=Grain(p*2.3+7);
                float lump=Grain(p*6.7+3*broad);
                float grit=lerp(Grain(p*31),.5,smoothstep(.012,.045,footprint));
                float speck=lerp(Grain(p*83),.5,smoothstep(.005,.018,footprint));
                // A crack runs where two slow fields cross. It stays thin when the stone is far away.
                float seam=abs(Grain(p*3.1+19+.8*lump)-.5);
                float crack=1-smoothstep(.006,.03+footprint*2.1,seam);
                float height=.52*broad+.31*lump+.15*grit+.05*speck-.2*crack;

                // Relief from the height itself (surface gradient of Mikkelsen), so no tangents are needed.
                half3 G=normalize(i.n);
                float3 dx=ddx(p), dy=ddy(p);
                float3 r1=cross(dy,G), r2=cross(G,dx);
                float det=dot(dx,r1);
                float3 slope=(ddx(height)*r1+ddy(height)*r2)*(det<0 ? -1 : 1);
                half3 N=normalize(abs(det)*G-.085*slope+1e-7*G);

                half3 V=GetWorldSpaceNormalizeViewDir(p);
                half3 stone=_BaseColor.rgb*(.092h+.36h*height+.085h*(speck-.5h)+.06h*(grit-.5h));
                stone*=lerp(half3(1.05h,.985h,.91h),half3(.92h,.99h,1.06h),broad);
                stone*=1-.62h*crack;
                half pale=smoothstep(.60h,.73h,Grain(p*4.3+41)+.17h*(grit-.5h));
                stone=lerp(stone,half3(.274h,.292h,.247h)*(.71h+.6h*grit),.52h*pale);
                // Moss keeps to the damp, flat tops and creeps down into the hollows.
                half damp=smoothstep(.47h,.91h,G.y+.94h*(lump-.5h)+.41h*(grit-.5h)+.21h*crack)*_Moss;
                half3 moss=lerp(half3(.047h,.072h,.022h),half3(.133h,.164h,.051h),saturate(.2h+grit*.9h));
                half3 albedo=lerp(stone,moss,damp);

                Light sun=GetMainLight(TransformWorldToShadowCoord(p));
                half ao=.69h+.31h*smoothstep(.0h,.33h,(half)p.y);      // the foot of a stone sits in its own shade
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    ao*=lerp(.5h,1.h,GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.pos)).indirectAmbientOcclusion);
                #endif
                half3 light=max(.05h,SampleSH(N))*ao+sun.color*sun.shadowAttenuation*saturate(dot(N,sun.direction));
                half3 c=albedo*light;
                half3 H=normalize(V+sun.direction);
                c+=sun.color*sun.shadowAttenuation*(.05h*(1-damp)*pow(saturate(dot(N,H)),24.h));
                c+=ImpactLight(p,N)*albedo*.6h;
                return half4(MixFog(c,i.fog),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
