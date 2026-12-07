sampler2D input : register(s0);
float4 tone : register(c0); // contrast, brightness, saturation, U offset
float4 tint : register(c1); // V offset
float4 wipe : register(c2); // x: the picture left of this stays original
float4 main(float2 uv : TEXCOORD) : COLOR
{
    float4 pixel=tex2D(input,uv);
    float3 rgb=pixel.rgb/max(pixel.a,.0001);
    float y=dot(rgb,float3(.2126,.7152,.0722));
    float u=(rgb.b-y)/1.8556*tone.z+tone.w;
    float v=(rgb.r-y)/1.5748*tone.z+tint.x;
    y=(y-.5)*tone.x+.5+tone.y;
    float4 look=float4(saturate(float3(y+1.5748*v,y-.1873*u-.4681*v,y+1.8556*u))*pixel.a,pixel.a);
    return lerp(look,pixel,step(uv.x,wipe.x-.00001));
}
