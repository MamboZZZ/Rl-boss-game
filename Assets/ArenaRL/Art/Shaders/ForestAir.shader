Shader "Hidden/ArenaRL/ForestAir"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always
        ZWrite Off
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Clearing.hlsl"

        float _ForestSteps;
        float DepthMetres(float2 uv)
        {
            return LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
        }
        ENDHLSL

        Pass
        {
            Name "Integrate"
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Integrate
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE

            // The shadow tap is the unfiltered (hardware comparison) variant.
            // Average through depth rather than applying a PCF kernel at every step.
            half4 Integrate(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float z = SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                    z = max(z,.000001);
                #else
                    z = lerp(UNITY_NEAR_CLIP_VALUE, 1, z);
                #endif
                float3 endWS = ComputeWorldSpacePosition(uv,z,UNITY_MATRIX_I_VP);
                float3 eye = GetCameraPositionWS();
                float3 ray = endWS - eye;
                float dist = length(ray);
                ray /= max(.001,dist);
                const float nearClear = 1.4;
                if (dist <= nearClear) return half4(0,0,0,1);

                Light light = GetMainLight();
                float3 sun = light.direction;
                float forward = saturate(dot(ray,sun));
                float phase = .47 + .87 * forward * forward + 1.92 * pow(forward,12);
                float3 lit = light.color * phase * float3(1,.92,.735);
                float jitter = frac(52.982 * frac(dot(input.positionCS.xy,float2(.06711,.005837))));
                float3 sky = lerp(float3(.044,.141,.167),float3(.24,.385,.424),saturate(ray.y+.09));
                // Short portrait lens field of view. Desaturate the far sun only;
                // a clear two-metre foreground keeps face and costume ungraded.
                float closeup = smoothstep(4.10,4.67,abs(UNITY_MATRIX_P._m11));
                lit *= lerp(1, .26, closeup);
                float transmission = 1;
                float3 scatter = 0;
                int STEPS = _ForestSteps == 16 ? 16 : 36;
                float stepSize = (min(dist,46.)-nearClear)/STEPS;
                float3 worldSample = eye + ray*(nearClear+stepSize*jitter);
                [loop]
                for (int j=0; j<STEPS; ++j)
                {
                    float verge = smoothstep(5.5,14,length(worldSample.xz));
                    float mist = exp2(-.77*max(worldSample.y,0));
                    float air = (.0046 + verge*.039 + mist*(.002+.048*verge));
                    float dt = exp2(-1.4427*air*stepSize);
                    float gate = Canopy(worldSample,sun);
                    float4 coords = TransformWorldToShadowCoord(worldSample);
                    coords.w = 1.0;
                    float visibility = MainLightRealtimeShadow(coords);
                    float source = visibility*gate*gate;
                    float shafts = (2.08 - 1.96*verge) + .56*verge*(1-verge);
                    scatter += transmission*(1-dt)*(sky + lit*source*shafts);
                    transmission *= dt;
                    worldSample += ray*stepSize;
                }
                // A cool skylight background behind the close portrait. Evaluate the
                // horizon in world space so RT projection flips cannot invert it.
                float studio = .89*closeup*smoothstep(1.53,5.6,dist);
                float bounce = smoothstep(-.18,.135,-ray.y-.035);
                float3 portraitAmbient = lerp(float3(.018,.043,.054),float3(.086,.339,.38),bounce);
                return half4(lerp(scatter,portraitAmbient,studio),lerp(transmission,.102,studio));
            }
            ENDHLSL
        }
        Pass
        {
            Name "Composite"
            ColorMask RGB
            Blend One SrcAlpha
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Composite

            // Reconstruct only from matching depths so bright sky never bleeds
            // across the cheek, a blade or a dark silhouette in the foreground.
            half4 Resolve(float2 uv, float distance)
            {
                float2 size = ceil(_ScaledScreenParams.xy*.5);
                float2 pos = uv*size-.5;
                float2 corner = floor(pos+.5);
                float2 f = pos-corner;
                float4 total = 0;
                float weight = 0;
                [unroll]
                for (int i=0;i<9;++i)
                {
                    float2 offset = float2(i%3,i/3)-1;
                    float2 p = (corner + offset + .5)/size;
                    float2 w = max(0,1.6-abs(offset-f));
                    float diff = abs(distance-DepthMetres(p));
                    float b = w.x*w.y*rcp(1+diff*diff*58/max(1,distance));
                    total += b * SAMPLE_TEXTURE2D_X_LOD(_BlitTexture,sampler_PointClamp,p,0);
                    weight += b;
                }
                return lerp(half4(0,0,0,1),total/max(.0001,weight),saturate(weight*2.85));
            }

            half4 Composite(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float distance = DepthMetres(uv);
                if (distance < 1.39) return half4(0,0,0,1);
                half4 air = Resolve(uv,distance);
                // A twig or a needle thinner than one pixel owns the depth sample but only a part of the multisampled
                // colour. Most of that pixel is background, so give it the air of the background. Otherwise it stays
                // behind as a dark speck that flickers when the camera moves.
                float2 px = 1/_ScaledScreenParams.xy;
                float open = max(min(DepthMetres(uv+float2(px.x,0)),DepthMetres(uv-float2(px.x,0))),
                                 min(DepthMetres(uv+float2(0,px.y)),DepthMetres(uv-float2(0,px.y))));
                [branch] if (open > distance*1.1+.3) air = lerp(air,Resolve(uv,open),.76h);
                return air;
            }
            ENDHLSL
        }
        Pass
        {
            Name "WetReflections"
            ColorMask RGB
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment WetSoil

            // Reflection rays are restricted to shallow puddles on the flat
            // part of the arena. URP's ordinary specular remains at misses.
            half4 WetSoil(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float z = SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                    z = lerp(UNITY_NEAR_CLIP_VALUE,1,z);
                #endif
                float3 surface = ComputeWorldSpacePosition(uv,z,UNITY_MATRIX_I_VP);
                float radius = length(surface.xz);
                if (abs(surface.y) > .018 || radius > 9.32) return 0;
                float pattern = GroundPattern(surface.xz,WoodlandNoise(.514*surface.xz+.19));
                float wet = Dampness(pattern,smoothstep(6.8,9.24,radius+2.93*(pattern-.44)));
                if (wet < .043) return 0;
                float3 ray = normalize(surface-GetCameraPositionWS());
                float facing = saturate(-ray.y);
                if (facing > .85) return 0;
                float2 ripples = float2(WoodlandNoise(23*surface.xz),WoodlandNoise(21*surface.zx))-.5;
                float3 dir = reflect(ray,normalize(float3(ripples.x*.031,1,ripples.y*.028)));
                float3 last = surface+float3(0,.025,0);
                [loop]
                for (int k=1;k<=22;k++)
                {
                    float depth = .048*k+.035*k*k;
                    float3 sampleWS = surface + depth*dir;
                    float2 coord = ComputeNormalizedDeviceCoordinatesWithZ(sampleWS,UNITY_MATRIX_VP).xy;
                    float border = max(abs(coord.x-.5),abs(coord.y-.5));
                    if (border >= .499) break;
                    float error = -TransformWorldToView(sampleWS).z-DepthMetres(coord);
                    if (error>=0)
                    {
                        if (error > .36+.081*k) break;
                        float3 lo = last, hi = sampleWS;
                        [unroll]
                        for (int j=0;j<3;j++)
                        {
                            float3 mid = (lo+hi)*.5;
                            float2 m = ComputeNormalizedDeviceCoordinatesWithZ(mid,UNITY_MATRIX_VP).xy;
                            if (-TransformWorldToView(mid).z >= DepthMetres(m)) hi = mid;
                            else lo = mid;
                        }
                        float2 hit = ComputeNormalizedDeviceCoordinatesWithZ(hi,UNITY_MATRIX_VP).xy;
                        float mismatch = abs(-TransformWorldToView(hi).z-DepthMetres(hit));
                        float confidence = (1-smoothstep(.36,.5,border))*(1-smoothstep(.12,.64,mismatch));
                        float strength = wet*confidence*(.04+.49*pow(1-facing,2));
                        half3 color = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture,sampler_LinearClamp,hit,0).rgb;
                        return half4(min(color,2.6),strength);
                    }
                    last = sampleWS;
                }
                return 0;
            }
            ENDHLSL
        }
        Pass
        {
            Name "SkinDiffusion"
            ColorMask RGB
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment DiffuseSkin
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            // Diffuse more red light than green and blue. The radius is in metres
            // at the visible surface, so a distant face never gets a wide filter.
            half4 DiffuseSkin(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv=input.texcoord;
                half profile=SAMPLE_TEXTURE2D_X_LOD(_BlitTexture,sampler_PointClamp,uv,0).r;
                if (profile<.025h) return 0;
                float d=DepthMetres(uv);
                float radius=min(16.,.00455*abs(UNITY_MATRIX_P._m11)*_ScaledScreenParams.y*.5/max(.45,d));
                if (radius<.84) return 0;
                half3 center=SampleSceneColor(uv);
                float3 color=center;
                float3 weight=1;
                float2 direction=float2(1,0);
                // A centre sample and a pair of adjoining spirals give a symmetric
                // radial profile. Mask and depth reject the silhouette and the iris.
                [unroll]
                for (int j=0;j<9;j++)
                {
                    float q=(j+1.)/9.;
                    float2 delta=direction*radius*q/_ScaledScreenParams.xy;
                    float3 kernel=exp2(-float3(1.73,4.83,9.51)*q*q);
                    [unroll]
                    for (int side=-1;side<=1;side+=2)
                    {
                        float2 p=uv+side*delta;
                        half mask=SAMPLE_TEXTURE2D_X_LOD(_BlitTexture,sampler_PointClamp,p,0).r;
                        float depth=DepthMetres(p);
                        float w=smoothstep(.04,.5,mask)*(1-smoothstep(.0019,.0062,abs(d-depth)));
                        color+=SampleSceneColor(p)*w*kernel;
                        weight+=w*kernel;
                    }
                    direction=float2(-.737369*direction.x-.67549*direction.y,
                                      .67549*direction.x-.737369*direction.y);
                }
                half3 diffused=color/weight;
                half shine=saturate((center.r-diffused.r)*4);
                return half4(diffused,profile*(.54-.37*shine)*smoothstep(.84,2.65,radius));
            }
            ENDHLSL
        }
        Pass
        {
            Name "SunContact"
            ColorMask RGB
            Blend DstColor Zero
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Contact
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            float _ForestContact;
            // Close the gap lost to shadow-map bias. A short depth ray only
            // contributes on light-facing, sunlit surfaces inside the arena.
            half4 Contact(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv=input.texcoord;
                float z=SampleSceneDepth(uv);
                float d=LinearEyeDepth(z,_ZBufferParams);
                #if !UNITY_REVERSED_Z
                    z=lerp(UNITY_NEAR_CLIP_VALUE,1,z);
                #endif
                float3 world=ComputeWorldSpacePosition(uv,z,UNITY_MATRIX_I_VP);
                float3 N=normalize(cross(ddy(world),ddx(world)));
                float3 V=GetWorldSpaceNormalizeViewDir(world);
                if (dot(N,V)<0) N=-N;
                if (d>17 || d<1.1 || length(world.xz)>11) return 1;
                float4 coords=TransformWorldToShadowCoord(world);
                coords.w=1.0;
                Light sun=GetMainLight(coords);
                float k=saturate(dot(N,sun.direction)*4)*sun.shadowAttenuation;
                if (k<.12) return 1;
                float bias=.0018+.0005*d;
                float3 origin=world+N*bias;
                float blocked=0;
                int steps=_ForestContact>1.5 ? 13 : 6;
                float span=steps>6 ? .203 : .098;
                float jitter=frac(52.982*frac(dot(input.positionCS.xy,float2(.06711,.005837))));
                [loop]
                for (int j=0;j<steps;j++)
                {
                    float t=(j+.82+.41*jitter)/steps;
                    float3 q=origin+sun.direction*(span*t);
                    float2 screen=ComputeNormalizedDeviceCoordinatesWithZ(q,UNITY_MATRIX_VP).xy;
                    if (any(abs(screen-.5)>.499)) break;
                    float delta=-TransformWorldToView(q).z-DepthMetres(screen);
                    float range=.026+.004*d+.041*t;
                    float occlusion=smoothstep(bias,bias*2.45,delta)*(1-smoothstep(range*.61,range,delta));
                    blocked=max(blocked,occlusion*(1-.85*t*t));
                }
                float strength=blocked*k*.46*smoothstep(1.1,2.4,d)*(1-smoothstep(10,17,d));
                return half4(1-strength*half3(1,.94,.84),1);
            }
            ENDHLSL
        }
    }
}
