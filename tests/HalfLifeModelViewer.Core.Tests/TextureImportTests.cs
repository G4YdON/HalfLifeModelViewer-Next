using System.Numerics;
using HalfLifeModelViewer.Core.Editing;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.Core.Textures;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

public sealed class TextureImportTests
{
    [Fact]
    public void Bmp_RoundTripsIndexedPixelsAndPalette()
    {
        var image = new IndexedBitmap(3, 2, [1, 2, 3, 4, 5, 6], CreatePalette(7));

        byte[] bytes = BmpFile.Save(image);
        IndexedBitmap loaded = BmpFile.Load(bytes);

        Assert.Equal(3, loaded.Width);
        Assert.Equal(2, loaded.Height);
        Assert.Equal(image.Pixels, loaded.Pixels);
        Assert.Equal(image.Palette, loaded.Palette);
    }

    [Fact]
    public void Bmp_RejectsTrueColorImage()
    {
        byte[] bytes = BmpFile.Save(new IndexedBitmap(1, 1, [0], CreatePalette(1)));

        // 改成 24 位真彩色：导入只支持 8 位索引色。
        BitConverter.GetBytes((ushort)24).CopyTo(bytes, 28);

        Assert.Throws<InvalidDataException>(() => BmpFile.Load(bytes));
    }

    [Fact]
    public void Import_SameSize_ReplacesPixelsWithoutTouchingUvs()
    {
        string path = CopyPlayerModel("texture-import-same.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        StudioTexture texture = document.Textures[0];
        int width = texture.Width;
        int height = texture.Height;
        StudioMesh mesh = MeshUsingTexture(document, 0);
        short[] commandsBefore = mesh.TriangleCommands.ToArray();

        var image = new IndexedBitmap(width, height, CreatePixels(width * height, 3), CreatePalette(9));
        var stack = new UndoStack(document);
        stack.Execute(new ImportTextureCommand(0, image));

        Assert.Equal(image.Pixels, texture.Pixels.ToArray());
        Assert.Equal(image.Palette, texture.Palette.ToArray());
        Assert.Equal(commandsBefore, mesh.TriangleCommands.ToArray());

        long lengthBefore = new FileInfo(path).Length;
        StudioModelWriter.Save(document);
        Assert.Equal(lengthBefore, new FileInfo(path).Length);

        StudioModelDocument reloaded = StudioModelLoader.Load(path).Document;
        Assert.Equal(image.Pixels, reloaded.Textures[0].Pixels.Slice(0, width * height).ToArray());
        Assert.Equal(image.Palette, reloaded.Textures[0].Palette.ToArray());
    }

    [Fact]
    public void Import_SizeChange_ScalesUvsAndAppendsTextureData()
    {
        string path = CopyPlayerModel("texture-import-resize.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        StudioTexture texture = document.Textures[0];
        int oldWidth = texture.Width;
        int oldHeight = texture.Height;
        int newWidth = oldWidth / 2;
        int newHeight = oldHeight / 2;
        Assert.True(newWidth > 0 && newHeight > 0);

        StudioMesh mesh = MeshUsingTexture(document, 0);
        short[] before = mesh.TriangleCommands.ToArray();
        long lengthBefore = new FileInfo(path).Length;

        var image = new IndexedBitmap(newWidth, newHeight, CreatePixels(newWidth * newHeight, 5), CreatePalette(11));
        var stack = new UndoStack(document);
        stack.Execute(new ImportTextureCommand(0, image));

        short[] after = mesh.TriangleCommands.ToArray();
        Assert.Equal(before.Length, after.Length);
        Assert.Equal(Scale(before[2], newWidth, oldWidth), after[2]);
        Assert.Equal(Scale(before[3], newHeight, oldHeight), after[3]);

        StudioModelWriter.Save(document);

        Assert.True(new FileInfo(path).Length > lengthBefore);
        Assert.Equal(new FileInfo(path).Length, DeclaredLength(File.ReadAllBytes(path)));

        StudioModelDocument reloaded = StudioModelLoader.Load(path).Document;
        StudioTexture saved = reloaded.Textures[0];
        Assert.Equal(newWidth, saved.Width);
        Assert.Equal(newHeight, saved.Height);
        Assert.Equal(image.Pixels, saved.Pixels.ToArray());
        Assert.Equal(image.Palette, saved.Palette.ToArray());
        Assert.Equal(after, MeshUsingTexture(reloaded, 0).TriangleCommands.ToArray());
    }

    [Fact]
    public void Import_Undo_RestoresTextureAndUvs()
    {
        string path = CopyPlayerModel("texture-import-undo.mdl");
        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        StudioTexture texture = document.Textures[0];
        int width = texture.Width;
        int height = texture.Height;
        int newWidth = Math.Max(1, width / 4);
        int newHeight = Math.Max(1, height / 4);
        byte[] oldPixels = texture.Pixels.ToArray();
        byte[] oldPalette = texture.Palette.ToArray();
        StudioMesh mesh = MeshUsingTexture(document, 0);
        short[] oldCommands = mesh.TriangleCommands.ToArray();

        var stack = new UndoStack(document);
        stack.Execute(new ImportTextureCommand(
            0, new IndexedBitmap(newWidth, newHeight, CreatePixels(newWidth * newHeight, 2), CreatePalette(4))));

        Assert.NotEqual(oldPixels, texture.Pixels.ToArray());

        stack.Undo();

        Assert.Equal(width, texture.Width);
        Assert.Equal(height, texture.Height);
        Assert.Equal(oldPixels, texture.Pixels.ToArray());
        Assert.Equal(oldPalette, texture.Palette.ToArray());
        Assert.Equal(oldCommands, mesh.TriangleCommands.ToArray());
    }

    [Fact]
    public void Import_RejectsResizeWhenTextureIsUsedByOnlySomeSkinFamilies()
    {
        var families = new[]
        {
            new StudioSkinFamily { Index = 0, TextureIndices = [0, 1] },
            new StudioSkinFamily { Index = 1, TextureIndices = [0, 2] },
        };

        var document = new StudioModelDocument(
            new StudioHeader(),
            Array.Empty<StudioBone>(),
            Array.Empty<StudioBoneController>(),
            Array.Empty<StudioHitbox>(),
            Array.Empty<StudioSequence>(),
            Array.Empty<StudioSequenceGroup>(),
            Array.Empty<StudioBodyPart>(),
            [
                new StudioTexture { Index = 0, Width = 4, Height = 4, Pixels = new byte[16], Palette = new byte[768] },
                new StudioTexture { Index = 1, Width = 4, Height = 4, Pixels = new byte[16], Palette = new byte[768] },
                new StudioTexture { Index = 2, Width = 4, Height = 4, Pixels = new byte[16], Palette = new byte[768] },
            ],
            families,
            Array.Empty<StudioAttachment>(),
            Array.Empty<StudioTransition>(),
            ReadOnlyMemory<byte>.Empty,
            "synthetic.mdl");

        // 0 号纹理被两个皮肤族共用，可以改尺寸；1 号只被其中一个使用，必须保持原尺寸。
        Assert.True(ImportTextureCommand.CanResize(document, 0));
        Assert.False(ImportTextureCommand.CanResize(document, 1));

        var stack = new UndoStack(document);
        var image = new IndexedBitmap(8, 8, new byte[64], new byte[768]);
        Assert.Throws<InvalidOperationException>(() => stack.Execute(new ImportTextureCommand(1, image)));
        Assert.False(stack.CanUndo);
    }

    [Fact]
    public void Import_ExternalTexture_WritesOnlyTextureFile()
    {
        string path = CopyPlayerModel("texture-import-external.mdl");
        byte[] main = File.ReadAllBytes(path);
        byte[] patched = (byte[])main.Clone();
        BitConverter.GetBytes(0).CopyTo(patched, 184);
        File.WriteAllBytes(path, patched);

        string texturePath = Path.Combine(Path.GetDirectoryName(path)!, "texture-import-externalT.mdl");
        File.WriteAllBytes(texturePath, main);

        StudioModelDocument document = StudioModelLoader.Load(path).Document;
        StudioTexture texture = document.Textures[0];
        int width = texture.Width;
        int height = texture.Height;
        var image = new IndexedBitmap(width, height, CreatePixels(width * height, 1), CreatePalette(2));

        var stack = new UndoStack(document);
        stack.Execute(new ImportTextureCommand(0, image));

        long mainLength = new FileInfo(path).Length;
        IReadOnlyList<string> written = StudioModelWriter.Save(document);

        Assert.Single(written);
        Assert.Equal(texturePath, written[0]);
        Assert.Equal(mainLength, new FileInfo(path).Length);
        Assert.Equal(image.Pixels, StudioModelLoader.Load(path).Document.Textures[0].Pixels.ToArray());
    }

    private static short Scale(short value, int newSize, int oldSize)
        => (short)Math.Clamp(Math.Round(value * (double)newSize / oldSize), short.MinValue, short.MaxValue);

    private static byte[] CreatePixels(int count, byte value)
    {
        var pixels = new byte[count];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = (byte)(value + i % 7);
        }

        return pixels;
    }

    private static byte[] CreatePalette(byte seed)
    {
        var palette = new byte[IndexedBitmap.PaletteSize];
        for (int i = 0; i < IndexedBitmap.PaletteEntryCount; i++)
        {
            palette[i * 3] = (byte)(seed + i);
            palette[i * 3 + 1] = (byte)(seed + i * 2);
            palette[i * 3 + 2] = (byte)(seed + i * 3);
        }

        return palette;
    }

    private static StudioMesh MeshUsingTexture(StudioModelDocument document, int textureIndex)
    {
        foreach (StudioBodyPart part in document.BodyParts)
        {
            foreach (StudioSubModel subModel in part.SubModels)
            {
                foreach (StudioMesh mesh in subModel.Meshes)
                {
                    if (document.SkinFamilies.Count == 0
                        ? mesh.SkinRef == textureIndex
                        : document.SkinFamilies[0].TextureIndices[mesh.SkinRef] == textureIndex)
                    {
                        return mesh;
                    }
                }
            }
        }

        throw new InvalidOperationException($"player.mdl has no mesh using texture {textureIndex}.");
    }

    private static int DeclaredLength(byte[] bytes) => BitConverter.ToInt32(bytes, 72);

    private static string CopyPlayerModel(string fileName)
    {
        string directory = TestPaths.CreateTempDirectory();
        string path = Path.Combine(directory, fileName);
        File.Copy(TestPaths.PlayerModel, path);
        return path;
    }
}
