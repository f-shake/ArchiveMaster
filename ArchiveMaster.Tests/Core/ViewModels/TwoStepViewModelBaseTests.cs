using System.Diagnostics;
using System.Text.Json.Serialization;
using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;
using ArchiveMaster.ViewModels.FileSystem;

namespace ArchiveMaster.Tests.Core.ViewModels;

public class TwoStepViewModelBaseTests : IDisposable
{
    private readonly TempWorkspace workspace = new();
    private readonly GlobalStateScope globalState = new();
    private readonly TestViewModelServices host;
    private readonly List<FakeTwoStepService> createdServices = [];

    public TwoStepViewModelBaseTests()
    {
        host = new TestViewModelServices(workspace);
        host.AppConfig.RegisterConfig(new ConfigMetadata(typeof(TestConfig)));
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public void Constructor_Defaults()
    {
        var vm = CreateViewModel();

        Assert.Equal(TwoStepViewModelStatus.Ready, vm.Status);
        Assert.Equal("就绪", vm.Message);
        Assert.Equal(0, vm.Progress);
        Assert.False(vm.ProgressIndeterminate);
        Assert.True(vm.CanInitialize);
        Assert.False(vm.CanExecute);
        Assert.False(vm.CanReset);
        Assert.False(vm.CanCancel);
        Assert.True(vm.EnableInitialize);
        Assert.False(vm.EnableRepeatExecute);
        Assert.Null(vm.PresetName);
        Assert.Null(vm.Config);
        Assert.Null(vm.TwoStepService);
        Assert.Null(vm.SelectedFile);
    }

    [Fact]
    public void EnableInitializeFalse_GatesCommands()
    {
        var vm = CreateViewModel(enableInitialize: false);

        Assert.False(vm.EnableInitialize);
        Assert.False(vm.CanInitialize);
        Assert.True(vm.CanExecute);
        Assert.False(vm.CanReset);
        Assert.False(vm.CanCancel);
    }

    [Fact]
    public void Status_WithEnableInitializeFalse_CoercesInitializeOnlyStatusesToReady()
    {
        var vm = CreateViewModel(enableInitialize: false);

        foreach (TwoStepViewModelStatus status in new[]
                 {
                     TwoStepViewModelStatus.Initializing,
                     TwoStepViewModelStatus.Initialized,
                     TwoStepViewModelStatus.Executed,
                     TwoStepViewModelStatus.Canceled,
                 })
        {
            SetStatus(vm, status);
            Assert.Equal(TwoStepViewModelStatus.Ready, vm.Status);
        }

        SetStatus(vm, TwoStepViewModelStatus.Executing);
        Assert.Equal(TwoStepViewModelStatus.Executing, vm.Status);
        Assert.True(vm.CanCancel);
        Assert.False(vm.CanExecute);

        SetStatus(vm, TwoStepViewModelStatus.Cancelling);
        Assert.Equal(TwoStepViewModelStatus.Cancelling, vm.Status);
    }

    [Fact]
    public void Status_WithEnableInitializeTrue_DoesNotCoerce()
    {
        var vm = CreateViewModel();

        SetStatus(vm, TwoStepViewModelStatus.Executed);

        Assert.Equal(TwoStepViewModelStatus.Executed, vm.Status);
        Assert.True(vm.CanReset);
        Assert.False(vm.CanExecute);
    }

    [Fact]
    public void Progress_NaN_MarksIndeterminateAndNotifiesDependentProperty()
    {
        var vm = CreateViewModel();
        var notified = new List<string>();
        vm.PropertyChanged += (_, e) => notified.Add(e.PropertyName);

        vm.Progress = double.NaN;

        Assert.True(vm.ProgressIndeterminate);
        Assert.Contains(nameof(vm.ProgressIndeterminate), notified);

        vm.Progress = 0.5;

        Assert.False(vm.ProgressIndeterminate);
    }

    [Fact]
    public async Task Initialize_Success_RunsServiceInOrderAndReachesInitialized()
    {
        var vm = CreateViewModel();
        vm.OnEnter();
        vm.Events.Clear();
        vm.Config.CheckCallback = () => vm.Events.Add("ConfigCheck");
        vm.ConfigureService = service => service.InitializedFilesResult =
            [CreateFile("a.txt", f => f.Success())];

        await vm.InitializeCommand.ExecuteAsync(null);

        var service = Assert.Single(createdServices);
        Assert.Equal(1, service.InitializeCount);
        Assert.Equal(0, service.ExecuteCount);
        Assert.Same(service, vm.TwoStepService);
        Assert.Same(vm.Config, service.Config);
        Assert.Equal(TwoStepViewModelStatus.Initialized, vm.Status);
        Assert.True(vm.CanExecute);
        Assert.False(vm.CanInitialize);
        Assert.True(vm.CanReset);
        Assert.False(vm.CanCancel);
        Assert.Equal("完成", vm.Message);
        Assert.Equal(0, vm.Progress);
        Assert.False(vm.IsWorking);
        Assert.Equal(
            ["CreateService", "OnInitializing", "ConfigCheck", "ServiceInitialize", "OnInitialized"],
            vm.Events);
        Assert.Equal([false], host.ProgressOverlay.VisibleHistory);
        Assert.Empty(host.Dialog.WarningDialogs);
        Assert.Empty(host.Dialog.ErrorDialogs);
        Assert.True(File.Exists(host.AppConfig.ConfigPath));
    }

    [Fact]
    public async Task Initialize_WhileRunning_ShowsWorkingStateAndReceivesMessages()
    {
        var vm = CreateViewModel();
        vm.OnEnter();
        TwoStepViewModelStatus observedStatus = default;
        string observedMessage = null;
        double observedProgress = default;
        bool observedWorking = false;
        bool observedCanCancel = false;
        bool observedCanExecute = true;
        bool observedCanReset = true;

        vm.ConfigureService = service => service.InitializeAction = async _ =>
        {
            observedStatus = vm.Status;
            observedMessage = vm.Message;
            observedProgress = vm.Progress;
            observedWorking = vm.IsWorking;
            observedCanCancel = vm.CanCancel;
            observedCanExecute = vm.CanExecute;
            observedCanReset = vm.CanReset;
            service.RaiseMessage("服务消息");
            service.RaiseProgress(0.5);
            await WaitUntilAsync(() => vm.Message == "服务消息" && Math.Abs(vm.Progress - 0.5) < 1e-9);
        };
        vm.ConfigureService += service => service.InitializedFilesResult =
            [CreateFile("a.txt", f => f.Success())];

        await vm.InitializeCommand.ExecuteAsync(null);

        Assert.Equal(TwoStepViewModelStatus.Initializing, observedStatus);
        Assert.Equal("正在处理", observedMessage);
        Assert.True(double.IsNaN(observedProgress));
        Assert.True(observedWorking);
        Assert.True(observedCanCancel);
        Assert.False(observedCanExecute);
        Assert.False(observedCanReset);
        Assert.Equal(TwoStepViewModelStatus.Initialized, vm.Status);
        Assert.Equal("完成", vm.Message);
        Assert.Equal(0, vm.Progress);
        Assert.False(vm.IsWorking);
    }

    [Fact]
    public async Task Initialize_ServiceThrows_ShowsErrorAndReturnsToReady()
    {
        var vm = CreateViewModel();
        vm.OnEnter();
        vm.ConfigureService = service => service.InitializeAction =
            _ => throw new InvalidOperationException("初始化炸了");

        await vm.InitializeCommand.ExecuteAsync(null);

        var error = Assert.Single(host.Dialog.ErrorDialogs);
        Assert.Equal("初始化失败", error.Title);
        Assert.Equal("初始化炸了", error.Message);
        Assert.IsType<InvalidOperationException>(error.Exception);
        Assert.Equal(TwoStepViewModelStatus.Ready, vm.Status);
        Assert.False(vm.CanExecute);
        Assert.True(vm.CanInitialize);
        Assert.Equal("完成", vm.Message);
        Assert.Equal([false], host.ProgressOverlay.VisibleHistory);
        Assert.Empty(host.Dialog.WarningDialogs);
    }

    [Fact]
    public async Task Initialize_ConfigCheckThrows_ShowsErrorBeforeCallingService()
    {
        var vm = CreateViewModel();
        vm.OnEnter();
        vm.Config.CheckCallback = () => throw new Exception("配置不合法");

        await vm.InitializeCommand.ExecuteAsync(null);

        var error = Assert.Single(host.Dialog.ErrorDialogs);
        Assert.Equal("初始化失败", error.Title);
        Assert.Equal("配置不合法", error.Message);
        Assert.Equal(TwoStepViewModelStatus.Ready, vm.Status);
        var service = Assert.Single(createdServices);
        Assert.Equal(0, service.InitializeCount);
    }

    [Fact]
    public async Task Initialize_TimeoutCancelException_ShowsTimeoutWarning()
    {
        var vm = CreateViewModel();
        vm.OnEnter();
        vm.ConfigureService = service => service.InitializeAction =
            _ => throw new OperationCanceledException("被取消", new TimeoutException("超时了"));

        await vm.InitializeCommand.ExecuteAsync(null);

        var warning = Assert.Single(host.Dialog.WarningDialogs);
        Assert.Equal("操作已超时", warning.Title);
        Assert.Equal("发生了超时（超时了）", warning.Message);
        Assert.Equal(TwoStepViewModelStatus.Ready, vm.Status);
        Assert.Empty(host.Dialog.ErrorDialogs);
    }

    [Fact]
    public async Task Initialize_CancelledDuringRun_TransitionsThroughCancelling()
    {
        var vm = CreateViewModel();
        vm.OnEnter();
        var statusHistory = new List<TwoStepViewModelStatus>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.Status))
            {
                statusHistory.Add(vm.Status);
            }
        };
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.ConfigureService = service => service.InitializeAction = async ct =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
        };
        vm.ConfigureService += service => service.InitializedFilesResult =
            [CreateFile("a.txt", f => f.Success())];

        Task initializeTask = vm.InitializeCommand.ExecuteAsync(null);
        await entered.Task;
        Assert.Equal(TwoStepViewModelStatus.Initializing, vm.Status);
        Assert.True(vm.CanCancel);
        Assert.True(vm.InitializeCommand.IsRunning);

        vm.CancelCommand.Execute(null);
        await initializeTask;

        Assert.Contains(TwoStepViewModelStatus.Cancelling, statusHistory);
        Assert.Equal(TwoStepViewModelStatus.Ready, vm.Status);
        Assert.False(vm.InitializeCommand.IsRunning);
        Assert.Equal([TwoStepViewModelStatus.Initializing, TwoStepViewModelStatus.Cancelling,
            TwoStepViewModelStatus.Ready], statusHistory);
        Assert.Equal([true, false], host.ProgressOverlay.VisibleHistory);
        Assert.Empty(host.Dialog.ErrorDialogs);
        Assert.Empty(host.Dialog.WarningDialogs);
    }

    [Fact]
    public void Cancel_WhenNothingIsRunning_DoesNothing()
    {
        var vm = CreateViewModel();
        vm.OnEnter();

        vm.CancelCommand.Execute(null);

        Assert.Equal(TwoStepViewModelStatus.Ready, vm.Status);
        Assert.Empty(host.ProgressOverlay.VisibleHistory);
    }

    [Fact]
    public async Task Initialize_EmptyFiles_ShowsEmptyWarningAndReturnsToReady()
    {
        var vm = CreateViewModel();
        vm.OnEnter();
        vm.ConfigureService = service => service.InitializedFilesResult = [];

        await vm.InitializeCommand.ExecuteAsync(null);

        var warning = Assert.Single(host.Dialog.WarningDialogs);
        Assert.Equal("结果为空", warning.Title);
        Assert.Equal("不存在符合条件的需要处理的文件", warning.Message);
        Assert.Equal(TwoStepViewModelStatus.Ready, vm.Status);
        Assert.False(vm.CanExecute);
        Assert.False(vm.CanReset);
    }

    [Fact]
    public async Task Initialize_EmptyFilesWithCheckDisabled_SkipsEmptyWarning()
    {
        var vm = CreateViewModel();
        vm.OnEnter();
        vm.CheckOnInitializedValue = false;
        vm.ConfigureService = service => service.InitializedFilesResult = [];

        await vm.InitializeCommand.ExecuteAsync(null);

        Assert.Empty(host.Dialog.WarningDialogs);
        Assert.Equal(TwoStepViewModelStatus.Initialized, vm.Status);
    }

    [Fact]
    public async Task Initialize_NullFiles_DoesNotWarnAndBecomesInitialized()
    {
        var vm = CreateViewModel();
        vm.OnEnter();
        vm.ConfigureService = service => service.InitializedFilesResult = null;

        await vm.InitializeCommand.ExecuteAsync(null);

        Assert.Empty(host.Dialog.WarningDialogs);
        Assert.Equal(TwoStepViewModelStatus.Initialized, vm.Status);
    }

    [Fact]
    public async Task Initialize_WarningFiles_ShowsWarningDetailsAndStaysInitialized()
    {
        var vm = CreateViewModel();
        vm.OnEnter();
        var withMessage = CreateFile("a.txt", f => f.Warn("问题1"));
        var withoutMessage = CreateFile("b.txt", f => f.Error(""));
        var ok = CreateFile("c.txt", f => f.Success());
        vm.ConfigureService = service => service.InitializedFilesResult = [withMessage, withoutMessage, ok];

        await vm.InitializeCommand.ExecuteAsync(null);

        var warning = Assert.Single(host.Dialog.WarningDialogs);
        Assert.Equal("存在警告", warning.Title);
        Assert.Contains("存在2个警告或错误文件，请仔细检查", warning.Message);
        Assert.Contains("a.txt（问题1）", warning.Detail);
        Assert.Contains("b.txt", warning.Detail);
        Assert.DoesNotContain("b.txt（", warning.Detail);
        Assert.DoesNotContain("c.txt", warning.Detail);
        Assert.Equal(TwoStepViewModelStatus.Initialized, vm.Status);
        Assert.True(vm.CanExecute);
    }

    [Fact]
    public async Task Initialize_WarningFilesWithCheckDisabled_SkipsWarning()
    {
        var vm = CreateViewModel();
        vm.OnEnter();
        vm.CheckOnInitializedValue = false;
        vm.ConfigureService = service => service.InitializedFilesResult =
            [CreateFile("a.txt", f => f.Warn("问题1"))];

        await vm.InitializeCommand.ExecuteAsync(null);

        Assert.Empty(host.Dialog.WarningDialogs);
        Assert.Equal(TwoStepViewModelStatus.Initialized, vm.Status);
    }

    [Fact]
    public async Task Execute_AfterInitialize_SuccessRunsInOrderAndReachesExecuted()
    {
        var vm = CreateViewModel();
        vm.OnEnter();
        vm.ConfigureService = service => service.InitializeAction = _ => Task.CompletedTask;
        vm.ConfigureService += service => service.InitializedFilesResult =
            [CreateFile("a.txt", f => f.Success())];
        await vm.InitializeCommand.ExecuteAsync(null);
        vm.Events.Clear();
        vm.Config.CheckCallback = () => vm.Events.Add("ConfigCheck");
        var observedStatus = TwoStepViewModelStatus.Ready;
        var observedCanCancel = false;
        createdServices[0].ExecuteAction = _ =>
        {
            observedStatus = vm.Status;
            observedCanCancel = vm.CanCancel;
            return Task.CompletedTask;
        };

        await vm.ExecuteCommand.ExecuteAsync(null);

        var service = Assert.Single(createdServices);
        Assert.Equal(1, service.ExecuteCount);
        Assert.Equal(TwoStepViewModelStatus.Executed, vm.Status);
        Assert.Equal(TwoStepViewModelStatus.Executing, observedStatus);
        Assert.True(observedCanCancel);
        Assert.True(vm.CanReset);
        Assert.False(vm.CanExecute);
        Assert.False(vm.CanCancel);
        Assert.Equal("完成", vm.Message);
        Assert.Equal(
            ["OnExecuting", "ConfigCheck", "ServiceExecute", "OnExecuted"],
            vm.Events);
        Assert.Equal([false, false], host.ProgressOverlay.VisibleHistory);
        Assert.Empty(host.Dialog.WarningDialogs);
    }

    [Fact]
    public async Task Execute_WithEnableRepeatExecute_ReturnsToInitialized()
    {
        var vm = CreateViewModel(enableRepeatExecute: true);
        vm.OnEnter();
        vm.ConfigureService = service => service.InitializedFilesResult =
            [CreateFile("a.txt", f => f.Success())];
        await vm.InitializeCommand.ExecuteAsync(null);

        await vm.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal(TwoStepViewModelStatus.Initialized, vm.Status);
        Assert.True(vm.CanExecute);
    }

    [Fact]
    public async Task Execute_ServiceThrows_ShowsErrorAndBecomesCanceled()
    {
        var vm = CreateViewModel();
        vm.OnEnter();
        vm.ConfigureService = service => service.InitializedFilesResult =
            [CreateFile("a.txt", f => f.Success())];
        await vm.InitializeCommand.ExecuteAsync(null);
        createdServices[0].ExecuteAction =
            _ => throw new InvalidOperationException("执行炸了");

        await vm.ExecuteCommand.ExecuteAsync(null);

        var error = Assert.Single(host.Dialog.ErrorDialogs);
        Assert.Equal("执行失败", error.Title);
        Assert.Equal("执行炸了", error.Message);
        Assert.IsType<InvalidOperationException>(error.Exception);
        Assert.Equal(TwoStepViewModelStatus.Canceled, vm.Status);
        Assert.True(vm.CanReset);
        Assert.False(vm.CanExecute);
        Assert.Equal("完成", vm.Message);
    }

    [Fact]
    public async Task Execute_WhenEnableInitializeFalse_SavesCreatesServiceAndReturnsToReady()
    {
        var vm = CreateViewModel(enableInitialize: false);
        vm.OnEnter();
        vm.Events.Clear();

        await vm.ExecuteCommand.ExecuteAsync(null);

        var service = Assert.Single(createdServices);
        Assert.Equal(1, service.ExecuteCount);
        Assert.Equal(0, service.InitializeCount);
        Assert.Equal(TwoStepViewModelStatus.Ready, vm.Status);
        Assert.True(vm.CanExecute);
        Assert.Equal(
            ["CreateService", "OnExecuting", "ServiceExecute", "OnExecuted"],
            vm.Events);
        Assert.True(File.Exists(host.AppConfig.ConfigPath));
        Assert.Empty(host.Dialog.ErrorDialogs);
    }

    [Fact]
    public async Task Execute_WhenEnableInitializeFalseAndFails_ResetsToReady()
    {
        var vm = CreateViewModel(enableInitialize: false);
        vm.OnEnter();
        vm.ConfigureService = service => service.ExecuteAction =
            _ => throw new InvalidOperationException("执行炸了");

        await vm.ExecuteCommand.ExecuteAsync(null);

        var error = Assert.Single(host.Dialog.ErrorDialogs);
        Assert.Equal("执行失败", error.Title);
        Assert.Equal(TwoStepViewModelStatus.Ready, vm.Status);
        Assert.Equal("就绪", vm.Message);
        Assert.Contains("OnReset", vm.Events);
        Assert.Null(vm.TwoStepService);
        Assert.True(vm.CanExecute);
    }

    [Fact]
    public async Task Execute_WarningFilesNotIncreased_DoesNotWarnAgain()
    {
        var vm = CreateViewModel();
        vm.OnEnter();
        var warningFile = CreateFile("a.txt", f => f.Warn("问题1"));
        vm.ConfigureService = service =>
        {
            service.InitializedFilesResult = [warningFile];
            service.ExecutedFilesResult = [warningFile];
        };
        await vm.InitializeCommand.ExecuteAsync(null);
        Assert.Single(host.Dialog.WarningDialogs);
        host.Dialog.WarningDialogs.Clear();

        await vm.ExecuteCommand.ExecuteAsync(null);

        Assert.Empty(host.Dialog.WarningDialogs);
        Assert.Equal(TwoStepViewModelStatus.Executed, vm.Status);
    }

    [Fact]
    public async Task Execute_MoreWarningFilesThanInitialized_ShowsWarning()
    {
        var vm = CreateViewModel();
        vm.OnEnter();
        var first = CreateFile("a.txt", f => f.Warn("问题1"));
        var second = CreateFile("b.txt", f => f.Error("问题2"));
        vm.ConfigureService = service => service.InitializedFilesResult = [first];
        await vm.InitializeCommand.ExecuteAsync(null);
        Assert.Single(host.Dialog.WarningDialogs);
        host.Dialog.WarningDialogs.Clear();
        // 初始化阶段创建的实例已经保存了 InitializedFilesResult，这里直接改实例更贴近真实流程。
        createdServices[0].ExecutedFilesResult = [first, second];
        createdServices[0].ExecuteAction = _ => Task.CompletedTask;

        await vm.ExecuteCommand.ExecuteAsync(null);

        var warning = Assert.Single(host.Dialog.WarningDialogs);
        Assert.Equal("存在警告", warning.Title);
        Assert.Contains("2个警告或错误文件", warning.Message);
    }

    [Fact]
    public async Task Execute_NullExecutedFiles_DoesNotWarn()
    {
        var vm = CreateViewModel();
        vm.OnEnter();
        vm.ConfigureService = service =>
        {
            service.InitializedFilesResult = [CreateFile("a.txt", f => f.Success())];
            service.ExecutedFilesResult = null;
        };
        await vm.InitializeCommand.ExecuteAsync(null);

        await vm.ExecuteCommand.ExecuteAsync(null);

        Assert.Empty(host.Dialog.WarningDialogs);
        Assert.Equal(TwoStepViewModelStatus.Executed, vm.Status);
    }

    [Fact]
    public async Task Execute_WarningCheckDisabled_DoesNotWarn()
    {
        var vm = CreateViewModel();
        vm.OnEnter();
        vm.CheckOnExecutedValue = false;
        vm.ConfigureService = service =>
        {
            service.InitializedFilesResult = [CreateFile("a.txt", f => f.Success())];
            service.ExecutedFilesResult = [CreateFile("a.txt", f => f.Warn("问题1"))];
        };
        await vm.InitializeCommand.ExecuteAsync(null);

        await vm.ExecuteCommand.ExecuteAsync(null);

        Assert.Empty(host.Dialog.WarningDialogs);
        Assert.Equal(TwoStepViewModelStatus.Executed, vm.Status);
    }

    [Fact]
    public async Task Reset_ClearsStatusMessageAndService()
    {
        var vm = CreateViewModel();
        vm.OnEnter();
        vm.ConfigureService = service => service.InitializedFilesResult =
            [CreateFile("a.txt", f => f.Success())];
        await vm.InitializeCommand.ExecuteAsync(null);
        Assert.NotNull(vm.TwoStepService);
        vm.Events.Clear();

        vm.ResetCommand.Execute(null);

        Assert.Equal(TwoStepViewModelStatus.Ready, vm.Status);
        Assert.Equal("就绪", vm.Message);
        Assert.Null(vm.TwoStepService);
        Assert.True(vm.CanInitialize);
        Assert.False(vm.CanExecute);
        Assert.Contains("OnReset", vm.Events);
    }

    [Fact]
    public async Task ChangingPreset_ResetsPanel()
    {
        host.AppConfig.GetOrCreateConfig<TestConfig>(nameof(TestConfig), AppConfig.DefaultPresetName);
        host.AppConfig.GetOrCreateConfig<TestConfig>(nameof(TestConfig), "其他");
        host.AppConfig.SetCurrentPreset(nameof(TestConfig), AppConfig.DefaultPresetName);
        var vm = CreateViewModel();
        vm.OnEnter();
        vm.ConfigureService = service => service.InitializedFilesResult =
            [CreateFile("a.txt", f => f.Success())];
        await vm.InitializeCommand.ExecuteAsync(null);
        Assert.Equal(TwoStepViewModelStatus.Initialized, vm.Status);
        vm.Events.Clear();

        vm.PresetName = "其他";

        Assert.Equal(TwoStepViewModelStatus.Ready, vm.Status);
        Assert.Equal("就绪", vm.Message);
        Assert.Null(vm.TwoStepService);
        Assert.Contains("OnReset", vm.Events);
        Assert.Same(host.AppConfig.GetOrCreateConfig<TestConfig>(nameof(TestConfig), "其他"), vm.Config);
    }

    [Fact]
    public async Task SaveConfigFailure_ShowsErrorButContinuesInitialization()
    {
        var directory = workspace.Dir("配置目录");
        var brokenAppConfig = new AppConfig(directory);
        brokenAppConfig.RegisterConfig(new ConfigMetadata(typeof(TestConfig)));
        var brokenHost = new TestViewModelServices(workspace, brokenAppConfig);
        var vm = CreateViewModel(brokenHost);
        vm.OnEnter();
        vm.ConfigureService = service => service.InitializedFilesResult =
            [CreateFile("a.txt", f => f.Success())];

        await vm.InitializeCommand.ExecuteAsync(null);

        var error = Assert.Single(brokenHost.Dialog.ErrorDialogs);
        Assert.Equal("保存配置失败", error.Title);
        Assert.Contains("配置未能写入磁盘，本次操作仍会继续", error.Message);
        Assert.Contains("IOException", error.Detail);
        Assert.Equal(TwoStepViewModelStatus.Initialized, vm.Status);
        Assert.Equal(1, Assert.Single(createdServices).InitializeCount);
    }

    [Fact]
    public async Task OnEnter_ResetsFinishedPanel()
    {
        var vm = CreateViewModel();
        vm.OnEnter();
        vm.ConfigureService = service => service.InitializedFilesResult =
            [CreateFile("a.txt", f => f.Success())];
        await vm.InitializeCommand.ExecuteAsync(null);
        Assert.Equal(TwoStepViewModelStatus.Initialized, vm.Status);

        vm.OnEnter();

        Assert.Equal(TwoStepViewModelStatus.Ready, vm.Status);
        Assert.Equal("就绪", vm.Message);
        Assert.Null(vm.TwoStepService);
    }

    private TestTwoStepViewModel CreateViewModel(TestViewModelServices target = null,
        bool enableInitialize = true, bool enableRepeatExecute = false)
    {
        target ??= host;
        return new TestTwoStepViewModel(target.Services, Events =>
            {
                var service = new FakeTwoStepService(target.AppConfig, Events);
                createdServices.Add(service);
                return service;
            },
            enableInitialize, enableRepeatExecute);
    }

    private SimpleFileInfo CreateFile(string relativePath, Action<SimpleFileInfo> setStatus = null)
    {
        var file = new SimpleFileInfo(relativePath, workspace.Root);
        setStatus?.Invoke(file);
        return file;
    }

    private static void SetStatus(TestTwoStepViewModel vm, TwoStepViewModelStatus status)
    {
        typeof(TwoStepViewModelBase<FakeTwoStepService, TestConfig>)
            .GetProperty(nameof(TwoStepViewModelBase<FakeTwoStepService, TestConfig>.Status))!
            .GetSetMethod(true)!
            .Invoke(vm, [status]);
    }

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMilliseconds = 3000)
    {
        var stopwatch = Stopwatch.StartNew();
        while (!condition())
        {
            if (stopwatch.ElapsedMilliseconds > timeoutMilliseconds)
            {
                throw new TimeoutException("等待条件超时");
            }

            await Task.Delay(10);
        }
    }

    public sealed class TestConfig : ConfigBase
    {
        [JsonIgnore]
        public int CheckCount { get; private set; }

        [JsonIgnore]
        public Action CheckCallback { get; set; }

        public override void Check()
        {
            CheckCount++;
            CheckCallback?.Invoke();
        }
    }

    public sealed class FakeTwoStepService(AppConfig appConfig, List<string> events)
        : TwoStepServiceBase<TestConfig>(appConfig)
    {
        public int InitializeCount { get; private set; }

        public int ExecuteCount { get; private set; }

        public Func<CancellationToken, Task> InitializeAction { get; set; }

        public Func<CancellationToken, Task> ExecuteAction { get; set; }

        public IEnumerable<SimpleFileInfo> InitializedFilesResult { get; set; } = [];

        public IEnumerable<SimpleFileInfo> ExecutedFilesResult { get; set; } = [];

        public override async Task InitializeAsync(CancellationToken ct = default)
        {
            InitializeCount++;
            events.Add("ServiceInitialize");
            if (InitializeAction != null)
            {
                await InitializeAction(ct);
            }
        }

        public override async Task ExecuteAsync(CancellationToken ct = default)
        {
            ExecuteCount++;
            events.Add("ServiceExecute");
            if (ExecuteAction != null)
            {
                await ExecuteAction(ct);
            }
        }

        public override IEnumerable<SimpleFileInfo> GetInitializedFiles()
        {
            return InitializedFilesResult;
        }

        public override IEnumerable<SimpleFileInfo> GetExecutedFiles()
        {
            return ExecutedFilesResult;
        }

        public void RaiseMessage(string message)
        {
            NotifyMessage(message);
        }

        public void RaiseProgress(double progress)
        {
            NotifyProgress(progress);
        }
    }

    public sealed class TestTwoStepViewModel : TwoStepViewModelBase<FakeTwoStepService, TestConfig>
    {
        private readonly Func<List<string>, FakeTwoStepService> serviceFactory;

        public TestTwoStepViewModel(ViewModelServices services,
            Func<List<string>, FakeTwoStepService> serviceFactory,
            bool enableInitialize, bool enableRepeatExecute) : base(services)
        {
            this.serviceFactory = serviceFactory;
            EnableInitializeValue = enableInitialize;
            EnableRepeatExecuteValue = enableRepeatExecute;
        }

        public bool EnableInitializeValue { get; }

        public bool EnableRepeatExecuteValue { get; }

        public override bool EnableInitialize => EnableInitializeValue;

        public override bool EnableRepeatExecute => EnableRepeatExecuteValue;

        public Action<FakeTwoStepService> ConfigureService { get; set; }

        public List<string> Events { get; } = [];

        public bool CheckOnInitializedValue
        {
            get => CheckWarningFilesOnInitialized;
            set => CheckWarningFilesOnInitialized = value;
        }

        public bool CheckOnExecutedValue
        {
            get => CheckWarningFilesOnExecuted;
            set => CheckWarningFilesOnExecuted = value;
        }

        protected override FakeTwoStepService CreateServiceImplement()
        {
            Events.Add("CreateService");
            var service = serviceFactory(Events);
            service.Config = Config;
            ConfigureService?.Invoke(service);
            return service;
        }

        protected override Task OnInitializingAsync()
        {
            Events.Add("OnInitializing");
            return Task.CompletedTask;
        }

        protected override Task OnInitializedAsync()
        {
            Events.Add("OnInitialized");
            return Task.CompletedTask;
        }

        protected override Task OnExecutingAsync(CancellationToken ct)
        {
            Events.Add("OnExecuting");
            return Task.CompletedTask;
        }

        protected override Task OnExecutedAsync(CancellationToken ct)
        {
            Events.Add("OnExecuted");
            return Task.CompletedTask;
        }

        protected override void OnReset()
        {
            Events.Add("OnReset");
        }
    }
}
