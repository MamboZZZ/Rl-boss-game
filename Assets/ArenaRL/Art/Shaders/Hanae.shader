Shader "ArenaRL/Hanae"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        [Normal] _BumpMap("Normal", 2D) = "bump" {}
        _BumpScale("Detail", Range(0,2)) = 1
        _MetallicGlossMap("Surface mask", 2D) = "white" {}
        [HDR] _EmissionColor("Emission", Color) = (0,0,0,0)
        [Toggle(_RONIN_EYES)] _Eyes("Eyes", Float) = 0
        [Toggle(_RONIN_HAIR)] _Hair("Hair", Float) = 0
        [HideInInspector] _Cull("Cull", Float) = 2
        [HideInInspector] _AlphaClip("Clip", Float) = 0
        [HideInInspector] _Cutoff("Cutoff", Float) = .5
        [HideInInspector] _Surface("Surface", Float) = 0
        [HideInInspector] _ZWrite("ZWrite", Float) = 1
        [HideInInspector] _Metallic("Metallic", Float) = 0
        [HideInInspector] _Smoothness("Smoothness", Float) = .28
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" "UniversalMaterialType"="Lit" }
        Pass
        {
            Name "HanaeForward"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull [_Cull]
            ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #pragma shader_feature_local_fragment _ _RONIN_EYES _RONIN_HAIR
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_fog
            #define _NORMALMAP 1
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float3 positionOS : POSITION;
                half3 normalOS : NORMAL;
                half4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half4 tangent : TEXCOORD2;
                float2 uv : TEXCOORD3;
                half fog : TEXCOORD4;
            };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs w = GetVertexPositionInputs(v.positionOS);
                VertexNormalInputs b = GetVertexNormalInputs(v.normalOS,v.tangentOS);
                o.positionCS = w.positionCS;
                o.world = w.positionWS;
                o.normal = b.normalWS;
                o.tangent = half4(b.tangentWS,v.tangentOS.w * GetOddNegativeScale());
                o.uv = TRANSFORM_TEX(v.uv,_BaseMap);
                o.fog = ComputeFogFactor(w.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half4 baseTex = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv);
                #if defined(_ALPHATEST_ON)
                    clip(baseTex.a-_Cutoff);
                #endif
                half3 albedo = baseTex.rgb * _BaseColor.rgb;
                half4 detail = SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,i.uv);
                half smooth = SAMPLE_TEXTURE2D(_MetallicGlossMap,sampler_MetallicGlossMap,i.uv).a;
                half3 G = normalize(i.normal);
                half3 T = normalize(i.tangent.xyz);
                half3 B = cross(G,T)*i.tangent.w;
                half3 d = UnpackNormalScale(detail,_BumpScale);
                half3 N = normalize(G*d.z + T*d.x + B*d.y);
                half3 V = GetWorldSpaceNormalizeViewDir(i.world);
                // A large, front-quarter soft source and sky bounce stay legible at either spawn.
                #if defined(_ALPHATEST_ON)
                    if (dot(N,V)<0) { N=-N; G=-G; }
                #endif
                half3 upper = UNITY_MATRIX_V[1].xyz;
                half3 across = UNITY_MATRIX_V[0].xyz;
                half3 K = normalize(V + .65h*upper - .38h*across);
                half3 H = normalize(K+V);
                half nv = saturate(dot(N,V));
                half nk = dot(N,K);
                half nh = saturate(dot(N,H));
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 daylight = sun.color * (0.31h + 0.69h*sun.shadowAttenuation);
                half3 sky = max(0,SampleSH(G));
                half3 key = half3(1,.934h,.891h);
                half3 edge = half3(.72h,.86h,.99h);
                half rim = pow(1-nv, 3.0h)*saturate(.5h + .7h*dot(G,upper));
                half3 c;
                #if defined(_RONIN_EYES)
                    // Two small specular lobes over a wet curved cornea, no painted reflections.
                    half shine = pow(nh,361.0h);
                    half3 kicker = normalize(V + .35h*across + .29h*upper);
                    half glint = pow(saturate(dot(N,kicker)),703.0h);
                    c = albedo * (.48h + .43h*sky + .52h*key*saturate(nk));
                    c += key*(1.87h*shine+.026h*pow(nh,52.0h)) + edge*.61h*glint;
                #elif defined(_RONIN_HAIR)
                    // Fibres run along texture V. Shift the primary reflection across each lock.
                    half bt = dot(normalize(B+.14h*N),H);
                    half bt2 = dot(normalize(B-.17h*N),H);
                    half band = pow(saturate(1-bt*bt),13.0h);
                    half lowBand = pow(saturate(1-bt2*bt2),8.0h);
                    half sheen = (.25h+.74h*saturate(nk)) * (.32h + smooth*1.7h);
                    c = albedo * (.27h+.42h*sky+.45h*key*saturate(nk)+.26h*daylight*saturate(dot(N,sun.direction)));
                    c += (half3(.072h,.062h,.056h)*band + half3(.038h,.032h,.025h)*lowBand)*sheen*nv;
                    c += .073h*edge*rim + .029h*key*pow(nh,16.0h);
                #else
                    half3 wrap = half3(.55h,.41h,.36h);
                    half3 soft = saturate((nk+wrap)/(1+wrap));
                    half3 sunWrap = saturate((dot(N,sun.direction)+wrap)/(1+wrap));
                    half occlusion = saturate(.87h + .19h*dot(G,upper));
                    half3 bounce = .25h*sky + half3(.159h,.127h,.134h);
                    half3 diffuse = bounce + .77h*key*soft + .226h*daylight*sunWrap;
                    c = albedo*diffuse*occlusion;
                    c += .032h*albedo.r*half3(1,.32h,.29h)*saturate(1.0h-abs(nk)*1.5h);
                    half lobe = pow(nh,36.0h)*.065h + pow(nh,128.0h)*max(0.0h,smooth-.282h)*.63h;
                    c += key*lobe + .085h*edge*rim;
                #endif
                return half4(MixFog(c+_EmissionColor.rgb, i.fog),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}

