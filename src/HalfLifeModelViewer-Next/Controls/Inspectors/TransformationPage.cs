using System.Numerics;
using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Rendering;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace HalfLifeModelViewer_Next.Controls.Inspectors;

/// <summary>
/// 整体变换：旋转、缩放与位移。与参考项目不同，这里的数值是绝对量——每次都从模型加载时的
/// 数据重新计算，重复应用同一个数值不会累积；撤销栈里的一条命令对应一次 Apply。
/// </summary>
internal sealed class TransformationPage : InspectorPageBase
{
    private enum TransformMode
    {
        Rotate,
        Scale,
        Move,
    }

    private static readonly string[] ModeNames = { "Rotate", "Scale", "Move" };

    private TransformMode _mode = TransformMode.Rotate;
    private NumberBox[] _rotate = [];
    private NumberBox[] _move = [];
    private NumberBox? _scale;
    private CheckBox[] _scaleFlags = [];

    public override void Refresh()
    {
        ClearContent();

        if (Tab is null || Scene is null)
        {
            AddRow("Status", "No model open");
            return;
        }

        EnterUpdating();
        ModelTransform transform = Tab.Document.Transform;

        AddSection("Mode");
        var selector = new SegmentedControl(ModeNames) { HorizontalAlignment = HorizontalAlignment.Stretch };
        selector.StretchToWidth();
        selector.Select((int)_mode);
        selector.SelectionChanged += (_, _) =>
        {
            if (Updating)
            {
                return;
            }

            _mode = (TransformMode)selector.SelectedIndex;
            Refresh();
        };
        Root.Children.Add(selector);

        AddRow("Basis", "Absolute, relative to the model as loaded.");

        switch (_mode)
        {
            case TransformMode.Rotate:
                BuildRotate(transform);
                break;

            case TransformMode.Scale:
                BuildScale(transform);
                break;

            default:
                BuildMove(transform);
                break;
        }

        AddButton("Apply", Apply);
        AddButton("Reset Transform", ResetTransform);
        LeaveUpdating();
    }

    private void BuildRotate(ModelTransform transform)
    {
        AddSection("Rotation");
        AddRow("Center", "Average of the root bones.");
        _rotate = AddNumberBoxRow(
            static () => { },
            ("Rotate X (deg)", -36000, 36000, 15),
            ("Rotate Y (deg)", -36000, 36000, 15),
            ("Rotate Z (deg)", -36000, 36000, 15));
        SetBoxes(_rotate, transform.RotationDegrees);
    }

    private void BuildScale(ModelTransform transform)
    {
        AddSection("Scale");
        _scale = AddNumberBoxRow(
            static () => { },
            ("Scale", 0.001, 1000, 0.1))[0];
        _scale.Value = transform.Scale;

        AddSection("Scale Parts");
        TransformScaleFlags flags = Tab?.TransformScaleFlags ?? TransformScaleFlags.All;
        _scaleFlags = new[]
        {
            CreateCheck("Meshes", flags.HasFlag(TransformScaleFlags.Meshes), static _ => { }),
            CreateCheck("Hitboxes", flags.HasFlag(TransformScaleFlags.Hitboxes), static _ => { }),
            CreateCheck("Sequence BBoxes", flags.HasFlag(TransformScaleFlags.SequenceBounds), static _ => { }),
            CreateCheck("Bones", flags.HasFlag(TransformScaleFlags.Bones), static _ => { }),
            CreateCheck("Eye Position", flags.HasFlag(TransformScaleFlags.EyePosition), static _ => { }),
            CreateCheck("Attachments", flags.HasFlag(TransformScaleFlags.Attachments), static _ => { }),
        };

        foreach (CheckBox box in _scaleFlags)
        {
            Root.Children.Add(box);
        }
    }

    private void BuildMove(ModelTransform transform)
    {
        AddSection("Move");
        AddRow("Applies to", "Root bones and everything attached to them.");
        _move = AddNumberBoxRow(
            static () => { },
            ("Move X", -20000, 20000, 1),
            ("Move Y", -20000, 20000, 1),
            ("Move Z", -20000, 20000, 1));
        SetBoxes(_move, transform.Offset);
    }

    private void Apply()
    {
        if (Tab is null)
        {
            return;
        }

        ModelTransform current = Tab.Document.Transform;
        Vector3 rotation = current.RotationDegrees;
        float scale = current.Scale;
        Vector3 offset = current.Offset;

        switch (_mode)
        {
            case TransformMode.Rotate:
                if (!TryReadBoxes(_rotate, out rotation))
                {
                    return;
                }

                break;

            case TransformMode.Scale:
                if (_scale is null
                    || !double.IsFinite(_scale.Value)
                    || _scale.Value <= 0
                    || !float.IsFinite((float)_scale.Value))
                {
                    return;
                }

                scale = (float)_scale.Value;
                break;

            default:
                if (!TryReadBoxes(_move, out offset))
                {
                    return;
                }

                break;
        }

        TransformScaleFlags flags = ReadScaleFlags(_mode);
        var target = new ModelTransform(rotation, scale, offset);

        if (target == current && flags == Tab.TransformScaleFlags)
        {
            return;
        }

        Tab.TransformScaleFlags = flags;
        Tab.Undo.Execute(new TransformModelCommand(Tab.Document, target, flags));
    }

    private void ResetTransform()
    {
        if (Tab is null || Tab.Document.Transform.IsIdentity)
        {
            return;
        }

        TransformScaleFlags flags = Tab.TransformScaleFlags;
        Tab.Undo.Execute(new TransformModelCommand(Tab.Document, ModelTransform.Identity, flags));
    }

    /// <summary>只有缩放页会改动缩放开关；其它模式沿用上一次的选择。</summary>
    private TransformScaleFlags ReadScaleFlags(TransformMode mode)
    {
        if (mode != TransformMode.Scale || _scaleFlags.Length != 6)
        {
            return Tab?.TransformScaleFlags ?? TransformScaleFlags.All;
        }

        TransformScaleFlags flags = TransformScaleFlags.None;

        if (_scaleFlags[0].IsChecked == true)
        {
            flags |= TransformScaleFlags.Meshes;
        }

        if (_scaleFlags[1].IsChecked == true)
        {
            flags |= TransformScaleFlags.Hitboxes;
        }

        if (_scaleFlags[2].IsChecked == true)
        {
            flags |= TransformScaleFlags.SequenceBounds;
        }

        if (_scaleFlags[3].IsChecked == true)
        {
            flags |= TransformScaleFlags.Bones;
        }

        if (_scaleFlags[4].IsChecked == true)
        {
            flags |= TransformScaleFlags.EyePosition;
        }

        if (_scaleFlags[5].IsChecked == true)
        {
            flags |= TransformScaleFlags.Attachments;
        }

        return flags;
    }

    private static void SetBoxes(NumberBox[] boxes, Vector3 value)
    {
        if (boxes.Length != 3)
        {
            return;
        }

        boxes[0].Value = value.X;
        boxes[1].Value = value.Y;
        boxes[2].Value = value.Z;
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
}
