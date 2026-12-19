using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels.FileSystem;

namespace ArchiveMaster.Tests.FileTools;

public class DirStructureCloneServiceAdditionalTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly AppConfig appConfig;

    public DirStructureCloneServiceAdditionalTests()
    {
        appConfig = TestAppConfig.Create(workspace);
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public async Task Execute_Import_CreatesSparseFilesIncludingZeroLengthFile()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string source = workspace.Dir("source");
        workspace.Dir("source/sub");
        workspace.WriteText("source/sub/a.txt", "hello");
        workspace.WriteBytes("source/empty.bin", []);
        string json = await ExportAsync(source);
        string target = workspace.Dir("target");
        var import = new DirStructureCloneService(appConfig)
        {
            Config = new DirStructureCloneConfig
            {
                SourceDirOrFile = json,
                InputStructureFile = true,
                TargetDirOrFile = target,
            },
        };

        await import.InitializeAsync(CancellationToken.None);
        var files = import.GetInitializedFiles().ToList();
        await import.ExecuteAsync(CancellationToken.None);

        Assert.Equal(2, files.Count);
        Assert.All(files, file => Assert.Equal(ProcessStatus.Success, file.Status));
        Assert.Equal(5L, new FileInfo(Path.Combine(target, "sub", "a.txt")).Length);
        Assert.Equal(0L, new FileInfo(Path.Combine(target, "empty.bin")).Length);
    }

    [Fact]
    public async Task Execute_Import_DoesNotOverwriteExistingTargetFile()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string source = workspace.Dir("source");
        workspace.Dir("source/sub");
        workspace.WriteText("source/sub/a.txt", "hello");
        string json = await ExportAsync(source);
        string target = workspace.Dir("target");
        workspace.Dir("target/sub");
        string existing = workspace.WriteText("target/sub/a.txt", "keep");
        var import = new DirStructureCloneService(appConfig)
        {
            Config = new DirStructureCloneConfig
            {
                SourceDirOrFile = json,
                InputStructureFile = true,
                TargetDirOrFile = target,
            },
        };

        await import.InitializeAsync(CancellationToken.None);
        await import.ExecuteAsync(CancellationToken.None);

        var file = Assert.Single(import.GetInitializedFiles());
        Assert.Equal(ProcessStatus.Error, file.Status);
        Assert.Contains("目标文件已存在", file.Message);
        Assert.Equal("keep", File.ReadAllText(existing));
    }

    [Fact]
    public async Task Execute_Import_RejectsRelativePathEscapingTargetDirectory()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string origin = workspace.Dir("origin");
        var tree = TreeDirInfo.CreateEmptyTree();
        tree.AddFile(new SimpleFileInfo(Path.Combine("..", "evil.txt"), origin));
        string json = workspace.PathOf("evil.json");
        await File.WriteAllTextAsync(json, tree.ToJson(), TestContext.Current.CancellationToken);
        string target = workspace.Dir("target");
        var import = new DirStructureCloneService(appConfig)
        {
            Config = new DirStructureCloneConfig
            {
                SourceDirOrFile = json,
                InputStructureFile = true,
                TargetDirOrFile = target,
            },
        };

        await import.InitializeAsync(CancellationToken.None);
        await import.ExecuteAsync(CancellationToken.None);

        var file = Assert.Single(import.GetInitializedFiles());
        Assert.Equal(ProcessStatus.Error, file.Status);
        Assert.Contains("不合法", file.Message);
        Assert.False(File.Exists(workspace.PathOf("evil.txt")));
    }

    private async Task<string> ExportAsync(string source)
    {
        string json = workspace.PathOf("structure.json");
        var export = new DirStructureCloneService(appConfig)
        {
            Config = new DirStructureCloneConfig
            {
                SourceDirOrFile = source,
                TargetDirOrFile = json,
                ExportStructureFile = true,
            },
        };
        await export.InitializeAsync(CancellationToken.None);
        await export.ExecuteAsync(CancellationToken.None);
        return json;
    }
}
