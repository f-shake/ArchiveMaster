using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Core.ViewModels;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;

namespace ArchiveMaster.Tests.FileTools;

public class FileFilterOperationViewModelTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly TestViewModelServices services;

    public FileFilterOperationViewModelTests()
    {
        services = new TestViewModelServices(workspace);
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public async Task Initialize_DuplicateTargetNames_ShowsWarningWithDuplicatePath()
    {
        string source = CreateDuplicateNameSource();
        var vm = CreateViewModel();
        vm.Config = new FileFilterOperationConfig
        {
            SourceDirs = source,
            TargetDir = workspace.Dir("target"),
            Type = FileFilterOperationType.Copy,
            TargetFileNameMode = FileFilterOperationTargetFileNameMode.FlattenWithOriginalNames,
        };

        await vm.InitializeCommand.ExecuteAsync(null);

        Assert.Equal(2, vm.Files.Count);
        var dialog = Assert.Single(services.Dialog.WarningDialogs);
        Assert.Equal("存在重复目标文件", dialog.Title);
        Assert.Contains("存在1个重复的目标文件", dialog.Message);
        Assert.Contains("a.txt", dialog.Detail);
    }

    [Fact]
    public async Task Initialize_DeleteType_DoesNotCheckDuplicateTargetNames()
    {
        string source = CreateDuplicateNameSource();
        var vm = CreateViewModel();
        vm.Config = new FileFilterOperationConfig
        {
            SourceDirs = source,
            Type = FileFilterOperationType.Delete,
            TargetFileNameMode = FileFilterOperationTargetFileNameMode.FlattenWithOriginalNames,
        };

        await vm.InitializeCommand.ExecuteAsync(null);

        Assert.Equal(2, vm.Files.Count);
        Assert.Empty(services.Dialog.WarningDialogs);
    }

    [Fact]
    public async Task Initialize_UniqueTargetNames_DoesNotShowWarning()
    {
        string source = workspace.Dir("source");
        workspace.Dir("source/s1");
        workspace.Dir("source/s2");
        workspace.WriteText("source/s1/a.txt", "1");
        workspace.WriteText("source/s2/b.txt", "2");
        var vm = CreateViewModel();
        vm.Config = new FileFilterOperationConfig
        {
            SourceDirs = source,
            TargetDir = workspace.Dir("target"),
            Type = FileFilterOperationType.Copy,
            TargetFileNameMode = FileFilterOperationTargetFileNameMode.FlattenWithOriginalNames,
        };

        await vm.InitializeCommand.ExecuteAsync(null);

        Assert.Empty(services.Dialog.WarningDialogs);
    }

    [Fact]
    public async Task Reset_ClearsFiles()
    {
        string source = workspace.Dir("source");
        workspace.WriteText("source/a.txt", "1");
        var vm = CreateViewModel();
        vm.Config = new FileFilterOperationConfig
        {
            SourceDirs = source,
            TargetDir = workspace.Dir("target"),
            Type = FileFilterOperationType.Copy,
        };
        await vm.InitializeCommand.ExecuteAsync(null);

        vm.ResetCommand.Execute(null);

        Assert.Null(vm.Files);
        Assert.Equal(TwoStepViewModelStatus.Ready, vm.Status);
    }

    private string CreateDuplicateNameSource()
    {
        string source = workspace.Dir("source");
        workspace.Dir("source/s1");
        workspace.Dir("source/s2");
        workspace.WriteText("source/s1/a.txt", "1");
        workspace.WriteText("source/s2/a.txt", "2");
        return source;
    }

    private TestableViewModel CreateViewModel()
    {
        return new TestableViewModel(services.Services, services.AppConfig);
    }

    private sealed class TestableViewModel(ViewModelServices services, AppConfig appConfig)
        : FileFilterOperationViewModel(services)
    {
        protected override FileFilterOperationService CreateServiceImplement()
        {
            return new FileFilterOperationService(appConfig) { Config = Config };
        }
    }
}
