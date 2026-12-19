using System.Globalization;
using ArchiveMaster.Converters;
using FzLib.IO;

namespace ArchiveMaster.Tests.Core.Converters;

public class FileFilterDescriptionConverterTests
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    private readonly FileFilterDescriptionConverter converter = new();

    [Fact]
    public void Convert_Null_ReturnsNotSetText()
    {
        Assert.Equal("未设置筛选", converter.Convert(null, typeof(string), null, Culture));
    }

    [Fact]
    public void Convert_NonRule_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => converter.Convert("不是筛选规则", typeof(string), null, Culture));
    }

    [Fact]
    public void ConvertBack_IsNotImplemented()
    {
        Assert.Throws<NotImplementedException>(() =>
            converter.ConvertBack("描述", typeof(FileFilterRule), null, Culture));
    }

    [Fact]
    public void GetDescription_NullRule_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => converter.GetDescription(null));
    }

    [Fact]
    public void GetDescription_DefaultRule_DescribesAllFilesAndDefaultExclusions()
    {
        string description = converter.GetDescription(new FileFilterRule());

        Assert.Equal("包含：所有文件；排除：（默认值）", description);
    }

    [Fact]
    public void GetDescription_CustomRules_FormatsIncludeAndExcludeParts()
    {
        var rule = new FileFilterRule
        {
            IncludeFiles = "*.txt",
            IncludeFolders = "src",
            IncludePaths = "a/b",
            ExcludeFiles = "*.log",
            ExcludeFolders = "bin",
            ExcludePaths = "c/d",
        };

        string description = converter.GetDescription(rule);

        Assert.Equal(
            "包含：文件（*.txt）、目录（src）、路径（a/b）；排除：文件（*.log）、目录（bin）、路径（c/d）",
            description);
    }

    [Fact]
    public void GetDescription_OnlyExcludes_KeepsAllFilesInclude()
    {
        var rule = new FileFilterRule
        {
            ExcludeFiles = "*.tmp",
        };

        string description = converter.GetDescription(rule);

        Assert.Equal("包含：所有文件；排除：文件（*.tmp）", description);
    }

    [Fact]
    public void GetDescription_UseRegex_AddsRegexPrefix()
    {
        var rule = new FileFilterRule
        {
            UseRegex = true,
            IncludeFiles = @"\.md$",
        };

        string description = converter.GetDescription(rule);

        Assert.Equal(@"[正则] 包含：文件（\.md$）；排除：（默认值）", description);
    }

    [Fact]
    public void GetDescription_DefaultRuleWithRegex_HasRegexPrefixOnly()
    {
        var rule = new FileFilterRule
        {
            UseRegex = true,
        };

        Assert.Equal("[正则] 包含：所有文件；排除：（默认值）", converter.GetDescription(rule));
    }

    [Fact]
    public void GetDescription_MultipleLines_ShowsFirstLineAndEllipsisHint()
    {
        var rule = new FileFilterRule
        {
            IncludeFiles = "*.txt\n*.md\n*.doc",
        };

        string description = converter.GetDescription(rule);

        Assert.Equal("包含：文件（*.txt 等）；排除：（默认值）", description);
    }

    [Fact]
    public void GetDescription_TooLong_TruncatesToTwentyCharacters()
    {
        const string longValue = "abcdefghijklmnopqrstuvwxyz";
        var rule = new FileFilterRule
        {
            IncludeFiles = longValue,
        };

        string description = converter.GetDescription(rule);

        Assert.Equal("包含：文件（abcdefghijklmnopqrst...）；排除：（默认值）", description);
    }

    [Fact]
    public void GetDescription_ValuesEqualDefaults_AreHidden()
    {
        var rule = new FileFilterRule
        {
            IncludeFiles = "*",
            IncludeFolders = "*",
            IncludePaths = "*",
            ExcludePaths = " ",
        };

        Assert.Equal("包含：所有文件；排除：（默认值）", converter.GetDescription(rule));
    }
}
