using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Tests.Core.ViewModels;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;

namespace ArchiveMaster.Tests.UI;

public class SettingViewModelTests : IDisposable
{
    private readonly TempWorkspace workspace = new();
    private readonly GlobalStateScope globalState = new();
    private readonly GlobalConfigs globals;
    private readonly AiProvidersConfig originalAiProviders;
    private readonly TestViewModelServices host;

    public SettingViewModelTests()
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
    public void OnSettingPanelOpened_LoadsProviders()
    {
        globals.AiProviders.Providers.Clear();
        globals.AiProviders.Providers.Add(new AiProviderConfig { Name = "供应商", Model = "m" });
        var (vm, aiVm) = CreateViewModels();

        vm.OnSettingPanelOpened();

        Assert.Single(aiVm.Providers);
        Assert.Equal("供应商", aiVm.Providers[0].Name);
        Assert.Same(aiVm, vm.AiProvidersViewModel);
        Assert.Same(host.Services, vm.Services);
        Assert.Same(GlobalConfigs.Instance, vm.Configs);
    }

    [Fact]
    public void OnSettingPanelClosing_OtherDeleteMode_DoesNotValidateFolderButUnloadsProviders()
    {
        globals.DeleteMode = DeleteMode.DeleteDirectly;
        globals.SpecialDeleteFolderName = "";
        globals.AiProviders.Providers.Clear();
        globals.AiProviders.Providers.Add(new AiProviderConfig { Name = "原供应商" });
        var (vm, aiVm) = CreateViewModels();
        vm.OnSettingPanelOpened();
        aiVm.AddProviderCommand.Execute(null);

        bool result = vm.OnSettingPanelClosing();

        Assert.True(result);
        Assert.Empty(host.Dialog.ErrorDialogs);
        Assert.Equal(2, globals.AiProviders.Providers.Count);
    }

    [Fact]
    public void OnSettingPanelClosing_MoveToSpecialFolderWithoutName_RejectsAndSkipsUnload()
    {
        globals.DeleteMode = DeleteMode.MoveToSpecialFolder;
        globals.SpecialDeleteFolderName = "  ";
        globals.AiProviders.Providers.Clear();
        globals.AiProviders.Providers.Add(new AiProviderConfig { Name = "原供应商" });
        var (vm, aiVm) = CreateViewModels();
        vm.OnSettingPanelOpened();
        aiVm.AddProviderCommand.Execute(null);

        bool result = vm.OnSettingPanelClosing();

        Assert.False(result);
        var error = Assert.Single(host.Dialog.ErrorDialogs);
        Assert.Equal("未指定删除文件夹", error.Title);
        Assert.Equal("请指定删除文件夹", error.Message);
        Assert.Single(globals.AiProviders.Providers);
    }

    [Fact]
    public void OnSettingPanelClosing_MoveToSpecialFolderWithInvalidChar_RejectsAndReportsChars()
    {
        char invalidChar = Path.GetInvalidPathChars().First();
        string invalidName = $"目录{invalidChar}非法";
        globals.DeleteMode = DeleteMode.MoveToSpecialFolder;
        globals.SpecialDeleteFolderName = invalidName;
        globals.AiProviders.Providers.Clear();
        globals.AiProviders.Providers.Add(new AiProviderConfig { Name = "原供应商" });
        var (vm, aiVm) = CreateViewModels();
        vm.OnSettingPanelOpened();
        aiVm.AddProviderCommand.Execute(null);

        bool result = vm.OnSettingPanelClosing();

        Assert.False(result);
        var error = Assert.Single(host.Dialog.ErrorDialogs);
        Assert.Equal("文件夹名称包含非法字符", error.Title);
        Assert.Equal("文件夹名称包含非法字符，请修改后再保存", error.Message);
        Assert.Contains("非法字符包括：", error.Detail);
        Assert.Contains(invalidChar.ToString(), error.Detail);
        Assert.Single(globals.AiProviders.Providers);
    }

    [Fact]
    public void OnSettingPanelClosing_MoveToSpecialFolderWithValidName_AcceptsAndUnloads()
    {
        globals.DeleteMode = DeleteMode.MoveToSpecialFolder;
        globals.SpecialDeleteFolderName = "ArchiveMaster回收站";
        globals.AiProviders.Providers.Clear();
        globals.AiProviders.Providers.Add(new AiProviderConfig { Name = "原供应商" });
        var (vm, aiVm) = CreateViewModels();
        vm.OnSettingPanelOpened();
        aiVm.AddProviderCommand.Execute(null);

        bool result = vm.OnSettingPanelClosing();

        Assert.True(result);
        Assert.Empty(host.Dialog.ErrorDialogs);
        Assert.Equal(2, globals.AiProviders.Providers.Count);
    }

    [Fact]
    public async Task ExportConfigs_SavesToPickedPathAndShowsOk()
    {
        string exportPath = workspace.PathOf("export.amcfg");
        host.StorageProvider.SavePath = exportPath;
        var (vm, _) = CreateViewModels();

        await vm.ExportConfigsCommand.ExecuteAsync(null);

        Assert.True(File.Exists(exportPath));
        var builder = host.StorageProvider.LastBuilder;
        Assert.Contains("ArchiveMaster配置", builder.FilterNames);
        Assert.Contains("amcfg", builder.FilterExtensions);
        Assert.StartsWith("ArchiveMaster配置（", builder.LastSuggestedFileName);
        Assert.EndsWith("）", builder.LastSuggestedFileName);
        var ok = Assert.Single(host.Dialog.OkDialogs);
        Assert.Equal("配置已导出", ok.Title);
        Assert.Equal($"配置已导出到{exportPath}", ok.Message);
        Assert.Empty(host.Dialog.ErrorDialogs);
    }

    [Fact]
    public async Task ExportConfigs_Cancelled_DoesNothing()
    {
        host.StorageProvider.SavePath = null;
        var (vm, _) = CreateViewModels();

        await vm.ExportConfigsCommand.ExecuteAsync(null);

        Assert.Empty(host.Dialog.OkDialogs);
        Assert.Empty(host.Dialog.ErrorDialogs);
    }

    [Fact]
    public async Task ExportConfigs_SaveFails_ShowsError()
    {
        host.StorageProvider.SavePath = workspace.Dir("导出目标目录");
        var (vm, _) = CreateViewModels();

        await vm.ExportConfigsCommand.ExecuteAsync(null);

        var error = Assert.Single(host.Dialog.ErrorDialogs);
        Assert.Equal("导出配置失败", error.Title);
        Assert.NotNull(error.Exception);
        Assert.Empty(host.Dialog.OkDialogs);
    }

    [Fact]
    public async Task ImportConfigs_ValidFile_StagesNextStartLoadAndKeepsGlobals()
    {
        string importPath = workspace.PathOf("import.amcfg");
        host.AppConfig.Save(importPath);
        host.StorageProvider.OpenPath = importPath;
        var beforeGlobals = GlobalConfigs.Instance;
        var (vm, _) = CreateViewModels();

        await vm.ImportConfigsCommand.ExecuteAsync(null);

        var ok = Assert.Single(host.Dialog.OkDialogs);
        Assert.Equal("配置已导入", ok.Title);
        Assert.Equal("配置已导入，下次启动时生效", ok.Message);
        Assert.True(File.Exists(host.AppConfig.ConfigPath + AppConfig.NextStartLoadConfigExtension));
        Assert.Same(beforeGlobals, GlobalConfigs.Instance);
        var builder = host.StorageProvider.LastBuilder;
        Assert.Contains("ArchiveMaster配置", builder.FilterNames);
        Assert.Contains("amcfg", builder.FilterExtensions);
        Assert.Empty(host.Dialog.ErrorDialogs);
    }

    [Fact]
    public async Task ImportConfigs_InvalidFile_ShowsErrorWithoutStaging()
    {
        string importPath = workspace.WriteText("bad.amcfg", "{ 这不是 JSON");
        host.StorageProvider.OpenPath = importPath;
        var beforeGlobals = GlobalConfigs.Instance;
        var (vm, _) = CreateViewModels();

        await vm.ImportConfigsCommand.ExecuteAsync(null);

        var error = Assert.Single(host.Dialog.ErrorDialogs);
        Assert.Equal("导入配置文件失败", error.Title);
        Assert.NotNull(error.Exception);
        Assert.False(File.Exists(host.AppConfig.ConfigPath + AppConfig.NextStartLoadConfigExtension));
        Assert.Same(beforeGlobals, GlobalConfigs.Instance);
        Assert.Empty(host.Dialog.OkDialogs);
    }

    [Fact]
    public async Task ImportConfigs_Cancelled_DoesNothing()
    {
        host.StorageProvider.OpenPath = null;
        var (vm, _) = CreateViewModels();

        await vm.ImportConfigsCommand.ExecuteAsync(null);

        Assert.Empty(host.Dialog.OkDialogs);
        Assert.Empty(host.Dialog.ErrorDialogs);
    }

    [Fact]
    public void ConfigExtension_IsAmcfg()
    {
        Assert.Equal("amcfg", SettingViewModel.ConfigExtension);
    }

    private (SettingViewModel ViewModel, AiProvidersViewModel AiProviders) CreateViewModels()
    {
        var aiProviders = new AiProvidersViewModel(host.Services);
        return (new SettingViewModel(host.Services, aiProviders), aiProviders);
    }
}
