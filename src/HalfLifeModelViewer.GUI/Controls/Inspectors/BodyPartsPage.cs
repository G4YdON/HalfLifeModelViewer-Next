using HalfLifeModelViewer.Core.Presentation;
using HalfLifeModelViewer.GUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer.GUI.Controls.Inspectors;

/// <summary>身体Part页：Part、Submodel、Skin三段内容竖直平铺。</summary>
internal sealed partial class BodyPartsPage : InspectorPageBase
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
            AddRow(Strings.Get("Common_Status"), Strings.Get("Common_NoModelOpen"));
            return;
        }

        var parts = Tab.Document.BodyParts;
        if (parts.Count == 0)
        {
            AddRow(Strings.Get("Common_Status"), Strings.Get("BodyPart_NoParts"));
            return;
        }

        // Part
        AddSection(Strings.Get("BodyPart_Part"));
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
        AddSection(Strings.Get("BodyPart_Submodel"));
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
        AddSection(Strings.Get("BodyPart_Skin"));
        var families = Tab.Document.SkinFamilies;
        if (families.Count == 0)
        {
            Root.Children.Add(new TextBlock { Text = Strings.Get("BodyPart_NoSkins"), FontSize = BodyFontSize, Opacity = 0.65 });
        }
        else
        {
            _skins = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = BodyFontSize };
            for (int i = 0; i < families.Count; i++)
            {
                _skins.Items.Add(Strings.Format("BodyPart_SkinFamily", i));
            }
            _skins.SelectedIndex = Math.Clamp(Scene?.SkinIndex ?? 0, 0, families.Count - 1);
            _skins.SelectionChanged += (_, _) =>
            {
                if (_skins.SelectedIndex >= 0)
                {
                    Scene?.SetSkin(_skins.SelectedIndex);
                    FillSubModels();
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
        AddRowTo(_partsHost, Strings.Get("Common_Name"), part.Name);
        AddRowTo(_partsHost, Strings.Get("BodyPart_Base"), part.Base.ToString());
        AddRowTo(_partsHost, Strings.Get("BodyPart_SubmodelCount"), part.SubModels.Count.ToString());
        AddRowTo(_partsHost, Strings.Get("BodyPart_MeshCount"), part.SubModels.Sum(s => s.Meshes.Count).ToString());
        AddRowTo(_partsHost, Strings.Get("BodyPart_VertexCount"), part.SubModels.Sum(s => s.Vertices.Count).ToString());
        AddRowTo(_partsHost, Strings.Get("BodyPart_NormalCount"), part.SubModels.Sum(s => s.Normals.Count).ToString());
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
        AddRowTo(_subModelsHost, Strings.Get("Common_Name"), sub.Name);
        AddRowTo(_subModelsHost, Strings.Get("Common_Type"), sub.Type.ToString());
        AddRowTo(_subModelsHost, Strings.Get("BodyPart_BoundingRadius"), sub.BoundingRadius.ToString("0.##"));
        AddRowTo(_subModelsHost, Strings.Get("BodyPart_MeshCount"), sub.Meshes.Count.ToString());
        AddRowTo(_subModelsHost, Strings.Get("BodyPart_VertexCount"), sub.Vertices.Count.ToString());
        AddRowTo(_subModelsHost, Strings.Get("BodyPart_NormalCount"), sub.Normals.Count.ToString());
        int skinIndex = Scene?.SkinIndex ?? 0;
        foreach (var mesh in sub.Meshes)
        {
            int textureIndex = SkinTextureResolver.ResolveTextureIndex(Tab.Document, skinIndex, mesh.SkinRef);
            string texture = textureIndex >= 0 ? textureIndex.ToString() : Strings.Get("Common_Unknown");
            AddRowTo(_subModelsHost, Strings.Format("BodyPart_MeshItem", mesh.Index),
                Strings.Format(
                    "BodyPart_MeshSummary", mesh.TriangleCount, mesh.NormalCount, mesh.SkinRef, texture));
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

        var document = Tab.Document;
        var family = document.SkinFamilies[_skins.SelectedIndex];

        // numtextures 是模型实际存储的纹理总数；numskinref 只是每个皮肤族的可替换槽位数，
        // 同一槽位在不同皮肤族下可以映射到不同的纹理索引。
        AddRowTo(_skinsHost, Strings.Get("BodyPart_TextureCount"), document.Textures.Count.ToString());
        AddRowTo(_skinsHost, Strings.Get("BodyPart_SkinRefCount"), family.TextureIndices.Count.ToString());
        for (int i = 0; i < family.TextureIndices.Count; i++)
        {
            int index = family.TextureIndices[i];
            string name = document.Textures.ElementAtOrDefault(index)?.Name ?? Strings.Get("Common_Unknown");
            AddRowTo(_skinsHost, Strings.Format("BodyPart_Slot", i), $"{index}: {name}");
        }
    }
}
