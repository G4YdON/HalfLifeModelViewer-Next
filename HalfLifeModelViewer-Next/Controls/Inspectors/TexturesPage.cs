using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>Texture列表：Name、Flags、Dimensions、像素与Skin Family Reference。</summary>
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
            AddRow("Status", "No model open");
            return;
        }

        var textures = Tab.Document.Textures;
        if (textures.Count == 0)
        {
            AddRow("Status", "Model has no textures");
            return;
        }

        _textures = AddCombo("Texture", combo =>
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

        AddSection("Properties");
        AddRow("Name", texture.Name);
        AddRow("Dimensions", $"{texture.Width} × {texture.Height}");
        AddRow("Source", texture.IsExternal ? "External T.mdl" : "Main File");
        AddRow("Flags", InspectorFormat.TextureFlags(texture.Flags));
        AddRow("Pixel Count", texture.Pixels.Length.ToString());
        AddRow("Palette Bytes", texture.Palette.Length.ToString());

        AddSection("Skin Family Reference");
        int count = 0;
        foreach (var family in Tab.Document.SkinFamilies)
        {
            if (family.TextureIndices.Contains(texture.Index) && count++ < 8)
            {
                AddRow($"Skin #{family.Index}", "References this texture");
            }
        }
        if (count == 0)
        {
            AddRow("Status", "No skin family references this texture");
        }
    }
}
