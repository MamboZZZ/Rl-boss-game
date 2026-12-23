#ifndef ARENA_CLEARING_INCLUDED
#define ARENA_CLEARING_INCLUDED
float4 _ArenaFlash;
half4 _ArenaFlashTint;
float _ForestWind;

half3 ImpactLight(float3 p, half3 n)
{
    float3 toLight = _ArenaFlash.xyz-p;
    float d2 = dot(toLight,toLight);
    half wrap = saturate(.25+.75*dot(n,toLight*rsqrt(.001+d2)));
    // Bright beside the wound and quickly gone, so a hit lights the armour around it instead of tinting the whole body.
    return _ArenaFlashTint.rgb * (_ArenaFlash.w*wrap*saturate(1-.57*d2)/(.27+6.3*d2));
}
float WoodlandHash(float2 p)
{
    float3 v = frac(p.xyx * float3(.1031,.1030,.0973));
    v += dot(v, v.yzx + 33.33);
    return frac((v.x+v.y)*v.z);
}

float WoodlandNoise(float2 p)
{
    float2 a = floor(p);
    float2 u = frac(p);
    u = u*u*(3-2*u);
    return lerp(lerp(WoodlandHash(a),WoodlandHash(a+float2(1,0)),u.x),
                lerp(WoodlandHash(a+float2(0,1)),WoodlandHash(a+1),u.x),u.y);
}

// A projected, world-locked canopy filter shared by the shafts and sunlit soil.
float Canopy(float3 p, float3 toSun)
{
    float2 q = p.xz - toSun.xz*(p.y/max(.22,toSun.y));
    float2 f = float2(dot(q,float2(.87,.49)),dot(q,float2(-.49,.87)));
    float wide = WoodlandNoise(f*float2(.34,.25)+3.4);
    float2 drift = _ForestWind*float2(.13*sin(_Time.y*.63+wide*6),.09*cos(_Time.y*.94+wide*3));
    float fine = WoodlandNoise(q*1.94+wide*.51+drift);
    return smoothstep(.373,.647,wide*.66+fine*.34);
}

float GroundPattern(float2 p, float broad)
{
    return .60*broad+.29*WoodlandNoise(2.1*p+.39)+.11*WoodlandNoise(p*9.1);
}
float Dampness(float patches,float verge)
{
    return smoothstep(.586,.80,patches)*(1-.74*verge);
}
#endif
