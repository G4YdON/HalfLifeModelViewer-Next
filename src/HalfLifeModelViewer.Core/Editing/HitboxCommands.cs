using HalfLifeModelViewer.Core.Mdl;

namespace HalfLifeModelViewer.Core.Editing;

/// <summary>
/// 修改一个碰撞盒的 Hitgroup。Hitgroup 只影响游戏里伤害区域的归类，不改变几何，
/// 所以 Kind 用 Metadata；写回由 <see cref="StudioModelWriter"/> 就地改写碰撞盒表项。
/// </summary>
public sealed class SetHitboxGroupCommand(int hitboxIndex, int group) : IModelCommand
{
    private int _oldGroup;

    public string Title => "Set Hitgroup";

    public ModelChangeKind ChangeKind => ModelChangeKind.Metadata;

    /// <summary>Hitgroup 是非负整数；GoldSrc 约定 0–7，更大的值保留给自定义分组。</summary>
    public static bool IsValidGroup(int group) => group >= 0;

    public void Execute(StudioModelDocument document)
    {
        if (!IsValidGroup(group))
        {
            throw new ArgumentOutOfRangeException(nameof(group), group, "Hitgroup must be zero or greater.");
        }

        StudioHitbox hitbox = Get(document);
        _oldGroup = hitbox.Group;
        hitbox.Group = group;
    }

    public void Undo(StudioModelDocument document) => Get(document).Group = _oldGroup;

    private StudioHitbox Get(StudioModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var hitboxes = document.Hitboxes;
        return (uint)hitboxIndex < (uint)hitboxes.Count
            ? hitboxes[hitboxIndex]
            : throw new ArgumentOutOfRangeException(nameof(hitboxIndex));
    }
}
