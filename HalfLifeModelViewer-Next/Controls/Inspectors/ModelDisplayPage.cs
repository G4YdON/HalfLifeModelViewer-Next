using HalfLifeModelViewer.Rendering;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>渲染模式、不透明度与显示开关。</summary>
internal sealed class ModelDisplayPage : InspectorPageBase
{
    private static readonly string[] ModeNames = { "纹理", "平滑", "平面", "线框" };
    private static readonly RenderMode[] Modes =
    {
        RenderMode.TextureShaded, RenderMode.SmoothShaded, RenderMode.FlatShaded, RenderMode.Wireframe,
    };

    public override void Refresh()
    {
        ClearContent();
        if (Scene is null)
        {
            AddRow("状态", "没有打开的模型");
            return;
        }

        EnterUpdating();
        var settings = Scene.Settings;

        AddSection("渲染");
        ComboBox modeCombo = AddCombo("渲染模式", combo =>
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

        AddSlider("不透明度", 100, settings.Opacity * 100f, v =>
            Write(s => s with { Opacity = (float)(v / 100.0) }));

        AddSection("显示");
        AddCheck("背面剔除", settings.CullBackfaces, v => Write(s => s with { CullBackfaces = v }));
        AddCheck("线框叠加", settings.WireframeOverlay, v => Write(s => s with { WireframeOverlay = v }));
        AddCheck("骨骼", settings.ShowBones, v => Write(s => s with { ShowBones = v }));
        AddCheck("附件", settings.ShowAttachments, v => Write(s => s with { ShowAttachments = v }));
        AddCheck("视点", settings.ShowEyePosition, v => Write(s => s with { ShowEyePosition = v }));
        AddCheck("法线", settings.ShowNormals, v => Write(s => s with { ShowNormals = v }));

        AddSection("包围与碰撞");
        AddCheck("碰撞盒", settings.ShowHitboxes, v => Write(s => s with { ShowHitboxes = v }));
        AddCheck("包围盒", settings.ShowBoundingBox, v => Write(s => s with { ShowBoundingBox = v }));
        AddCheck("裁剪盒", settings.ShowClippingBox, v => Write(s => s with { ShowClippingBox = v }));
        AddCheck("玩家碰撞盒", settings.ShowPlayerHitbox, v => Write(s => s with { ShowPlayerHitbox = v }));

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
