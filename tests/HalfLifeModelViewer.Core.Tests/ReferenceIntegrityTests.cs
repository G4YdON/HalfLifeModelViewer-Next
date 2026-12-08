using HalfLifeModelViewer.Core.Mdl;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

/// <summary>
/// 引用完整性不变量：模型里所有“下标”都必须指向存在的元素。
/// 这类下标一旦越界，渲染层会在别处以看似无关的方式失败（纯色、错骨骼、崩溃）。
/// </summary>
public sealed class ReferenceIntegrityTests
{
    [Fact]
    public void EveryMeshSkinRef_HasAMatchingTexture()
    {
        foreach (string model in TestPaths.AllModels())
        {
            StudioModelDocument document = StudioModelLoader.Load(model).Document;
            int textureCount = document.Textures.Count;
            if (textureCount == 0)
            {
                continue;
            }

            int slots = document.SkinFamilies.Count > 0
                ? document.SkinFamilies[0].TextureIndices.Count
                : textureCount;

            foreach (StudioBodyPart part in document.BodyParts)
            {
                foreach (StudioSubModel subModel in part.SubModels)
                {
                    foreach (StudioMesh mesh in subModel.Meshes)
                    {
                        Assert.InRange(mesh.SkinRef, 0, Math.Max(0, slots - 1));

                        foreach (StudioSkinFamily family in document.SkinFamilies)
                        {
                            if (mesh.SkinRef < family.TextureIndices.Count)
                            {
                                Assert.InRange(
                                    family.TextureIndices[mesh.SkinRef],
                                    0,
                                    textureCount - 1);
                            }
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void EverySequenceGroupIndex_IsInRange()
    {
        foreach (string model in TestPaths.AllModels())
        {
            StudioModelDocument document = StudioModelLoader.Load(model).Document;
            int groupCount = document.SequenceGroups.Count;

            foreach (StudioSequence sequence in document.Sequences)
            {
                if (groupCount == 0)
                {
                    Assert.Equal(0, sequence.SequenceGroup);
                }
                else
                {
                    Assert.InRange(sequence.SequenceGroup, 0, groupCount - 1);
                }
            }
        }
    }

    [Fact]
    public void EveryMotionBoneIndex_IsInRange()
    {
        foreach (string model in TestPaths.AllModels())
        {
            StudioModelDocument document = StudioModelLoader.Load(model).Document;
            int boneCount = document.Bones.Count;

            foreach (StudioSequence sequence in document.Sequences)
            {
                if (sequence.MotionBone >= 0 && boneCount > 0)
                {
                    Assert.InRange(sequence.MotionBone, 0, boneCount - 1);
                }
            }
        }
    }

    [Fact]
    public void EverySubModelVertexBone_IsInRange()
    {
        foreach (string model in TestPaths.AllModels())
        {
            StudioModelDocument document = StudioModelLoader.Load(model).Document;
            int boneCount = document.Bones.Count;

            foreach (StudioBodyPart part in document.BodyParts)
            {
                foreach (StudioSubModel subModel in part.SubModels)
                {
                    foreach (StudioVertex vertex in subModel.Vertices)
                    {
                        if (vertex.Bone is not null)
                        {
                            Assert.InRange(vertex.Bone.Index, 0, Math.Max(0, boneCount - 1));
                        }
                    }
                }
            }
        }
    }
}
