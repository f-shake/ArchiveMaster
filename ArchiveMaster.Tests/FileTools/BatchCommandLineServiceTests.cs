using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels.FileSystem;

namespace ArchiveMaster.Tests.FileTools;

public class BatchCommandLineServiceTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly AppConfig appConfig;

    public BatchCommandLineServiceTests()
    {
        appConfig = TestAppConfig.Create(workspace);
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Theory]
    [InlineData(BatchTarget.EachFiles, 3)]
    [InlineData(BatchTarget.TopFiles, 1)]
    [InlineData(BatchTarget.EachDirs, 4)]
    [InlineData(BatchTarget.TopDirs, 2)]
    [InlineData(BatchTarget.EachElement, 7)]
    [InlineData(BatchTarget.TopElements, 3)]
    public async Task Initialize_EnumeratesExpectedScope(BatchTarget target, int expectedCount)
    {
        string dir = CreateScopeTree();
        var service = CreateService(dir, target);

        await service.InitializeAsync(CancellationToken.None);

        Assert.Equal(expectedCount, service.Files.Count);
    }

    [Theory]
    [InlineData(BatchTarget.SpecialLevelDirs, 1, 1)]
    [InlineData(BatchTarget.SpecialLevelDirs, 2, 1)]
    [InlineData(BatchTarget.SpecialLevelFiles, 1, 1)]
    [InlineData(BatchTarget.SpecialLevelFiles, 2, 1)]
    [InlineData(BatchTarget.SpecialLevelElements, 1, 2)]
    [InlineData(BatchTarget.SpecialLevelElements, 2, 2)]
    public async Task Initialize_SpecialLevelEnumeratesRequestedDepth(BatchTarget target, int level,
        int expectedCount)
    {
        string dir = workspace.Dir("special");
        workspace.WriteText("special/r.txt", "r");
        workspace.WriteText("special/l1/a.txt", "a");
        workspace.WriteText("special/l1/l2/b.txt", "b");
        var service = CreateService(dir, target);
        service.Config.Level = level;

        await service.InitializeAsync(CancellationToken.None);

        Assert.Equal(expectedCount, service.Files.Count);
    }

    [Fact]
    public async Task Initialize_SpecialLevelDirs_LevelTwoReturnsSecondLevelFiles()
    {
        string dir = workspace.Dir("special");
        workspace.WriteText("special/r.txt", "r");
        workspace.WriteText("special/l1/a.txt", "a");
        workspace.WriteText("special/l1/l2/b.txt", "b");
        var service = CreateService(dir, BatchTarget.SpecialLevelDirs);
        service.Config.Level = 2;

        await service.InitializeAsync(CancellationToken.None);

        Assert.Equal("a.txt", Assert.Single(service.Files).Name);
    }

    [Fact]
    public async Task Initialize_SpecialLevelFiles_LevelTwoReturnsSecondLevelDirectories()
    {
        string dir = workspace.Dir("special");
        workspace.WriteText("special/r.txt", "r");
        workspace.WriteText("special/l1/a.txt", "a");
        workspace.WriteText("special/l1/l2/b.txt", "b");
        var service = CreateService(dir, BatchTarget.SpecialLevelFiles);
        service.Config.Level = 2;

        await service.InitializeAsync(CancellationToken.None);

        var file = Assert.Single(service.Files);
        Assert.Equal("l2", file.Name);
        Assert.True(file.IsDir);
    }

    [Fact]
    public async Task Initialize_ReplacesPlaceholdersInArgumentsAndAutoCreateDir()
    {
        string dir = workspace.Dir("source");
        string filePath = workspace.WriteText("source/sub/a.txt", "hello");
        var service = CreateService(dir, BatchTarget.EachFiles);
        service.Config.Arguments =
            "--path <Path> --rel <RelPath> --name <Name> --ext <Ext> --len <Len> --dir <DirRelPath>";
        service.Config.AutoCreateDir = Path.Combine(workspace.PathOf("out"), "<DirRelPath>");

        await service.InitializeAsync(CancellationToken.None);

        var file = Assert.Single(service.Files);
        Assert.Equal(Path.GetFullPath(filePath), file.Path);
        Assert.Equal(
            $"--path {Path.GetFullPath(filePath)} --rel {Path.Combine("sub", "a.txt")} --name a --ext txt --len 5 --dir sub",
            file.CommandLine);
        Assert.Equal(Path.Combine(workspace.PathOf("out"), "sub"), file.AutoCreateDir);
    }

    [Fact]
    public async Task Initialize_ArgumentsWithoutPlaceholder_Throws()
    {
        string dir = workspace.Dir("source");
        workspace.WriteText("source/a.txt", "x");
        var service = CreateService(dir, BatchTarget.EachFiles);
        service.Config.Arguments = "echo no-placeholder";

        var exception = await Assert.ThrowsAnyAsync<Exception>(() => service.InitializeAsync(CancellationToken.None));

        Assert.Contains("命令行参数不包含需要替换的占位符", exception.Message);
    }

    [Fact]
    public async Task Initialize_AutoCreateDirWithoutPlaceholder_ShouldThrow()
    {
        string dir = workspace.Dir("source");
        workspace.WriteText("source/a.txt", "x");
        var service = CreateService(dir, BatchTarget.EachFiles);
        service.Config.AutoCreateDir = workspace.PathOf("out");

        var exception = await Assert.ThrowsAnyAsync<Exception>(() => service.InitializeAsync(CancellationToken.None));

        Assert.Contains("自动创建目录不包含需要替换的占位符", exception.Message);
    }

    [Fact]
    public async Task Initialize_EmptyDirectory_ProducesEmptyFileList()
    {
        string dir = workspace.Dir("empty");
        var service = CreateService(dir, BatchTarget.EachFiles);

        await service.InitializeAsync(CancellationToken.None);

        Assert.Empty(service.Files);
        Assert.Empty(service.GetInitializedFiles());
    }

    [Fact]
    public async Task Execute_NoCheckedFiles_DoesNotStartProcess()
    {
        string dir = workspace.Dir("source");
        string filePath = workspace.WriteText("source/a.txt", "x");
        var service = new BatchCommandLineService(appConfig)
        {
            Config = new BatchCommandLineConfig { Dir = dir, Program = "non-existent-program" },
            Files =
            [
                new BatchCommandLineFileInfo(new FileInfo(filePath), dir) { IsChecked = false },
            ],
        };

        await service.ExecuteAsync(CancellationToken.None);

        Assert.Equal(ProcessStatus.Ready, service.Files[0].Status);
    }

    private string CreateScopeTree()
    {
        string dir = workspace.Dir("scope");
        workspace.WriteText("scope/a.txt", "a");
        workspace.WriteText("scope/sub/b.txt", "b");
        workspace.WriteText("scope/sub/deep/c.txt", "c");
        workspace.Dir("scope/emptydir");
        workspace.Dir("scope/sub/emptydir2");
        return dir;
    }

    private BatchCommandLineService CreateService(string dir, BatchTarget target)
    {
        return new BatchCommandLineService(appConfig)
        {
            Config = new BatchCommandLineConfig
            {
                Dir = dir,
                Program = "cmd",
                Arguments = "echo <Name>",
                Target = target,
                Level = 1,
            },
        };
    }
}
