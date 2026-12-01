using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>身体Part页：Part、Submodel、Skin三段内容竖直平铺。</summary>
internal sealed class BodyPartsPage : InspectorPageBase
{
    private ComboBox? _parts;
    private ComboBox? _subParts;
    private ComboBox? _subModels;
    private ComboBox? _skins;
    private StackPanel? _partsHost;
    private StackPanel? _subModelsHost;
    private StackPanel? _skinsHost;

    public override void Refresh()
    {
        ClearContent();
        _parts = _subParts = _subModels = _skins = null;
        _partsHost = _subModelsHost = _skinsHost = null;
        if (Tab is null || Scene is null)
        {
            AddRow("Status", "No model open");
            return;
        }

        var parts = Tab.Document.BodyParts;
        if (parts.Count == 0)
        {
            AddRow("Status", "Model has no body parts");
            return;
        }

        // Part
        AddSection("Part");
        _parts = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = BodyFontSize };
        for (int i = 0; i < parts.Count; i++)
        {
            _parts.Items.Add($"{i}: {parts[i].Name}");
        }
        _parts.SelectedIndex = 0;
        _parts.SelectionChanged += (_, _) => FillParts();
        Root.Children.Add(_parts);
        _partsHost = new StackPanel { Spacing = 6 };
        Root.Children.Add(_partsHost);

        // Submodel
        AddSection("Submodel");
        _subParts = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = BodyFontSize };
        foreach (var part in parts)
        {
            _subParts.Items.Add(part.Name);
        }
        _subParts.SelectedIndex = 0;
        _subModels = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = BodyFontSize };
        _subParts.SelectionChanged += (_, _) => FillSubModelCombo();
        _subModels.SelectionChanged += (_, _) =>
        {
            if (_subParts.SelectedIndex >= 0 && _subModels.SelectedIndex >= 0 && Scene is not null)
            {
                Scene.SetBodyPartSubModel(_subParts.SelectedIndex, _subModels.SelectedIndex);
            }
            FillSubModels();
        };
        Root.Children.Add(_subParts);
        Root.Children.Add(_subModels);
        _subModelsHost = new StackPanel { Spacing = 6 };
        Root.Children.Add(_subModelsHost);

        // Skin
        AddSection("Skin");
        var families = Tab.Document.SkinFamilies;
        if (families.Count == 0)
        {
            Root.Children.Add(new TextBlock { Text = "Model has no skin families", FontSize = BodyFontSize, Opacity = 0.65 });
        }
        else
        {
            _skins = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = BodyFontSize };
            for (int i = 0; i < families.Count; i++)
            {
                _skins.Items.Add($"Skin #{i}");
            }
            _skins.SelectedIndex = 0;
            _skins.SelectionChanged += (_, _) =>
            {
                if (_skins.SelectedIndex >= 0 && Scene is not null)
                {
                    Scene.SetSkin(_skins.SelectedIndex);
                }
                FillSkins();
            };
            Root.Children.Add(_skins);
            _skinsHost = new StackPanel { Spacing = 6 };
            Root.Children.Add(_skinsHost);
        }

        FillParts();
        FillSubModelCombo();
        FillSubModels();
        FillSkins();
    }

    private void FillParts()
    {
        if (_partsHost is null || Tab is null || _parts is null || _parts.SelectedIndex < 0)
        {
            return;
        }

        _partsHost.Children.Clear();
        var part = Tab.Document.BodyParts[_parts.SelectedIndex];
        AddTo(_partsHost, "Name", part.Name);
        AddTo(_partsHost, "Starting Submodel", part.Base.ToString());
        AddTo(_partsHost, "Submodel Count", part.SubModels.Count.ToString());
        AddTo(_partsHost, "Mesh Count", part.SubModels.Sum(s => s.Meshes.Count).ToString());
        AddTo(_partsHost, "Vertex Count", part.SubModels.Sum(s => s.Vertices.Count).ToString());
        AddTo(_partsHost, "Normal Count", part.SubModels.Sum(s => s.Normals.Count).ToString());
    }

    private void FillSubModelCombo()
    {
        if (_subParts is null || _subModels is null || Tab is null || _subParts.SelectedIndex < 0)
        {
            return;
        }

        _subModels.Items.Clear();
        var subs = Tab.Document.BodyParts[_subParts.SelectedIndex].SubModels;
        for (int i = 0; i < subs.Count; i++)
        {
            _subModels.Items.Add($"{i}: {subs[i].Name}");
        }
        _subModels.SelectedIndex = subs.Count > 0 ? 0 : -1;
        FillSubModels();
    }

    private void FillSubModels()
    {
        if (_subModelsHost is null || Tab is null || _subParts is null || _subModels is null
            || _subParts.SelectedIndex < 0 || _subModels.SelectedIndex < 0)
        {
            return;
        }

        _subModelsHost.Children.Clear();
        var sub = Tab.Document.BodyParts[_subParts.SelectedIndex].SubModels[_subModels.SelectedIndex];
        AddTo(_subModelsHost, "Name", sub.Name);
        AddTo(_subModelsHost, "Type", sub.Type.ToString());
        AddTo(_subModelsHost, "Bounding Radius", sub.BoundingRadius.ToString("0.##"));
        AddTo(_subModelsHost, "Mesh Count", sub.Meshes.Count.ToString());
        AddTo(_subModelsHost, "Vertex Count", sub.Vertices.Count.ToString());
        AddTo(_subModelsHost, "Normal Count", sub.Normals.Count.ToString());
        foreach (var mesh in sub.Meshes)
        {
            AddTo(_subModelsHost, $"Mesh #{mesh.Index}",
                $"Triangles {mesh.TriangleCount} · Normals {mesh.NormalCount} · Skin {mesh.SkinRef}");
        }
    }

    private void FillSkins()
    {
        if (_skinsHost is null || Tab is null)
        {
            return;
        }

        _skinsHost.Children.Clear();
        if (_skins is null || _skins.SelectedIndex < 0 || _skins.SelectedIndex >= Tab.Document.SkinFamilies.Count)
        {
            return;
        }

        var family = Tab.Document.SkinFamilies[_skins.SelectedIndex];
        AddTo(_skinsHost, "Texture Count", family.TextureIndices.Count.ToString());
        for (int i = 0; i < family.TextureIndices.Count && i < 12; i++)
        {
            int index = family.TextureIndices[i];
            string name = Tab.Document.Textures.ElementAtOrDefault(index)?.Name ?? "Unknown";
            AddTo(_skinsHost, $"Slot #{i}", $"{index}: {name}");
        }
    }

    private static void AddTo(StackPanel host, string label, string value)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelColumnWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = BodyFontSize,
            Opacity = 0.65,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 18,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        });
        var valueText = new TextBlock
        {
            Text = value,
            FontSize = BodyFontSize,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 18,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        };
        Grid.SetColumn(valueText, 1);
        grid.Children.Add(valueText);
        host.Children.Add(grid);
    }
}
