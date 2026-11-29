namespace HalfLifeModelViewer_Next.Controls;

/// <summary>侧边信息面板的页，对应参考项目的 13 个标签。</summary>
public enum InspectorPage
{
    Cameras,
    Scene,
    ModelDisplay,
    Lighting,
    Sequences,
    BodyParts,
    Textures,
    ModelData,
    Bones,
    BoneControllers,
    Attachments,
    Hitboxes,
    Transformation,
}

/// <summary>页面标题与图标的集中映射。</summary>
public static class InspectorPageInfo
{
    public static string GetTitle(InspectorPage page) => page switch
    {
        InspectorPage.Cameras => "相机",
        InspectorPage.Scene => "场景",
        InspectorPage.ModelDisplay => "模型显示",
        InspectorPage.Lighting => "光照",
        InspectorPage.Sequences => "序列",
        InspectorPage.BodyParts => "身体部件",
        InspectorPage.Textures => "纹理",
        InspectorPage.ModelData => "模型数据",
        InspectorPage.Bones => "骨骼",
        InspectorPage.BoneControllers => "骨骼控制器",
        InspectorPage.Attachments => "附件",
        InspectorPage.Hitboxes => "碰撞盒",
        InspectorPage.Transformation => "变换",
        _ => string.Empty,
    };

    public static string GetGlyph(InspectorPage page) => page switch
    {
        InspectorPage.Cameras => "\uE722",
        InspectorPage.Scene => "\uE7B3",
        InspectorPage.ModelDisplay => "\uE9A1",
        InspectorPage.Lighting => "\uE708",
        InspectorPage.Sequences => "\uE768",
        InspectorPage.BodyParts => "\uE8B7",
        InspectorPage.Textures => "\uE91B",
        InspectorPage.ModelData => "\uE946",
        InspectorPage.Bones => "\uE98E",
        InspectorPage.BoneControllers => "\uE9C7",
        InspectorPage.Attachments => "\uE948",
        InspectorPage.Hitboxes => "\uE7C5",
        InspectorPage.Transformation => "\uE8B4",
        _ => "\uE946",
    };
}
