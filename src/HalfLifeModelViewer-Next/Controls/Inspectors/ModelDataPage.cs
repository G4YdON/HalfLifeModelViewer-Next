using System.Globalization;
using System.Numerics;
using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer_Next.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>
/// Model Header、Bounds、Flags、File 与结构统计。视点、运动包围盒、裁剪盒与模型 flags 可编辑，
/// 修改通过撤销栈进入文档；名称、ID/版本、长度、结构计数与诊断信息保持只读。
/// 页面只构建一次，编辑后就地回填，避免每次提交都丢失焦点。
/// </summary>
internal sealed class ModelDataPage : InspectorPageBase
{
    private static readonly (StudioModelFlags Flag, string Label)[] FlagOptions =
    [
        (StudioModelFlags.Rocket, "Rocket Trail"),
        (StudioModelFlags.Grenade, "Grenade Smoke"),
        (StudioModelFlags.Gib, "Gib Blood"),
        (StudioModelFlags.Rotate, "Model Rotate"),
        (StudioModelFlags.Tracer, "Green Trail"),
        (StudioModelFlags.ZombieGib, "Zombie Blood"),
        (StudioModelFlags.Tracer2, "Orange Trail"),
        (StudioModelFlags.Tracer3, "Purple Trail"),
        (StudioModelFlags.NoShadeLight, "No Shade Light"),
        (StudioModelFlags.HitboxCollisions, "Hitbox Collision"),
        (StudioModelFlags.ForceSkyLight, "Force Skylight"),
    ];

    private readonly Dictionary<StudioModelFlags, CheckBox> _flagChecks = [];
    private DocumentTab? _builtTab;
    private bool _syncing;

    private NumberBox[] _eye = [];
    private NumberBox[] _boundingMin = [];
    private NumberBox[] _boundingMax = [];
    private NumberBox[] _clipMin = [];
    private NumberBox[] _clipMax = [];

    public override void Refresh()
    {
        if (Tab is null)
        {
            ShowStatus("No model open");
            return;
        }

        if (_eye.Length != 3 || _flagChecks.Count == 0 || !ReferenceEquals(_builtTab, Tab))
        {
            Build(Tab);
        }

        Sync();
    }

    private void ShowStatus(string message)
    {
        ClearContent();
        _builtTab = null;
        _eye = [];
        _boundingMin = [];
        _boundingMax = [];
        _clipMin = [];
        _clipMax = [];
        _flagChecks.Clear();
        AddRow("Status", message);
    }

    private void Build(DocumentTab tab)
    {
        ClearContent();
        _builtTab = tab;
        _eye = [];
        _boundingMin = [];
        _boundingMax = [];
        _clipMin = [];
        _clipMax = [];
        _flagChecks.Clear();

        var document = tab.Document;
        var header = document.Header;

        AddSection("File");
        AddRow("Name", tab.Title);
        AddRow("Path", tab.SourcePath);
        AddRow("Size", InspectorFormat.FileSize(tab.SourcePath), FileSizeBytes(tab.SourcePath));

        AddSection("Model Header");
        AddRow("Internal Name", header.Name);
        AddRow("ID / Version", $"{header.Id} / {header.Version}");
        AddRow("Declared Length", header.Length.ToString(CultureInfo.InvariantCulture));

        AddSection("Structure Counts");
        AddRow("Bones", document.Bones.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("Bone Controllers", document.BoneControllers.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("Hitboxes", document.Hitboxes.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("Sequences", document.Sequences.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("Sequence Groups", document.SequenceGroups.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("Textures", document.Textures.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("Skin Families", document.SkinFamilies.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("Body Parts", document.BodyParts.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("Attachments", document.Attachments.Count.ToString(CultureInfo.InvariantCulture));
        AddRow("Transitions", document.Transitions.Count.ToString(CultureInfo.InvariantCulture));

        AddSection("Diagnostics");
        if (tab.Diagnostics.Count == 0)
        {
            AddRow("Status", "None");
        }
        else
        {
            foreach (var diagnostic in tab.Diagnostics)
            {
                AddRow(diagnostic.Severity.ToString(), diagnostic.Message);
            }
        }

        // 只读的文本信息统一排在前面，可编辑的边界与 flags 留在最后。
        AddSection("Bounds");
        _eye = AddVectorEditor("Eye Position", header.EyePosition);
        _boundingMin = AddVectorEditor("Bounding Box Min", header.Min);
        _boundingMax = AddVectorEditor("Bounding Box Max", header.Max);
        _clipMin = AddVectorEditor("Clipping Box Min", header.ClipMin);
        _clipMax = AddVectorEditor("Clipping Box Max", header.ClipMax);

        AddSection("Flags");
        AddFlagChecks(header.Flags);
    }

    /// <summary>一组 X/Y/Z 数值框，标签写在行的上方，列宽与其它页的数值行一致。</summary>
    private NumberBox[] AddVectorEditor(string label, Vector3 value)
    {
        Root.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = BodyFontSize,
            Opacity = 0.65,
            Margin = new Thickness(0, 6, 0, 2),
        });

        NumberBox[] boxes = AddNumberBoxRow(
            Commit,
            ("X", -float.MaxValue, float.MaxValue, 1),
            ("Y", -float.MaxValue, float.MaxValue, 1),
            ("Z", -float.MaxValue, float.MaxValue, 1));

        // 构建期间其它向量数组可能还没赋值，先挡住提交。
        _syncing = true;
        try
        {
            SetBoxes(boxes, value);
        }
        finally
        {
            _syncing = false;
        }

        return boxes;
    }

    private void AddFlagChecks(StudioModelFlags flags)
    {
        var grid = new Grid { ColumnSpacing = 8, RowSpacing = 4 };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int row = 0; row < (FlagOptions.Length + 1) / 2; row++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        for (int i = 0; i < FlagOptions.Length; i++)
        {
            (StudioModelFlags flag, string label) = FlagOptions[i];
            CheckBox check = CreateCheck(label, flags.HasFlag(flag), _ => Commit());
            Grid.SetColumn(check, i % 2);
            Grid.SetRow(check, i / 2);
            grid.Children.Add(check);
            _flagChecks[flag] = check;
        }

        Root.Children.Add(grid);
    }

    /// <summary>把文档里的值回填到编辑控件。</summary>
    private void Sync()
    {
        if (Tab is null || _eye.Length != 3)
        {
            return;
        }

        StudioHeader header = Tab.Document.Header;

        _syncing = true;
        try
        {
            SetBoxes(_eye, header.EyePosition);
            SetBoxes(_boundingMin, header.Min);
            SetBoxes(_boundingMax, header.Max);
            SetBoxes(_clipMin, header.ClipMin);
            SetBoxes(_clipMax, header.ClipMax);

            foreach ((StudioModelFlags flag, CheckBox check) in _flagChecks)
            {
                bool value = header.Flags.HasFlag(flag);
                if (check.IsChecked != value)
                {
                    check.IsChecked = value;
                }
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    private static void SetBoxes(NumberBox[] boxes, Vector3 value)
    {
        float[] values = [value.X, value.Y, value.Z];
        for (int i = 0; i < boxes.Length; i++)
        {
            if ((float)boxes[i].Value != values[i])
            {
                boxes[i].Value = values[i];
            }
        }
    }

    /// <summary>把编辑控件里的值提交成一条撤销命令；数值无效或没有变化时不做任何事。</summary>
    private void Commit()
    {
        if (_syncing || Updating || Tab is null || _eye.Length != 3)
        {
            return;
        }

        if (!TryReadBoxes(_eye, out Vector3 eye)
            || !TryReadBoxes(_boundingMin, out Vector3 min)
            || !TryReadBoxes(_boundingMax, out Vector3 max)
            || !TryReadBoxes(_clipMin, out Vector3 clipMin)
            || !TryReadBoxes(_clipMax, out Vector3 clipMax))
        {
            // 输入不合法：退回文档里的值，避免留下无效状态。
            Sync();
            return;
        }

        StudioHeader header = Tab.Document.Header;
        StudioModelFlags flags = header.Flags;
        foreach ((StudioModelFlags flag, CheckBox check) in _flagChecks)
        {
            flags = check.IsChecked == true ? flags | flag : flags & ~flag;
        }

        var state = new ModelHeaderState(eye, min, max, clipMin, clipMax, flags);
        if (ModelHeaderState.From(header) == state)
        {
            return;
        }

        Tab.Undo.Execute(new SetModelHeaderCommand(state));
    }

    private static bool TryReadBoxes(NumberBox[] boxes, out Vector3 value)
    {
        value = default;
        if (boxes.Length != 3)
        {
            return false;
        }

        var numbers = new float[3];
        for (int i = 0; i < 3; i++)
        {
            double raw = boxes[i].Value;
            if (!double.IsFinite(raw) || !float.IsFinite((float)raw))
            {
                return false;
            }

            numbers[i] = (float)raw;
        }

        value = new Vector3(numbers[0], numbers[1], numbers[2]);
        return true;
    }

    /// <summary>文件大小的原始字节数，供复制到剪贴板使用；读取失败时退回显示文本。</summary>
    private static string? FileSizeBytes(string path)
    {
        try
        {
            return new FileInfo(path).Length.ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
