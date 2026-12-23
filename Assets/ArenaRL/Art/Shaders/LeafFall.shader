// A leaf drifting down over the clearing. The older sheet was a small unlit picture, so a leaf glowed bright green in the
// shade and turned into a blurred blob near the lens. The outline and the veins are drawn here, the light is the light of
// the clearing (sun through the canopy, sky, and sun shining through the blade from behind), and a leaf fades out before
// it reaches the lens. Values are (proposed), picked by eye.
Shader "ArenaRL/LeafFall"
{
    Properties
    {
        _MainTex("Older sheet (not sampled)",2D)="white" {}
        _Color("Tint",Color)=(1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Name "Leaf"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off Cull Off
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex LeafVert
            #pragma fragment LeafFrag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Clearing.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
            CBUFFER_END
            struct Input { float4 position:POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            struct Varying { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; float4 world:TEXCOORD1; };

            Varying LeafVert(Input v)
            {
                Varying o;
                o.world.xyz=TransformObjectToWorld(v.position.xyz);
                o.pos=TransformWorldToHClip(o.world.xyz);
                o.world.w=ComputeFogFactor(o.pos.z);
                o.uv=v.uv*2-1;
                o.color=v.color*_Color;
                return o;
            }
            half4 LeafFrag(Varying i):SV_Target
            {
                float3 p=i.world.xyz;
                float2 q=i.uv;
                q.x+=.17*(q.y*q.y-.31);                                   // the midrib bends a little
                float across=abs(q.x);
                float width=.43*pow(saturate((1-q.y)*(q.y+.83)*1.19),.74)*(1.05-.24*q.y);
                float saw=.018*(1-2*abs(frac(q.y*8.3)-.5));
                float edge=max(width-saw-across,min(.021-across,-.68-q.y));  // blade, and the stalk below it
                float soft=fwidth(edge)+.0001;
                half cover=saturate(edge/soft+.5);
                clip(cover-.01h);

                half rib=1-smoothstep(.006,.034+soft,across);
                float side=abs(frac((q.y-across*.86)*4.6)-.5);
                half vein=(1-smoothstep(.02,.10+4*soft,side))*smoothstep(0,.05,width-across)*.45h;
                half3 leaf=i.color.rgb*lerp(i.color.rgb,.6h,.42h)*(.81h+.33h*WoodlandNoise(q*5+i.color.r*41));
                leaf*=1+.36h*max(rib,vein);

                half3 N=normalize(cross(ddy(p),ddx(p)));
                if (dot(N,GetWorldSpaceNormalizeViewDir(p))<0) N=-N;
                Light sun=GetMainLight(TransformWorldToShadowCoord(p));
                half gate=sun.shadowAttenuation*Canopy(p,sun.direction);
                half facing=dot(N,sun.direction);
                half3 light=SampleSH(N)+half3(.05h,.07h,.08h)
                    +sun.color*gate*(.82h*saturate(facing)+.61h*saturate(-facing)*half3(1.2h,1.08h,.52h)*(1-.5h*rib));
                // The haze of the clearing is added before the transparent queue, so a leaf far away needs its own share.
                float away=distance(p,GetCameraPositionWS());
                half3 c=lerp(leaf*light,half3(.17h,.215h,.19h),1-exp2(-.052*away));
                return half4(MixFog(c,i.world.w),cover*smoothstep(.8,2.2,away)*i.color.a);
            }
            ENDHLSL
        }
    }
}
