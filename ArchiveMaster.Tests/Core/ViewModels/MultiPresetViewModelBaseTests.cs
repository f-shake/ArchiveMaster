using System.ComponentModel;
using ArchiveMaster.Configs;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;

namespace ArchiveMaster.Tests.Core.ViewModels;

public class MultiPresetViewModelBaseTests : IDisposable
{
    private readonly TempWorkspace workspace = new();
    private readonly GlobalStateScope globalState = new();
    private readonly TestViewModelServices host;
    private readonly AppConfig appConfig;

    public MultiPresetViewModelBaseTests()
    {
        host = new TestViewModelServices(workspace);
        appConfig = host.AppConfig;
        appConfig.RegisterConfig(new ConfigMetadata(typeof(TestConfig)));
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public void OnEnter_LoadsPresetsAndSelectsCurrentConfig()
    {
        appConfig.GetOrCreateConfig<TestConfig>(nameof(TestConfig), AppConfig.DefaultPresetName).Value = "默认值";
        appConfig.GetOrCreateConfig<TestConfig>(nameof(TestConfig), "工作").Value = "工作值";
        appConfig.SetCurrentPreset(nameof(TestConfig), "工作");
        var vm = CreateViewModel();

        vm.OnEnter();

        Assert.Equal(["默认", "工作"], vm.PresetNames);
        Assert.Equal("工作", vm.PresetName);
        Assert.Same(appConfig.GetOrCreateConfig<TestConfig>(nameof(TestConfig), "工作"), vm.Config);
        Assert.Equal("工作值", vm.Config.Value);
    }

    [Fact]
    public void OnEnter_WithoutPresets_FallsBackToDefaultAndCreatesConfig()
    {
        var vm = CreateViewModel();

        vm.OnEnter();

        Assert.Equal([AppConfig.DefaultPresetName], vm.PresetNames);
        Assert.Equal(AppConfig.DefaultPresetName, vm.PresetName);
        Assert.NotNull(vm.Config);
        Assert.Equal(AppConfig.DefaultPresetName, appConfig.GetCurrentPreset(nameof(TestConfig)));
        Assert.True(appConfig.HasPreset(typeof(TestConfig), AppConfig.DefaultPresetName));
    }

    [Fact]
    public void OnEnter_AlwaysResetsPanel()
    {
        var vm = CreateViewModel();

        vm.OnEnter();

        Assert.Same(vm, ViewModelBase.Current);
    }

    [Fact]
    public void ChangingPresetName_SwitchesConfigAndRaisesConfigChangeCallbacks()
    {
        var defaultConfig = appConfig.GetOrCreateConfig<TestConfig>(nameof(TestConfig), AppConfig.DefaultPresetName);
        var otherConfig = appConfig.GetOrCreateConfig<TestConfig>(nameof(TestConfig), "其他");
        defaultConfig.Value = "默认";
        otherConfig.Value = "其他";
        var vm = CreateViewModel();
        vm.OnEnter();
        vm.Events.Clear();

        vm.PresetName = "其他";

        Assert.Same(otherConfig, vm.Config);
        Assert.Equal("其他", vm.Config.Value);
        Assert.Equal("其他", appConfig.GetCurrentPreset(nameof(TestConfig)));
        Assert.Equal(["ConfigChanged", "CurrentConfigChanged"], vm.Events);
        Assert.Same(defaultConfig, vm.OldConfig);
        Assert.Same(otherConfig, vm.NewConfig);
    }

    [Fact]
    public void SettingPresetNameToNull_ClearsConfigWithoutTouchingAppConfig()
    {
        var vm = CreateViewModel();
        vm.OnEnter();

        vm.PresetName = null;

        Assert.Null(vm.Config);
        Assert.Equal(AppConfig.DefaultPresetName, appConfig.GetCurrentPreset(nameof(TestConfig)));
    }

    [Fact]
    public async Task AddPreset_CreatesConfigAndSwitchesToIt()
    {
        var vm = CreateViewModel();
        vm.OnEnter();
        host.Dialog.InputTextResult = "新增预设";

        await vm.AddPresetCommand.ExecuteAsync(null);

        Assert.Contains("新增预设", vm.PresetNames);
        Assert.Equal("新增预设", vm.PresetName);
        var config = appConfig.GetOrCreateConfig<TestConfig>(nameof(TestConfig), "新增预设");
        Assert.Same(config, vm.Config);
        Assert.Equal("新增预设", appConfig.GetCurrentPreset(nameof(TestConfig)));
        var request = Assert.Single(host.Dialog.InputDialogs);
        Assert.Equal("新增配置", request.Title);
        Assert.Equal("新配置", request.DefaultText);
        Assert.Equal("", request.Message);
        Assert.NotNull(host.Dialog.LastInputValidation);
    }

    [Fact]
    public async Task AddPreset_Cancelled_DoesNothing()
    {
        var vm = CreateViewModel();
        vm.OnEnter();
        var before = vm.PresetNames.ToList();
        host.Dialog.InputTextResult = null;

        await vm.AddPresetCommand.ExecuteAsync(null);

        Assert.Equal(before, vm.PresetNames);
        Assert.Equal(AppConfig.DefaultPresetName, vm.PresetName);
        Assert.False(appConfig.HasPreset(typeof(TestConfig), ""));
    }

    [Fact]
    public async Task AddPreset_ValidatorRejectsEmptyWhitespaceAndDuplicateNames()
    {
        var vm = CreateViewModel();
        vm.OnEnter();
        host.Dialog.InputTextResult = null;

        await vm.AddPresetCommand.ExecuteAsync(null);

        var validate = host.Dialog.LastInputValidation;
        var empty = validate("");
        Assert.False(empty.IsValid);
        Assert.Equal("配置名为空", empty.ErrorMessage);
        Assert.False(validate("   ").IsValid);
        var duplicate = validate(AppConfig.DefaultPresetName);
        Assert.False(duplicate.IsValid);
        Assert.Equal("配置名已存在", duplicate.ErrorMessage);
        Assert.True(validate("新的名称").IsValid);
    }

    [Fact]
    public void ClonePreset_CopiesConfigContentIntoNextAvailableName()
    {
        var source = appConfig.GetOrCreateConfig<TestConfig>(nameof(TestConfig), AppConfig.DefaultPresetName);
        source.Value = "模板内容";
        source.Number = 42;
        appConfig.GetOrCreateConfig<TestConfig>(nameof(TestConfig), "默认 (2)");
        var vm = CreateViewModel();
        vm.OnEnter();
        vm.Events.Clear();

        vm.ClonePresetCommand.Execute(null);

        Assert.Equal("默认 (3)", vm.PresetName);
        Assert.Contains("默认 (3)", vm.PresetNames);
        Assert.NotSame(source, vm.Config);
        Assert.Equal("模板内容", vm.Config.Value);
        Assert.Equal(42, vm.Config.Number);
        Assert.Same(appConfig.GetOrCreateConfig<TestConfig>(nameof(TestConfig), "默认 (3)"), vm.Config);
        Assert.Equal("默认 (3)", appConfig.GetCurrentPreset(nameof(TestConfig)));
        Assert.Equal(["ConfigChanged", "CurrentConfigChanged"], vm.Events);
    }

    [Fact]
    public async Task ModifyPresetName_RenamesPresetInPlace()
    {
        var config = appConfig.GetOrCreateConfig<TestConfig>(nameof(TestConfig), AppConfig.DefaultPresetName);
        config.Value = "数据";
        appConfig.GetOrCreateConfig<TestConfig>(nameof(TestConfig), "其他");
        var vm = CreateViewModel();
        vm.OnEnter();
        vm.Events.Clear();
        host.Dialog.InputTextResult = "改名";

        await vm.ModifyPresetNameCommand.ExecuteAsync(null);

        Assert.Equal(["改名", "其他"], vm.PresetNames);
        Assert.Equal("改名", vm.PresetName);
        Assert.Same(config, vm.Config);
        Assert.Equal("数据", vm.Config.Value);
        Assert.True(appConfig.HasPreset(typeof(TestConfig), "改名"));
        Assert.False(appConfig.HasPreset(typeof(TestConfig), AppConfig.DefaultPresetName));
        Assert.Equal("改名", appConfig.GetCurrentPreset(nameof(TestConfig)));
        var request = Assert.Single(host.Dialog.InputDialogs);
        Assert.Equal("修改配置名称", request.Title);
        Assert.Equal(AppConfig.DefaultPresetName, request.DefaultText);
        Assert.Empty(vm.Events);
    }

    [Fact]
    public async Task ModifyPresetName_Cancelled_DoesNothing()
    {
        var vm = CreateViewModel();
        vm.OnEnter();
        host.Dialog.InputTextResult = null;

        await vm.ModifyPresetNameCommand.ExecuteAsync(null);

        Assert.Equal([AppConfig.DefaultPresetName], vm.PresetNames);
        Assert.Equal(AppConfig.DefaultPresetName, vm.PresetName);
        Assert.True(appConfig.HasPreset(typeof(TestConfig), AppConfig.DefaultPresetName));
    }

    [Fact]
    public async Task RemovePreset_Confirmed_SelectsNextPresetThenRecreatesDefault()
    {
        appConfig.GetOrCreateConfig<TestConfig>(nameof(TestConfig), AppConfig.DefaultPresetName).Value = "默认值";
        appConfig.GetOrCreateConfig<TestConfig>(nameof(TestConfig), "其他").Value = "其他值";
        var vm = CreateViewModel();
        vm.OnEnter();
        host.Dialog.YesNoResult = true;

        await vm.RemovePresetCommand.ExecuteAsync(null);

        var dialog = Assert.Single(host.Dialog.YesNoDialogs);
        Assert.Equal("删除配置", dialog.Title);
        Assert.Contains(AppConfig.DefaultPresetName, dialog.Message);
        Assert.Equal(["其他"], vm.PresetNames);
        Assert.Equal("其他", vm.PresetName);
        Assert.Equal("其他值", vm.Config.Value);
        Assert.False(appConfig.HasPreset(typeof(TestConfig), AppConfig.DefaultPresetName));

        await vm.RemovePresetCommand.ExecuteAsync(null);

        Assert.Equal([AppConfig.DefaultPresetName], vm.PresetNames);
        Assert.Equal(AppConfig.DefaultPresetName, vm.PresetName);
        Assert.NotNull(vm.Config);
        Assert.True(appConfig.HasPreset(typeof(TestConfig), AppConfig.DefaultPresetName));
        Assert.Equal(2, host.Dialog.YesNoDialogs.Count);
    }

    [Fact]
    public async Task RemovePreset_Declined_DoesNothing()
    {
        var config = appConfig.GetOrCreateConfig<TestConfig>(nameof(TestConfig), AppConfig.DefaultPresetName);
        var vm = CreateViewModel();
        vm.OnEnter();

        foreach (bool? answer in new bool?[] { false, null })
        {
            host.Dialog.YesNoResult = answer;
            await vm.RemovePresetCommand.ExecuteAsync(null);
        }

        Assert.Equal([AppConfig.DefaultPresetName], vm.PresetNames);
        Assert.Equal(AppConfig.DefaultPresetName, vm.PresetName);
        Assert.Same(config, vm.Config);
        Assert.True(appConfig.HasPreset(typeof(TestConfig), AppConfig.DefaultPresetName));
        Assert.Equal(2, host.Dialog.YesNoDialogs.Count);
    }

    [Fact]
    public async Task Exit_RaisesRequestClosingAndOnExit_ClearsCurrent()
    {
        var vm = CreateViewModel();
        vm.OnEnter();
        bool raised = false;
        vm.RequestClosing += (_, _) => raised = true;

        vm.Exit();

        Assert.True(raised);
        await vm.OnExitAsync(new CancelEventArgs());
        Assert.Null(ViewModelBase.Current);
    }

    private TestMultiPresetViewModel CreateViewModel()
    {
        return new TestMultiPresetViewModel(host.Services);
    }

    public sealed class TestConfig : ConfigBase
    {
        public string Value { get; set; } = "";

        public int Number { get; set; }

        public override void Check()
        {
        }
    }

    public sealed class TestMultiPresetViewModel(ViewModelServices services)
        : MultiPresetViewModelBase<TestConfig>(services, nameof(TestConfig))
    {
        public List<string> Events { get; } = [];

        public TestConfig OldConfig { get; private set; }

        public TestConfig NewConfig { get; private set; }

        protected override void OnConfigChanged()
        {
            Events.Add("ConfigChanged");
        }

        protected override void OnCurrentConfigChanged(TestConfig oldConfig, TestConfig newConfig)
        {
            OldConfig = oldConfig;
            NewConfig = newConfig;
            Events.Add("CurrentConfigChanged");
        }
    }
}
