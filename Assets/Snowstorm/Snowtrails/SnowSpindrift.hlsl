#ifndef SNOWSTORM_SPINDRIFT_INCLUDED
#define SNOWSTORM_SPINDRIFT_INCLUDED
float4 _SnowstormWind;
float DriftHash(float2 p) { return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453); }
float DriftNoise(float2 p)
{
    float2 i=floor(p), f=frac(p); f=f*f*(3-2*f);
    return lerp(lerp(DriftHash(i),DriftHash(i+float2(1,0)),f.x),
                lerp(DriftHash(i+float2(0,1)),DriftHash(i+1),f.x),f.y);
}
float3 ApplySnowSpindrift(float3 color,float3 worldPos)
{
    float2 wind=_SnowstormWind.xy;
    float speed=length(wind);
    float2 axis=speed>0.001?wind/max(speed,0.001):float2(1,0);
    float2 p=worldPos.xz-wind*_Time.y;
    float2 q=float2(dot(p,axis),dot(p,float2(-axis.y,axis.x)));
    float2 warp=float2(DriftNoise(q*.19+_Time.y*.12),DriftNoise(q*.23+17-_Time.y*.16))-.5;
    q += warp * 1.2;
    float density=DriftNoise(q*float2(.24,.65))*.7+DriftNoise(q*float2(.7,1.4))*.3;
    density=smoothstep(.25,.8,density);
    return lerp(color,float3(.65,.76,.89),saturate(density*_SnowstormWind.z));
}
#endif
