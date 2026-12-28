sampler2D video : register(s0);
float4 accent : register(c0);

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float4 sample = tex2D(video, uv);
    float luminance = dot(sample.rgb, float3(0.2126, 0.7152, 0.0722));
    float3 colorized = saturate(luminance * 1.6) * accent.rgb;
    return float4(lerp(sample.rgb, colorized, accent.a), sample.a);
}
