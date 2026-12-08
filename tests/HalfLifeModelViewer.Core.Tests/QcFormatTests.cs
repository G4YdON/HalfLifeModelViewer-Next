using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using HalfLifeModelViewer.Core.Mdl;
using HalfLifeModelViewer.Core.Presentation;
using Xunit;

namespace HalfLifeModelViewer.Core.Tests;

/// <summary>
/// 回归自提交 <c>0450142</c>（QC 串格式错误，粘贴进 .qc 无法编译）。
/// 性质：输出必须匹配 GoldSrc 的索引式语法，且与文化无关的定点格式稳定。
/// </summary>
public sealed class QcFormatTests
{
    // GoldSrc：$attachment <索引> "<骨骼名>" x y z，坐标为 6 位定点数。
    private static readonly Regex AttachmentPattern = new(
        @"^\$attachment (?<index>[0-9]+) ""(?<bone>[^""]+)""" +
        @" (?<x>-?[0-9]+\.[0-9]{6}) (?<y>-?[0-9]+\.[0-9]{6}) (?<z>-?[0-9]+\.[0-9]{6})$",
        RegexOptions.CultureInvariant);

    // GoldSrc：$hitbox <组号> "<骨骼名>" minx miny minz maxx maxy maxz
    private static readonly Regex HitboxPattern = new(
        @"^\$hitbox (?<group>[0-9]+) ""(?<bone>[^""]+)""" +
        @"(?: -?[0-9]+\.[0-9]{6}){6}$",
        RegexOptions.CultureInvariant);

    [Fact]
    public void Attachment_AlwaysMatchesGoldSrcIndexedSyntax()
    {
        var attachment = new StudioAttachment
        {
            Index = 3,
            BoneIndex = 1,
            Bone = new StudioBone { Name = "Bip01 R Hand" },
            Origin = new Vector3(1.5f, -2.25f, 0.125f),
        };

        string text = ModelQcFormat.Attachment(attachment);
        Match match = AttachmentPattern.Match(text);

        Assert.True(match.Success, $"不匹配 GoldSrc 语法: {text}");
        Assert.Equal("3", match.Groups["index"].Value);
        Assert.Equal("Bip01 R Hand", match.Groups["bone"].Value);
    }

    [Fact]
    public void Attachment_IndexAlwaysEqualsAttachmentIndex()
    {
        for (int index = 0; index < 12; index++)
        {
            var attachment = new StudioAttachment
            {
                Index = index,
                Bone = new StudioBone { Name = $"bone{index}" },
                Origin = new Vector3(index, 0f, -index),
            };

            Match match = AttachmentPattern.Match(ModelQcFormat.Attachment(attachment));
            Assert.True(match.Success);
            Assert.Equal(index.ToString(CultureInfo.InvariantCulture), match.Groups["index"].Value);
        }
    }

    [Fact]
    public void Attachment_WithoutBone_FallsBackToBoneIndex()
    {
        var attachment = new StudioAttachment { Index = 0, BoneIndex = 7, Bone = null };

        string text = ModelQcFormat.Attachment(attachment);

        Assert.Contains("\"7\"", text);
        Assert.Matches(AttachmentPattern, text);
    }

    [Fact]
    public void Hitbox_AlwaysMatchesGoldSrcSyntax_AndCarriesGroup()
    {
        for (int group = 0; group <= 8; group++)
        {
            var hitbox = new StudioHitbox
            {
                Index = group,
                Group = group,
                Bone = new StudioBone { Name = "Bip01 Pelvis" },
                Min = new Vector3(-1f, -2f, -3f),
                Max = new Vector3(1f, 2f, 3f),
            };

            string text = ModelQcFormat.Hitbox(hitbox);
            Match match = HitboxPattern.Match(text);

            Assert.True(match.Success, $"不匹配 GoldSrc 语法: {text}");
            Assert.Equal(group.ToString(CultureInfo.InvariantCulture), match.Groups["group"].Value);
        }
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("fr-FR")]
    [InlineData("zh-CN")]
    public void QcFormatting_IsCultureInvariant(string cultureName)
    {
        // 德语/法语区域设置用逗号作小数分隔符；QC 串必须始终用 '.'。
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(cultureName);

            var attachment = new StudioAttachment
            {
                Index = 0,
                Bone = new StudioBone { Name = "b" },
                Origin = new Vector3(1.5f, 2.5f, 3.5f),
            };
            var hitbox = new StudioHitbox
            {
                Group = 1,
                Bone = new StudioBone { Name = "b" },
                Min = new Vector3(-0.5f, 0f, 0f),
                Max = new Vector3(0.5f, 1f, 1f),
            };

            Assert.Contains("1.500000", ModelQcFormat.Attachment(attachment));
            Assert.DoesNotContain("1,500000", ModelQcFormat.Attachment(attachment));
            Assert.DoesNotContain(",", ModelQcFormat.Attachment(attachment));
            Assert.DoesNotContain(",", ModelQcFormat.Hitbox(hitbox));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void BoneController_UsesMouthForUserIndexFourAndAbove()
    {
        var bone = new StudioBone { Name = "Bip01 Head" };
        var controller = new StudioBoneController
        {
            UserIndex = 4,
            Type = (int)StudioMotionFlags.X,
            Start = -30f,
            End = 30f,
        };

        Assert.StartsWith("$controller mouth", ModelQcFormat.BoneController(controller, bone));
    }

    [Fact]
    public void BoneController_WithoutBone_EmitsOnlyTheCommand()
    {
        var controller = new StudioBoneController { UserIndex = 1 };

        Assert.Equal("$controller 1", ModelQcFormat.BoneController(controller, bone: null));
    }

    [Fact]
    public void AxisCode_MapsEachSingleAxisFlagToItsQcName()
    {
        Assert.Equal("X", ModelQcFormat.AxisCode((int)StudioMotionFlags.X));
        Assert.Equal("Y", ModelQcFormat.AxisCode((int)StudioMotionFlags.Y));
        Assert.Equal("Z", ModelQcFormat.AxisCode((int)StudioMotionFlags.Z));
        Assert.Equal("XR", ModelQcFormat.AxisCode((int)StudioMotionFlags.XRotation));
        Assert.Equal("YR", ModelQcFormat.AxisCode((int)StudioMotionFlags.YRotation));
        Assert.Equal("ZR", ModelQcFormat.AxisCode((int)StudioMotionFlags.ZRotation));
    }

    [Fact]
    public void MotionAxes_CombinationIsOrderedAndLossless()
    {
        int combined = (int)(StudioMotionFlags.X | StudioMotionFlags.ZRotation);

        Assert.Equal("X / ZR", ModelQcFormat.MotionAxes(combined));
    }
}
