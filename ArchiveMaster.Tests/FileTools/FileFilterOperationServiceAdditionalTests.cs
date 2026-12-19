using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;

namespace ArchiveMaster.Tests.FileTools;

public class FileFilterOperationServiceAdditionalTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly AppConfig appConfig;

    public FileFilterOperationServiceAdditionalTests()
    {
        appConfig = TestAppConfig.Create(workspace);
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public async Task Initialize_FiltersByTimeRangeAndMaxLength()
    {
        string source = workspace.Dir("source");
        var t0 = new DateTime(2020, 1, 1, 10, 0, 0);
        var t1 = new DateTime(2020, 1, 2, 10, 0, 0);
        var t2 = new DateTime(2020, 1, 3, 10, 0, 0);
        File.SetLastWriteTime(workspace.WriteFile("source/old.bin", 3), t0);
        File.SetLastWriteTime(workspace.WriteFile("source/mid.bin", 10), t1);
        File.SetLastWriteTime(workspace.WriteFile("source/big.bin", 20), t1);
        File.SetLastWriteTime(workspace.WriteFile("source/new.bin", 10), t2);
        var service = CreateService(new FileFilterOperationConfig
        {
            SourceDirs = source,
            Type = FileFilterOperationType.Hash,
            EarliestTime = t1,
            LatestTime = t1,
            MaxLength = 15,
        });

        await service.InitializeAsync(CancellationToken.None);

        var file = Assert.Single(service.Files);
        Assert.Equal("mid.bin", file.Name);
    }

    [Fact]
    public async Task Initialize_FlattenWithOriginalNames_KeepsOnlyFileName()
    {
        string source = workspace.Dir("source");
        workspace.Dir("source/sub");
        workspace.WriteText("source/sub/a.txt", "content");
        var service = CreateService(new FileFilterOperationConfig
        {
            SourceDirs = source,
            TargetDir = workspace.Dir("target"),
            Type = FileFilterOperationType.Copy,
            TargetFileNameMode = FileFilterOperationTargetFileNameMode.FlattenWithOriginalNames,
        });

        await service.InitializeAsync(CancellationToken.None);

        Assert.Equal("a.txt", Assert.Single(service.Files).TargetPath);
    }

    [Fact]
    public async Task Copy_FlattenWithOriginalNames_CopiesToTargetDirectory()
    {
        string source = workspace.Dir("source");
        string target = workspace.Dir("target");
        workspace.Dir("source/sub");
        workspace.WriteText("source/sub/a.txt", "content");
        var service = CreateService(new FileFilterOperationConfig
        {
            SourceDirs = source,
            TargetDir = target,
            Type = FileFilterOperationType.Copy,
            TargetFileNameMode = FileFilterOperationTargetFileNameMode.FlattenWithOriginalNames,
        });

        await service.InitializeAsync(CancellationToken.None);
        await service.ExecuteAsync(CancellationToken.None);

        Assert.Equal("content", File.ReadAllText(Path.Combine(target, "a.txt")));
    }

    [Fact]
    public async Task HardLink_CreatesLinkSharingContentWithSource()
    {
        string source = workspace.Dir("source");
        string target = workspace.Dir("target");
        string sourceFile = workspace.WriteText("source/a.txt", "original");
        var service = CreateService(new FileFilterOperationConfig
        {
            SourceDirs = source,
            TargetDir = target,
            Type = FileFilterOperationType.HardLink,
        });

        await service.InitializeAsync(CancellationToken.None);
        await service.ExecuteAsync(CancellationToken.None);

        string targetFile = Path.Combine(target, "a.txt");
        Assert.True(File.Exists(targetFile));
        Assert.Equal("original", File.ReadAllText(targetFile));
        File.WriteAllText(targetFile, "changed");
        Assert.Equal("changed", File.ReadAllText(sourceFile));
    }

    [Fact]
    public async Task Execute_SkipsUncheckedFiles()
    {
        string source = workspace.Dir("source");
        string target = workspace.Dir("target");
        workspace.WriteText("source/a.txt", "a");
        workspace.WriteText("source/b.txt", "b");
        var service = CreateService(new FileFilterOperationConfig
        {
            SourceDirs = source,
            TargetDir = target,
            Type = FileFilterOperationType.Copy,
        });
        await service.InitializeAsync(CancellationToken.None);
        service.Files.Single(p => p.Name == "b.txt").IsChecked = false;

        await service.ExecuteAsync(CancellationToken.None);

        Assert.True(File.Exists(Path.Combine(target, "a.txt")));
        Assert.False(File.Exists(Path.Combine(target, "b.txt")));
    }

    private FileFilterOperationService CreateService(FileFilterOperationConfig config)
    {
        return new FileFilterOperationService(appConfig) { Config = config };
    }
}
