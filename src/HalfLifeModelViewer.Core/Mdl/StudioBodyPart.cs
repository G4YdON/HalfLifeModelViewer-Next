using System.Numerics;

namespace HalfLifeModelViewer.Core.Mdl;

public sealed class StudioBodyPart
{
    public int Index { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>该部件在复合 body 值中的基数（<c>mstudiobodyparts_t::base</c>），用于按部件切换子模型。</summary>
    public int Base { get; set; }

    public IReadOnlyList<StudioSubModel> SubModels { get; set; } = Array.Empty<StudioSubModel>();
}

public sealed class StudioSubModel
{
    public int Index { get; set; }

    public string Name { get; set; } = string.Empty;

    public int Type { get; set; }

    public float BoundingRadius { get; set; }

    public IReadOnlyList<StudioMesh> Meshes { get; set; } = Array.Empty<StudioMesh>();

    public IReadOnlyList<StudioVertex> Vertices { get; set; } = Array.Empty<StudioVertex>();

    public IReadOnlyList<StudioVertex> Normals { get; set; } = Array.Empty<StudioVertex>();
}

/// <summary>顶点或法线，附带绑定骨骼。法线绑定仅用于骨骼变换，与位置同样处理。</summary>
public readonly record struct StudioVertex(Vector3 Position, StudioBone? Bone);

public sealed class StudioMesh
{
    public int Index { get; set; }

    public int TriangleCount { get; set; }

    /// <summary>该网格独立法线数量；首版渲染使用子模型法线。</summary>
    public int NormalCount { get; set; }

    public int SkinRef { get; set; }

    /// <summary>
    /// 三角形命令原始流：<c>short count</c> 后跟 <c>|count| * 4</c> 个 short
    /// （顶点索引、法线索引、S、T），以 count 为 0 结束。
    /// </summary>
    public ReadOnlyMemory<short> TriangleCommands { get; set; }
}
