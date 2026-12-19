using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Models;
using ArchiveMaster.Services;
using ArchiveMaster.ViewModels;

namespace ArchiveMaster.Tests.CoreAI;

public class LlmCallerServiceTests
{
    private static AiProviderConfig CreateConfig(string url = "http://fake.test", string model = "test-model",
        string name = "测试提供者", AiProviderType type = AiProviderType.OpenAI)
    {
        return new AiProviderConfig
        {
            Name = name,
            Type = type,
            Url = url,
            Model = model
        };
    }

    private static async Task<List<string>> CollectAsync(IAsyncEnumerable<string> source)
    {
        var list = new List<string>();
        await foreach (string item in source)
        {
            list.Add(item);
        }

        return list;
    }

    private static AiChatMessage[] TwoMessages()
    {
        return
        [
            AiChatMessage.CreateSystemMessage("sys"),
            AiChatMessage.CreateUserMessage("user")
        ];
    }

    [Theory]
    [InlineData("", "model")]
    [InlineData("   ", "model")]
    [InlineData("http://fake.test", "")]
    [InlineData("http://fake.test", "   ")]
    public void Constructor_MissingUrlOrModel_ThrowsArgumentExceptionWithProviderName(string url, string model)
    {
        var config = CreateConfig(url, model, name: "我的提供者");

        var ex = Assert.Throws<ArgumentException>(() => new LlmCallerService(config));

        Assert.Contains("我的提供者", ex.Message);
    }

    [Fact]
    public void Constructor_NullConfig_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new LlmCallerService(null));
    }

    [Fact]
    public void Constructor_ValidConfig_IsExposed()
    {
        var config = CreateConfig();

        var service = new LlmCallerService(config);

        Assert.Same(config, service.Config);
    }

    [Fact]
    public async Task CallAsync_SystemAndUserPrompt_CreatesMessagesAndForwardsOptionsAndToken()
    {
        var config = CreateConfig();
        var fake = FakeChatClientFactory.Returning("回答");
        LlmCallerTestHelper.InjectClient(config, fake);
        var service = new LlmCallerService(config);
        using var cts = new CancellationTokenSource();
        var options = new ChatOptions { Temperature = 0.5 };

        string result = await service.CallAsync("系统提示", "用户输入", options, cts.Token);

        Assert.Equal("回答", result);
        var call = Assert.Single(fake.Calls);
        Assert.False(call.IsStreaming);
        Assert.Same(options, call.Options);
        Assert.Equal(cts.Token, call.Token);
        Assert.Equal(["system", "user"], call.Messages.Select(m => m.Sender.ToString().ToLower()));
        Assert.Equal(["系统提示", "用户输入"], call.Messages.Select(m => m.FullText));
    }

    [Fact]
    public async Task CallAsync_Messages_ForwardsMessages()
    {
        var config = CreateConfig();
        var fake = FakeChatClientFactory.Returning("回答");
        LlmCallerTestHelper.InjectClient(config, fake);
        var service = new LlmCallerService(config);
        AiChatMessage[] messages = TwoMessages();

        string result = await service.CallAsync(messages);

        Assert.Equal("回答", result);
        var call = Assert.Single(fake.Calls);
        Assert.Equal(2, call.Messages.Count);
        Assert.Equal("sys", call.Messages[0].FullText);
        Assert.Equal("user", call.Messages[1].FullText);
    }

    [Fact]
    public async Task CallAsync_ClientException_IsWrappedWithChineseMessage()
    {
        var config = CreateConfig();
        var fake = new FakeChatClient
        {
            OnGetResponse = (_, _, _) => throw new InvalidOperationException("boom")
        };
        LlmCallerTestHelper.InjectClient(config, fake);
        var service = new LlmCallerService(config);

        var ex = await Assert.ThrowsAsync<Exception>(() => service.CallAsync("s", "u"));

        Assert.Equal("AI模型调用失败（boom）", ex.Message);
        Assert.IsType<InvalidOperationException>(ex.InnerException);
    }

    [Fact]
    public async Task CallAsync_OperationCanceled_IsNotWrapped()
    {
        var config = CreateConfig();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var fake = new FakeChatClient
        {
            OnGetResponse = (_, _, _) => Task.FromException<string>(new OperationCanceledException("cancelled"))
        };
        LlmCallerTestHelper.InjectClient(config, fake);
        var service = new LlmCallerService(config);

        var ex = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.CallAsync("s", "u", ct: cts.Token));

        Assert.Equal("cancelled", ex.Message);
    }

    [Fact]
    public async Task CallAsync_OperationCanceledWithoutCallerCancellation_IsWrapped()
    {
        var config = CreateConfig();
        var fake = new FakeChatClient
        {
            OnGetResponse = (_, _, _) => Task.FromException<string>(new OperationCanceledException("timeout"))
        };
        LlmCallerTestHelper.InjectClient(config, fake);
        var service = new LlmCallerService(config);

        var ex = await Assert.ThrowsAsync<Exception>(() => service.CallAsync("s", "u"));

        Assert.Equal("AI模型调用失败（timeout）", ex.Message);
        Assert.IsType<OperationCanceledException>(ex.InnerException);
    }

    [Fact]
    public async Task CallAsync_UnknownProviderType_ThrowsArgumentOutOfRangeException()
    {
        var config = CreateConfig(type: (AiProviderType)999);
        var service = new LlmCallerService(config);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.CallAsync("s", "u"));
    }

    [Fact]
    public async Task ClientCache_SameConfigInstance_ReusesInjectedClient()
    {
        var config = CreateConfig();
        var fake = FakeChatClientFactory.Returning("回答");
        LlmCallerTestHelper.InjectClient(config, fake);
        var service = new LlmCallerService(config);

        await service.CallAsync("s", "u");
        await service.CallAsync("s", "u");

        Assert.Equal(2, fake.Calls.Count);
    }

    [Fact]
    public async Task ClientCache_DifferentConfigInstances_AreIndependent()
    {
        var firstConfig = CreateConfig();
        var secondConfig = CreateConfig();
        var firstFake = FakeChatClientFactory.Returning("甲");
        var secondFake = FakeChatClientFactory.Returning("乙");
        LlmCallerTestHelper.InjectClient(firstConfig, firstFake);
        LlmCallerTestHelper.InjectClient(secondConfig, secondFake);

        Assert.Equal("甲", await new LlmCallerService(firstConfig).CallAsync("s", "u"));
        Assert.Equal("乙", await new LlmCallerService(secondConfig).CallAsync("s", "u"));
        Assert.Single(firstFake.Calls);
        Assert.Single(secondFake.Calls);
    }

    [Fact]
    public async Task CallStreamAsync_SystemAndUserPrompt_YieldsParts()
    {
        var config = CreateConfig();
        var fake = new FakeChatClient
        {
            OnGetStreaming = (_, _, _) => FakeChatClientFactory.Yielding("a", "b")
        };
        LlmCallerTestHelper.InjectClient(config, fake);
        var service = new LlmCallerService(config);

        var parts = await CollectAsync(service.CallStreamAsync("系统", "用户"));

        Assert.Equal(["a", "b"], parts);
        var call = Assert.Single(fake.Calls);
        Assert.True(call.IsStreaming);
        Assert.Equal(["系统", "用户"], call.Messages.Select(m => m.FullText));
    }

    [Fact]
    public async Task CallStreamAsync_Messages_YieldsParts()
    {
        var config = CreateConfig();
        var fake = new FakeChatClient
        {
            OnGetStreaming = (_, _, _) => FakeChatClientFactory.Yielding("a", "b")
        };
        LlmCallerTestHelper.InjectClient(config, fake);
        var service = new LlmCallerService(config);

        var parts = await CollectAsync(service.CallStreamAsync(TwoMessages()));

        Assert.Equal(["a", "b"], parts);
    }

    [Fact]
    public async Task CallWithStreamAsync_SystemAndUser_InvokesCallbackAndConcatenates()
    {
        var config = CreateConfig();
        var fake = new FakeChatClient
        {
            OnGetStreaming = (_, _, _) => FakeChatClientFactory.Yielding("a", "b")
        };
        LlmCallerTestHelper.InjectClient(config, fake);
        var service = new LlmCallerService(config);
        var received = new List<string>();

        string result = await service.CallWithStreamAsync("s", "u", null, (_, e) => received.Add(e.Value));

        Assert.Equal("ab", result);
        Assert.Equal(["a", "b"], received);
    }

    [Fact]
    public async Task CallWithStreamAsync_Messages_InvokesCallbackAndConcatenates()
    {
        var config = CreateConfig();
        var fake = new FakeChatClient
        {
            OnGetStreaming = (_, _, _) => FakeChatClientFactory.Yielding("a", "b")
        };
        LlmCallerTestHelper.InjectClient(config, fake);
        var service = new LlmCallerService(config);
        var received = new List<string>();

        string result = await service.CallWithStreamAsync(TwoMessages(), null, (_, e) => received.Add(e.Value));

        Assert.Equal("ab", result);
        Assert.Equal(["a", "b"], received);
    }

    [Fact]
    public async Task CallWithStreamAsync_Canceled_ThrowOnCancelFalse_ReturnsPartialResult()
    {
        var config = CreateConfig();
        using var cts = new CancellationTokenSource();
        var fake = new FakeChatClient
        {
            OnGetStreaming = (_, _, ct) => FakeChatClientFactory.YieldThenHang("first", ct)
        };
        LlmCallerTestHelper.InjectClient(config, fake);
        var service = new LlmCallerService(config);
        var received = new List<string>();

        string result = await service.CallWithStreamAsync(TwoMessages(), null, (_, e) =>
        {
            received.Add(e.Value);
            cts.Cancel();
        }, throwOnCancel: false, ct: cts.Token);

        Assert.Equal("first", result);
        Assert.Equal(["first"], received);
        Assert.True(cts.IsCancellationRequested);
    }

    [Fact]
    public async Task CallWithStreamAsync_Canceled_ThrowOnCancelTrue_Rethrows()
    {
        var config = CreateConfig();
        using var cts = new CancellationTokenSource();
        var fake = new FakeChatClient
        {
            OnGetStreaming = (_, _, ct) => FakeChatClientFactory.YieldThenHang("first", ct)
        };
        LlmCallerTestHelper.InjectClient(config, fake);
        var service = new LlmCallerService(config);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.CallWithStreamAsync(TwoMessages(), null, (_, _) => cts.Cancel(), throwOnCancel: true,
                ct: cts.Token));
    }

    [Fact]
    public async Task CallWithStreamAsync_SystemAndUser_Canceled_Propagates()
    {
        var config = CreateConfig();
        using var cts = new CancellationTokenSource();
        var fake = new FakeChatClient
        {
            OnGetStreaming = (_, _, ct) => FakeChatClientFactory.YieldThenHang("first", ct)
        };
        LlmCallerTestHelper.InjectClient(config, fake);
        var service = new LlmCallerService(config);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.CallWithStreamAsync("s", "u", null, (_, _) => cts.Cancel(), cts.Token));
    }

    [Fact]
    public async Task CallStreamAsync_ClientException_IsWrappedWithChineseMessage()
    {
        var config = CreateConfig();
        var fake = new FakeChatClient
        {
            OnGetStreaming = (_, _, _) => FakeChatClientFactory.Throwing(new InvalidOperationException("boom"))
        };
        LlmCallerTestHelper.InjectClient(config, fake);
        var service = new LlmCallerService(config);

        var ex = await Assert.ThrowsAsync<Exception>(() => CollectAsync(service.CallStreamAsync(TwoMessages())));

        Assert.Equal("AI模型调用失败（boom）", ex.Message);
        Assert.IsType<InvalidOperationException>(ex.InnerException);
    }

    [Fact]
    public async Task CallWithStreamAsync_OperationCanceledWithoutCallerCancellation_IsWrapped()
    {
        var config = CreateConfig();
        var fake = new FakeChatClient
        {
            OnGetStreaming = (_, _, _) => FakeChatClientFactory.Throwing(new OperationCanceledException("timeout"))
        };
        LlmCallerTestHelper.InjectClient(config, fake);
        var service = new LlmCallerService(config);

        var ex = await Assert.ThrowsAsync<Exception>(() => service.CallWithStreamAsync(TwoMessages()));

        Assert.Equal("AI模型调用失败（timeout）", ex.Message);
        Assert.IsType<OperationCanceledException>(ex.InnerException);
    }

    [Fact]
    public async Task CallStreamAsync_PreCanceledToken_StopsBeforeYielding()
    {
        var config = CreateConfig();
        var fake = new FakeChatClient
        {
            OnGetStreaming = (_, _, ct) => FakeChatClientFactory.Yielding("a", "b")
        };
        LlmCallerTestHelper.InjectClient(config, fake);
        var service = new LlmCallerService(config);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CollectAsync(service.CallStreamAsync(TwoMessages(), null, cts.Token)));
    }
}
