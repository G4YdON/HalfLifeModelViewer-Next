using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>纹理列表：名称、标志、尺寸、像素与皮肤族引用。</summary>
internal sealed class TexturesPage : InspectorPageBase
{
    private ComboBox? _textures;
    private int _detailStart;

    public override void Refresh()
    {
        ClearContent();
        _textures = null;
        if (Tab is null)
        {
            AddRow("状态", "没有打开的模型");
            return;
        }

        var textures = Tab.Document.Textures;
        if (textures.Count == 0)
        {
            AddRow("状态", "模型没有纹理");
            return;
        }

        _textures = AddCombo("纹理", combo =>
        {
            for (int i = 0; i < textures.Count; i++)
            {
                combo.Items.Add($"{i}: {textures[i].Name}");
            }
            combo.SelectedIndex = 0;
            combo.SelectionChanged += (_, _) => ShowTexture();
        });
        _detailStart = Root.Children.Count;
        ShowTexture();
    }

    private void ShowTexture()
    {
        if (_textures is null || Tab is null || _textures.SelectedIndex < 0)
        {
            return;
        }

        var texture = Tab.Document.Textures[_textures.SelectedIndex];

        while (Root.Children.Count > _detailStart)
        {
            Root.Children.RemoveAt(Root.Children.Count - 1);
        }

        AddSection("属性");
        AddRow("名称", texture.Name);
        AddRow("尺寸", $"{texture.Width} × {texture.Height}");
        AddRow("来源", texture.IsExternal ? "外部 T.mdl" : "主文件");
        AddRow("标志", InspectorFormat.TextureFlags(texture.Flags));
        AddRow("像素数", texture.Pixels.Length.ToString());
        AddRow("调色板字节", texture.Palette.Length.ToString());

        AddSection("皮肤族引用");
        int count = 0;
        foreach (var family in Tab.Document.SkinFamilies)
        {
            if (family.TextureIndices.Contains(texture.Index) && count++ < 8)
            {
                AddRow($"皮肤 #{family.Index}", "引用此纹理");
            }
        }
        if (count == 0)
        {
            AddRow("状态", "无皮肤族引用此纹理");
        }
    }
}
