using System.Numerics;

namespace HalfLifeModelViewer.Core.Mdl;

/// <summary>studiohdr_t 的字段。偏移量保留供信息面板显示。</summary>
public sealed class StudioHeader
{
    public int Id { get; set; }

    public int Version { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>文件头声明的文件长度。</summary>
    public int Length { get; set; }

    public Vector3 EyePosition { get; set; }

    public Vector3 Min { get; set; }

    public Vector3 Max { get; set; }

    public Vector3 ClipMin { get; set; }

    public Vector3 ClipMax { get; set; }

    public StudioModelFlags Flags { get; set; }

    public int NumBones { get; set; }
    public int BoneIndex { get; set; }

    public int NumBoneControllers { get; set; }
    public int BoneControllerIndex { get; set; }

    public int NumHitboxes { get; set; }
    public int HitboxIndex { get; set; }

    public int NumSequences { get; set; }
    public int SequenceIndex { get; set; }

    public int NumSequenceGroups { get; set; }
    public int SequenceGroupIndex { get; set; }

    public int NumTextures { get; set; }
    public int TextureIndex { get; set; }
    public int TextureDataIndex { get; set; }

    public int NumSkinRefs { get; set; }
    public int NumSkinFamilies { get; set; }
    public int SkinIndex { get; set; }

    public int NumBodyParts { get; set; }
    public int BodyPartIndex { get; set; }

    public int NumAttachments { get; set; }
    public int AttachmentIndex { get; set; }

    public int SoundTable { get; set; }
    public int SoundIndex { get; set; }
    public int SoundGroups { get; set; }
    public int SoundGroupIndex { get; set; }

    public int NumTransitions { get; set; }
    public int TransitionIndex { get; set; }
}

/// <summary>studiohdr_t::flags 的已知取值。</summary>
[Flags]
public enum StudioModelFlags
{
    None = 0,
    Rocket = 1,
    Grenade = 2,
    Gib = 4,
    Rotate = 8,
    Tracer = 16,
    ZombieGib = 32,
    Tracer2 = 64,
    Tracer3 = 128,
    NoShadeLight = 256,
    HitboxCollisions = 512,
    ForceSkyLight = 1024,
}
