using HalfLifeModelViewer.GUI.Services;

namespace HalfLifeModelViewer.GUI.Controls;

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
        InspectorPage.Cameras => Strings.Get("Page_Cameras"),
        InspectorPage.Scene => Strings.Get("Page_Scene"),
        InspectorPage.ModelDisplay => Strings.Get("Page_ModelDisplay"),
        InspectorPage.Lighting => Strings.Get("Page_Lighting"),
        InspectorPage.Sequences => Strings.Get("Page_Sequences"),
        InspectorPage.BodyParts => Strings.Get("Page_BodyParts"),
        InspectorPage.Textures => Strings.Get("Page_Textures"),
        InspectorPage.ModelData => Strings.Get("Page_ModelData"),
        InspectorPage.Bones => Strings.Get("Page_Bones"),
        InspectorPage.BoneControllers => Strings.Get("Page_BoneControllers"),
        InspectorPage.Attachments => Strings.Get("Page_Attachments"),
        InspectorPage.Hitboxes => Strings.Get("Page_Hitboxes"),
        InspectorPage.Transformation => Strings.Get("Page_Transformation"),
        _ => string.Empty,
    };

    public static string GetGlyph(InspectorPage page) => page switch
    {
        InspectorPage.Cameras => "\uE722",
        InspectorPage.Scene => "\uE74C",
        InspectorPage.ModelDisplay => "\uE7B3",
        InspectorPage.Lighting => "\uEA80",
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
