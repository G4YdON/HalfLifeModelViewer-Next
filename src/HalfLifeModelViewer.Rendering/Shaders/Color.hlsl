// WP3 冒烟场景与 WP5 辅助对象共用的顶点色着色器。
// 常量缓冲来自 System.Numerics.Matrix4x4，上传前已转置，因此按默认列主序使用 mul(v, M)。

cbuffer FrameConstants : register(b0)
{
    float4x4 WorldViewProjection;
};

struct VSInput
{
    float3 Position : POSITION;
    float4 Color : COLOR;
};

struct PSInput
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR;
};

PSInput VSMain(VSInput input)
{
    PSInput output;
    output.Position = mul(float4(input.Position, 1.0f), WorldViewProjection);
    output.Color = input.Color;
    return output;
}

float4 PSMain(PSInput input) : SV_TARGET
{
    return input.Color;
}
