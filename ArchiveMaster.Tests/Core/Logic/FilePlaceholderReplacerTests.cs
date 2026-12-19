using ArchiveMaster.Helpers;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels.FileSystem;

namespace ArchiveMaster.Tests.Core.Logic;

public class FilePlaceholderReplacerTests : IDisposable
{
    private readonly TempWorkspace workspace = new();

    public void Dispose()
    {
        workspace.Dispose();
    }

    [Fact]
    public void FixedPlaceholders_UseAllFileInformation()
    {
        string fullPath = workspace.WriteText(Path.Combine("folder", "photo.jpg"), "x");
        var file = new SimpleFileInfo
        {
            Name = "photo.jpg",
            Path = fullPath,
            TopDirectory = workspace.Root,
            Length = 123,
        };
        file.SetRelativePath(Path.Combine("folder", "photo.jpg"));

        Assert.Equal(fullPath, new FilePlaceholderReplacer("<Path>").GetTargetName(file));
        Assert.Equal(Path.Combine("folder", "photo.jpg"),
            new FilePlaceholderReplacer("<RelPath>").GetTargetName(file));
        Assert.Equal("123", new FilePlaceholderReplacer("<Len>").GetTargetName(file));
        Assert.Equal(workspace.PathOf("folder"),
            new FilePlaceholderReplacer("<DirPath>").GetTargetName(file));
        Assert.Equal("folder", new FilePlaceholderReplacer("<DirRelPath>").GetTargetName(file));
        Assert.Equal("folder", new FilePlaceholderReplacer("<DirName>").GetTargetName(file));
    }

    [Fact]
    public void DirectoryPlaceholders_ForTopLevelFile_AreEmpty()
    {
        string path = workspace.WriteText("top.txt", "x");
        var file = new SimpleFileInfo
        {
            Name = "top.txt",
            Path = path,
            TopDirectory = workspace.Root,
        };
        file.SetRelativePath("top.txt");

        Assert.Equal("", new FilePlaceholderReplacer("<DirRelPath>").GetTargetName(file));
        Assert.Equal("", new FilePlaceholderReplacer("<DirName>").GetTargetName(file));
    }

    [Theory]
    [InlineData("plain", false)]
    [InlineData("", false)]
    [InlineData("<Name>", true)]
    [InlineData("a<Name>b", true)]
    [InlineData("<Unknown>", true)]
    public void HasPattern_DetectsPlaceholders(string template, bool hasPattern)
    {
        var replacer = new FilePlaceholderReplacer(template);

        Assert.Equal(hasPattern, replacer.HasPattern);
        Assert.Equal(template, replacer.Template);
    }

    [Fact]
    public void ExtraProcess_OnlyAppliesToPlaceholderSegments()
    {
        var file = new SimpleFileInfo { Name = "photo.jpg", Path = workspace.PathOf("photo.jpg") };
        var replacer = new FilePlaceholderReplacer("pre-<Name>-<Unknown>-post");

        string result = replacer.GetTargetName(file, value => $"[{value}]");

        Assert.Equal("pre-[photo]-[<Unknown>]-post", result);
        Assert.Equal("plain", new FilePlaceholderReplacer("plain")
            .GetTargetName(file, _ => "changed"));
    }

    [Fact]
    public void SubName_HandlesOutOfRangeAndCountLargerThanName()
    {
        var file = new SimpleFileInfo { Name = "photo.jpg", Path = workspace.PathOf("photo.jpg") };

        Assert.Equal("photo", new FilePlaceholderReplacer("<Name-Left-0-99>").GetTargetName(file));
        Assert.Equal("", new FilePlaceholderReplacer("<Name-Left-10-2>").GetTargetName(file));
        Assert.Equal("photo", new FilePlaceholderReplacer("<Name-Right-0-5>").GetTargetName(file));
        Assert.Equal("ph", new FilePlaceholderReplacer("<Name-Right-10-2>").GetTargetName(file));
        Assert.Equal("<Name-Left-abc-2>",
            new FilePlaceholderReplacer("<Name-Left-abc-2>").GetTargetName(file));
    }

    [Fact]
    public void TimePlaceholders_MatchFileTimes()
    {
        string path = workspace.WriteText("dated.txt", "x");
        var time = new DateTime(2023, 8, 25, 14, 25, 30);
        File.SetLastWriteTime(path, time);
        File.SetLastAccessTime(path, time);
        var file = new SimpleFileInfo { Name = "dated.txt", Path = path };
        const string format = "yyyyMMddHHmmss";

        Assert.Equal(File.GetLastWriteTime(path).ToString(format),
            new FilePlaceholderReplacer($"<LastWriteTime-{format}>").GetTargetName(file));
        Assert.Equal(File.GetLastWriteTimeUtc(path).ToString(format),
            new FilePlaceholderReplacer($"<LastWriteTimeUtc-{format}>").GetTargetName(file));
        Assert.Equal(File.GetLastAccessTime(path).ToString(format),
            new FilePlaceholderReplacer($"<LastAccessTime-{format}>").GetTargetName(file));
        Assert.Equal(File.GetLastAccessTimeUtc(path).ToString(format),
            new FilePlaceholderReplacer($"<LastAccessTimeUtc-{format}>").GetTargetName(file));
        Assert.Equal(File.GetCreationTime(path).ToString(format),
            new FilePlaceholderReplacer($"<CreatTime-{format}>").GetTargetName(file));
        Assert.Equal(File.GetCreationTimeUtc(path).ToString(format),
            new FilePlaceholderReplacer($"<CreatTimeUtc-{format}>").GetTargetName(file));
    }

    [Fact]
    public void DateTimePlaceholder_SupportsDocumentedFormatsWithPunctuation()
    {
        // 文档约定 Format 可以是任意 DateTime 格式字符串，示例含 "MMM dd" 这样的空格；
        // 当前正则只接受字母和连字符，冒号/斜杠/空格会被当作未知占位符原样返回。
        string path = workspace.WriteText("dated.txt", "x");
        File.SetLastWriteTime(path, new DateTime(2023, 8, 25, 14, 25, 30));
        var file = new SimpleFileInfo { Name = "dated.txt", Path = path };

        Assert.Equal("14:25:30", new FilePlaceholderReplacer("<LastWriteTime-HH:mm:ss>").GetTargetName(file));
        Assert.Equal("2023/08/25", new FilePlaceholderReplacer("<LastWriteTime-yyyy/MM/dd>").GetTargetName(file));
        Assert.Equal("2023-08-25", new FilePlaceholderReplacer("<LastWriteTime-yyyy-MM-dd>").GetTargetName(file));
    }
}
