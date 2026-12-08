using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using HalfLifeModelViewer.Core.Animation;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.Core.Textures;
using HalfLifeModelViewer.Rendering;

namespace HalfLifeModelViewer.Benchmarks;

/// <summary>
/// 可复现的微基准：直接调用产品代码中的热路径，不经过 GPU 与 UI。
/// 输出为 JSON，供 before/after 对比脚本消费。
/// </summary>
public static class Program
{
    private sealed record Workload(
        string Name,
        Action Action,
        int Iterations);

    public static int Main(string[] args)
    {
        string? modelPath = args.Length > 0 ? args[0] : null;
        int rounds = args.Length > 1 && int.TryParse(args[1], out int r) ? r : 5;

        modelPath ??= FindDefaultModel();
        if (modelPath is null)
        {
            Console.Error.WriteLine("No .mdl model found. Pass a path: bench <model.mdl>");
            return 1;
        }

        LoadResult loaded = StudioModelLoader.Load(modelPath);
        StudioModelDocument document = loaded.Document;
        Console.Error.WriteLine(
            $"Model: {Path.GetFileName(modelPath)}  bones={document.Bones.Count} " +
            $"sequences={document.Sequences.Count} textures={document.Textures.Count}");

        var boneMatrices = new Matrix4x4[Math.Max(1, document.Bones.Count)];
        var workloads = BuildWorkloads(document, boneMatrices);

        var results = new List<(string Name, double NsPerOp, double OpsPerSec)>();

        // 预热：JIT 与静态初始化不计入测量。
        foreach (var w in workloads)
        {
            Warmup(w, TimeSpan.FromMilliseconds(200));
        }

        foreach (var w in workloads)
        {
            var samples = new List<double>(rounds);
            for (int i = 0; i < rounds; i++)
            {
                samples.Add(Measure(w, TimeSpan.FromMilliseconds(400)));
            }

            samples.Sort();
            double median = samples[samples.Count / 2];
            results.Add((w.Name, median, 1e9 / median));
        }

        Console.WriteLine("{");
        Console.WriteLine($"  \"model\": \"{Path.GetFileName(modelPath)}\",");
        Console.WriteLine($"  \"bones\": {document.Bones.Count},");
        Console.WriteLine($"  \"sequences\": {document.Sequences.Count},");
        Console.WriteLine($"  \"textures\": {document.Textures.Count},");
        Console.WriteLine("  \"workloads\": {");
        for (int i = 0; i < results.Count; i++)
        {
            var (name, ns, ops) = results[i];
            string comma = i == results.Count - 1 ? string.Empty : ",";
            Console.WriteLine(
                $"    \"{name}\": {{ \"nsPerOp\": {ns:F1}, \"opsPerSec\": {ops:F0} }}{comma}");
        }

        Console.WriteLine("  }");
        Console.WriteLine("}");
        return 0;
    }

    private static List<Workload> BuildWorkloads(
        StudioModelDocument document,
        Matrix4x4[] boneMatrices)
    {
        var list = new List<Workload>();

        // 1) 单帧骨骼求值（动画播放的每帧成本）。
        int sequenceIndex = PickAnimatedSequence(document);
        list.Add(new Workload(
            "boneEvaluate",
            () => BoneAnimator.Evaluate(
                document,
                new PoseInputs { SequenceIndex = sequenceIndex, Frame = 12.5f },
                boneMatrices),
            1));

        // 2) CPU 蒙皮：每帧把整模型顶点变换到模型空间（Renderer 的实际热路径）。
        var skin = BuildSkinWorkload(document);
        list.Add(new Workload(
            "skinAllVertices",
            () => Skinner.Skin(skin.Source, skin.Target, boneMatrices, skin.UvScale),
            1));

        // 2b) 一帧内的蒙皮总量。改动前主绘制 / 线框叠加 / 阴影各蒙皮一次（3 次），
        // 改动后按姿态版本去重，每帧只蒙皮一次。这里同时给出两种口径。
        list.Add(new Workload(
            "frameSkinUncached",
            () =>
            {
                for (int pass = 0; pass < 3; pass++)
                {
                    Skinner.Skin(skin.Source, skin.Target, boneMatrices, skin.UvScale);
                }
            },
            1));

        // 2c) 纹理重载成本：编辑一张纹理时，旧实现重转全部纹理，新实现只转这一张。
        if (document.Textures.Count > 0)
        {
            StudioTexture first = document.Textures[0];
            long totalBytes = 0;
            foreach (StudioTexture texture in document.Textures)
            {
                totalBytes += texture.Width * texture.Height;
            }

            Console.Error.WriteLine(
                $"Textures: {document.Textures.Count}, total texels {totalBytes}");

            list.Add(new Workload(
                "textureReloadAll",
                () =>
                {
                    int sum = 0;
                    foreach (StudioTexture texture in document.Textures)
                    {
                        TextureImage image = TextureConverter.Convert(texture);
                        sum += image.Bgra32.Length;
                    }

                    GC.KeepAlive(sum);
                },
                1));

            list.Add(new Workload(
                "textureReloadOne",
                () => GC.KeepAlive(TextureConverter.Convert(first)),
                1));
        }

        // 3) 纹理转换（打开模型/切皮肤时的一次性成本）。
        if (document.Textures.Count > 0)
        {
            StudioTexture texture = document.Textures[0];
            list.Add(new Workload(
                "textureConvert",
                () => TextureConverter.Convert(texture),
                1));
        }

        // 4) 三角形解码（打开模型/重建几何时的成本）。
        var meshes = new List<(StudioSubModel SubModel, StudioMesh Mesh)>();
        foreach (StudioBodyPart part in document.BodyParts)
        {
            foreach (StudioSubModel subModel in part.SubModels)
            {
                foreach (StudioMesh mesh in subModel.Meshes)
                {
                    if (mesh.TriangleCount > 0)
                    {
                        meshes.Add((subModel, mesh));
                    }
                }
            }
        }

        if (meshes.Count > 0)
        {
            list.Add(new Workload(
                "triangleDecodeAll",
                () =>
                {
                    int total = 0;
                    foreach (var (subModel, mesh) in meshes)
                    {
                        total += TriangleDecoder.Decode(subModel, mesh).TriangleCount;
                    }

                    GC.KeepAlive(total);
                },
                1));
        }

        // 5) 模型加载（打开文件的端到端成本）。
        string? path = document.FilePath;
        if (!string.IsNullOrEmpty(path))
        {
            list.Add(new Workload(
                "modelLoad",
                () => GC.KeepAlive(StudioModelLoader.Load(path)),
                1));
        }

        return list;
    }

    private static int PickAnimatedSequence(StudioModelDocument document)
    {
        for (int i = 0; i < document.Sequences.Count; i++)
        {
            if (document.Sequences[i].FrameCount > 2)
            {
                return i;
            }
        }

        return 0;
    }

    private static (ModelVertex[] Source, PackedVertex[] Target, Vector2 UvScale) BuildSkinWorkload(
        StudioModelDocument document)
    {
        var source = new List<ModelVertex>();
        foreach (StudioBodyPart part in document.BodyParts)
        {
            foreach (StudioSubModel subModel in part.SubModels)
            {
                foreach (StudioMesh mesh in subModel.Meshes)
                {
                    DecodedMesh decoded = TriangleDecoder.Decode(subModel, mesh);
                    source.AddRange(decoded.Vertices);
                }
            }
        }

        var vertices = source.ToArray();
        return (vertices, new PackedVertex[vertices.Length], new Vector2(1f / 256f, 1f / 256f));
    }

    /// <summary>与 SceneRenderer.SkinBatch 相同的算法，用于隔离测量蒙皮成本。</summary>
    private static void SkinPass(
        ModelVertex[] source,
        PackedVertex[] target,
        Matrix4x4[] boneMatrices,
        Vector2 uvScale)
    {
        for (int i = 0; i < source.Length; i++)
        {
            ModelVertex vertex = source[i];
            Matrix4x4 matrix = (uint)vertex.BoneIndex < (uint)boneMatrices.Length
                ? boneMatrices[vertex.BoneIndex]
                : Matrix4x4.Identity;

            Vector3 position = Vector3.Transform(vertex.Position, matrix);
            Vector3 normal = Vector3.TransformNormal(vertex.Normal, matrix);
            float lengthSquared = normal.LengthSquared();
            if (lengthSquared > 1e-12f && float.IsFinite(lengthSquared))
            {
                normal /= MathF.Sqrt(lengthSquared);
            }
            else
            {
                normal = Vector3.UnitZ;
            }

            target[i] = new PackedVertex(
                position,
                normal,
                new Vector2(vertex.TexCoord.X * uvScale.X, vertex.TexCoord.Y * uvScale.Y));
        }
    }

    private static void Warmup(Workload workload, TimeSpan duration)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < duration)
        {
            workload.Action();
        }
    }

    private static double Measure(Workload workload, TimeSpan duration)
    {
        int iterations = 0;
        var sw = Stopwatch.StartNew();
        do
        {
            workload.Action();
            iterations += workload.Iterations;
        }
        while (sw.Elapsed < duration);

        return sw.Elapsed.TotalNanoseconds / iterations;
    }

    private static string? FindDefaultModel()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null)
        {
            string candidate = Path.Combine(dir, "test-models", "player.mdl");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            string heavy = Path.Combine(dir, "test-models", "hgrunt.mdl");
            if (File.Exists(heavy))
            {
                return heavy;
            }

            dir = Path.GetDirectoryName(dir);
        }

        return null;
    }
}
