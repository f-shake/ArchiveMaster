using ArchiveMaster.Platforms;
using ArchiveMaster.Tests.Core.ViewModels;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;

namespace ArchiveMaster.Tests.UI;

public class MainViewModelTests : IDisposable
{
    private readonly TempWorkspace workspace = new();
    private readonly TestViewModelServices host;

    public MainViewModelTests()
    {
        host = new TestViewModelServices(workspace);
    }

    public void Dispose()
    {
        workspace.Dispose();
    }

    [Fact]
    public void Constructor_CopiesModuleGroups()
    {
        var vm = new MainViewModel(host.Services);

        Assert.Equal(Initializer.Views, vm.PanelGroups);
        Assert.Null(vm.BackCommandService);
        Assert.False(vm.IsProgressRingOverlayActive);
        Assert.False(vm.ScrollViewBringIntoViewOnFocusChange);
    }

    [Fact]
    public void Constructor_WithBackService_RegistersBackAction()
    {
        var backService = new FakeBackCommandService();

        var vm = new MainViewModel(host.Services, backService);

        Assert.Same(backService, vm.BackCommandService);
        Assert.Equal(1, backService.RegisterCount);
        Assert.NotNull(backService.BackAction);
        Assert.False(backService.BackAction());
    }

    [Fact]
    public void ScrollViewKeyDown_SetsBringIntoViewFlag()
    {
        var vm = new MainViewModel(host.Services);
        var notified = new List<string>();
        vm.PropertyChanged += (_, e) => notified.Add(e.PropertyName);

        vm.ScrollViewKeyDownCommand.Execute(null);

        Assert.True(vm.ScrollViewBringIntoViewOnFocusChange);
        Assert.Contains(nameof(vm.ScrollViewBringIntoViewOnFocusChange), notified);
    }

    // OpenMasterPasswordDialog/OpenSettingDialog 依赖 HostServices 与 Avalonia 对话框实例，
    // 测试中不初始化全局宿主，故这两个命令未覆盖，见 findings。

    private sealed class FakeBackCommandService : IBackCommandService
    {
        public Func<bool> BackAction { get; private set; }

        public int RegisterCount { get; private set; }

        public void RegisterBackCommand(Func<bool> backAction)
        {
            BackAction = backAction;
            RegisterCount++;
        }
    }
}
