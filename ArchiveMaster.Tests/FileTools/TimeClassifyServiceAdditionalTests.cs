using ArchiveMaster.Configs;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;

namespace ArchiveMaster.Tests.FileTools;

public class TimeClassifyServiceAdditionalTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly AppConfig appConfig;

    public TimeClassifyServiceAdditionalTests()
    {
        appConfig = TestAppConfig.Create(workspace);
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public async Task Initialize_FileBeforeFolder_GroupedTogetherAndExecuteMovesBoth()
    {
        string dir = workspace.Dir("source");
        var start = new DateTime(2020, 1, 1, 10, 0, 0);
        File.SetLastWriteTime(workspace.WriteText("source/a.txt", "a"), start);
        File.SetLastWriteTime(workspace.WriteText("source/folder/f.txt", "f"), start.AddMinutes(30));
        var service = new TimeClassifyService(appConfig)
        {
            Config = new TimeClassifyConfig { Dir = dir, MinTimeInterval = TimeSpan.FromHours(1) },
        };

        await service.InitializeAsync(CancellationToken.None);

        var group = Assert.Single(service.TargetDirs);
        Assert.Equal(2, group.Subs.Count);
        Assert.Equal(start, group.EarliestTime);
        Assert.Equal(start.AddMinutes(30), group.LatestTime);

        await service.ExecuteAsync(CancellationToken.None);

        string targetDir = Path.Combine(dir, "20200101-100000");
        Assert.True(File.Exists(Path.Combine(targetDir, "a.txt")));
        Assert.True(File.Exists(Path.Combine(targetDir, "folder", "f.txt")));
    }

    [Fact]
    public async Task Initialize_FolderBeforeRootFile_GroupedTogether()
    {
        string dir = workspace.Dir("source");
        var start = new DateTime(2020, 1, 1, 10, 0, 0);
        File.SetLastWriteTime(workspace.WriteText("source/folder/f.txt", "f"), start);
        File.SetLastWriteTime(workspace.WriteText("source/a.txt", "a"), start.AddMinutes(30));
        var service = new TimeClassifyService(appConfig)
        {
            Config = new TimeClassifyConfig { Dir = dir, MinTimeInterval = TimeSpan.FromHours(1) },
        };

        await service.InitializeAsync(CancellationToken.None);

        var group = Assert.Single(service.TargetDirs);
        Assert.Equal(2, group.Subs.Count);
        Assert.True(group.Subs[0].IsDir);
        Assert.Equal(start, group.EarliestTime);
        Assert.Equal(start.AddMinutes(30), group.LatestTime);
    }

    [Fact]
    public async Task Initialize_FolderAndFileFarApart_CreatesSeparateGroups()
    {
        string dir = workspace.Dir("source");
        var start = new DateTime(2020, 1, 1, 10, 0, 0);
        File.SetLastWriteTime(workspace.WriteText("source/folder/f.txt", "f"), start);
        File.SetLastWriteTime(workspace.WriteText("source/a.txt", "a"), start.AddHours(3));
        var service = new TimeClassifyService(appConfig)
        {
            Config = new TimeClassifyConfig { Dir = dir, MinTimeInterval = TimeSpan.FromHours(1) },
        };

        await service.InitializeAsync(CancellationToken.None);

        Assert.Equal(2, service.TargetDirs.Count);
        Assert.Single(service.TargetDirs[0].Subs);
        Assert.Single(service.TargetDirs[1].Subs);
    }
}
