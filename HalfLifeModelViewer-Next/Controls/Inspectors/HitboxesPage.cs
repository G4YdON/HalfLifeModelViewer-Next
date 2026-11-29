using HalfLifeModelViewer.Rendering;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>Hitbox列表：Bone、Hitgroup、最小/Maximum与 QC 串。</summary>
internal sealed class HitboxesPage : InspectorPageBase
{
    private ComboBox? _hitboxes;
    private int _detailStart;

    public override void Refresh()
    {
        ClearContent();
        _hitboxes = null;
        if (Tab is null)
        {
            AddRow("Status", "No model open");
            return;
        }

        AddCheck("Show Hitboxes", Scene?.Settings.ShowHitboxes ?? false,
            v => Write(s => s with { ShowHitboxes = v }));

        var hitboxes = Tab.Document.Hitboxes;
        if (hitboxes.Count == 0)
        {
            AddRow("Status", "Model has no hitboxes");
            return;
        }

        _hitboxes = AddCombo("Hitbox", combo =>
        {
            for (int i = 0; i < hitboxes.Count; i++)
            {
                combo.Items.Add($"#{i}: {hitboxes[i].Bone?.Name ?? hitboxes[i].BoneIndex.ToString()}");
            }
            combo.SelectedIndex = 0;
            combo.SelectionChanged += (_, _) => ShowHitbox();
        });
        _detailStart = Root.Children.Count;
        ShowHitbox();
    }

    private void ShowHitbox()
    {
        if (_hitboxes is null || Tab is null || _hitboxes.SelectedIndex < 0)
        {
            return;
        }

        var hitbox = Tab.Document.Hitboxes[_hitboxes.SelectedIndex];

        while (Root.Children.Count > _detailStart)
        {
            Root.Children.RemoveAt(Root.Children.Count - 1);
        }

        AddSection("Properties");
        AddRow("Index", hitbox.Index.ToString());
        AddRow("Bone", hitbox.Bone?.Name ?? hitbox.BoneIndex.ToString());
        AddRow("Hitgroup", hitbox.Group.ToString());
        AddRow("Minimum", InspectorFormat.Vector(hitbox.Min));
        AddRow("Maximum", InspectorFormat.Vector(hitbox.Max));

        AddSection("QC");
        AddRow("QC String", InspectorFormat.HitboxQc(hitbox));
    }

    private void Write(Func<RenderSettings, RenderSettings> update)
    {
        if (!Updating && Scene is not null)
        {
            Scene.Settings = update(Scene.Settings);
        }
    }
}
