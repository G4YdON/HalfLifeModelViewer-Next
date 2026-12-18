using HalfLifeModelViewer.Core.Mdl;

namespace HalfLifeModelViewer.Core.Presentation;

/// <summary>
/// 把网格的 <c>skinref</c> 槽位按所选皮肤族解析为实际纹理索引。
/// GoldSrc 的皮肤表是一个 <c>numskinfamilies × numskinref</c> 的矩阵：
/// 同一槽位在不同皮肤族下可以指向不同纹理，槽位号本身不是纹理索引。
/// </summary>
public static class SkinTextureResolver
{
    /// <summary>
    /// 返回所选皮肤族中该槽位对应的实际纹理索引；皮肤族缺失、槽位越界或解析结果越界时返回 -1。
    /// 没有皮肤表时退回把 <paramref name="skinRef"/> 当作纹理索引（与渲染器一致）。
    /// </summary>
    public static int ResolveTextureIndex(StudioModelDocument document, int skinFamilyIndex, int skinRef)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (document.SkinFamilies.Count == 0)
        {
            return (uint)skinRef < (uint)document.Textures.Count ? skinRef : -1;
        }

        StudioSkinFamily family = document.SkinFamilies[
            Math.Clamp(skinFamilyIndex, 0, document.SkinFamilies.Count - 1)];

        if ((uint)skinRef >= (uint)family.TextureIndices.Count)
        {
            return -1;
        }

        int textureIndex = family.TextureIndices[skinRef];
        return (uint)textureIndex < (uint)document.Textures.Count ? textureIndex : -1;
    }

    /// <summary>
    /// 找出在指定皮肤族下使用该纹理的全部网格。切换皮肤族后，同一纹理对应的网格集合可能改变。
    /// </summary>
    public static IReadOnlyList<(StudioSubModel SubModel, StudioMesh Mesh)> FindMeshesUsingTexture(
        StudioModelDocument document,
        int skinFamilyIndex,
        int textureIndex)
    {
        ArgumentNullException.ThrowIfNull(document);

        var result = new List<(StudioSubModel SubModel, StudioMesh Mesh)>();

        foreach (StudioBodyPart bodyPart in document.BodyParts)
        {
            foreach (StudioSubModel subModel in bodyPart.SubModels)
            {
                foreach (StudioMesh mesh in subModel.Meshes)
                {
                    if (ResolveTextureIndex(document, skinFamilyIndex, mesh.SkinRef) == textureIndex)
                    {
                        result.Add((subModel, mesh));
                    }
                }
            }
        }

        return result;
    }
}
