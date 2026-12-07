// The same cells as Nv12Overlay.Cover, so the preview hides exactly what the export hides.
sampler2D input : register(s0);
float4 grid : register(c0); // cells across, cells down, 1 for soft or 0 for pixels
float3 cell(float2 at)
{
    at=clamp(at,0,grid.xy-1);
    float3 sum=0;
    [unroll] for(int y=0;y<4;y++) [unroll] for(int x=0;x<4;x++) sum+=tex2Dlod(input,float4((at+(float2(x,y)+.5)/4)/grid.xy,0,0)).rgb;
    return sum/16;
}
float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 hard=floor(uv*grid.xy);
    float2 soft=uv*grid.xy-.5;
    float2 from=lerp(hard,floor(soft),grid.z);
    float2 part=(soft-floor(soft))*grid.z;
    part=part*part*(3-2*part);
    return float4(lerp(lerp(cell(from),cell(from+float2(1,0)),part.x),lerp(cell(from+float2(0,1)),cell(from+float2(1,1)),part.x),part.y),1);
}
