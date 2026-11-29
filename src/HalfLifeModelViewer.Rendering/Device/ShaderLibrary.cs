using System.Reflection;
using System.Text;
using SharpGen.Runtime;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;

namespace HalfLifeModelViewer.Rendering;

/// <summary>
/// 从嵌入资源编译 HLSL，并按“文件 + 入口 + 目标配置”缓存字节码。
/// 编译失败的诊断以异常形式抛出，便于在开发期定位。
/// </summary>
internal static unsafe class ShaderLibrary
{
    private static readonly Dictionary<string, byte[]> Cache = new(StringComparer.Ordinal);

    private static readonly Assembly ShaderAssembly = typeof(ShaderLibrary).Assembly;

    public static (ID3D11VertexShader Shader, ID3D11InputLayout Layout) CreateVertexShader(
        ID3D11Device device,
        string fileName,
        string entryPoint,
        string profile,
        InputElementDescription[] inputElements)
    {
        var bytecode = Compile(fileName, entryPoint, profile);
        fixed (byte* p = bytecode)
        {
            var shader = device.CreateVertexShader(p, (nuint)bytecode.Length, null);
            var layout = device.CreateInputLayout(inputElements, bytecode);
            return (shader, layout);
        }
    }

    public static ID3D11PixelShader CreatePixelShader(
        ID3D11Device device,
        string fileName,
        string entryPoint,
        string profile)
    {
        var bytecode = Compile(fileName, entryPoint, profile);
        fixed (byte* p = bytecode)
        {
            return device.CreatePixelShader(p, (nuint)bytecode.Length, null);
        }
    }

    private static byte[] Compile(string fileName, string entryPoint, string profile)
    {
        var key = $"{fileName}:{entryPoint}:{profile}";
        if (Cache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var source = ReadEmbeddedSource(fileName);
        byte[] bytecode;
        fixed (byte* p = source)
        {
            var result = Compiler.Compile(
                p,
                new PointerUSize((nuint)source.Length),
                fileName,
                null,
                null,
                entryPoint,
                profile,
                ShaderFlags.OptimizationLevel3,
                EffectFlags.None,
                out var code,
                out var errors);

            if (result.Failure)
            {
                var message = errors is null
                    ? $"Shader {fileName} compilation failed (HRESULT 0x{result.Code:X8})."
                    : $"Shader {fileName} compilation failed: {ReadBlobText(errors)}";
                errors?.Dispose();
                code?.Dispose();
                throw new InvalidOperationException(message);
            }

            errors?.Dispose();
            bytecode = ReadBlob(code);
            code.Dispose();
        }

        Cache[key] = bytecode;
        return bytecode;
    }

    private static byte[] ReadEmbeddedSource(string fileName)
    {
        var resourceName = $"HalfLifeModelViewer.Rendering.Shaders.{fileName}";
        using var stream = ShaderAssembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Cannot find embedded shader resource {resourceName}.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static byte[] ReadBlob(Blob blob)
        => new ReadOnlySpan<byte>((void*)blob.BufferPointer, (int)blob.BufferSize.Value).ToArray();

    private static string ReadBlobText(Blob blob)
        => Encoding.UTF8.GetString(new ReadOnlySpan<byte>((void*)blob.BufferPointer, (int)blob.BufferSize.Value));
}
