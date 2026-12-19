using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Tests.Core.ViewModels;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;

namespace ArchiveMaster.Tests.UI;

public class AiProvidersViewModelTests : IDisposable
{
    private readonly TempWorkspace workspace = new();
    private readonly GlobalStateScope globalState = new();
    private readonly GlobalConfigs globals;
    private readonly AiProvidersConfig originalAiProviders;
    private readonly TestViewModelServices host;

    public AiProvidersViewModelTests()
    {
        host = new TestViewModelServices(workspace);
        globals = GlobalConfigs.Instance;
        originalAiProviders = globals.AiProviders;
        globals.AiProviders = new AiProvidersConfig();
    }

    public void Dispose()
    {
        globals.AiProviders = originalAiProviders;
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public void ViewLoaded_EmptyConfig_AddsAndSelectsDefaultProvider()
    {
        globals.AiProviders.Providers.Clear();
        var vm = CreateViewModel();

        vm.ViewLoadedCommand.Execute(null);

        var provider = Assert.Single(vm.Providers);
        Assert.True(provider.IsDefault);
        Assert.Same(provider, vm.SelectedProvider);
        Assert.Equal("", provider.Name);
        Assert.Equal(AiProviderType.OpenAI, provider.Type);

        vm.ViewUnloadedCommand.Execute(null);

        var persisted = Assert.Single(globals.AiProviders.Providers);
        Assert.Equal("", persisted.Name);
        Assert.Equal(0, globals.AiProviders.CurrentProviderIndex);
    }

    [Fact]
    public void ViewLoaded_LoadsConfigAndSelectsCurrentProvider()
    {
        var config = globals.AiProviders;
        config.Providers.Clear();
        config.Providers.Add(new AiProviderConfig { Name = "A", Model = "ma", Url = "ua", Type = AiProviderType.Ollama });
        config.Providers.Add(new AiProviderConfig { Name = "B", Model = "mb", Url = "ub", Type = AiProviderType.OpenAI });
        config.Providers.Add(new AiProviderConfig { Name = "C", Model = "mc", Url = "uc", Type = AiProviderType.Ollama });
        config.CurrentProviderIndex = 1;
        var vm = CreateViewModel();

        vm.ViewLoadedCommand.Execute(null);

        Assert.Equal(["A", "B", "C"], vm.Providers.Select(p => p.Name));
        Assert.Equal([false, true, false], vm.Providers.Select(p => p.IsDefault));
        Assert.Same(vm.Providers[1], vm.SelectedProvider);
        Assert.Equal("mb", vm.SelectedProvider.Model);
        Assert.Equal("ub", vm.SelectedProvider.Url);
    }

    [Fact]
    public void ViewLoaded_OutOfRangeCurrentIndex_FallsBackToFirstProvider()
    {
        var config = globals.AiProviders;
        config.Providers.Clear();
        config.Providers.Add(new AiProviderConfig { Name = "A" });
        config.Providers.Add(new AiProviderConfig { Name = "B" });
        config.CurrentProviderIndex = 5;
        var vm = CreateViewModel();

        vm.ViewLoadedCommand.Execute(null);

        Assert.Equal([true, false], vm.Providers.Select(p => p.IsDefault));
        Assert.Same(vm.Providers[0], vm.SelectedProvider);
    }

    [Fact]
    public void AddProvider_AddsAndSelectsNewProvider()
    {
        var vm = CreateViewModel();
        vm.ViewLoadedCommand.Execute(null);
        var previousSelected = vm.SelectedProvider;

        vm.AddProviderCommand.Execute(null);

        Assert.Equal(2, vm.Providers.Count);
        Assert.NotSame(previousSelected, vm.SelectedProvider);
        Assert.Same(vm.Providers[^1], vm.SelectedProvider);
        Assert.False(vm.SelectedProvider.IsDefault);
    }

    [Fact]
    public void DeleteSelectedProvider_RemovesItAndSelectsFirstRemaining()
    {
        var config = globals.AiProviders;
        config.Providers.Clear();
        config.Providers.Add(new AiProviderConfig { Name = "A" });
        config.Providers.Add(new AiProviderConfig { Name = "B" });
        config.Providers.Add(new AiProviderConfig { Name = "C" });
        config.CurrentProviderIndex = 1;
        var vm = CreateViewModel();
        vm.ViewLoadedCommand.Execute(null);
        var removed = vm.SelectedProvider;

        vm.DeleteSelectedProviderCommand.Execute(null);

        Assert.Equal(2, vm.Providers.Count);
        Assert.DoesNotContain(removed, vm.Providers);
        Assert.Same(vm.Providers[0], vm.SelectedProvider);
    }

    [Fact]
    public void DeleteSelectedProvider_WithoutSelection_DoesNothing()
    {
        var vm = CreateViewModel();
        vm.ViewLoadedCommand.Execute(null);
        vm.SelectedProvider = null;

        vm.DeleteSelectedProviderCommand.Execute(null);

        Assert.Single(vm.Providers);
    }

    [Fact]
    public void MakeCurrent_UpdatesIndexAndDefaultFlags()
    {
        var config = globals.AiProviders;
        config.Providers.Clear();
        config.Providers.Add(new AiProviderConfig { Name = "A" });
        config.Providers.Add(new AiProviderConfig { Name = "B" });
        config.Providers.Add(new AiProviderConfig { Name = "C" });
        config.CurrentProviderIndex = 0;
        var vm = CreateViewModel();
        vm.ViewLoadedCommand.Execute(null);

        vm.MakeCurrentCommand.Execute(vm.Providers[2]);

        Assert.Equal(2, globals.AiProviders.CurrentProviderIndex);
        Assert.Equal([false, false, true], vm.Providers.Select(p => p.IsDefault));
    }

    [Fact]
    public void ViewUnloaded_PersistsEditsAndCurrentIndex()
    {
        var config = globals.AiProviders;
        config.Providers.Clear();
        config.Providers.Add(new AiProviderConfig { Name = "A", Model = "ma" });
        config.Providers.Add(new AiProviderConfig { Name = "B", Model = "mb" });
        config.CurrentProviderIndex = 0;
        var vm = CreateViewModel();
        vm.ViewLoadedCommand.Execute(null);
        vm.Providers[1].Name = "修改后的B";
        vm.Providers[1].Model = "新模型";
        vm.Providers[1].Url = "新地址";
        vm.MakeCurrentCommand.Execute(vm.Providers[1]);

        vm.ViewUnloadedCommand.Execute(null);

        Assert.Equal(2, globals.AiProviders.Providers.Count);
        Assert.Equal("A", globals.AiProviders.Providers[0].Name);
        Assert.Equal("修改后的B", globals.AiProviders.Providers[1].Name);
        Assert.Equal("新模型", globals.AiProviders.Providers[1].Model);
        Assert.Equal("新地址", globals.AiProviders.Providers[1].Url);
        Assert.Equal(1, globals.AiProviders.CurrentProviderIndex);
    }

    [Fact]
    public void DeleteSelectedDefaultProvider_ThenUnloaded_PersistsSelectedProviderAsCurrent()
    {
        var config = globals.AiProviders;
        config.Providers.Clear();
        config.Providers.Add(new AiProviderConfig { Name = "A" });
        config.Providers.Add(new AiProviderConfig { Name = "B" });
        config.Providers.Add(new AiProviderConfig { Name = "C" });
        config.CurrentProviderIndex = 1;
        var vm = CreateViewModel();
        vm.ViewLoadedCommand.Execute(null);
        Assert.Same(vm.Providers[1], vm.SelectedProvider);

        vm.DeleteSelectedProviderCommand.Execute(null);
        Assert.Same(vm.Providers[0], vm.SelectedProvider);
        vm.ViewUnloadedCommand.Execute(null);

        // 删除默认供应商后，界面选中的是剩下的第一个供应商；
        // 关闭设置时应把“当前供应商”持久化为它，而不是停留在旧索引指向的另一个供应商。
        Assert.Equal(0, globals.AiProviders.CurrentProviderIndex);
    }

    private AiProvidersViewModel CreateViewModel()
    {
        return new AiProvidersViewModel(host.Services);
    }
}
