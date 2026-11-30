using Xunit;

namespace HalfLifeModelViewer.Rendering.Tests;

public sealed class RenderSettingsTests
{
    [Fact]
    public void CreateDefault_HasNoSelectionAndStructureOverlaysOff()
    {
        var settings = RenderSettings.CreateDefault();

        Assert.Null(settings.SelectedBone);
        Assert.Null(settings.SelectedBoneController);
        Assert.Null(settings.SelectedAttachment);
        Assert.Null(settings.SelectedHitbox);
        Assert.False(settings.ShowBones);
        Assert.False(settings.ShowBoneControllers);
        Assert.False(settings.ShowAttachments);
        Assert.False(settings.ShowHitboxes);
    }

    [Fact]
    public void DefaultValue_AlsoHasNoSelection()
    {
        // 未调用 CreateDefault 时 int? 默认为 null，不会误选中第 0 个条目。
        RenderSettings settings = default;

        Assert.Null(settings.SelectedBone);
        Assert.Null(settings.SelectedBoneController);
        Assert.Null(settings.SelectedAttachment);
        Assert.Null(settings.SelectedHitbox);
    }

    [Fact]
    public void With_CanSetAndClearSingleSelection()
    {
        var settings = RenderSettings.CreateDefault() with { SelectedBone = 3 };

        Assert.Equal(3, settings.SelectedBone);

        var cleared = settings with { SelectedBone = null };

        Assert.Null(cleared.SelectedBone);
        Assert.Equal(3, settings.SelectedBone);
    }
}
