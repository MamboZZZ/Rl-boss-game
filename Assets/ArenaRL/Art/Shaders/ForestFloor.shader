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
                half3 N = normalize(G*max(.44,relief.z) + half3(relief.x,0,relief.y)*(1-.69*wet));
                // Grass clumps and moss on the bank share the polar mesh with the flat soil.
                N = normalize(lerp(G,N,saturate(1.7*G.y)));
                half3 tint = lerp(half3(.81,.92,1.04),half3(.72,.75,.67),cover);
                half3 albedo = lerp(sand,shade,cover)*tint;
                float shaft = Canopy(i.world,GetMainLight().direction);
                albedo *= (.63+.71*shaft)*(.80+.37*broad)*(1-.48*wet);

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
                return half4(MixFog(c,i.fog),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
