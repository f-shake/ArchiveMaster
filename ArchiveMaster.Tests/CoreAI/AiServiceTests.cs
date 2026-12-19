using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Models;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;

namespace ArchiveMaster.Tests.CoreAI;

public class AiServiceTests
{
    private static AiProviderConfig CreateProviderConfig()
    {
        return new AiProviderConfig
        {
            Name = "测试提供者",
            Type = AiProviderType.OpenAI,
            Url = "http://fake.test",
            Model = "test-model"
        };
    }

    [Fact]
    public void MaxLength_IsSameForBothServiceBases()
    {
        Assert.Equal(300_000, AiServiceBase<TestAiConfig>.MaxLength);
        Assert.Equal(300_000, AiTwoStepServiceBase<TestAiConfig>.MaxLength);
    }

    [Fact]
    public void AiServiceBase_OnAiTextGenerate_RaisesEventWithItem()
    {
        using var workspace = new TempWorkspace();
        var service = new TestAiService(TestAppConfig.Create(workspace));
        try
        {
            var received = new List<LlmOutputItem>();
            service.AiTextGenerate += (sender, e) =>
            {
                Assert.Same(service, sender);
                received.Add(e.Value);
            };

            service.OnAiTextGenerate(new LlmOutputItem("分片"));

            var item = Assert.Single(received);
            Assert.Equal("分片", item.Text);
        }
        finally
        {
            service.Dispose();
        }
    }

    [Fact]
    public void AiServiceBase_PostProcessLine_DefaultReturnsInput()
    {
        using var workspace = new TempWorkspace();
        var service = new TestAiService(TestAppConfig.Create(workspace));
        try
        {
            Assert.Equal("abc", service.PostProcessLine("abc"));
        }
        finally
        {
            service.Dispose();
        }
    }

    [Fact]
    public async Task AiServiceBase_Properties_ExposePromptSettings()
    {
        using var workspace = new TempWorkspace();
        var service = new TestAiService(TestAppConfig.Create(workspace))
        {
            ProvideFirstUserPromptOption = true,
            SystemPrompt = "系统",
            FirstUserPrompt = "首个"
        };
        try
        {
            Assert.True(service.ProvideFirstUserPrompt);
            Assert.Null(service.ChatOptions);
            Assert.Equal("系统", await service.GetSystemPromptAsync(CancellationToken.None));
            Assert.Equal("首个", await service.GetFirstUserPromptAsync(CancellationToken.None));
            Assert.Equal(1, service.SystemPromptCalls);
            Assert.Equal(1, service.FirstUserPromptCalls);
        }
        finally
        {
            service.Dispose();
        }
    }

    [Fact]
    public void AiServiceBase_AI_ReturnsCurrentGlobalProvider()
    {
        using var workspace = new TempWorkspace();
        var provider = CreateProviderConfig();
        using var providerScope = new AiProviderGlobalScope(provider);
        var service = new TestAiService(TestAppConfig.Create(workspace));
        try
        {
            Assert.Same(provider, service.AI);
        }
        finally
        {
            service.Dispose();
        }
    }

    [Fact]
    public void AiServiceBase_Reset_IsDelegatedToSubclass()
    {
        using var workspace = new TempWorkspace();
        var service = new TestAiService(TestAppConfig.Create(workspace));
        try
        {
            service.Reset();

            Assert.Equal(1, service.ResetCalls);
        }
        finally
        {
            service.Dispose();
        }
    }

    [Fact]
    public void AiTwoStepServiceBase_OnAiTextGenerate_RaisesEventWithItem()
    {
        using var workspace = new TempWorkspace();
        var service = new TestAiTwoStepService(TestAppConfig.Create(workspace));
        try
        {
            var received = new List<string>();
            service.AiTextGenerate += (sender, e) =>
            {
                Assert.Same(service, sender);
                received.Add(e.Value.Text);
            };

            service.OnAiTextGenerate("内容");

            Assert.Equal(["内容"], received);
        }
        finally
        {
            service.Dispose();
        }
    }

    [Fact]
    public async Task AiTwoStepServiceBase_Properties_ExposePromptSettings()
    {
        using var workspace = new TempWorkspace();
        var provider = CreateProviderConfig();
        using var providerScope = new AiProviderGlobalScope(provider);
        var service = new TestAiTwoStepService(TestAppConfig.Create(workspace))
        {
            ProvideFirstUserPromptOption = true
        };
        try
        {
            Assert.Same(provider, service.AI);
            Assert.Null(service.ChatOptions);
            Assert.True(service.ProvideFirstUserPrompt);
            Assert.Equal("系统提示", await service.GetSystemPromptAsync(CancellationToken.None));
            Assert.Equal("首个用户提示", await service.GetFirstUserPromptAsync(CancellationToken.None));
            Assert.Equal("abc", service.PostProcessLine("abc"));
        }
        finally
        {
            service.Dispose();
        }
    }

    [Fact]
    public void CheckTextSource_NullOrWhitespace_ThrowsArgumentException()
    {
        using var workspace = new TempWorkspace();
        var service = new TestAiService(TestAppConfig.Create(workspace));
        try
        {
            var nullEx = Assert.Throws<ArgumentException>(() =>
                service.CheckTextSource(null, 10, "系统提示词"));
            var whitespaceEx = Assert.Throws<ArgumentException>(() =>
                service.CheckTextSource("   ", 10, "系统提示词"));
            var emptyEx = Assert.Throws<ArgumentException>(() =>
                service.CheckTextSource("", 10, "系统提示词"));

            Assert.Equal("系统提示词为空", nullEx.Message);
            Assert.Equal("系统提示词为空", whitespaceEx.Message);
            Assert.Equal("系统提示词为空", emptyEx.Message);
        }
        finally
        {
            service.Dispose();
        }
    }

    [Fact]
    public void CheckTextSource_AtLimit_DoesNotThrow()
    {
        using var workspace = new TempWorkspace();
        var service = new TestAiService(TestAppConfig.Create(workspace));
        try
        {
            service.CheckTextSource(new string('a', 10), 10, "文本");
        }
        finally
        {
            service.Dispose();
        }
    }

    [Fact]
    public void CheckTextSource_OverLimit_ThrowsArgumentOutOfRangeException()
    {
        using var workspace = new TempWorkspace();
        var service = new TestAiService(TestAppConfig.Create(workspace));
        try
        {
            var ex = Assert.Throws<ArgumentOutOfRangeException>(() =>
                service.CheckTextSource(new string('a', 11), 10, "用户输入"));

            Assert.Equal("text", ex.ParamName);
            Assert.Contains("用户输入长度超过限制（10）", ex.Message);
        }
        finally
        {
            service.Dispose();
        }
    }

    [Fact]
    public async Task CallAiWithStreamAsync_ForwardsChunksToEventAndAssistantMessage()
    {
        using var workspace = new TempWorkspace();
        using var globalState = new GlobalStateScope();
        var provider = CreateProviderConfig();
        var fake = new FakeChatClient
        {
            OnGetStreaming = (_, _, _) => FakeChatClientFactory.Yielding("甲", "乙")
        };
        LlmCallerTestHelper.InjectClient(provider, fake);
        using var providerScope = new AiProviderGlobalScope(provider);
        var service = new TestAiService(TestAppConfig.Create(workspace));
        var received = new List<string>();
        service.AiTextGenerate += (_, e) => received.Add(e.Value);
        var assistantMessage = AiChatMessage.CreateAssistantMessage();
        try
        {
            string result = await service.CallAiWithStreamAsync(
                [AiChatMessage.CreateUserMessage("问题")], assistantMessage);

            Assert.Equal("甲乙", result);
            Assert.Equal(["甲", "乙"], received);
            Assert.True(assistantMessage.IsFrozen);
            Assert.Equal("甲乙", Flatten(assistantMessage.FullText));
            Assert.Equal("甲乙", Flatten(assistantMessage.PlainText));
            var call = Assert.Single(fake.Calls);
            Assert.True(call.IsStreaming);
            Assert.Null(call.Options);
        }
        finally
        {
            service.Dispose();
        }
    }

    [Fact]
    public async Task CallAiWithStreamAsync_NullAssistant_ReturnsResult()
    {
        using var workspace = new TempWorkspace();
        using var globalState = new GlobalStateScope();
        var provider = CreateProviderConfig();
        var fake = FakeChatClientFactory.Returning("回答");
        LlmCallerTestHelper.InjectClient(provider, fake);
        using var providerScope = new AiProviderGlobalScope(provider);
        var service = new TestAiService(TestAppConfig.Create(workspace));
        try
        {
            string result = await service.CallAiWithStreamAsync(
                [AiChatMessage.CreateUserMessage("问题")], null);

            Assert.Equal("回答", result);
        }
        finally
        {
            service.Dispose();
        }
    }

    [Fact]
    public async Task CallAiWithStreamAsync_StreamFailure_CompletesAssistantAndRethrows()
    {
        using var workspace = new TempWorkspace();
        using var globalState = new GlobalStateScope();
        var provider = CreateProviderConfig();
        var fake = new FakeChatClient
        {
            OnGetStreaming = (_, _, _) => FakeChatClientFactory.Throwing(new InvalidOperationException("boom"))
        };
        LlmCallerTestHelper.InjectClient(provider, fake);
        using var providerScope = new AiProviderGlobalScope(provider);
        var service = new TestAiService(TestAppConfig.Create(workspace));
        var assistantMessage = AiChatMessage.CreateAssistantMessage();
        try
        {
            var ex = await Assert.ThrowsAsync<Exception>(() =>
                service.CallAiWithStreamAsync([AiChatMessage.CreateUserMessage("问题")], assistantMessage));

            Assert.Equal("AI模型调用失败（boom）", ex.Message);
            Assert.IsType<InvalidOperationException>(ex.InnerException);
            Assert.True(assistantMessage.IsFrozen);
        }
        finally
        {
            service.Dispose();
        }
    }

    private static string Flatten(string text)
    {
        return text.Replace("\r", "").Replace("\n", "");
    }
}
