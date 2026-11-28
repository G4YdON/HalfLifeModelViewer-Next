// WP4 模型着色：纹理/平面/平滑三种着色路径共用一个像素着色器。
// 常量缓冲来自 System.Numerics，上传前已转置，因此按默认列主序使用 mul(v, M)。

cbuffer FrameConstants : register(b0)
{
    float4x4 WorldViewProjection;
    float4 LightDirection;   // xyz：由表面指向光源的单位向量
    float4 LightColor;
    float4 AmbientColor;
    float4 Options;          // x 使用纹理，y 平面着色，z 不透明度，w 遮罩阈值
    float4 CameraPosition;
};

Texture2D DiffuseTexture : register(t0);
SamplerState DiffuseSampler : register(s0);

struct VSInput
{
    float3 Position : POSITION;
    float3 Normal : NORMAL;
    float2 TexCoord : TEXCOORD0;
};

struct PSInput
{
    float4 Position : SV_POSITION;
    float3 Normal : NORMAL;
    float2 TexCoord : TEXCOORD0;
    float3 WorldPosition : TEXCOORD1;
};

PSInput VSMain(VSInput input)
{
    PSInput output;
    output.Position = mul(float4(input.Position, 1.0f), WorldViewProjection);
    output.Normal = input.Normal;
    output.TexCoord = input.TexCoord;
    output.WorldPosition = input.Position;
    return output;
}

float4 PSMain(PSInput input) : SV_TARGET
{
    float3 normal;
    if (Options.y > 0.5f)
    {
        // 平面着色：用屏幕空间导数还原面法线，并用视线方向统一朝向相机。
        normal = normalize(cross(ddx(input.WorldPosition), ddy(input.WorldPosition)));
    }
    else
    {
        normal = normalize(input.Normal);
    }

    float3 viewDirection = normalize(CameraPosition.xyz - input.WorldPosition);
    normal = faceforward(normal, -viewDirection, normal);

    float4 baseColor = Options.x > 0.5f
        ? DiffuseTexture.Sample(DiffuseSampler, input.TexCoord)
        : float4(1.0f, 1.0f, 1.0f, 1.0f);

    if (Options.w > 0.0f && baseColor.a < Options.w)
    {
        discard;
    }

    float lambert = saturate(dot(normal, normalize(-LightDirection.xyz)));
    float3 lit = baseColor.rgb * (AmbientColor.rgb + (LightColor.rgb * lambert));

    // 输出直通颜色：实心混合按 SrcAlpha 调制，加法混合同样按 SrcAlpha 累加。
    return float4(lit, baseColor.a * Options.z);
}
