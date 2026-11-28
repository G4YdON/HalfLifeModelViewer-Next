// WP5 辅助对象着色：3D 线与 2D 覆盖共用同一套顶点色着色器；
// 地面与背景使用纹理着色器。2D 覆盖把裁剪空间坐标直接当作位置，变换矩阵传单位矩阵。

cbuffer HelperConstants : register(b0)
{
    float4x4 ViewProjection;
    float4 Color;
    float4 Options;          // x：纹理平铺次数
};

struct LineInput
{
    float3 Position : POSITION;
    float4 Color : COLOR0;
};

struct LineOutput
{
    float4 Position : SV_POSITION;
    float4 Color : COLOR0;
};

LineOutput VSLine(LineInput input)
{
    LineOutput output;
    output.Position = mul(float4(input.Position, 1.0f), ViewProjection);
    output.Color = input.Color;
    return output;
}

float4 PSLine(LineOutput input) : SV_TARGET
{
    return input.Color;
}

Texture2D DiffuseTexture : register(t0);
SamplerState DiffuseSampler : register(s0);

struct TexturedInput
{
    float3 Position : POSITION;
    float2 TexCoord : TEXCOORD0;
};

struct TexturedOutput
{
    float4 Position : SV_POSITION;
    float2 TexCoord : TEXCOORD0;
};

TexturedOutput VSTextured(TexturedInput input)
{
    TexturedOutput output;
    output.Position = mul(float4(input.Position, 1.0f), ViewProjection);
    output.TexCoord = input.TexCoord * Options.x;
    return output;
}

float4 PSTextured(TexturedOutput input) : SV_TARGET
{
    return DiffuseTexture.Sample(DiffuseSampler, input.TexCoord) * Color;
}
