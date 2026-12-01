using System.Globalization;
using HalfLifeModelViewer.Rendering;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>Hitbox列表：显示全部或单独选中一个，并显示 Bone、Hitgroup、最小/最大与 QC 串。</summary>
internal sealed class HitboxesPage : InspectorPageBase
{
    private int _detailStart;

    public override void Refresh()
    {
        ClearContent();
        if (Tab is null)
        {
            AddRow("Status", "No model open");
            return;
        }

        var settings = Scene?.Settings ?? RenderSettings.CreateDefault();
        AddCheck("Show All", settings.ShowHitboxes, v => Write(s => s with { ShowHitboxes = v }));

        var hitboxes = Tab.Document.Hitboxes;
        if (hitboxes.Count == 0)
        {
            AddRow("Status", "Model has no hitboxes");
            return;
        }

        var names = new string[hitboxes.Count];
        for (int i = 0; i < hitboxes.Count; i++)
        {
            names[i] = $"#{i}: {hitboxes[i].Bone?.Name ?? hitboxes[i].BoneIndex.ToString(CultureInfo.InvariantCulture)}";
        }

        AddEntrySelector("Hitbox", names, settings.SelectedHitbox, index =>
        {
            Write(s => s with { SelectedHitbox = index });
            ShowHitbox(index);
        });

        _detailStart = Root.Children.Count;
        ShowHitbox(settings.SelectedHitbox);
    }

    private void ShowHitbox(int? index)
    {
        while (Root.Children.Count > _detailStart)
        {
            Root.Children.RemoveAt(Root.Children.Count - 1);
        }

        if (Tab is null)
        {
            return;
        }

        var hitboxes = Tab.Document.Hitboxes;
        if (index is not int value || (uint)value >= (uint)hitboxes.Count)
        {
            AddRow("Status", "Select a hitbox to inspect");
            return;
        }

        var hitbox = hitboxes[value];

        AddSection("Properties");
        AddRow("Index", hitbox.Index.ToString(CultureInfo.InvariantCulture));
        AddRow("Bone", hitbox.Bone?.Name ?? hitbox.BoneIndex.ToString(CultureInfo.InvariantCulture));
        AddRow("Hitgroup", hitbox.Group.ToString(CultureInfo.InvariantCulture));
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
