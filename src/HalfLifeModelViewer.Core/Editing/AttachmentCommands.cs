using System.Numerics;
using HalfLifeModelViewer.Core.Mdl;

namespace HalfLifeModelViewer.Core.Editing;

/// <summary>
/// Attachment 可编辑字段的快照：名称、所挂骨骼与相对骨骼原点的偏移。
/// 参考项目的 Attachments 页也只改这三项，Type 与三个 Vectors 保持原值。
/// </summary>
public readonly record struct AttachmentState(string Name, int BoneIndex, Vector3 Origin)
{
    public static AttachmentState From(StudioAttachment attachment)
        => new(attachment.Name, attachment.BoneIndex, attachment.Origin);
}

/// <summary>
/// 修改一个 Attachment 的 Name / Bone / Origin，对应参考项目 Attachments 页。
/// 保存时由 <see cref="StudioModelWriter"/> 就地改写附件表项。
/// </summary>
public sealed class SetAttachmentStateCommand : IModelCommand
{
    /// <summary>名称字段固定 32 字节，含结尾零。</summary>
    public const int MaxNameBytes = 31;

    private readonly int _attachmentIndex;
    private readonly AttachmentState _state;
    private AttachmentState _oldState;

    public SetAttachmentStateCommand(int attachmentIndex, AttachmentState state)
    {
        _attachmentIndex = attachmentIndex;
        _state = state;
    }

    public string Title => "Change attachment";

    public ModelChangeKind ChangeKind => ModelChangeKind.Metadata;

    public void Execute(StudioModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        Validate(document);

        StudioAttachment attachment = Get(document);
        _oldState = AttachmentState.From(attachment);
        Apply(document, attachment, _state);
    }

    public void Undo(StudioModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        Apply(document, Get(document), _oldState);
    }

    /// <summary>
    /// 名称是否合法：不超过字段长度、能用 Windows-1252 写进名称字段、不与其他附件重名。
    /// 与参考项目一致，空名称视为合法（默认附件名就是空的），也不参与重名判断。
    /// </summary>
    public static bool IsValidName(StudioModelDocument document, int attachmentIndex, string name)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(name);

        if (name.Length > MaxNameBytes)
        {
            return false;
        }

        if (!NameCodec.TryEncode(name, MaxNameBytes, out _))
        {
            return false;
        }

        if (name.Length == 0)
        {
            return true;
        }

        for (int i = 0; i < document.Attachments.Count; i++)
        {
            if (i != attachmentIndex && string.Equals(document.Attachments[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private void Validate(StudioModelDocument document)
    {
        if ((uint)_attachmentIndex >= (uint)document.Attachments.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(_attachmentIndex));
        }

        if ((uint)_state.BoneIndex >= (uint)document.Bones.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(_state), _state.BoneIndex, "Attachment bone is out of range.");
        }

        if (!float.IsFinite(_state.Origin.X) || !float.IsFinite(_state.Origin.Y) || !float.IsFinite(_state.Origin.Z))
        {
            throw new ArgumentOutOfRangeException(nameof(_state), "Attachment origin must be finite.");
        }

        if (!IsValidName(document, _attachmentIndex, _state.Name ?? string.Empty))
        {
            throw new ArgumentOutOfRangeException(nameof(_state), _state.Name, "Attachment name is not valid.");
        }
    }

    private static void Apply(StudioModelDocument document, StudioAttachment attachment, AttachmentState state)
    {
        attachment.Name = state.Name ?? string.Empty;
        attachment.BoneIndex = state.BoneIndex;
        attachment.Bone = document.Bones[state.BoneIndex];
        attachment.Origin = state.Origin;
    }

    private StudioAttachment Get(StudioModelDocument document)
    {
        var attachments = document.Attachments;
        return (uint)_attachmentIndex < (uint)attachments.Count
            ? attachments[_attachmentIndex]
            : throw new ArgumentOutOfRangeException(nameof(_attachmentIndex));
    }
}
