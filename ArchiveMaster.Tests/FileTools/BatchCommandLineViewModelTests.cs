using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Core.ViewModels;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;

namespace ArchiveMaster.Tests.FileTools;

public class BatchCommandLineViewModelTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly TestViewModelServices services;

    public BatchCommandLineViewModelTests()
    {
        services = new TestViewModelServices(workspace);
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public void SetProcess_WithSpace_SplitsProgramAndArguments()
    {
        var vm = CreateViewModel();
        vm.Config = new BatchCommandLineConfig();

        vm.SetProcessCommand.Execute("cmd /c echo hello world");

        Assert.Equal("cmd", vm.Config.Program);
        Assert.Equal("/c echo hello world", vm.Config.Arguments);
    }

    [Fact]
    public void SetProcess_WithoutSpace_SetsOnlyProgram()
    {
        var vm = CreateViewModel();
        vm.Config = new BatchCommandLineConfig();

        vm.SetProcessCommand.Execute("notepad.exe");

        Assert.Equal("notepad.exe", vm.Config.Program);
        Assert.Null(vm.Config.Arguments);
    }

    [Fact]
    public void OnConfigChanged_TogglesLevelsVisibilityWithTarget()
    {
        var vm = CreateViewModel();
        vm.Config = new BatchCommandLineConfig { Target = BatchTarget.EachFiles };
        vm.RaiseConfigChanged();

        Assert.False(vm.ShowLevels);

        vm.Config.Target = BatchTarget.SpecialLevelElements;
        Assert.True(vm.ShowLevels);

        vm.Config.Target = BatchTarget.EachDirs;
        Assert.False(vm.ShowLevels);
    }

    [Fact]
    public async Task Initialize_PopulatesFilesFromService()
    {
        string dir = workspace.Dir("source");
        workspace.WriteText("source/sub/a.txt", "hello");
        var vm = CreateViewModel();
        vm.Config = new BatchCommandLineConfig
        {
            Dir = dir,
            Program = "cmd",
            Arguments = "echo <Name>",
            Target = BatchTarget.EachFiles,
        };

        await vm.InitializeCommand.ExecuteAsync(null);

        var file = Assert.Single(vm.Files);
        Assert.Equal("echo a", file.CommandLine);
        Assert.Equal(TwoStepViewModelStatus.Initialized, vm.Status);
    }

    [Fact]
    public async Task Reset_ClearsFiles()
    {
        string dir = workspace.Dir("source");
        workspace.WriteText("source/a.txt", "x");
        var vm = CreateViewModel();
        vm.Config = new BatchCommandLineConfig
        {
            Dir = dir,
            Program = "cmd",
            Arguments = "echo <Name>",
            Target = BatchTarget.EachFiles,
        };
        await vm.InitializeCommand.ExecuteAsync(null);

        vm.ResetCommand.Execute(null);

        Assert.Null(vm.Files);
        Assert.Equal(TwoStepViewModelStatus.Ready, vm.Status);
    }

    [Fact]
    public async Task ConfigChanged_ResetsFilesAndStatusLikeOtherTools()
    {
        string dir = workspace.Dir("source");
        workspace.WriteText("source/a.txt", "x");
        var vm = CreateViewModel();
        vm.Config = new BatchCommandLineConfig
        {
            Dir = dir,
            Program = "cmd",
            Arguments = "echo <Name>",
            Target = BatchTarget.EachFiles,
        };
        await vm.InitializeCommand.ExecuteAsync(null);
        Assert.NotNull(vm.Files);

        vm.Config = new BatchCommandLineConfig { Target = BatchTarget.EachFiles };
        vm.RaiseConfigChanged();

        Assert.Null(vm.Files);
        Assert.Equal(TwoStepViewModelStatus.Ready, vm.Status);
    }

    private TestableViewModel CreateViewModel()
    {
        return new TestableViewModel(services.Services, services.AppConfig);
    }

    private sealed class TestableViewModel(ViewModelServices services, AppConfig appConfig)
        : BatchCommandLineViewModel(services)
    {
        protected override BatchCommandLineService CreateServiceImplement()
        {
            return new BatchCommandLineService(appConfig) { Config = Config };
        }

        public void RaiseConfigChanged()
        {
            OnConfigChanged();
        }
    }
}
