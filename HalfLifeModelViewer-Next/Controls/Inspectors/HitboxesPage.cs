using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>碰撞盒列表：骨骼、分组、最小/最大点与 QC 串。</summary>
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
            AddRow("状态", "没有打开的模型");
            return;
        }

        var hitboxes = Tab.Document.Hitboxes;
        if (hitboxes.Count == 0)
        {
            AddRow("状态", "模型没有碰撞盒");
            return;
        }

        _hitboxes = AddCombo("碰撞盒", combo =>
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

        AddSection("属性");
        AddRow("序号", hitbox.Index.ToString());
        AddRow("骨骼", hitbox.Bone?.Name ?? hitbox.BoneIndex.ToString());
        AddRow("分组", hitbox.Group.ToString());
        AddRow("最小点", InspectorFormat.Vector(hitbox.Min));
        AddRow("最大点", InspectorFormat.Vector(hitbox.Max));

        AddSection("QC");
        AddRow("声明", InspectorFormat.HitboxQc(hitbox));
    }
}
