using HalfLifeModelViewer.Rendering;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>Render Mode、Opacity与Display开关。</summary>
internal sealed class ModelDisplayPage : InspectorPageBase
{
    private static readonly string[] ModeNames = { "Textures", "Smooth", "Flat", "Wireframe" };
    private static readonly RenderMode[] Modes =
    {
        RenderMode.TextureShaded, RenderMode.SmoothShaded, RenderMode.FlatShaded, RenderMode.Wireframe,
    };

    public override void Refresh()
    {
        ClearContent();
        if (Scene is null)
        {
            AddRow("Status", "No model open");
            return;
        }

        EnterUpdating();
        var settings = Scene.Settings;

        AddSection("Rendering");
        ComboBox modeCombo = AddCombo("Render Mode", combo =>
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

        AddSlider("Opacity", 100, settings.Opacity * 100f, v =>
            Write(s => s with { Opacity = (float)(v / 100.0) }));

        AddSection("Mirror");
        AddCheck("Mirror On X Axis", settings.MirrorX, v => Write(s => s with { MirrorX = v }));
        AddCheck("Mirror On Y Axis", settings.MirrorY, v => Write(s => s with { MirrorY = v }));
        AddCheck("Mirror On Z Axis", settings.MirrorZ, v => Write(s => s with { MirrorZ = v }));

        AddSection("Display");
        AddCheck("Backface Culling", settings.CullBackfaces, v => Write(s => s with { CullBackfaces = v }));
        AddCheck("Wireframe Overlay", settings.WireframeOverlay, v => Write(s => s with { WireframeOverlay = v }));
        AddCheck("Bones", settings.ShowBones, v =>
            Write(s => s with { ShowBones = v, SelectedBone = v ? s.SelectedBone : null }));
        AddCheck("Bone Controllers", settings.ShowBoneControllers, v =>
            Write(s => s with
            {
                ShowBoneControllers = v,
                SelectedBoneController = v ? s.SelectedBoneController : null,
            }));
        AddCheck("Attachments", settings.ShowAttachments, v =>
            Write(s => s with { ShowAttachments = v, SelectedAttachment = v ? s.SelectedAttachment : null }));
        AddCheck("Eye Position", settings.ShowEyePosition, v => Write(s => s with { ShowEyePosition = v }));
        AddCheck("Normals", settings.ShowNormals, v => Write(s => s with { ShowNormals = v }));

        AddSection("Bounds & Collision");
        AddCheck("Hitboxes", settings.ShowHitboxes, v =>
            Write(s => s with { ShowHitboxes = v, SelectedHitbox = v ? s.SelectedHitbox : null }));
        AddCheck("Bounding Box", settings.ShowBoundingBox, v => Write(s => s with { ShowBoundingBox = v }));
        AddCheck("Clipping Box", settings.ShowClippingBox, v => Write(s => s with { ShowClippingBox = v }));
        AddCheck("Player Hitbox", settings.ShowPlayerHitbox, v => Write(s => s with { ShowPlayerHitbox = v }));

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
