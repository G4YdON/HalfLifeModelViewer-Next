using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>按页类型懒创建页面实例。</summary>
internal static class InspectorPageFactory
{
    public static UserControl Create(InspectorPage page) => page switch
    {
        InspectorPage.Cameras => new CamerasPage(),
        InspectorPage.Scene => new ScenePage(),
        InspectorPage.ModelDisplay => new ModelDisplayPage(),
        InspectorPage.Lighting => new LightingPage(),
        InspectorPage.Sequences => new SequencesPage(),
        InspectorPage.BodyParts => new BodyPartsPage(),
        InspectorPage.Textures => new TexturesPage(),
        InspectorPage.ModelData => new ModelDataPage(),
        InspectorPage.Bones => new BonesPage(),
        InspectorPage.BoneControllers => new BoneControllersPage(),
        InspectorPage.Attachments => new AttachmentsPage(),
        InspectorPage.Hitboxes => new HitboxesPage(),
        InspectorPage.Transformation => new TransformationPage(),
        _ => throw new ArgumentOutOfRangeException(nameof(page)),
    };
}
