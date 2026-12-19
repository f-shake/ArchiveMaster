using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Core.ViewModels;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;

namespace ArchiveMaster.Tests.FileTools;

public class DirStructureCloneViewModelTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly TestViewModelServices services;

    public DirStructureCloneViewModelTests()
    {
        services = new TestViewModelServices(workspace);
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public async Task Initialize_PopulatesTreeFilesFromRoot()
    {
        string source = workspace.Dir("source");
        workspace.Dir("source/sub");
        workspace.WriteText("source/root.txt", "root");
        workspace.WriteText("source/sub/a.txt", "a");
        var vm = new TestableViewModel(services.Services, services.AppConfig);
        vm.Config = new DirStructureCloneConfig
        {
            SourceDirOrFile = source,
            TargetDirOrFile = workspace.PathOf("structure.json"),
            ExportStructureFile = true,
        };

        await vm.InitializeCommand.ExecuteAsync(null);

        Assert.NotNull(vm.TreeFiles);
        Assert.Equal(2, vm.TreeFiles.Count);
        Assert.Contains(vm.TreeFiles, file => file.Name == "sub" && file.IsDir);
        Assert.Contains(vm.TreeFiles, file => file.Name == "root.txt" && !file.IsDir);
        Assert.Equal(TwoStepViewModelStatus.Initialized, vm.Status);
    }

    [Fact]
    public async Task Reset_ClearsTreeFiles()
    {
        string source = workspace.Dir("source");
        workspace.WriteText("source/root.txt", "root");
        var vm = new TestableViewModel(services.Services, services.AppConfig);
        vm.Config = new DirStructureCloneConfig
        {
            SourceDirOrFile = source,
            TargetDirOrFile = workspace.PathOf("structure.json"),
            ExportStructureFile = true,
        };
        await vm.InitializeCommand.ExecuteAsync(null);

        vm.ResetCommand.Execute(null);

        Assert.Null(vm.TreeFiles);
        Assert.Equal(TwoStepViewModelStatus.Ready, vm.Status);
    }

    [Fact]
    public void OnCurrentConfigChanged_ResetsFieldsAndUnsubscribesOldConfig()
    {
        var vm = new TestableViewModel(services.Services, services.AppConfig);
        var oldConfig = new DirStructureCloneConfig
        {
            SourceDirOrFile = "old-source",
            TargetDirOrFile = "old-target",
        };
        var newConfig = new DirStructureCloneConfig
        {
            SourceDirOrFile = "new-source",
            TargetDirOrFile = "new-target",
        };
        vm.Config = newConfig;
        vm.RaiseCurrentConfigChanged(oldConfig, newConfig);

        newConfig.InputStructureFile = true;

        Assert.Null(newConfig.SourceDirOrFile);

        newConfig.SourceDirOrFile = "new-source-2";
        newConfig.ExportStructureFile = true;

        Assert.Null(newConfig.TargetDirOrFile);

        newConfig.SourceDirOrFile = "new-source-3";
        oldConfig.InputStructureFile = true;

        Assert.Equal("new-source-3", newConfig.SourceDirOrFile);
        Assert.Equal("old-source", oldConfig.SourceDirOrFile);
    }

    [Fact]
    public void OnCurrentConfigChanged_WithNullNewConfig_DoesNotThrow()
    {
        var vm = new TestableViewModel(services.Services, services.AppConfig);
        var oldConfig = new DirStructureCloneConfig { SourceDirOrFile = "old-source" };

        vm.RaiseCurrentConfigChanged(oldConfig, null);

        oldConfig.InputStructureFile = true;
        Assert.Equal("old-source", oldConfig.SourceDirOrFile);
    }

    private sealed class TestableViewModel(ViewModelServices services, AppConfig appConfig)
        : DirStructureCloneViewModel(services)
    {
        protected override DirStructureCloneService CreateServiceImplement()
        {
            return new DirStructureCloneService(appConfig) { Config = Config };
        }

        public void RaiseCurrentConfigChanged(DirStructureCloneConfig oldConfig, DirStructureCloneConfig newConfig)
        {
            OnCurrentConfigChanged(oldConfig, newConfig);
        }
    }
}
