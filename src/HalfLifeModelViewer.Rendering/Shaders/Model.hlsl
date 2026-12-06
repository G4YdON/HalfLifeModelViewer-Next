// WP4 模型着色：纹理/平面/平滑三种着色路径共用一个像素着色器。
// Chrome 纹理不使用三角形命令里的 UV，而按视线相关的球面映射采样
// （与参考实现的 Chrome() 一致），否则所有铬面只取到同一个纹素。
// 常量缓冲来自 System.Numerics，上传前已转置，因此按默认列主序使用 mul(v, M)。

cbuffer FrameConstants : register(b0)
{
    float4x4 WorldViewProjection;
    float4 LightDirection;   // xyz：由表面指向光源的单位向量
    float4 LightColor;
    float4 AmbientColor;
    float4 Options;          // x 使用纹理，y 平面着色，z 不透明度，w 遮罩阈值
    float4 CameraPosition;
    float4x4 WorldView;      // 模型空间 → 视图空间，用于铬面法线
    float4 ChromeOptions;    // x：铬面，y：贴图带 FLATSHADE，z：贴图带 FULLBRIGHT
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
    float2 texCoord = input.TexCoord;

    if (ChromeOptions.x > 0.5f)
    {
        // 球面映射：视图空间法线的 x/y 直接作为 s/t。v 取反以匹配纹理行序。
        float3 viewNormal = normalize(mul(float4(input.Normal, 0.0f), WorldView).xyz);
        texCoord = float2(viewNormal.x, -viewNormal.y) * 0.5f + 0.5f;
        normal = normalize(input.Normal);
    }
    else if (Options.y > 0.5f)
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
        ? DiffuseTexture.Sample(DiffuseSampler, texCoord)
        : float4(1.0f, 1.0f, 1.0f, 1.0f);

    if (Options.w > 0.0f && baseColor.a < Options.w)
    {
        discard;
    }

    float3 lighting;
    if (ChromeOptions.z > 0.5f)
    {
        // FULLBRIGHT 贴图完全不参与光照，直接使用纹理颜色（与参考查看器一致）。
        lighting = float3(1.0f, 1.0f, 1.0f);
    }
    else if (ChromeOptions.y > 0.5f)
    {
        // FLATSHADE 贴图整片使用同一亮度：环境光 + 0.8 倍平行光，不按法线产生阴影。
        // 光照总量超过 1 时按总量压缩，避免平面着色饱和成一片全白；未超过时保持原值。
        float3 flatLight = AmbientColor.rgb + (LightColor.rgb * 0.8f);
        lighting = flatLight / max(AmbientColor.rgb + LightColor.rgb, 1.0f);
    }
    else
    {
        float lambert = saturate(dot(normal, normalize(LightDirection.xyz)));
        lighting = AmbientColor.rgb + (LightColor.rgb * lambert);
    }

    float3 lit = baseColor.rgb * lighting;

    // 输出直通颜色：实心混合按 SrcAlpha 调制，加法混合同样按 SrcAlpha 累加。
    return float4(lit, baseColor.a * Options.z);
}
