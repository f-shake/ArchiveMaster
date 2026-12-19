using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Core.ViewModels;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;

namespace ArchiveMaster.Tests.FileTools;

public class DirStructureSyncViewModelTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly TestViewModelServices services;

    public DirStructureSyncViewModelTests()
    {
        services = new TestViewModelServices(workspace);
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public async Task Initialize_DefaultListHidesRightPositionAndMultipleMatchesShown()
    {
        var vm = await CreateInitializedViewModelAsync();

        Assert.False(vm.DisplayRightPosition);
        Assert.True(vm.DisplayMultipleMatches);
        Assert.Equal(2, vm.Files.Count);
        Assert.Equal(2, vm.FilesCount);
        Assert.Equal(2, vm.CheckedFilesCount);
        Assert.DoesNotContain(vm.Files, file => file.RightPosition);
        Assert.Equal(TwoStepViewModelStatus.Initialized, vm.Status);
    }

    [Fact]
    public async Task DisplayRightPositionChanged_IncludesRightPositionFiles()
    {
        var vm = await CreateInitializedViewModelAsync();

        vm.DisplayRightPosition = true;

        Assert.Equal(4, vm.Files.Count);
        Assert.Equal(4, vm.FilesCount);
        Assert.Equal(4, vm.CheckedFilesCount);
        Assert.Contains(vm.Files, file => file.RightPosition);
    }

    [Fact]
    public async Task DisplayMultipleMatchesChanged_ExcludesMultipleMatches()
    {
        var vm = await CreateInitializedViewModelAsync();
        vm.DisplayRightPosition = true;

        vm.DisplayMultipleMatches = false;

        Assert.Equal(2, vm.Files.Count);
        Assert.Equal(2, vm.FilesCount);
        Assert.All(vm.Files, file => Assert.False(file.MultipleMatches));
    }

    [Fact]
    public async Task CheckedFilesCount_ReflectsUncheckedFilesAfterRefresh()
    {
        var vm = await CreateInitializedViewModelAsync();
        vm.Files[0].IsChecked = false;

        vm.DisplayRightPosition = true;

        Assert.Equal(4, vm.FilesCount);
        Assert.Equal(3, vm.CheckedFilesCount);
    }

    [Fact]
    public async Task SelectAllCommand_ChecksEveryFile()
    {
        var vm = await CreateInitializedViewModelAsync();
        foreach (var file in vm.Files)
        {
            file.IsChecked = false;
        }

        vm.SelectAllCommand.Execute(null);

        Assert.All(vm.Files, file => Assert.True(file.IsChecked));
        Assert.Equal(vm.Files.Count, vm.CheckedFilesCount);
    }

    [Fact]
    public async Task SelectNoneCommand_ShouldUncheckEveryFile()
    {
        var vm = await CreateInitializedViewModelAsync();
        foreach (var file in vm.Files)
        {
            file.IsChecked = false;
        }

        vm.SelectNoneCommand.Execute(null);

        Assert.All(vm.Files, file => Assert.False(file.IsChecked));
        Assert.Equal(0, vm.CheckedFilesCount);
    }

    [Fact]
    public async Task CheckedFilesCount_TracksIndividualCheckboxChanges()
    {
        var vm = await CreateInitializedViewModelAsync();

        vm.Files[0].IsChecked = false;
        Assert.Equal(vm.Files.Count - 1, vm.CheckedFilesCount);

        vm.Files[0].IsChecked = true;
        Assert.Equal(vm.Files.Count, vm.CheckedFilesCount);
    }

    [Fact]
    public async Task ResetCommand_ClearsFilesAndCounts()
    {
        var vm = await CreateInitializedViewModelAsync();

        vm.ResetCommand.Execute(null);

        Assert.Null(vm.Files);
        Assert.Equal(0, vm.FilesCount);
        Assert.Equal(0, vm.CheckedFilesCount);
        Assert.Equal(TwoStepViewModelStatus.Ready, vm.Status);
    }

    private async Task<TestableViewModel> CreateInitializedViewModelAsync()
    {
        string template = workspace.Dir("template");
        string source = workspace.Dir("source");
        workspace.Dir("template/sub");
        workspace.Dir("template/other");
        workspace.Dir("source/sub");
        workspace.Dir("source/wrong");
        workspace.WriteText("template/sub/b.txt", "bb");
        workspace.WriteText("source/sub/b.txt", "bb");
        workspace.WriteText("template/sub/a.txt", "aa");
        workspace.WriteText("source/wrong/a.txt", "aa");
        workspace.WriteText("template/sub/dup.txt", "dup");
        workspace.WriteText("template/other/dup.txt", "dup");
        workspace.WriteText("source/sub/dup.txt", "dup");
        var vm = new TestableViewModel(services.Services, services.AppConfig);
        vm.Config = new DirStructureSyncConfig
        {
            TemplateDir = template,
            SourceDir = source,
            TargetDir = workspace.Dir("target"),
            CompareName = true,
            Copy = true,
        };

        await vm.InitializeCommand.ExecuteAsync(null);

        return vm;
    }

    private sealed class TestableViewModel(ViewModelServices services, AppConfig appConfig)
        : DirStructureSyncViewModel(services)
    {
        protected override DirStructureSyncService CreateServiceImplement()
        {
            return new DirStructureSyncService(appConfig) { Config = Config };
        }
    }
}
