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
        [Toggle(_RONIN_FUR)] _Fur("Fleece", Float) = 0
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
            AlphaToMask On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #pragma shader_feature_local_fragment _ _RONIN_EYES _RONIN_HAIR _RONIN_FUR
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_fog
            #define _NORMALMAP 1
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Clearing.hlsl"

            float _RoninSkin, _RoninPelt;
            struct Attributes
            {
                float3 positionOS : POSITION;
                half3 normalOS : NORMAL;
                half4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                float2 sculpt : TEXCOORD1;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half4 tangent : TEXCOORD2;
                float2 uv : TEXCOORD3;
                half fog : TEXCOORD4;
                half recess : TEXCOORD5;
            };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs w = GetVertexPositionInputs(v.positionOS);
                VertexNormalInputs b = GetVertexNormalInputs(v.normalOS,v.tangentOS);
                o.positionCS = w.positionCS;
                o.world = w.positionWS;
                o.recess = v.sculpt.x;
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
                    half coverage = saturate((baseTex.a-_Cutoff) / max(fwidth(baseTex.a), .09h) + .38h);
                #else
                    half coverage = 1;
                #endif
                half3 albedo = baseTex.rgb * _BaseColor.rgb;
                half4 detail = SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,i.uv);
                half4 surface = SAMPLE_TEXTURE2D(_MetallicGlossMap,sampler_MetallicGlossMap,i.uv);
                half smooth = surface.a;
                half3 G = normalize(i.normal);
                half3 T = normalize(i.tangent.xyz);
                half3 B = cross(G,T)*i.tangent.w;
                half3 d = UnpackNormalScale(detail,_BumpScale);
                half3 N = normalize(G*d.z + T*d.x + B*d.y);
                half3 V = GetWorldSpaceNormalizeViewDir(i.world);
                // Soft portrait key, cool sky strip and the scene's shadowed sun.
                // The key follows the lens so opposing spawns receive the same fill.
                #if defined(_ALPHATEST_ON)
                    if (dot(N,V)<0) { N=-N; G=-G; }
                #endif
                half3 upper = UNITY_MATRIX_V[1].xyz;
                half3 across = UNITY_MATRIX_V[0].xyz;
                half3 K = normalize(V + .51h*upper - .52h*across);
                half3 H = normalize(K + V);
                half nv = saturate(dot(N,V));
                half nk = dot(N,K);
                half nh = saturate(dot(N,H));
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 daylight = sun.color * sun.shadowAttenuation;
                half3 sky = max(0,SampleSH(G));
                half3 key = half3(1,.956h,.927h);
                half3 edge = half3(.62h,.83h,1);
                half3 back = normalize(.7h*upper + across - .42h*V);
                half rim = pow(1-nv,2.5h)*saturate(.15h+dot(G,back));
                half3 c;
                #if defined(_RONIN_EYES)
                    // Corneal reflections from the key and a smaller overhead bounce.
                    float2 eye = i.uv - float2(.5,.497);
                    half iris = 1.0h - smoothstep(.18h,.245h,length(eye));
                    half lower = smoothstep(-.19h,.02h,-eye.y);
                    half shine = pow(nh,504.0h);
                    half3 kicker = normalize(V + .26h*across + .19h*upper);
                    half glint = pow(saturate(dot(N,kicker)),1052.0h);
                    c = albedo*(.265h + .274h*sky + .373h*key*saturate(nk) + .24h*lower*iris);
                    c *= lerp(half3(1,.97h,.95h),half3(.95h,.985h,1.05h),iris);
                    c += half3(.013h,.012h,.011h)*iris;
                    half skyGlint = pow(saturate(dot(N,normalize(V+.23h*upper-.071h*across))),1130.0h);
                    c += key*(1.17h*shine+.026h*pow(nh,44.0h)) + edge*(.43h*glint+.06h*rim+.61h*skyGlint);
                    half2 glintUV = (eye - half2(-.061h,.056h)) * half2(42,71);
                    c += key*.87h*exp2(-1.21h*dot(glintUV,glintUV));
                    c += edge*.064h*iris*pow(saturate(dot(N,normalize(V+upper*.35h))),22.0h);
                #elif defined(_RONIN_FUR)
                    // Soft transmission through the tips and a broad reflection
                    // orthogonal to the strand. Do not shade each card as a rigid plate.
                    half3 P = normalize(half3(N.x*.62h, 1.34h+N.y*.44h, N.z*.62h));
                    half sunWrap = saturate(.41h + .59h*dot(P,sun.direction));
                    half backLight = saturate(dot(-V,sun.direction));
                    half card = smoothstep(.18h,.91h,i.uv.y);
                    half strand = pow(saturate(1-dot(B,H)*dot(B,H)),7.0h);
                    half3 baseLight = .48h*sky + (.43h+.46h*max(0,dot(P,K)))*key;
                    c = albedo * (baseLight + (.14h+.39h*sunWrap)*daylight) * (.83h+.37h*card);
                    c += albedo*(.22h*strand*key+.43h*backLight*daylight*card)*_RoninPelt;
                    half guard=pow(saturate(1-dot(B,normalize(V+back))*dot(B,normalize(V+back))),14);
                    c += (.085h*edge*rim+.096h*guard*half3(1,.83h,.63h)*albedo)*card*_RoninPelt;
                #elif defined(_RONIN_HAIR)
                    // Two anisotropic lobes shifted along the strand, plus grazing transmission.
                    half fibre = dot(albedo,half3(.28h,.62h,.10h));
                    half shift = clamp(1.5h*fibre-.024h,-.15h,.14h);
                    half bt = dot(normalize(B+(.106h+shift)*N),H);
                    half bt2 = dot(normalize(B-(.186h+shift)*N),normalize(V+back));
                    half band = pow(saturate(1-bt*bt),39.0h);
                    half lowBand = pow(saturate(1-bt2*bt2),21.0h);
                    half sheen = (.23h+.77h*saturate(nk)) * (.235h + smooth*1.79h);
                    c = albedo*half3(.987h,.981h,.992h)*(.45h+.45h*sky+.48h*key*saturate(nk)+.40h*daylight*saturate(dot(N,sun.direction)));
                    c += half3(.10h,.097h,.100h)*band*sheen*nv;
                    c += half3(.078h,.078h,.079h)*lowBand*saturate(dot(G,back)+.05h);
                    half3 skyH = normalize(V+.234h*upper+.096h*across);
                    half satin = pow(saturate(dot(N,skyH)),12.0h);
                    // Narrow guard fibres pick up the sky between the broader combed clumps.
                    half grain = saturate(.37h+3.9h*fibre+.81h*(smooth-.34h));
                    c += half3(.042h,.041h,.042h)*grain*pow(saturate(1-bt*bt),18.0h)*saturate(dot(N,upper)+.22h);
                    c += half3(.045h,.043h,.045h)*satin*smooth*(.21h+.79h*saturate(dot(N,upper)+.18h));
                    half warmBand = pow(saturate(1-bt2*bt2),51.0h)*grain;
                    c += (.016h+.088h*warmBand)*saturate(dot(G,back))*half3(1,.82h,.61h);
                    c += .098h*edge*rim + .021h*key*pow(nh,15.0h) + half3(.0094h,.0097h,.0101h);
                #else
                    // Local, channel-dependent diffuse wrap. Thickness, cavity and lip coverage
                    // come from the fitted surface. Specular stays on the pore normal.
                    half scattering = saturate(_RoninSkin);
                    half thickness = surface.r * scattering;
                    half lip = surface.b;
                    half cavity = surface.g * (1-.59h*saturate(i.recess));
                    // The shadow of the fringe and the light bouncing up from cloth are
                    // evaluated in rest-space rather than left behind when the head turns.
                    float h = 1367 + 280*i.uv.y;
                    float dMid = abs(i.uv.x-.5)*6.283185;
                    float acrossFace = sin(dMid)*96;
                    half front = 1-smoothstep(1.17,1.74,dMid);
                    half bangs = front*smoothstep(1539,1564,h);
                    half eyes = front*(1-smoothstep(9,21,abs(h-1537)))*smoothstep(11,26,acrossFace);
                    half malar = front*(1-smoothstep(7,29,abs(h-1489)))*smoothstep(13,33,acrossFace);
                    half tip = front*(1-smoothstep(5,16,abs(h-1505)))*(1-smoothstep(4,16,acrossFace));
                    // Feather the warm cheek colour beneath the socket and retain the lid edge.
                    half blush = front*(1-smoothstep(7,29,abs(h-1514)))*smoothstep(16,39,acrossFace);
                    half red = saturate(albedo.r-albedo.g*1.38h);
                    albedo += half3(-.175h,.267h,.129h)*red*blush;
                    albedo += half3(.034h,.032h,.026h)*eyes;
                    cavity*=1-.291h*bangs-.083h*eyes;
                    half3 wrap = scattering*half3(.24h,.17h,.13h)+thickness*half3(.54h,.21h,.12h);
                    half3 soft = saturate((dot(G,K)+wrap)/(1+wrap));
                    half3 sunWrap = saturate((dot(G,sun.direction)+wrap)/(1+wrap));
                    half occlusion = saturate(.866h + .185h*dot(G,upper))*cavity;
                    half3 bounce = .29h*sky + half3(.201h,.192h,.198h);
                    bounce += malar*half3(.311h,.309h,.327h) + tip*half3(.19h,.193h,.177h);
                    half3 diffuse = bounce + .871h*key*soft + .221h*daylight*sunWrap;
                    diffuse += lip*half3(.329h,.268h,.242h);
                    // Soften the thin rim where both lip margins meet.
                    half mouthSeam = front*(1-smoothstep(19,25,acrossFace))*(1-smoothstep(.4,2.2,abs(h-1466.7)));
                    c = albedo*diffuse*occlusion;
                    c += half3(.136h,.034h,.029h)*thickness*saturate(1-abs(nk)*1.84h)*albedo.r;
                    half oil = saturate((smooth-.255h)*4.3h);
                    half lobe = pow(nh,33.0h)*.055h + pow(nh,119.0h)*oil*.154h;
                    half lipCorner = front*smoothstep(9,19,acrossFace)*(1-smoothstep(21,29,acrossFace))*(1-smoothstep(2,7,abs(h-1466)));
                    half mouth = front*(1-smoothstep(18,26,acrossFace))*(1-smoothstep(5,14,abs(h-1465)));
                    half3 lipH = normalize(V + .393h*upper + .111h*across);
                    half gloss = pow(saturate(dot(N,lipH)),112.0h);
                    lobe += lip*(.33h*gloss+.34h*pow(nh,199.0h));
                    half3 stripH = normalize(V + .46h*upper + .13h*across);
                    // Faint vertical lip creases break up the softbox reflection.
                    half film = saturate(.61h + 8.7h*d.x + .53h*(smooth-.5h));
                    lobe += .706h*lip*film*pow(saturate(dot(N,stripH)),195.0h);
                    // Avoid a pin of white at the mouth commissure.
                    lobe *= 1-.974h*lipCorner;
                    c *= 1-.174h*lipCorner;
                    c += mouth*half3(.033h,.013h,.014h)*saturate(.56h-dot(N,K));
                    half lidSpec = smoothstep(.56h,.96h,cavity);
                    c += key*lobe*occlusion*(lidSpec+.14h*lip) + .175h*edge*rim;
                    c += .165h*key*tip*pow(saturate(dot(N,normalize(V+.35h*upper-.56h*across))),31.0h);
                    c += (1-lipCorner)*.066h*daylight*pow(saturate(dot(N,normalize(sun.direction+V))),42.0h);
                    c = lerp(c,albedo*half3(.97h,.82h,.76h),mouthSeam*.38h);
                    c = lerp(c,albedo*half3(.53h,.455h,.43h),lipCorner*.48h);
                    // Fine detail fades below the pixel footprint of the face.
                    float2 skinUV=i.uv*float2(530,260);
                    float grainFade=1-smoothstep(.45,1.53,length(fwidth(skinUV)));
                    float pores=WoodlandNoise(skinUV*1.47)-.5;
                    float fleck=WoodlandNoise(skinUV*.63 + 3.1);
                    half spots=smoothstep(.84,.98,fleck+.22*pores)*blush;
                    c *= 1 + grainFade*(.058*pores-.161*spots);
                    c += edge*.042h*saturate(dot(N,back))*saturate(.5h+nv);
                    // Submerged surfaces have no sky or forehead highlights.
                    if (i.uv.y<.019 && i.uv.x<.041)
                        c = i.uv.x>.013 ? lerp(half3(.71h,.622h,.54h),albedo, .46h)*lerp(.65h,1.14h,saturate(dot(G,K))) : albedo*.56h;
                #endif
                c+=ImpactLight(i.world,N)*(.021h+albedo*.34h);
                return half4(MixFog(c+_EmissionColor.rgb, i.fog),coverage);
            }
            ENDHLSL
        }
        // This pass only runs on the facial material. The resolved depth includes
        // foreground hair, eyebrows, lashes, jewellery and both eyes.
        Pass
        {
            Name "SkinProfile"
            Tags { "LightMode"="SkinProfile" }
            ZTest Always
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex MaskVert
            #pragma fragment MaskFrag
            #define _NORMALMAP 1
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            struct MaskVaryings { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; };
            MaskVaryings MaskVert(float3 p:POSITION,float2 uv:TEXCOORD0)
            {
                MaskVaryings i;
                i.pos=TransformObjectToHClip(p);
                i.uv=TRANSFORM_TEX(uv,_BaseMap);
                return i;
            }
            half MaskFrag(MaskVaryings i) : SV_Target
            {
                float2 screen=GetNormalizedScreenSpaceUV(i.pos);
                float surface=LinearEyeDepth(i.pos.z,_ZBufferParams);
                float z=LinearEyeDepth(SampleSceneDepth(screen),_ZBufferParams);
                clip(.00078+.00037*z-abs(z-surface));
                half4 profile=SAMPLE_TEXTURE2D(_MetallicGlossMap,sampler_MetallicGlossMap,i.uv);
                return saturate(profile.r+.24h)*lerp(.22h,1.h,profile.g)*(1-.21h*profile.b);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}

