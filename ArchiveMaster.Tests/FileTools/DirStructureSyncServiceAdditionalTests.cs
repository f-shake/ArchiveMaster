using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;

namespace ArchiveMaster.Tests.FileTools;

public class DirStructureSyncServiceAdditionalTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly AppConfig appConfig;

    public DirStructureSyncServiceAdditionalTests()
    {
        appConfig = TestAppConfig.Create(workspace);
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public async Task Initialize_FileAtTemplateRelativePath_GoesToRightPositionFiles()
    {
        string template = workspace.Dir("template");
        string source = workspace.Dir("source");
        workspace.Dir("template/sub");
        workspace.Dir("source/sub");
        workspace.WriteText("template/sub/a.txt", "content");
        workspace.WriteText("source/sub/a.txt", "content");
        var service = CreateService(template, source, compareName: true);

        await service.InitializeAsync(CancellationToken.None);

        Assert.Single(service.RightPositionFiles);
        Assert.Empty(service.WrongPositionFiles);
        Assert.True(service.RightPositionFiles[0].RightPosition);
    }

    [Fact]
    public async Task Initialize_NoMatchingTemplate_ProducesEmptyResults()
    {
        string template = workspace.Dir("template");
        string source = workspace.Dir("source");
        workspace.WriteText("template/a.txt", "a");
        workspace.WriteText("source/b.txt", "b");
        var service = CreateService(template, source, compareName: true);

        await service.InitializeAsync(CancellationToken.None);

        Assert.Empty(service.RightPositionFiles);
        Assert.Empty(service.WrongPositionFiles);
        Assert.Empty(service.GetInitializedFiles());
    }

    [Fact]
    public async Task Initialize_MultipleMatchesWithoutRightPosition_AllMarkedMultiple()
    {
        string template = workspace.Dir("template");
        string source = workspace.Dir("source");
        workspace.Dir("template/sub");
        workspace.Dir("template/other");
        workspace.Dir("source/wrong");
        workspace.WriteText("template/sub/dup.txt", "dup");
        workspace.WriteText("template/other/dup.txt", "dup");
        workspace.WriteText("source/wrong/dup.txt", "dup");
        var service = CreateService(template, source, compareName: true);

        await service.InitializeAsync(CancellationToken.None);

        Assert.Empty(service.RightPositionFiles);
        Assert.Equal(2, service.WrongPositionFiles.Count);
        Assert.All(service.WrongPositionFiles, file => Assert.True(file.MultipleMatches));
    }

    [Fact]
    public async Task Initialize_OneRightAmongMultipleMatches_WarnsWrongDuplicate()
    {
        string template = workspace.Dir("template");
        string source = workspace.Dir("source");
        workspace.Dir("template/sub");
        workspace.Dir("template/other");
        workspace.Dir("source/sub");
        workspace.WriteText("template/sub/dup.txt", "dup");
        workspace.WriteText("template/other/dup.txt", "dup");
        workspace.WriteText("source/sub/dup.txt", "dup");
        var service = CreateService(template, source, compareName: true);

        await service.InitializeAsync(CancellationToken.None);

        var right = Assert.Single(service.RightPositionFiles);
        var wrong = Assert.Single(service.WrongPositionFiles);
        Assert.True(right.RightPosition);
        Assert.True(right.MultipleMatches);
        Assert.False(wrong.RightPosition);
        Assert.True(wrong.MultipleMatches);
        Assert.Equal(ProcessStatus.Warn, wrong.Status);
        Assert.Contains("位置正确的匹配", wrong.Message);
    }

    [Fact]
    public async Task Initialize_CompareTime_UsesToleranceInSeconds()
    {
        string template = workspace.Dir("template");
        string source = workspace.Dir("source");
        var time = new DateTime(2020, 1, 2, 3, 4, 5);
        string templateFile = workspace.WriteText("template/t.txt", "t");
        string sourceFile = workspace.WriteText("source/s.txt", "s");
        File.SetLastWriteTime(templateFile, time);
        File.SetLastWriteTime(sourceFile, time.AddSeconds(1));
        var service = new DirStructureSyncService(appConfig)
        {
            Config = new DirStructureSyncConfig
            {
                TemplateDir = template,
                SourceDir = source,
                TargetDir = workspace.Dir("target"),
                CompareTime = true,
                MaxTimeToleranceSecond = 1,
            },
        };

        await service.InitializeAsync(CancellationToken.None);

        var file = Assert.Single(service.WrongPositionFiles);
        Assert.Equal("s.txt", file.Name);
    }

    [Fact]
    public async Task Execute_AfterInitializeWithoutViewModelSetter_CopiesWrongPositionFile()
    {
        string template = workspace.Dir("template");
        string source = workspace.Dir("source");
        workspace.Dir("template/sub");
        workspace.Dir("source/wrong");
        workspace.WriteText("template/sub/a.txt", "content");
        workspace.WriteText("source/wrong/a.txt", "content");
        var service = CreateService(template, source, compareName: true);

        await service.InitializeAsync(CancellationToken.None);
        await service.ExecuteAsync(CancellationToken.None);

        Assert.True(File.Exists(Path.Combine(workspace.PathOf("target"), "sub", "a.txt")));
    }

    [Fact]
    public async Task Execute_UncheckedWrongPositionFile_IsNotCopied()
    {
        string template = workspace.Dir("template");
        string source = workspace.Dir("source");
        workspace.Dir("template/sub");
        workspace.Dir("source/wrong");
        workspace.WriteText("template/sub/a.txt", "content");
        string sourceFile = workspace.WriteText("source/wrong/a.txt", "content");
        var service = CreateService(template, source, compareName: true);

        await service.InitializeAsync(CancellationToken.None);
        Assert.Single(service.WrongPositionFiles).IsChecked = false;
        await service.ExecuteAsync(CancellationToken.None);

        Assert.True(File.Exists(sourceFile));
        Assert.False(File.Exists(Path.Combine(workspace.PathOf("target"), "sub", "a.txt")));
    }

    [Fact]
    public async Task Execute_Move_MovesWrongPositionFileIntoPlace()
    {
        string template = workspace.Dir("template");
        string source = workspace.Dir("source");
        string target = workspace.Dir("target");
        workspace.Dir("template/sub");
        workspace.Dir("source/wrong");
        workspace.WriteText("template/sub/a.txt", "content");
        string sourceFile = workspace.WriteText("source/wrong/a.txt", "content");
        var service = CreateService(template, source, compareName: true);
        service.Config.Copy = false;
        await service.InitializeAsync(CancellationToken.None);
        service.ExecutingFiles = service.WrongPositionFiles;

        await service.ExecuteAsync(CancellationToken.None);

        Assert.False(File.Exists(sourceFile));
        Assert.True(File.Exists(Path.Combine(target, "sub", "a.txt")));
    }

    private DirStructureSyncService CreateService(string template, string source, bool compareName)
    {
        return new DirStructureSyncService(appConfig)
        {
            Config = new DirStructureSyncConfig
            {
                TemplateDir = template,
                SourceDir = source,
                TargetDir = workspace.Dir("target"),
                CompareName = compareName,
                Copy = true,
            },
        };
    }
}
