// Light thrown off by steel. One additive shader draws every bright part of a hit, chosen by _Shape:
// 0 spark or ember, 1 the slash of light along the cut, 2 the ring of a broken guard, 3 the burst at the point of contact.
// Shapes 1 to 3 read the particle's own age and random number from TEXCOORD0.zw (vertex streams set in ArenaEffects.Field).
Shader "ArenaRL/ForgeSpark"
{
    Properties
    {
        _MainTex("Fallback spark", 2D) = "white" {}
        [HDR] _Color("Heat", Color) = (3.2,3.2,3.2,1)
        [HideInInspector] _Shape("Shape", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+3" "RenderType"="Transparent" }
        Pass
        {
            Name "Incandescent iron"
            ZWrite Off Cull Off
            Blend One One
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Streak
            #pragma fragment Glow
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Clearing.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Shape;
            CBUFFER_END
            struct Vertex { float3 p:POSITION; half4 color:COLOR; float4 uv:TEXCOORD0; };
            struct Interp { float4 pos:SV_POSITION; half4 color:COLOR; float4 uv:TEXCOORD0; half fog:TEXCOORD1; };
            Interp Streak(Vertex v)
            {
                Interp o;
                o.pos=TransformObjectToHClip(v.p);
                o.fog=ComputeFogFactor(o.pos.z);
                o.color=v.color;
                o.uv=float4(v.uv.xy*2-1,v.uv.zw);
                return o;
            }

            // A crescent. x runs along the cut: the head shoots ahead, then the tail catches up with it.
            // The outside of the bow is sharp and the light trails off towards the hands. side = +1 or -1.
            half2 Slash(float2 p, float age, float dice, float side)
            {
                float open=1-pow(1-saturate(age*4.1),3);
                float head=lerp(.55,1,open), tail=lerp(-1,.79,smoothstep(.24,1,age));
                float s=saturate((p.x-tail)/max(.02,head-tail));
                float lens=saturate(pow(s,.78)*pow(1-s,.52)*1.83);
                float d=p.y*side+.88*p.x*p.x;          // the middle of the bow lies on the wound
                float thin=lens*lerp(.128,.017,sqrt(age))+.0008;
                float fray=WoodlandNoise(float2(p.x*1.9+dice*53,d*19));
                fray=.55*fray+.45*WoodlandNoise(float2(p.x*3.7-dice*17,d*47));
                half core=exp2(-1.7*d*d/(thin*thin))*step(.001,lens);
                half inner=d<0 ? exp2(d*lerp(4.6,9,age)/max(.05,lens)) : exp2(-d*61);
                half skirt=inner*lens*lens*smoothstep(age*.72,age*.72+.46,fray+.16);
                return half2(core,skirt*.29h)*(1-age*age);
            }
            half2 Ring(float2 p, float age, float dice)
            {
                float r=length(p);
                float open=1-pow(1-age,3.2);
                float gap=(r-.93*open)/lerp(.15,.021,open);
                float torn=WoodlandNoise(p/max(r,.001)*3.7+dice*31);
                half band=exp2(-2.4*gap*gap)*smoothstep(.31,.83,torn);
                return half2(band*.09h,band*.25h)*(1-age)*(1-age);
            }
            half2 Burst(float2 p, float age, float dice)
            {
                float r=length(p);
                float2 way=p/max(r,.0001);
                // Splinters of light: each one narrows to a point and lets go of the centre as it dies.
                float spoke=WoodlandNoise(way*9.7+dice*41);
                float grown=1-pow(1-saturate(age*3.4),2);
                float reach=lerp(.36,.98,grown)*(.31+.69*WoodlandNoise(way*4.3+dice*23));
                float along=saturate(r/reach);
                float shaft=smoothstep(.55+.38*along,.76+.24*along,spoke)*(1-along*along);
                shaft*=smoothstep(age*age-.09,age*age+.04,along);
                float hub=exp2(-r*r*lerp(61,230,age));
                return half2(hub+shaft*.7,.33*hub+.21*shaft)*(1-age)*(1-.4*age);
            }

            half4 Glow(Interp i):SV_Target
            {
                half2 light;
                half power=i.color.a;
                if (_Shape<.5)
                {
                    // Let the central filament span a pixel in wide views. Depth still hides sparks behind a guard.
                    half2 p=abs(i.uv.xy);
                    half spot=saturate(1-dot(p,p));
                    light=half2(.84h*pow(spot,3.1h),.19h*spot);
                }
                else if (_Shape<1.5)
                {
                    // The vertex alpha only says which way the bow opens.
                    light=Slash(i.uv.xy,i.uv.z,i.uv.w,i.color.a>.9h ? 1 : -1);
                    power=1;
                }
                else if (_Shape<2.5) light=Ring(i.uv.xy,i.uv.z,i.uv.w);
                else light=Burst(i.uv.xy,i.uv.z,i.uv.w);
                half3 c=lerp(i.color.rgb,1,(_Shape<.5 ? .29h : .74h)*saturate(light.x)*power);
                c*=min(_Color.rgb,4.6h)*(light.x+light.y)*power;
                return half4(MixFogColor(c,0,i.fog),0);
            }
            ENDHLSL
        }
    }
}
