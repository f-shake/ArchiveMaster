using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Helpers;
using ArchiveMaster.Tests.Infrastructure;
using FzLib.IO;

namespace ArchiveMaster.Tests.Core.Logic;

public class FileHelperTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public void GetNoDuplicateFile_SkipsExistingIndexes()
    {
        string file = workspace.WriteText("a.txt", "x");
        workspace.WriteText("a (2).txt", "x");

        Assert.Equal(workspace.PathOf("a (3).txt"), FileHelper.GetNoDuplicateFile(file));
        Assert.Equal(workspace.PathOf("a_v2.txt"), FileHelper.GetNoDuplicateFile(file, "_v{i}"));
    }

    [Fact]
    public void GetNoDuplicateDirectory_SkipsExistingIndexes()
    {
        string dir = workspace.Dir("folder");
        workspace.Dir("folder (2)");

        Assert.Equal(workspace.PathOf("folder (3)"), FileHelper.GetNoDuplicateDirectory(dir));
        Assert.Equal(workspace.PathOf("folder_v2"), FileHelper.GetNoDuplicateDirectory(dir, "_v{i}"));
    }

    [Fact]
    public void GetNoDuplicate_InvalidSuffix_ThrowsWhenCollisionOccurs()
    {
        string file = workspace.WriteText("a.txt", "x");
        string dir = workspace.Dir("folder");

        Assert.Throws<ArgumentException>(() => FileHelper.GetNoDuplicateFile(file, " (copy)"));
        Assert.Throws<ArgumentException>(() => FileHelper.GetNoDuplicateDirectory(dir, " (copy)"));
    }

    [Fact]
    public void IsDirectory_DistinguishesFilesDirectoriesAndMissingPaths()
    {
        string file = workspace.WriteText("a.txt", "x");
        string dir = workspace.Dir("folder");

        Assert.False(FileHelper.IsDirectory(file));
        Assert.True(FileHelper.IsDirectory(dir));
        Assert.ThrowsAny<IOException>(() => FileHelper.IsDirectory(workspace.PathOf("missing")));
    }

    [Fact]
    public void GetStringComparer_AutoFollowsPlatform()
    {
        GlobalConfigs.Instance.FileNameCase = FilenameCasePolicy.Auto;

        bool equals = FileHelper.GetStringComparer().Equals("A", "a");

        if (OperatingSystem.IsLinux())
        {
            Assert.False(equals);
        }
        else
        {
            Assert.True(equals);
        }
    }

    [Fact]
    public void GetStringComparer_InvalidPolicy_Throws()
    {
        GlobalConfigs.Instance.FileNameCase = (FilenameCasePolicy)999;

        Assert.Throws<ArgumentOutOfRangeException>(() => FileHelper.GetStringComparer());
    }

    [Fact]
    public void FileFilterRules_ContainExpectedExtensions()
    {
        var image = new FileFilterHelper(FileHelper.ImageFileFilterRule);
        var noRaw = new FileFilterHelper(FileHelper.NoRawImageFileFilterRule);
        var video = new FileFilterHelper(FileHelper.VideoFileFilterRule);
        string PathOf(string name) => workspace.PathOf(name);

        // FileFilterHelper.IsMatched 需要完整路径（它会同时匹配父目录名），裸文件名会因没有父目录而不匹配
        Assert.True(image.IsMatched(PathOf("photo.jpg")));
        Assert.True(image.IsMatched(PathOf("photo.heic")));
        Assert.True(image.IsMatched(PathOf("photo.arw")));
        Assert.False(image.IsMatched(PathOf("photo.gif")));
        Assert.False(image.IsMatched(PathOf("photo.mp4")));

        Assert.True(noRaw.IsMatched(PathOf("photo.jpg")));
        Assert.True(noRaw.IsMatched(PathOf("photo.tif")));
        Assert.False(noRaw.IsMatched(PathOf("photo.arw")));
        Assert.False(noRaw.IsMatched(PathOf("photo.dng")));

        Assert.True(video.IsMatched(PathOf("clip.mp4")));
        Assert.True(video.IsMatched(PathOf("clip.webp")));
        Assert.True(video.IsMatched(PathOf("clip.mov")));
        Assert.False(video.IsMatched(PathOf("clip.jpg")));
    }

    [Fact]
    public void DeleteByConfig_MoveToSpecialFolder_KeepsRelativePathUnderRoot()
    {
        string specialRoot = workspace.PathOf("special");
        GlobalConfigs.Instance.DeleteMode = DeleteMode.MoveToSpecialFolder;
        GlobalConfigs.Instance.SpecialDeleteFolderName = specialRoot;
        string file = workspace.WriteText("source/file.txt", "内容");
        string root = Path.GetPathRoot(file);
        string expected = Path.Combine(root, specialRoot, "工具", Path.GetRelativePath(root, file));

        FileHelper.DeleteByConfig(file, "工具");

        Assert.False(File.Exists(file));
        Assert.True(File.Exists(expected));
        Assert.Equal("内容", File.ReadAllText(expected));
    }

    [Fact]
    public void DeleteByConfig_MoveToSpecialFolder_UsesExplicitRelativePathAndAvoidsDuplicates()
    {
        string specialRoot = workspace.PathOf("special");
        GlobalConfigs.Instance.DeleteMode = DeleteMode.MoveToSpecialFolder;
        GlobalConfigs.Instance.SpecialDeleteFolderName = specialRoot;
        string first = workspace.WriteText("first.txt", "1");
        string second = workspace.WriteText("second.txt", "2");
        string relative = Path.Combine("sub", "renamed.txt");

        FileHelper.DeleteByConfig(first, "工具", relative);
        FileHelper.DeleteByConfig(second, "工具", relative);

        Assert.True(File.Exists(Path.Combine(specialRoot, "工具", relative)));
        Assert.True(File.Exists(Path.Combine(specialRoot, "工具", "sub", "renamed (2).txt")));
        Assert.False(File.Exists(first));
        Assert.False(File.Exists(second));
    }

    [Fact]
    public void DeleteByConfig_MoveToSpecialFolder_MovesDirectoriesAndRenamesDuplicates()
    {
        string specialRoot = workspace.PathOf("special");
        GlobalConfigs.Instance.DeleteMode = DeleteMode.MoveToSpecialFolder;
        GlobalConfigs.Instance.SpecialDeleteFolderName = specialRoot;
        string root = Path.GetPathRoot(workspace.Root);
        string relative = Path.GetRelativePath(root, workspace.PathOf("source"));
        string expected = Path.Combine(root, specialRoot, "工具", relative);

        workspace.WriteText("source/a.txt", "a");
        FileHelper.DeleteByConfig(workspace.PathOf("source"), "工具");
        Assert.True(Directory.Exists(expected));
        Assert.True(File.Exists(Path.Combine(expected, "a.txt")));
        Assert.False(Directory.Exists(workspace.PathOf("source")));

        workspace.WriteText("source/b.txt", "b");
        FileHelper.DeleteByConfig(workspace.PathOf("source"), "工具");
        Assert.True(Directory.Exists(expected + " (2)"));
        Assert.True(File.Exists(Path.Combine(expected + " (2)", "b.txt")));
    }

    [Fact]
    public void DeleteByConfig_MoveToSpecialFolderWithoutFolder_ThrowsIOException()
    {
        GlobalConfigs.Instance.DeleteMode = DeleteMode.MoveToSpecialFolder;
        GlobalConfigs.Instance.SpecialDeleteFolderName = "";
        string file = workspace.WriteText("a.txt", "x");

        var exception = Assert.Throws<IOException>(() => FileHelper.DeleteByConfig(file, "工具"));

        Assert.Contains("未指定删除文件夹", exception.InnerException!.Message);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void DeleteByConfig_InvalidDeleteMode_Throws()
    {
        GlobalConfigs.Instance.DeleteMode = (DeleteMode)999;
        string file = workspace.WriteText("a.txt", "x");

        Assert.Throws<ArgumentOutOfRangeException>(() => FileHelper.DeleteByConfig(file, "工具"));
        Assert.True(File.Exists(file));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void DeleteByConfig_EmptyPath_ThrowsInsteadOfTouchingFileSystem(string path)
    {
        Assert.ThrowsAny<ArgumentException>(() => FileHelper.DeleteByConfig(path, "工具"));
    }
}
