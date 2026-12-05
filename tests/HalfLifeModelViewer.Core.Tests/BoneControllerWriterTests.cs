using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

public sealed class BoneControllerWriterTests
{
    [Fact]
    public void Save_WritesControllerFieldsAndAxisLink()
    {
        string path = CopyPlayerModel("bonecontroller.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        StudioBoneController controller = document.BoneControllers[0];
        long length = new FileInfo(path).Length;
        int bone = 0;
        int axis = 0;

        var state = new BoneControllerState(
            Start: controller.Start + 10f,
            End: controller.End + 20f,
            Rest: 7,
            UserIndex: 1,
            Type: 1 << axis,
            BoneIndex: bone);

        var stack = new UndoStack(document);
        stack.Execute(new SetBoneControllerStateCommand(0, state));

        Assert.Equal(state.Start, controller.Start);
        Assert.Equal(state.Type, controller.Type);
        Assert.Equal(bone, controller.BoneIndex);
        Assert.Same(controller, document.Bones[bone].Controllers[axis]);

        StudioModelWriter.Save(document);

        Assert.Equal(length, new FileInfo(path).Length);

        StudioModelDocument reloaded = StudioModelLoader.Load(path).Document;
        StudioBoneController saved = reloaded.BoneControllers[0];

        Assert.Equal(state.Start, saved.Start, 4);
        Assert.Equal(state.End, saved.End, 4);
        Assert.Equal(state.Rest, saved.Rest);
        Assert.Equal(state.UserIndex, saved.UserIndex);
        Assert.Equal(state.Type, saved.Type);
        Assert.Equal(state.BoneIndex, saved.BoneIndex);
        Assert.Same(saved, reloaded.Bones[bone].Controllers[axis]);
    }

    [Fact]
    public void Undo_RestoresControllerFieldsAndEveryAxisReference()
    {
        StudioModelDocument document = StudioModelLoader.Load(TestPaths.PlayerModel).Document;
        StudioBoneController controller = document.BoneControllers[0];

        BoneControllerState original = BoneControllerState.From(controller);
        var originalRefs = CaptureRefs(document);

        var stack = new UndoStack(document);
        stack.Execute(new SetBoneControllerStateCommand(
            0,
            new BoneControllerState(original.Start + 1f, original.End + 2f, 3, 2, 1, 0)));

        Assert.NotEqual(original, BoneControllerState.From(controller));

        stack.Undo();

        Assert.Equal(original, BoneControllerState.From(controller));
        Assert.Equal(originalRefs, CaptureRefs(document));
    }

    [Fact]
    public void Save_RejectsControllerCountChange()
    {
        string path = CopyPlayerModel("bonecontroller-changed-file.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        byte[] bytes = File.ReadAllBytes(path);

        // 加载之后文件被别的程序改过：控制器数量对不上时必须拒绝保存。
        BitConverter.GetBytes(document.BoneControllers.Count - 1).CopyTo(bytes, 148);
        File.WriteAllBytes(path, bytes);

        Assert.Throws<MdlSaveException>(() => StudioModelWriter.Save(document));
    }

    private static string CopyPlayerModel(string fileName)
    {
        string directory = TestPaths.CreateTempDirectory();
        string path = Path.Combine(directory, fileName);
        File.Copy(TestPaths.PlayerModel, path);
        return path;
    }

    /// <summary>每根骨骼 6 条轴的控制器数组下标，-1 表示未连接。</summary>
    private static int[] CaptureRefs(StudioModelDocument document)
    {
        var indices = new Dictionary<StudioBoneController, int>();
        for (int i = 0; i < document.BoneControllers.Count; i++)
        {
            indices[document.BoneControllers[i]] = i;
        }

        var refs = new int[document.Bones.Count * StudioBone.AxisCount];
        for (int bone = 0; bone < document.Bones.Count; bone++)
        {
            for (int axis = 0; axis < StudioBone.AxisCount; axis++)
            {
                StudioBoneController? controller = document.Bones[bone].Controllers[axis];
                refs[(bone * StudioBone.AxisCount) + axis] =
                    controller is not null && indices.TryGetValue(controller, out int index) ? index : -1;
            }
        }

        return refs;
    }
}
