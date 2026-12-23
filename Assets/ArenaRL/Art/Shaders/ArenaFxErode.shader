// Sword smear (human play only): air drawn along by the edge. The ribbon supplies its age, the place across the blade and
// the metres the tip has swept, so the streaks stay where the blade left them instead of sliding along with it.
// Vertex colour rgb tints the stroke; vertex colour alpha is the life left (1 = just made, 0 = gone). The stroke dissolves
// from the hilt side and from its tail first instead of fading evenly ("erosion", as in the slash breakdowns cited in
// decisions.md).
// Air that crosses in front of a fighter thins out, so a face or a guard is never lost behind a stroke.
// _SrcBlend/_DstBlend: alpha blend (5, 10) for the body of the stroke, additive (1, 1) for the bright edge.
// Unlit, no depth write, both faces. Values are (proposed), picked by eye.
Shader "ArenaRL/FxErode"
{
    Properties
    {
        _MainTex ("Older painted stroke (not sampled)", 2D) = "white" {}
        [HDR] _Color ("Tint", Color) = (1, 1, 1, 1)
        _Soft ("Erosion edge softness", Range(0.01, 0.5)) = 0.12
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst blend", Float) = 10
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "FxErode"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off Cull Off
            ColorMask RGB

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Clearing.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST; half4 _Color; half _Soft; half _SrcBlend; half _DstBlend;
            CBUFFER_END

            // Head and hips of each fighter with a radius in w, set by ArenaEffects after the poses are final.
            float4 _ArenaFigures[4];

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float2 path : TEXCOORD1; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 uv : TEXCOORD0; half4 color : COLOR; float4 world : TEXCOORD1; };

            // How much of the stroke to keep: the distance between the view ray and the spine of the fighter behind it.
            half Clear(float3 p)
            {
                float3 eye = GetCameraPositionWS();
                float3 ray = p-eye;
                float reach = length(ray);
                ray /= max(.001,reach);
                half keep = 1;
                [unroll]
                for (int k=0;k<4;k+=2)
                {
                    float4 top = _ArenaFigures[k], low = _ArenaFigures[k+1];
                    float3 spine = low.xyz-top.xyz, w = eye-top.xyz;
                    float lean = dot(spine,ray);
                    float s = saturate((dot(spine,w)-lean*dot(ray,w))/max(.0001,dot(spine,spine)-lean*lean));
                    float3 near = top.xyz+s*spine-eye;
                    float depth = dot(near,ray);
                    float radius = max(.001,lerp(top.w,low.w,s));
                    float beside = smoothstep(radius*.72,radius*1.34,length(near-depth*ray));
                    keep = min(keep,lerp(.13h,1,max(beside,1-smoothstep(-.12,.1,depth-reach))));
                }
                return keep;
            }

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.world.xyz = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.world.xyz);
                o.uv = float4(i.uv, i.path);
                o.color = i.color;
                o.world.w = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float v = i.uv.y, metres = i.uv.z, seed = i.uv.w*37;
                half life = saturate(i.color.a);
                // Long streaks parallel to the path: a broad fold, the lanes inside it and single hairs.
                float w = fwidth(v);
                float broad = WoodlandNoise(float2(metres*.83+seed, v*6.3+seed*3.1));
                float lane = WoodlandNoise(float2(metres*1.7-seed, v*27+1.9*broad));
                float hair = WoodlandNoise(float2(metres*2.9+seed*1.3, v*88));
                hair = lerp(hair,.5,smoothstep(.004,.012,w));
                half streak = .43*broad+.36*lane+.21*hair;
                half outer = smoothstep(.02,.94,v);
                half rim = 1-smoothstep(.972-w,1,v);
                half3 c = i.color.rgb*_Color.rgb;
                half keep = Clear(i.world.xyz);
                if (_DstBlend < 2)
                {
                    // The bright line of the edge itself and the light it throws on the air behind it.
                    half thin = max(.013,1.15*w);
                    half d = (v-.952)/thin;
                    half halo = (v-.93)/.088;
                    half glow = exp2(-d*d)+.24h*exp2(-halo*halo)*(.45h+streak);
                    half hold = smoothstep(0,.62h+_Soft,life*1.55h-.71h*(1-streak));
                    half a = _Color.a*glow*hold*life*rim*(.35h+.65h*keep);
                    return half4(MixFogColor(c*a,0,i.world.w),a);
                }
                half left = life*lerp(.61h,1.29h,outer);
                half mask = smoothstep(1-left,1.27h-left+_Soft,streak+.10h*outer);
                // Thin enough to see a face through it. The lanes carry the shape, not a filled sheet.
                half body = _Color.a*mask*rim*(.035h+.41h*outer*outer)*(.22h+1.31h*streak*streak*1.7h);
                body = keep*body/(1+.48h*body);
                c *= .77h+.52h*lane*outer;
                return half4(MixFog(c,i.world.w),saturate(body));
            }
            ENDHLSL
        }
    }
}
