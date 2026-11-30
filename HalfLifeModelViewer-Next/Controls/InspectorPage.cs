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
        InspectorPage.Cameras => "Cameras",
        InspectorPage.Scene => "Scene",
        InspectorPage.ModelDisplay => "Model Display",
        InspectorPage.Lighting => "Lighting",
        InspectorPage.Sequences => "Sequences",
        InspectorPage.BodyParts => "Body Parts",
        InspectorPage.Textures => "Textures",
        InspectorPage.ModelData => "Model Data",
        InspectorPage.Bones => "Bones",
        InspectorPage.BoneControllers => "Bone Controllers",
        InspectorPage.Attachments => "Attachments",
        InspectorPage.Hitboxes => "Hitboxes",
        InspectorPage.Transformation => "Transformation",
        _ => string.Empty,
    };

    public static string GetGlyph(InspectorPage page) => page switch
    {
        InspectorPage.Cameras => "\uE722",
        InspectorPage.Scene => "\uE74C",
        InspectorPage.ModelDisplay => "\uE7B3",
        InspectorPage.Lighting => "\uE793",
        InspectorPage.Sequences => "\uE768",
        InspectorPage.BodyParts => "\uE81E",
        InspectorPage.Textures => "\uE7AA",
        InspectorPage.ModelData => "\uE946",
        InspectorPage.Bones => "\uE776",
        InspectorPage.BoneControllers => "\uE9F5",
        InspectorPage.Attachments => "\uE718",
        InspectorPage.Hitboxes => "\uF158",
        InspectorPage.Transformation => "\uE93A",
        _ => "\uE946",
    };
}
