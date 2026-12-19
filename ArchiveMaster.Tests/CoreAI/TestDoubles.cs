using System.Collections.ObjectModel;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Models;
using ArchiveMaster.Services;
using ArchiveMaster.ViewModels;
using ArchiveMaster.ViewModels.FileSystem;
using Avalonia.Controls;
using FzLib.Avalonia.Dialogs;
using Microsoft.Extensions.DependencyInjection;

namespace ArchiveMaster.Tests.CoreAI;

/// <summary>
/// Core.AI 测试用的最小配置实现。
/// </summary>
internal sealed class TestAiConfig : ConfigBase
{
    public override void Check()
    {
    }
}

/// <summary>
/// AiServiceBase 的具体子类，用于验证基类行为以及作为 AiConversation 的假服务。
/// </summary>
internal sealed class TestAiService(AppConfig appConfig) : AiServiceBase<TestAiConfig>(appConfig)
{
    private bool provideFirstUserPrompt;

    public override bool ProvideFirstUserPrompt => provideFirstUserPrompt;

    public bool ProvideFirstUserPromptOption
    {
        get => provideFirstUserPrompt;
        set => provideFirstUserPrompt = value;
    }

    public string FirstUserPrompt { get; set; } = "首个用户提示";

    public string SystemPrompt { get; set; } = "系统提示";

    public int FirstUserPromptCalls { get; private set; }

    public int SystemPromptCalls { get; private set; }

    public int ResetCalls { get; private set; }

    public Func<string, string> PostProcess { get; set; }

    public override ValueTask<string> GetFirstUserPromptAsync(CancellationToken ct)
    {
        FirstUserPromptCalls++;
        return ValueTask.FromResult(FirstUserPrompt);
    }

    public override ValueTask<string> GetSystemPromptAsync(CancellationToken ct)
    {
        SystemPromptCalls++;
        return ValueTask.FromResult(SystemPrompt);
    }

    public override string PostProcessLine(string text)
    {
        return PostProcess?.Invoke(text) ?? base.PostProcessLine(text);
    }

    public override void Reset()
    {
        ResetCalls++;
    }
}

/// <summary>
/// AiTwoStepServiceBase 的具体子类。
/// </summary>
internal sealed class TestAiTwoStepService(AppConfig appConfig) : AiTwoStepServiceBase<TestAiConfig>(appConfig)
{
    private bool provideFirstUserPrompt;

    public override bool ProvideFirstUserPrompt => provideFirstUserPrompt;

    public bool ProvideFirstUserPromptOption
    {
        get => provideFirstUserPrompt;
        set => provideFirstUserPrompt = value;
    }

    public int SystemPromptCalls { get; private set; }

    public override ValueTask<string> GetFirstUserPromptAsync(CancellationToken ct)
    {
        return ValueTask.FromResult("首个用户提示");
    }

    public override ValueTask<string> GetSystemPromptAsync(CancellationToken ct)
    {
        SystemPromptCalls++;
        return ValueTask.FromResult("系统提示");
    }

    public override Task InitializeAsync(CancellationToken ct = default)
    {
        return Task.CompletedTask;
    }

    public override Task ExecuteAsync(CancellationToken ct = default)
    {
        return Task.CompletedTask;
    }

    public override IEnumerable<SimpleFileInfo> GetInitializedFiles()
    {
        return [];
    }
}

internal sealed record ChatCall(
    IReadOnlyList<AiChatMessage> Messages,
    ChatOptions Options,
    CancellationToken Token,
    bool IsStreaming);

/// <summary>
/// 可控的假聊天客户端。它记录调用参数，并把响应委托给测试用例设置的函数。
/// </summary>
internal sealed class FakeChatClient : IChatClient
{
    public string Model { get; set; } = "fake-model";

    public Func<IReadOnlyList<AiChatMessage>, ChatOptions, CancellationToken, Task<string>> OnGetResponse { get; set; }

    public Func<IReadOnlyList<AiChatMessage>, ChatOptions, CancellationToken, IAsyncEnumerable<string>>
        OnGetStreaming { get; set; }

    public List<ChatCall> Calls { get; } = [];

    public Task<string> GetResponseAsync(IEnumerable<AiChatMessage> messages, ChatOptions options = null,
        CancellationToken cancellationToken = default)
    {
        var list = messages.ToList();
        Calls.Add(new ChatCall(list, options, cancellationToken, false));
        return OnGetResponse?.Invoke(list, options, cancellationToken) ?? Task.FromResult(string.Empty);
    }

    public IAsyncEnumerable<string> GetStreamingResponseAsync(IEnumerable<AiChatMessage> messages,
        ChatOptions options = null, CancellationToken ct = default)
    {
        var list = messages.ToList();
        Calls.Add(new ChatCall(list, options, ct, true));
        return OnGetStreaming?.Invoke(list, options, ct) ?? EmptyAsync();
    }

    private static async IAsyncEnumerable<string> EmptyAsync()
    {
        await Task.CompletedTask;
        yield break;
    }

    public void Dispose()
    {
    }
}

internal static class FakeChatClientFactory
{
    public static FakeChatClient Returning(string response)
    {
        return new FakeChatClient
        {
            OnGetResponse = (_, _, _) => Task.FromResult(response),
            OnGetStreaming = (_, _, _) => Yielding(response)
        };
    }

    public static async IAsyncEnumerable<string> Yielding(params string[] items)
    {
        foreach (string item in items)
        {
            yield return item;
        }

        await Task.CompletedTask;
    }

    /// <summary>
    /// 先产出一个分片，然后等待外部放行；取消时抛出 OperationCanceledException。
    /// </summary>
    public static async IAsyncEnumerable<string> YieldThenWait(string first, Task gate,
        [EnumeratorCancellation] CancellationToken ct)
    {
        yield return first;
        await gate.WaitAsync(ct);
        yield return "after";
    }

    /// <summary>
    /// 先产出一个分片，然后永远等待直到被取消；用于验证取消路径。
    /// </summary>
    public static async IAsyncEnumerable<string> YieldThenHang(string first,
        [EnumeratorCancellation] CancellationToken ct)
    {
        yield return first;
        await Task.Delay(Timeout.InfiniteTimeSpan, ct);
        yield return "unreachable";
    }

    /// <summary>
    /// 在首次枚举时抛出指定异常。
    /// </summary>
    public static async IAsyncEnumerable<string> Throwing(Exception exception)
    {
        await Task.CompletedTask;
        if (exception != null)
        {
            throw exception;
        }

        yield break;
    }
}

internal static class LlmCallerTestHelper
{
    private static readonly FieldInfo CacheField = typeof(LlmCallerService).GetField("ClientCache",
        BindingFlags.Static | BindingFlags.NonPublic)!;

    /// <summary>
    /// 把假客户端写入 LlmCallerService 的静态弱键缓存，使被测调用不触网。
    /// </summary>
    public static void InjectClient(AiProviderConfig config, IChatClient client)
    {
        var cache = (ConditionalWeakTable<AiProviderConfig, IChatClient>)CacheField.GetValue(null)!;
        cache.AddOrUpdate(config, client);
    }
}

/// <summary>
/// 替换 GlobalConfigs.Instance.AiProviders，并在用例结束时恢复。
/// </summary>
internal sealed class AiProviderGlobalScope : IDisposable
{
    private readonly AiProvidersConfig original;
    private readonly GlobalConfigs instance;

    public AiProviderGlobalScope(params AiProviderConfig[] providers)
    {
        instance = GlobalConfigs.Instance;
        original = instance.AiProviders;
        Config = new AiProvidersConfig
        {
            Providers = new ObservableCollection<AiProviderConfig>(providers)
        };
        instance.AiProviders = Config;
    }

    public AiProvidersConfig Config { get; }

    public void Dispose()
    {
        instance.AiProviders = original;
    }
}

/// <summary>
/// 替换静态 HostServices.Provider，并在用例结束时恢复。
/// </summary>
internal sealed class HostServicesScope : IDisposable
{
    private static readonly PropertyInfo ProviderProperty = typeof(HostServices).GetProperty("Provider",
        BindingFlags.Static | BindingFlags.NonPublic)!;

    private readonly IServiceProvider previous;
    private readonly ServiceProvider provider;

    public HostServicesScope(Action<IServiceCollection> configure)
    {
        previous = (IServiceProvider)ProviderProperty.GetValue(null);
        var services = new ServiceCollection();
        configure(services);
        provider = services.BuildServiceProvider();
        ProviderProperty.SetValue(null, provider);
    }

    public void Dispose()
    {
        ProviderProperty.SetValue(null, previous);
        provider.Dispose();
    }
}

/// <summary>
/// 只记录错误对话框的假 IDialogService，其余成员不支持。
/// </summary>
internal sealed class RecordingDialogService : IDialogService
{
    public List<(string Title, Exception Exception)> Errors { get; } = [];

    public List<(string Title, string Message, string Detail)> Warnings { get; } = [];

    public TopLevel DefaultOwner
    {
        get => null;
        set { }
    }

    public DialogContainerType ContainerType { get; set; }

    public Task ShowOkDialogAsync(string title, string message = null, string detail = null)
    {
        throw new NotSupportedException();
    }

    public Task ShowWarningDialogAsync(string title, string message = null, string detail = null)
    {
        Warnings.Add((title, message, detail));
        return Task.CompletedTask;
    }

    public Task<bool> ShowErrorDialogAsync(string title, string message = null, string detail = null,
        bool retryButton = false)
    {
        throw new NotSupportedException();
    }

    public Task<bool> ShowErrorDialogAsync(string title, Exception ex, bool retryButton = false)
    {
        Errors.Add((title, ex));
        return Task.FromResult(false);
    }

    public Task<bool?> ShowYesNoDialogAsync(string title, string message = null, string detail = null,
        bool cancelButon = false)
    {
        throw new NotSupportedException();
    }

    public Task<string> ShowInputTextDialogAsync(string title, string message, string defaultText = null,
        string watermark = null, Func<string, ValidationResult> validation = null)
    {
        throw new NotSupportedException();
    }

    public Task<string> ShowInputMultiLinesTextDialogAsync(string title, string message, int minLines = 3,
        int maxLines = 10, string defaultText = null, string watermark = null,
        Func<string, ValidationResult> validation = null)
    {
        throw new NotSupportedException();
    }

    public Task<string> ShowInputPasswordDialogAsync(string title, string message, string watermark = null,
        Func<string, ValidationResult> validation = null)
    {
        throw new NotSupportedException();
    }

    public Task<T?> ShowInputNumberDialogAsync<T>(string title, string message, string watermark = null)
        where T : struct, INumber<T>
    {
        throw new NotSupportedException();
    }

    public Task<T?> ShowInputNumberDialogAsync<T>(string title, string message, T defaultValue,
        string watermark = null) where T : struct, INumber<T>
    {
        throw new NotSupportedException();
    }

    public Task<int?> ShowSelectItemDialog(string title, IList<SelectDialogItem> items, string message = null,
        object buttonContent = null, Action buttonCommand = null)
    {
        throw new NotSupportedException();
    }

    public Task<bool> ShowCheckItemDialog(string title, IList<CheckDialogItem> items, string message = null,
        int minCheckCount = 0, int maxCheckCount = int.MaxValue)
    {
        throw new NotSupportedException();
    }

    public Task ShowCustomDialogAsync(DialogHost dialog)
    {
        throw new NotSupportedException();
    }

    public Task<T> ShowCustomDialogAsync<T>(DialogHost dialog)
    {
        throw new NotSupportedException();
    }
}

/// <summary>
/// 不带真实 DI 容器依赖的 ViewModelServices；只提供对话框与 AppConfig。
/// </summary>
internal static class TestViewModelServices
{
    public static ViewModelServices Create(AppConfig appConfig = null, RecordingDialogService dialog = null)
    {
        return new ViewModelServices(dialog ?? new RecordingDialogService(), null, null, null, appConfig);
    }
}

internal sealed class TestChatViewModel(ViewModelServices services)
    : AiChatViewModelBase<TestAiService, TestAiConfig>(services)
{
    public TestAiService ServiceInstance => Service;

    public void InvokeOnConfigChanged()
    {
        OnConfigChanged();
    }
}

internal sealed class TestTwoStepViewModel(ViewModelServices services)
    : AiTwoStepViewModelBase<TestAiTwoStepService, TestAiConfig>(services)
{
}
