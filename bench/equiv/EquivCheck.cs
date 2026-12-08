using System.Numerics;
using HalfLifeModelViewer.Core.Animation;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.Rendering;

public static class EquivCheck
{
    // 旧实现：逐字复制自改动前的 SceneRenderer.SkinBatch
    private static void OldSkin(ModelVertex[] source, PackedVertex[] target, Matrix4x4[] bones, Vector2 uvScale)
    {
        for (int i = 0; i < source.Length; i++)
        {
            var vertex = source[i];
            var matrix = (uint)vertex.BoneIndex < (uint)bones.Length ? bones[vertex.BoneIndex] : Matrix4x4.Identity;
            var position = Vector3.Transform(vertex.Position, matrix);
            var normal = Vector3.TransformNormal(vertex.Normal, matrix);
            float lengthSquared = normal.LengthSquared();
            if (lengthSquared > 1e-12f && float.IsFinite(lengthSquared))
                normal /= MathF.Sqrt(lengthSquared);
            else
                normal = Vector3.UnitZ;
            target[i] = new PackedVertex(position, normal,
                new Vector2(vertex.TexCoord.X * uvScale.X, vertex.TexCoord.Y * uvScale.Y));
        }
    }

    public static string Run(string modelPath)
    {
        var doc = StudioModelLoader.Load(modelPath).Document;
        var bones = new Matrix4x4[Math.Max(1, doc.Bones.Count)];
        int mismatches = 0, totalVertices = 0, sequencesChecked = 0;
        var sb = new System.Text.StringBuilder();

        for (int seq = -1; seq < Math.Min(doc.Sequences.Count, 40); seq++)
        {
            for (float frame = 0; frame < 6; frame += 1.5f)
            {
                BoneAnimator.Evaluate(doc, new PoseInputs { SequenceIndex = seq, Frame = frame }, bones);
                sequencesChecked++;
                foreach (var part in doc.BodyParts)
                foreach (var sub in part.SubModels)
                foreach (var mesh in sub.Meshes)
                {
                    var decoded = TriangleDecoder.Decode(sub, mesh);
                    if (decoded.Vertices.Length == 0) continue;
                    var oldOut = new PackedVertex[decoded.Vertices.Length];
                    var newOut = new PackedVertex[decoded.Vertices.Length];
                    var uv = new Vector2(1f / 256f, 1f / 256f);
                    OldSkin(decoded.Vertices, oldOut, bones, uv);
                    Skinner.Skin(decoded.Vertices, newOut, bones, uv);
                    totalVertices += oldOut.Length;
                    for (int i = 0; i < oldOut.Length; i++)
                    {
                        if (!oldOut[i].Position.Equals(newOut[i].Position) ||
                            !oldOut[i].Normal.Equals(newOut[i].Normal) ||
                            !oldOut[i].TexCoord.Equals(newOut[i].TexCoord))
                            mismatches++;
                    }
                }
            }
        }
        sb.Append($"poses={sequencesChecked} verticesCompared={totalVertices} bitwiseMismatches={mismatches}");
        return sb.ToString();
    }
}
