using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Events;
using ArchiveMaster.Models;
using ArchiveMaster.ViewModels;
using Serilog;

namespace ArchiveMaster.Services;

public class LlmCallerService
{
    public LlmCallerService(AiProviderConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        if (string.IsNullOrWhiteSpace(config.Url))
        {
            throw new ArgumentException($"AI提供商{config.Name}的地址为空");
        }

        if (string.IsNullOrWhiteSpace(config.Model))
        {
            throw new ArgumentException($"AI提供商{config.Name}的模型名为空");
        }

        Config = config;
    }

    public AiProviderConfig Config { get; }

    public async Task<string> CallAsync(string systemPrompt, string userPrompt, ChatOptions options = null,
        CancellationToken ct = default)
    {
        var sys = AiChatMessage.CreateSystemMessage(systemPrompt);
        var user = AiChatMessage.CreateUserMessage(userPrompt);
        return await GetResponseAsync([sys, user], options, ct);
    }
    public async Task<string> CallAsync(IEnumerable<AiChatMessage> messages, ChatOptions options = null,
        CancellationToken ct = default)
    {
        return await GetResponseAsync(messages, options, ct);
    }

    public async IAsyncEnumerable<string> CallStreamAsync(string systemPrompt, string userPrompt,
        ChatOptions options = null,
        [EnumeratorCancellation]
        CancellationToken ct = default)
    {
        // LogPrompt(systemPrompt, userPrompt, true);
        var sys = AiChatMessage.CreateSystemMessage(systemPrompt);
        var user = AiChatMessage.CreateUserMessage(userPrompt);
        await foreach (var p in GetStreamResponseAsync([sys, user], options, ct))
        {
            yield return p;
        }
    }

    public async IAsyncEnumerable<string> CallStreamAsync(IEnumerable<AiChatMessage> messages,
        ChatOptions options = null,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        await foreach (var p in GetStreamResponseAsync(messages, options, ct))
        {
            yield return p;
        }
    }

    public async Task<string> CallWithStreamAsync(string systemPrompt, string userPrompt,
        ChatOptions options = null,
        GenericEventHandler<LlmOutputItem> onStreamUpdate = null,
        CancellationToken ct = default)
    {
        List<string> result = new List<string>();
        await foreach (var part in CallStreamAsync(systemPrompt, userPrompt, options, ct))
        {
            onStreamUpdate?.Invoke(this, new GenericEventArgs<LlmOutputItem>(part));
            result.Add(part);
        }

        return string.Concat(result);
    }

    public async Task<string> CallWithStreamAsync(IEnumerable<AiChatMessage> messages,
        ChatOptions options = null,
        GenericEventHandler<LlmOutputItem> onStreamUpdate = null,
        bool throwOnCancel = false,
        CancellationToken ct = default)
    {
        List<string> result = new List<string>();
        try
        {
            await foreach (var part in CallStreamAsync(messages, options, ct))
            {
                onStreamUpdate?.Invoke(this, new GenericEventArgs<LlmOutputItem>(part));
                result.Add(part);
            }
        }
        catch (OperationCanceledException)
        {
            if (throwOnCancel)
            {
                throw;
            }
        }

        return string.Concat(result);
    }

    // 用弱键缓存：AiProvidersViewModel 每次关闭设置页都会重建 AiProviderConfig 实例，
    // 以实例为键可保证同一实例复用连接池，同时让被替换掉的实例连同客户端一起可回收
    // （值持有 Config 是允许的，ConditionalWeakTable 会把这种环按弱引用处理）。
    private static readonly ConditionalWeakTable<AiProviderConfig, IChatClient> ClientCache = new();

    private IChatClient GetChatClient()
    {
        // 复用 ChatClient/HttpClient：逐图打标时每次新建会把连接池和句柄耗尽
        return ClientCache.GetValue(Config, _ => Config.Type switch
        {
            AiProviderType.OpenAI => new OpenAIChatClient(Config),
            AiProviderType.Ollama => new OllamaChatClient(Config),
            // AiProviderType.OpenAICompatible => new OpenAICompatibleChatClient(Config),
            _ => throw new ArgumentOutOfRangeException()
        });
    }

    private async Task<string> GetResponseAsync(IEnumerable<AiChatMessage> messages, ChatOptions options = null,
                            CancellationToken ct = default)
    {
        var chatClient = GetChatClient();
        string response;
        try
        {
            response = await chatClient.GetResponseAsync(messages, options, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new Exception($"AI模型调用失败（{ex.Message}）", ex);
        }

        Debug.WriteLine($"AI回答：{response}");
        Log.Logger.Information("AI回答：{ResponseText}", response);
        Debug.WriteLine("AI调用完成");
        return response;
    }
    private async IAsyncEnumerable<string> GetStreamResponseAsync(
        IEnumerable<AiChatMessage> messages,
        ChatOptions options = null,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var chatClient = GetChatClient();

        Debug.WriteLine("AI开始回答");
        StringBuilder str = new StringBuilder("AI回答：");

        IAsyncEnumerable<string> items = null;
        try
        {
            items = chatClient.GetStreamingResponseAsync(messages, options, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new Exception($"AI模型调用失败（{ex.Message}）", ex);
        }

        await using IAsyncEnumerator<string> enumerator = items.GetAsyncEnumerator(ct);
        while (true)
        {
            bool hasNext;
            try
            {
                hasNext = await enumerator.MoveNextAsync();
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new Exception($"AI模型调用失败（{ex.Message}）", ex);
            }

            if (!hasNext)
            {
                break;
            }

            string item = enumerator.Current;
            Debug.Write(item);
            str.Append(item);
            ct.ThrowIfCancellationRequested();
            yield return item;
        }

        Log.Logger.Information(str.ToString());
        Debug.WriteLine("AI流式调用完成");
    }
}
