using HalfLifeModelViewer.GUI.Services;
using HalfLifeModelViewer.Rendering;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer.GUI.Controls.Inspectors;

/// <summary>Render Mode、Opacity与Display开关。</summary>
internal sealed partial class ModelDisplayPage : InspectorPageBase
{
    private static readonly string[] ModeNames =
    {
        Strings.Get("ModelDisplay_Mode_Textures"),
        Strings.Get("ModelDisplay_Mode_Smooth"),
        Strings.Get("ModelDisplay_Mode_Flat"),
        Strings.Get("ModelDisplay_Mode_Wireframe"),
    };
    private static readonly RenderMode[] Modes =
    {
        RenderMode.TextureShaded, RenderMode.SmoothShaded, RenderMode.FlatShaded, RenderMode.Wireframe,
    };

    public override void Refresh()
    {
        ClearContent();
        if (Scene is null)
        {
            AddRow(Strings.Get("Common_Status"), Strings.Get("Common_NoModelOpen"));
            return;
        }

        EnterUpdating();
        var settings = Scene.Settings;

        AddSection(Strings.Get("ModelDisplay_Rendering"));
        ComboBox modeCombo = AddCombo(Strings.Get("ModelDisplay_RenderMode"), combo =>
        {
            foreach (string name in ModeNames)
            {
                combo.Items.Add(name);
            }
            combo.SelectedIndex = Array.IndexOf(Modes, settings.Mode);
            combo.SelectionChanged += (_, _) =>
            {
                if (combo.SelectedIndex >= 0 && combo.SelectedIndex < Modes.Length)
                {
                    Write(s => s with { Mode = Modes[combo.SelectedIndex] });
                }
            };
        });

        AddSlider(Strings.Get("ModelDisplay_Opacity"), 100, settings.Opacity * 100f, v =>
            Write(s => s with { Opacity = (float)(v / 100.0) }));

        AddSection(Strings.Get("ModelDisplay_Mirror"));
        AddCheck(Strings.Get("ModelDisplay_MirrorX"), settings.MirrorX, v => Write(s => s with { MirrorX = v }));
        AddCheck(Strings.Get("ModelDisplay_MirrorY"), settings.MirrorY, v => Write(s => s with { MirrorY = v }));
        AddCheck(Strings.Get("ModelDisplay_MirrorZ"), settings.MirrorZ, v => Write(s => s with { MirrorZ = v }));

        AddSection(Strings.Get("ModelDisplay_Display"));
        AddCheck(Strings.Get("ModelDisplay_BackfaceCulling"), settings.CullBackfaces, v => Write(s => s with { CullBackfaces = v }));
        AddCheck(Strings.Get("ModelDisplay_WireframeOverlay"), settings.WireframeOverlay, v => Write(s => s with { WireframeOverlay = v }));
        AddCheck(Strings.Get("ModelDisplay_Bones"), settings.ShowBones, v =>
            Write(s => s with { ShowBones = v, SelectedBone = v ? s.SelectedBone : null }));
        AddCheck(Strings.Get("ModelDisplay_BoneControllers"), settings.ShowBoneControllers, v =>
            Write(s => s with
            {
                ShowBoneControllers = v,
                SelectedBoneController = v ? s.SelectedBoneController : null,
            }));
        AddCheck(Strings.Get("ModelDisplay_Attachments"), settings.ShowAttachments, v =>
            Write(s => s with { ShowAttachments = v, SelectedAttachment = v ? s.SelectedAttachment : null }));
        AddCheck(Strings.Get("ModelDisplay_EyePosition"), settings.ShowEyePosition, v => Write(s => s with { ShowEyePosition = v }));
        AddCheck(Strings.Get("ModelDisplay_Normals"), settings.ShowNormals, v => Write(s => s with { ShowNormals = v }));

        AddSection(Strings.Get("ModelDisplay_Bounds"));
        AddCheck(Strings.Get("ModelDisplay_Hitboxes"), settings.ShowHitboxes, v =>
            Write(s => s with { ShowHitboxes = v, SelectedHitbox = v ? s.SelectedHitbox : null }));
        AddCheck(Strings.Get("ModelDisplay_BoundingBox"), settings.ShowBoundingBox, v => Write(s => s with { ShowBoundingBox = v }));
        AddCheck(Strings.Get("ModelDisplay_ClippingBox"), settings.ShowClippingBox, v => Write(s => s with { ShowClippingBox = v }));
        AddCheck(Strings.Get("ModelDisplay_PlayerHitbox"), settings.ShowPlayerHitbox, v => Write(s => s with { ShowPlayerHitbox = v }));

        LeaveUpdating();
    }

    private void Write(Func<RenderSettings, RenderSettings> update)
    {
        if (!Updating && Scene is not null)
        {
            Scene.Settings = update(Scene.Settings);
        }
    }
}
