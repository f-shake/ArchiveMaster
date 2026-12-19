using System.ComponentModel;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels.FileSystem;

namespace ArchiveMaster.Tests.FileTools;

public class FileSystemModelsTests : IDisposable
{
    private readonly TempWorkspace workspace = new();

    public void Dispose()
    {
        workspace.Dispose();
    }

    [Fact]
    public void FileReadabilityInfo_RatioIsNullUntilBothCountsAreSet()
    {
        string path = workspace.WriteText("source/a.bin", "x");
        var info = new FileReadabilityInfo(new FileInfo(path), workspace.PathOf("source"));

        Assert.Null(info.Ratio);

        info.BitOneCount = 8;

        Assert.Null(info.Ratio);

        info.BitZeroCount = 8;

        Assert.Equal($"{0.5:P2} : {0.5:P2}", info.Ratio);
    }

    [Fact]
    public void FileReadabilityInfo_SettingCounts_NotifiesRatioChanged()
    {
        string path = workspace.WriteText("source/a.bin", "x");
        var info = new FileReadabilityInfo(new FileInfo(path), workspace.PathOf("source"));
        var changed = new List<string>();
        info.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        info.BitOneCount = 3;
        info.BitZeroCount = 1;

        Assert.Contains(nameof(FileReadabilityInfo.Ratio), changed);
        Assert.Equal($"{0.25:P2} : {0.75:P2}", info.Ratio);
    }

    [Fact]
    public void FileReadabilityInfo_AllOnes_RatioShowsFullOneProportion()
    {
        string path = workspace.WriteText("source/a.bin", "x");
        var info = new FileReadabilityInfo(new FileInfo(path), workspace.PathOf("source"))
        {
            BitOneCount = 8,
            BitZeroCount = 0,
        };

        Assert.Equal($"{0:P2} : {1:P2}", info.Ratio);
    }

    [Fact]
    public void FilesTimeDirInfo_DefaultConstructor_IsDirectory()
    {
        var info = new FilesTimeDirInfo();

        Assert.True(info.IsDir);
        Assert.Equal(0, info.FilesCount);
        Assert.Empty(info.Subs);
        Assert.Equal(default(DateTime), info.EarliestTime);
        Assert.Equal(default(DateTime), info.LatestTime);
    }

    [Fact]
    public void FilesTimeDirInfo_ComputesCountsAndTimeRangeFromDirectFiles()
    {
        string dir = workspace.Dir("source");
        var early = new DateTime(2020, 1, 1, 10, 0, 0);
        var late = new DateTime(2020, 1, 2, 10, 0, 0);
        File.SetLastWriteTime(workspace.WriteText("source/a.txt", "a"), early);
        File.SetLastWriteTime(workspace.WriteText("source/b.txt", "b"), late);
        workspace.Dir("source/sub");
        workspace.WriteText("source/sub/c.txt", "c");

        var info = new FilesTimeDirInfo(new DirectoryInfo(dir), workspace.Root);

        Assert.True(info.IsDir);
        Assert.Equal(2, info.FilesCount);
        Assert.Equal(2, info.Subs.Count);
        Assert.Equal(early, info.EarliestTime);
        Assert.Equal(late, info.LatestTime);
        Assert.DoesNotContain(info.Subs, file => file.Name == "c.txt");
    }

    [Fact]
    public void FilesTimeDirInfo_EmptyDirectory_LeavesDefaults()
    {
        string dir = workspace.Dir("empty");

        var info = new FilesTimeDirInfo(new DirectoryInfo(dir), workspace.Root);

        Assert.Equal(0, info.FilesCount);
        Assert.Empty(info.Subs);
        Assert.Equal(default(DateTime), info.EarliestTime);
        Assert.Equal(default(DateTime), info.LatestTime);
    }

    [Fact]
    public void RenameFileInfo_GetNewPath_UsesDirectoryAndNewName()
    {
        string dir = workspace.Dir("source");
        string path = workspace.WriteText("source/old.txt", "x");
        var info = new RenameFileInfo(new FileInfo(path), dir)
        {
            NewName = "new.txt",
        };

        Assert.Equal(Path.Combine(dir, "new.txt"), info.GetNewPath());
    }

    [Fact]
    public void RenameFileInfo_GetNewPath_WorksWithManualProperties()
    {
        string dir = workspace.Dir("source");
        var info = new RenameFileInfo
        {
            Path = Path.Combine(dir, "old.txt"),
            NewName = "new.txt",
        };

        Assert.Equal(Path.Combine(dir, "new.txt"), info.GetNewPath());
    }
}
