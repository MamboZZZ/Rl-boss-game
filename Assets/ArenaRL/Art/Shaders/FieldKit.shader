Shader "ArenaRL/FieldKit"
{
    Properties
    {
        [MainTexture] _BaseMap("Colour", 2D) = "white" {}
        [MainColor] _BaseColor("Dye", Color) = (1,1,1,1)
        [Normal] _BumpMap("Grain", 2D) = "bump" {}
        _BumpScale("Relief", Range(0,2)) = 1
        _MetallicGlossMap("Metal / occlusion / gloss", 2D) = "white" {}
        [HDR] _EmissionColor("Combat cue", Color) = (0,0,0,0)
        [Toggle(_BROCADE)] _Cloth("Embroidered cloth",Float) = 0
        [Toggle(_LACQUER)] _Saya("Lacquered fittings",Float) = 0
        [HideInInspector] _Cull("Cull", Float) = 0
        [HideInInspector] _Cutoff("Cutoff", Float) = .5
        [HideInInspector] _Surface("Surface", Float) = 0
        [HideInInspector] _ZWrite("ZWrite", Float) = 1
        [HideInInspector] _Metallic("Metallic", Float) = 0
        [HideInInspector] _Smoothness("Smoothness", Float) = .4
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "UniversalMaterialType"="Lit" }
        Pass
        {
            Name "Stitched leather and silk"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull [_Cull]
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex KitVert
            #pragma fragment KitFrag
            #pragma shader_feature_local_fragment _ _BROCADE _LACQUER
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #define _NORMALMAP 1
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Clearing.hlsl"

            struct Vertex { float3 p:POSITION; half3 n:NORMAL; half4 t:TANGENT; float2 uv:TEXCOORD0; };
            struct Interp
            {
                float4 pos:SV_POSITION;
                float3 world:TEXCOORD0;
                half3 n:TEXCOORD1;
                half4 t:TEXCOORD2;
                float2 uv:TEXCOORD3;
                half fog:TEXCOORD4;
            };
            Interp KitVert(Vertex v)
            {
                Interp o;
                o.world=TransformObjectToWorld(v.p);
                o.pos=TransformWorldToHClip(o.world);
                VertexNormalInputs basis=GetVertexNormalInputs(v.n,v.t);
                o.n=basis.normalWS;
                o.t=half4(basis.tangentWS,v.t.w*GetOddNegativeScale());
                o.uv=TRANSFORM_TEX(v.uv,_BaseMap);
                o.fog=ComputeFogFactor(o.pos.z);
                return o;
            }

            // Rows of staggered concentric scallops. Filter the fine threads at combat distance.
            half Stitch(float2 uv)
            {
                float2 tile=uv*float2(8,12);
                float2 p=frac(tile)-.5;
                float2 q=frac(tile+.5)-.5;
                float dist=min(length(p),length(q));
                float w=max(.006,length(fwidth(tile))*.5);
                float threadDistance=min(abs(dist-.30),abs(dist-.218));
                return (1-smoothstep(.012,.012+w,threadDistance))*(1-smoothstep(.061,.236,w));
            }

            half4 KitFrag(Interp i):SV_Target
            {
                half3 baseTex=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb;
                half4 map=SAMPLE_TEXTURE2D(_MetallicGlossMap,sampler_MetallicGlossMap,i.uv);
                half3 micro=UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,i.uv),_BumpScale);
                half3 G=normalize(i.n);
                half3 T=normalize(i.t.xyz);
                half3 N=normalize(G*micro.z + T*micro.x + cross(G,T)*i.t.w*micro.y);
                half3 V=GetWorldSpaceNormalizeViewDir(i.world);
                if (dot(G,V)<0) { G=-G; N=-N; }
                half3 albedo=baseTex*_BaseColor.rgb;
                half metal=map.r;
                half gloss=map.a;
                half detail=0;
                #if defined(_BROCADE)
                    // The packed metal channel already follows the peaks at the hem.
                    half trim=smoothstep(.061h,.225h,map.r);
                    half thread=Stitch(i.uv);
                    albedo=lerp(albedo*(1.1h+.35h*thread),half3(.51h,.286h,.105h),trim*.92h);
                    metal=.52h*trim;
                    gloss=saturate(gloss+.10h+.24h*trim+.13h*thread);
                    detail=thread;
                #elif defined(_LACQUER)
                    // The old props bake stores near-black lacquer and a very strong
                    // cavity term. The glossy dielectric coat still reflects the sky.
                    half varnish=smoothstep(.71h,.87h,gloss)*(1-smoothstep(.006h,.024h,albedo.r))*(1-metal);
                    albedo+=varnish*half3(.018h,.011h,.012h);
                    map.g=lerp(map.g,.92h,varnish);
                #endif
                half3 upper=UNITY_MATRIX_V[1].xyz;
                half3 across=UNITY_MATRIX_V[0].xyz;
                half3 key=normalize(.64h*upper-.72h*across+.67h*V);
                half3 rim=normalize(.72h*upper+.91h*across-.43h*V);
                half nv=saturate(dot(N,V));
                half edge=pow(1-nv,2.6h);
                half3 R=reflect(-V,N);
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 direct=sun.color*sun.shadowAttenuation;
                float2 screen=GetNormalizedScreenSpaceUV(i.pos);
                half ao=map.g;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    ao*=lerp(.43h,1.h,GetScreenSpaceAmbientOcclusion(screen).indirectAmbientOcclusion);
                #endif
                half3 sky=SampleSH(G);
                half3 fill=half3(.65h,.81h,1.03h);
                half3 gold=half3(1,.81h,.57h);
                half nk=saturate(dot(N,key));
                half grazing=saturate(dot(N,rim));
                half3 irradiance=.72h*sky + (.19h+.49h*nk)*half3(1,.96h,.94h) + .67h*fill*grazing;
                irradiance+=direct*saturate(dot(N,sun.direction))*.78h;
                half3 c=albedo*irradiance*(1-.65h*metal);
                half3 local=GlossyEnvironmentReflection(R,i.world,1-gloss,1,screen);
                half power=exp2(3.6h+6*gloss);
                half3 spec=lerp(.042h.xxx,albedo,metal);
                half specKey=pow(saturate(dot(N,normalize(key+V))),power);
                half specSun=pow(saturate(dot(N,normalize(sun.direction+V))),power);
                half strip=pow(saturate(1-abs(R.y-.43h)),8);
                half3 reflection=min(local,2.5h)+fill*(.08h+.43h*saturate(R.y))+.81h*strip*gold;
                c+=spec*((.27h+1.26h*gloss)*reflection+gloss*(specKey*2.1h+specSun*direct*2.4h));
                c+=edge*(.023h+.18h*grazing)*fill*(.4h+gloss);
                #if defined(_BROCADE)
                    half nap=pow(saturate(1-dot(T,key)*dot(T,key)),6);
                    c+=albedo*(.15h+.56h*edge+.23h*detail)*nap;
                #elif defined(_LACQUER)
                    half highlight=pow(saturate(1-abs(R.y-.22h)),17);
                    c+=varnish*(.116h*highlight+.019h*edge)*fill;
                #endif
                c+=ImpactLight(i.world,N)*(.033h+.72h*albedo+spec*.42h);
                c*=ao;
                // Coloured light concentrates on folds and silhouette instead of replacing the dye.
                c+=_EmissionColor.rgb*(.045h+.72h*edge+.21h*nk*gloss);
                return half4(MixFog(c,i.fog),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
