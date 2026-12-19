using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Core.ViewModels;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;

namespace ArchiveMaster.Tests.FileTools;

public class RenameViewModelTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly TestViewModelServices services;

    public RenameViewModelTests()
    {
        services = new TestViewModelServices(workspace);
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public async Task Initialize_ShowsOnlyMatchedFilesByDefaultAndCountsAll()
    {
        string dir = CreateSource();
        var vm = CreateViewModel();
        vm.Config = CreateConfig(dir);
        await vm.InitializeCommand.ExecuteAsync(null);

        Assert.Equal(2, vm.TotalCount);
        Assert.Equal(1, vm.MatchedCount);
        var file = Assert.Single(vm.Files);
        Assert.Equal("abc.txt", file.Name);
        Assert.True(file.IsMatched);

        vm.ShowMatchedOnly = false;

        Assert.Equal(2, vm.Files.Count);
    }

    [Fact]
    public async Task Initialize_WhenShowMatchedOnlyFalse_IncludesUnmatchedFiles()
    {
        string dir = CreateSource();
        var vm = CreateViewModel();
        vm.ShowMatchedOnly = false;
        vm.Config = CreateConfig(dir);

        await vm.InitializeCommand.ExecuteAsync(null);

        Assert.Equal(2, vm.Files.Count);
        Assert.Contains(vm.Files, file => !file.IsMatched);
    }

    [Fact]
    public async Task Execute_DeclinedWithdrawal_RenamesButKeepsAutomaticMode()
    {
        string dir = CreateSource();
        services.Dialog.YesNoResult = false;
        var vm = CreateViewModel();
        vm.Config = CreateConfig(dir);
        await vm.InitializeCommand.ExecuteAsync(null);

        await vm.ExecuteCommand.ExecuteAsync(null);

        Assert.True(File.Exists(Path.Combine(dir, "xyz.txt")));
        Assert.False(File.Exists(Path.Combine(dir, "abc.txt")));
        Assert.False(vm.Config.Manual);
        var dialog = Assert.Single(services.Dialog.YesNoDialogs);
        Assert.Equal("重命名完成，请检查结果", dialog.Title);
    }

    [Fact]
    public async Task Execute_AcceptedWithdrawal_RebuildsManualReverseMapping()
    {
        string dir = CreateSource();
        services.Dialog.YesNoResult = true;
        var vm = CreateViewModel();
        vm.Config = CreateConfig(dir);
        await vm.InitializeCommand.ExecuteAsync(null);

        await vm.ExecuteCommand.ExecuteAsync(null);

        Assert.True(vm.Config.Manual);
        Assert.Equal($"{Path.Combine(dir, "xyz.txt")}\tabc.txt", vm.Config.ManualMaps);
        Assert.True(File.Exists(Path.Combine(dir, "xyz.txt")));
        var planned = Assert.Single(vm.Files);
        Assert.Equal("xyz.txt", planned.Name);
        Assert.Equal("abc.txt", planned.NewName);
        Assert.True(planned.IsMatched);
    }

    [Fact]
    public async Task ResetCommand_ClearsFilesAndCounts()
    {
        string dir = CreateSource();
        var vm = CreateViewModel();
        vm.Config = CreateConfig(dir);
        await vm.InitializeCommand.ExecuteAsync(null);

        vm.ResetCommand.Execute(null);

        Assert.Null(vm.Files);
        Assert.Equal(0, vm.TotalCount);
        Assert.Equal(0, vm.MatchedCount);
        Assert.Equal(TwoStepViewModelStatus.Ready, vm.Status);
    }

    [Fact]
    public void ShowMatchedOnlyChanged_BeforeInitialize_DoesNotThrow()
    {
        var vm = CreateViewModel();

        vm.ShowMatchedOnly = false;

        Assert.False(vm.ShowMatchedOnly);
    }

    private string CreateSource()
    {
        string dir = workspace.Dir("source");
        workspace.WriteText("source/abc.txt", "x");
        workspace.WriteText("source/other.txt", "y");
        return dir;
    }

    private static RenameConfig CreateConfig(string dir)
    {
        return new RenameConfig
        {
            Dir = dir,
            SearchPattern = "abc",
            ReplacePattern = "xyz",
            RenameMode = RenameMode.ReplaceMatched,
            SearchMode = SearchMode.EqualWithName,
            IncludeSubDirs = false,
        };
    }

    private TestableViewModel CreateViewModel()
    {
        return new TestableViewModel(services.Services, services.AppConfig);
    }

    private sealed class TestableViewModel(ViewModelServices services, AppConfig appConfig)
        : RenameViewModel(services)
    {
        protected override RenameService CreateServiceImplement()
        {
            return new RenameService(appConfig) { Config = Config };
        }
    }
}
