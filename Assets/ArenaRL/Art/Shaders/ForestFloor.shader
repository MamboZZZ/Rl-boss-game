Shader "ArenaRL/Clearing"
{
    Properties
    {
        [MainTexture] _BaseMap("Gravel", 2D) = "white" {}
        [Normal] _BumpMap("Gravel relief", 2D) = "bump" {}
        _StoneARM("Gravel AO / roughness / metal", 2D) = "white" {}
        _Loam("Forest earth", 2D) = "white" {}
        [Normal] _LoamNormal("Forest relief", 2D) = "bump" {}
        _LoamARM("Forest AO / roughness / metal", 2D) = "white" {}
        [HideInInspector] _BaseColor("Tint", Color) = (1,1,1,1)
        [HideInInspector] _Cull("Cull", Float) = 2
        [HideInInspector] _ZWrite("ZWrite", Float) = 1
        [HideInInspector] _Surface("Surface", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" "UniversalMaterialType"="Lit" }
        Pass
        {
            Name "Damp clearing"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Back
            ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Clearing.hlsl"

            TEXTURE2D(_StoneARM);
            TEXTURE2D(_Loam);
            TEXTURE2D(_LoamNormal);
            TEXTURE2D(_LoamARM);
            float4 _ArenaPrints[8];

            // Contact impulses in ground coordinates. The near footprint darkens dry
            // loam, while the spreading wave disturbs the normal only in puddles.
            float3 Footfalls(float2 world, float wet)
            {
                float3 signal=0;
                [unroll] for(int j=0;j<8;++j)
                {
                    float4 stamp=_ArenaPrints[j];
                    float age=_Time.y-stamp.z;
                    float2 d=world-stamp.xy;
                    float d2=dot(d,d);
                    if (stamp.w<=0 || age<0 || age>1.3 || d2>.87) continue;
                    float r=sqrt(d2+.00001);
                    float weight=stamp.w*(1-smoothstep(.1,1.3,age));
                    float front=r-age*.74;
                    float wave=sin(front*63)*saturate(1-abs(front+.031)*7.1)*weight;
                    signal.xy+=.21*wet*d/r*wave;
                    signal.z+=weight*(.32*(1-smoothstep(.03,.19,r))+.13*wet*wave);
                }
                return signal;
            }

            struct Attributes
            {
                float3 positionOS : POSITION;
                half3 normalOS : NORMAL;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half fog : TEXCOORD2;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs w = GetVertexPositionInputs(v.positionOS);
                o.positionCS = w.positionCS;
                o.world = w.positionWS;
                o.normal = TransformObjectToWorldNormal(v.normalOS);
                o.fog = ComputeFogFactor(w.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.world.xz;
                float radius = length(p);
                float broad = WoodlandNoise(.514*p+.19);
                float patches = GroundPattern(p,broad);
                float verge = smoothstep(6.8,9.24,radius + 2.93*(patches-.44));
                float2 soilUV = p*.314 + .007*broad;
                float2 leafUV = float2(.79*p.x+.613*p.y,-.613*p.x+.79*p.y)*.326;
                half3 rough = SAMPLE_TEXTURE2D(_StoneARM,sampler_BaseMap,soilUV).rgb;
                half3 humus = SAMPLE_TEXTURE2D(_LoamARM,sampler_BaseMap,leafUV).rgb;
                half3 sand = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,soilUV).rgb;
                half3 shade = SAMPLE_TEXTURE2D(_Loam,sampler_BaseMap,leafUV).rgb;
                half3 gravel = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,soilUV),1.06);
                half3 leaves = UnpackNormalScale(SAMPLE_TEXTURE2D(_LoamNormal,sampler_BumpMap,leafUV),1.12);
                leaves.xy = half2(.79*leaves.x-.613*leaves.y,.613*leaves.x+.79*leaves.y);
                half wet = Dampness(patches,verge);
                half cover = saturate(verge+.43*smoothstep(.64,.79,patches));
                half3 relief = lerp(gravel,leaves,cover);
                half3 data = lerp(rough,humus,cover);
                half3 G = normalize(i.normal);
                float3 track = Footfalls(p,wet);
                half3 N = normalize(G*max(.44,relief.z) + half3(relief.x,0,relief.y)*(1-.69*wet)
                    + half3(track.x,0,track.y));
                // Grass clumps and moss on the bank share the polar mesh with the flat soil.
                N = normalize(lerp(G,N,saturate(1.7*G.y)));
                half3 tint = lerp(half3(.81,.92,1.04),half3(.72,.75,.67),cover);
                half3 albedo = lerp(sand,shade,cover)*tint;
                float shaft = Canopy(i.world,GetMainLight().direction);
                albedo *= (.52+.96*shaft)*(.77+.45*broad)*(1-.51*wet)*clamp(1-track.z,.57,1.1);
                albedo *= lerp(half3(.77,.91,1.04),half3(1.13,1.025,.88),shaft);

                InputData input = (InputData)0;
                input.positionWS = i.world;
                input.normalWS = N;
                input.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.world);
                input.shadowCoord = TransformWorldToShadowCoord(i.world);
                input.bakedGI = SampleSH(N);
                input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                input.shadowMask = half4(1,1,1,1);
                SurfaceData s = (SurfaceData)0;
                s.albedo = albedo;
                s.occlusion = lerp(.18,1,data.r);
                s.metallic = 0;
                s.smoothness = lerp(clamp(1-data.g,.125,.42),.702,wet);
                s.normalTS = half3(0,0,1);
                s.alpha = 1;
                half3 c = UniversalFragmentPBR(input,s).rgb;
                c += ImpactLight(i.world,N)*(albedo+.036h);
                return half4(MixFog(c,i.fog),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
