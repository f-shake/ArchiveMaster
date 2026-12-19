using System.Reflection;
using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;

namespace ArchiveMaster.Tests.CoreAI;

public class AiConversationTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private sealed class Fixture : IDisposable
    {
        private readonly GlobalStateScope globalState;
        private readonly AiProviderGlobalScope providerScope;

        public Fixture(FakeChatClient fake, bool provideFirstUserPrompt = false)
        {
            Workspace = new TempWorkspace();
            globalState = new GlobalStateScope();
            Dialog = new RecordingDialogService();
            Provider = new AiProviderConfig
            {
                Name = "测试提供者",
                Type = AiProviderType.OpenAI,
                Url = "http://fake.test",
                Model = "test-model"
            };
            LlmCallerTestHelper.InjectClient(Provider, fake);
            providerScope = new AiProviderGlobalScope(Provider);

            AppConfig appConfig = TestAppConfig.Create(Workspace);
            Service = new TestAiService(appConfig)
            {
                ProvideFirstUserPromptOption = provideFirstUserPrompt
            };
            Conversation = new AiConversation(TestViewModelServices.Create(appConfig, Dialog));
            Conversation.BindService(Service);
            Conversation.Reset();
        }

        public TempWorkspace Workspace { get; }

        public RecordingDialogService Dialog { get; }

        public AiProviderConfig Provider { get; }

        public TestAiService Service { get; }

        public AiConversation Conversation { get; }

        public void Dispose()
        {
            Service.Dispose();
            providerScope.Dispose();
            globalState.Dispose();
            Workspace.Dispose();
        }
    }

    private static string Flatten(string text)
    {
        return text.Replace("\r", "").Replace("\n", "");
    }

    [Fact]
    public void AddMessages_AppendToListAndExposeLastPerType()
    {
        using var fixture = new Fixture(FakeChatClientFactory.Returning("x"));
        AiConversation conversation = fixture.Conversation;
        var system1 = conversation.AddSystemMessage("系统一");
        var system2 = conversation.AddSystemMessage("系统二");
        var user1 = conversation.AddUserMessage("用户一");
        var user2 = conversation.AddUserMessage("用户二");
        var assistant1 = conversation.AddAssistantMessage();
        assistant1.Append("答一");
        assistant1.Complete();
        var assistant2 = conversation.AddAssistantMessage();
        assistant2.Append("答二");
        assistant2.Complete();

        Assert.Equal(6, conversation.Messages.Count);
        Assert.Same(system2, conversation.LastSystemMessage);
        Assert.Same(user2, conversation.LastUserMessage);
        Assert.Same(assistant2, conversation.LastAssistantMessage);
        Assert.Equal("系统二", system2.FullText);
        Assert.Equal("用户一", user1.FullText);
        Assert.True(conversation.LastAssistantMessage.IsFrozen);
    }

    [Fact]
    public void LastMessages_WhenEmpty_ReturnNull()
    {
        using var fixture = new Fixture(FakeChatClientFactory.Returning("x"));

        Assert.Null(fixture.Conversation.LastAssistantMessage);
        Assert.Null(fixture.Conversation.LastSystemMessage);
        Assert.Null(fixture.Conversation.LastUserMessage);
    }

    [Fact]
    public void MessageAppended_IsRaisedOnAddAndOnChildMessageAppend()
    {
        using var fixture = new Fixture(FakeChatClientFactory.Returning("x"));
        AiConversation conversation = fixture.Conversation;
        int count = 0;
        conversation.MessageAppended += (_, _) => count++;

        var assistant = conversation.AddAssistantMessage();
        Assert.Equal(1, count);

        assistant.Append("片段");
        assistant.Complete();

        Assert.Equal(2, count);
    }

    [Fact]
    public void BindService_AndOnEndResponse_UpdateState()
    {
        using var fixture = new Fixture(FakeChatClientFactory.Returning("x"));
        AiConversation conversation = fixture.Conversation;

        Assert.Same(fixture.Service, conversation.Service);

        conversation.CanUserInput = false;
        conversation.OnEndResponse();

        Assert.True(conversation.CanUserInput);
    }

    [Fact]
    public void Reset_WithoutService_ClearsMessagesAndWaitsForGeneratedFirstPrompt()
    {
        using var workspace = new TempWorkspace();
        var conversation = new AiConversation(TestViewModelServices.Create());
        conversation.AddUserMessage("用户");
        var assistant = conversation.AddAssistantMessage();
        assistant.Append("回答");
        assistant.Complete();

        conversation.Reset();

        Assert.Empty(conversation.Messages);
        Assert.False(conversation.CanUserInput);
        Assert.Equal("（自动生成）", conversation.InputText);
    }

    [Fact]
    public void Reset_WithServiceNotProvidingFirstUserPrompt_AllowsInput()
    {
        using var fixture = new Fixture(FakeChatClientFactory.Returning("x"), provideFirstUserPrompt: false);
        AiConversation conversation = fixture.Conversation;
        conversation.AddUserMessage("用户");
        conversation.InputText = "草稿";

        conversation.Reset();

        Assert.Empty(conversation.Messages);
        Assert.True(conversation.CanUserInput);
        Assert.Equal("", conversation.InputText);
    }

    [Fact]
    public void Reset_WithServiceProvidingFirstUserPrompt_DisablesInputAndSetsPlaceholder()
    {
        using var fixture = new Fixture(FakeChatClientFactory.Returning("x"), provideFirstUserPrompt: true);
        AiConversation conversation = fixture.Conversation;
        conversation.AddUserMessage("用户");

        conversation.Reset();

        Assert.Empty(conversation.Messages);
        Assert.False(conversation.CanUserInput);
        Assert.Equal("（自动生成）", conversation.InputText);
    }

    [Fact]
    public async Task Send_FirstMessage_AddsSystemUserAndAssistantMessages()
    {
        var fake = new FakeChatClient
        {
            OnGetStreaming = (_, _, _) => FakeChatClientFactory.Yielding("回答")
        };
        using var fixture = new Fixture(fake);
        AiConversation conversation = fixture.Conversation;
        conversation.InputText = "你好";

        await conversation.SendCommand.ExecuteAsync(null).WaitAsync(Timeout);

        Assert.Equal(3, conversation.Messages.Count);
        Assert.Equal(AiChatMessageSender.System, conversation.Messages[0].Sender);
        Assert.Equal(AiChatMessageSender.User, conversation.Messages[1].Sender);
        Assert.Equal(AiChatMessageSender.Assistant, conversation.Messages[2].Sender);
        Assert.Equal(fixture.Service.SystemPrompt, conversation.Messages[0].FullText);
        Assert.Equal("你好", conversation.Messages[1].FullText);
        Assert.Equal("回答", Flatten(conversation.LastAssistantMessage.PlainText));
        Assert.True(conversation.LastAssistantMessage.IsFrozen);
        Assert.True(conversation.CanUserInput);
        Assert.Equal("", conversation.InputText);
        Assert.Equal(1, fixture.Service.SystemPromptCalls);
        Assert.Equal(0, fixture.Service.FirstUserPromptCalls);
        Assert.Empty(fixture.Dialog.Errors);
        var call = Assert.Single(fake.Calls);
        Assert.True(call.IsStreaming);
        Assert.Equal([fixture.Service.SystemPrompt, "你好"], call.Messages.Select(m => m.FullText));
    }

    [Fact]
    public async Task Send_FirstMessage_WithProvidedFirstUserPrompt_UsesItInsteadOfInputText()
    {
        var fake = new FakeChatClient
        {
            OnGetStreaming = (_, _, _) => FakeChatClientFactory.Yielding("回答")
        };
        using var fixture = new Fixture(fake, provideFirstUserPrompt: true);
        fixture.Service.FirstUserPrompt = "固定首问";
        AiConversation conversation = fixture.Conversation;
        conversation.InputText = "被忽略的输入";

        await conversation.SendCommand.ExecuteAsync(null).WaitAsync(Timeout);

        var userMessage = Assert.Single(conversation.Messages.OfType<AiUserChatMessage>());
        Assert.Equal("固定首问", userMessage.FullText);
        Assert.Equal(1, fixture.Service.FirstUserPromptCalls);
        Assert.Equal(1, fixture.Service.SystemPromptCalls);
        Assert.Equal("", conversation.InputText);
        Assert.True(conversation.CanUserInput);
    }

    [Fact]
    public async Task Send_SecondMessage_AddsUserMessageWithoutRepeatingSystemPrompt()
    {
        var fake = new FakeChatClient
        {
            OnGetStreaming = (_, _, _) => FakeChatClientFactory.Yielding("回答")
        };
        using var fixture = new Fixture(fake);
        AiConversation conversation = fixture.Conversation;
        conversation.InputText = "第一问";
        await conversation.SendCommand.ExecuteAsync(null).WaitAsync(Timeout);

        conversation.InputText = "第二问";
        await conversation.SendCommand.ExecuteAsync(null).WaitAsync(Timeout);

        Assert.Equal(5, conversation.Messages.Count);
        Assert.Equal(1, fixture.Service.SystemPromptCalls);
        Assert.Equal(["第一问", "第二问"],
            conversation.Messages.OfType<AiUserChatMessage>().Select(m => m.FullText));
        Assert.Equal(2, fake.Calls.Count);
        Assert.Equal(4, fake.Calls[1].Messages.Count);
        Assert.Equal("第二问", fake.Calls[1].Messages[3].FullText);
        Assert.True(conversation.LastAssistantMessage.IsFrozen);
    }

    [Fact]
    public async Task Send_WithAttachment_IncludesAttachmentTextInUserPromptAndClearsAttachments()
    {
        var fake = new FakeChatClient
        {
            OnGetStreaming = (_, _, _) => FakeChatClientFactory.Yielding("回答")
        };
        using var fixture = new Fixture(fake);
        string path = fixture.Workspace.WriteText("附件.txt", "附件内容一\n附件内容二");
        AiConversation conversation = fixture.Conversation;
        conversation.Attachments.Add(new DocFile(path));
        conversation.InputText = "请总结";

        await conversation.SendCommand.ExecuteAsync(null).WaitAsync(Timeout);

        var userMessage = Assert.Single(conversation.Messages.OfType<AiUserChatMessage>());
        Assert.Contains("请总结", userMessage.FullText);
        Assert.Contains($"以下是第1个附件（{path}）", userMessage.FullText);
        Assert.Contains("附件内容一\n附件内容二", userMessage.FullText);
        Assert.Contains("第1个附件内容结束", userMessage.FullText);
        Assert.Empty(conversation.Attachments);
        Assert.Empty(fixture.Dialog.Errors);
    }

    [Fact]
    public async Task Send_PostProcessLine_IsAppliedToAssistantOutput()
    {
        var fake = new FakeChatClient
        {
            OnGetStreaming = (_, _, _) => FakeChatClientFactory.Yielding("坏词\n正常")
        };
        using var fixture = new Fixture(fake);
        fixture.Service.PostProcess = text => text.Replace("坏词", "好词");
        AiConversation conversation = fixture.Conversation;
        conversation.InputText = "问题";

        await conversation.SendCommand.ExecuteAsync(null).WaitAsync(Timeout);

        string plain = Flatten(conversation.LastAssistantMessage.PlainText);
        Assert.Contains("好词", plain);
        Assert.DoesNotContain("坏词", plain);
    }

    [Fact]
    public async Task Send_WhenCanceled_ReturnsPartialOutputAndAllowsInput()
    {
        var fake = new FakeChatClient
        {
            OnGetStreaming = (_, _, ct) => FakeChatClientFactory.YieldThenHang("片段", ct)
        };
        using var fixture = new Fixture(fake);
        AiConversation conversation = fixture.Conversation;
        fixture.Service.AiTextGenerate += (_, _) => conversation.SendCommand.Cancel();
        conversation.InputText = "问题";

        await conversation.SendCommand.ExecuteAsync(null).WaitAsync(Timeout);

        Assert.True(conversation.CanUserInput);
        Assert.Contains("片段", Flatten(conversation.LastAssistantMessage.PlainText));
        Assert.Empty(fixture.Dialog.Errors);
    }

    [Fact]
    public async Task Send_WhenServiceFails_ShowsErrorDialogAndAllowsInput()
    {
        var fake = new FakeChatClient
        {
            OnGetStreaming = (_, _, _) => FakeChatClientFactory.Throwing(new InvalidOperationException("boom"))
        };
        using var fixture = new Fixture(fake);
        AiConversation conversation = fixture.Conversation;
        conversation.InputText = "问题";

        await conversation.SendCommand.ExecuteAsync(null).WaitAsync(Timeout);

        var error = Assert.Single(fixture.Dialog.Errors);
        Assert.Equal("AI调用失败", error.Title);
        Assert.Contains("boom", error.Exception.Message);
        Assert.True(conversation.CanUserInput);
        Assert.True(conversation.LastAssistantMessage.IsFrozen);
    }

    [Fact]
    public async Task Send_WhenAttachmentReadFails_ShowsErrorDialogAndAllowsInput()
    {
        var fake = new FakeChatClient
        {
            OnGetStreaming = (_, _, _) => FakeChatClientFactory.Yielding("回答")
        };
        using var fixture = new Fixture(fake);
        AiConversation conversation = fixture.Conversation;
        conversation.Attachments.Add(new DocFile(fixture.Workspace.PathOf("不存在的附件.txt")));
        conversation.InputText = "问题";

        await conversation.SendCommand.ExecuteAsync(null).WaitAsync(Timeout);

        Assert.Single(fixture.Dialog.Errors);
        Assert.True(conversation.CanUserInput);
    }

    [Fact]
    public async Task Send_WhenAttachmentReadCanceled_DoesNotShowErrorDialog()
    {
        using var fixture = new Fixture(FakeChatClientFactory.Returning("回答"));
        AiConversation conversation = fixture.Conversation;
        conversation.Attachments.Add(new DocFile(fixture.Workspace.WriteText("attachment.txt", "x")));
        conversation.InputText = "问题";
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        MethodInfo send = typeof(AiConversation).GetMethod("SendAsync",
            BindingFlags.Instance | BindingFlags.NonPublic)!;

        var task = (Task)send.Invoke(conversation, [cts.Token])!;
        await task.WaitAsync(Timeout);

        Assert.Empty(fixture.Dialog.Errors);
        Assert.True(conversation.CanUserInput);
    }

    [Fact]
    public async Task Send_WhileRunning_IsBlockedByReset()
    {
        var firstChunk = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new FakeChatClient
        {
            OnGetStreaming = (_, _, ct) => FakeChatClientFactory.YieldThenWait("片段", gate.Task, ct)
        };
        using var fixture = new Fixture(fake);
        AiConversation conversation = fixture.Conversation;
        fixture.Service.AiTextGenerate += (_, _) => firstChunk.TrySetResult(true);
        conversation.InputText = "问题";

        Task sendTask = conversation.SendCommand.ExecuteAsync(null);
        await firstChunk.Task.WaitAsync(Timeout);
        Assert.True(conversation.SendCommand.IsRunning);

        var ex = Assert.Throws<Exception>(() => conversation.Reset());
        Assert.Equal("正在生成中", ex.Message);

        gate.SetResult(true);
        await sendTask.WaitAsync(Timeout);
        Assert.True(conversation.CanUserInput);
    }

    [Fact]
    public async Task Regenerate_RemovesTargetAndFollowingMessagesAndResends()
    {
        var fake = new FakeChatClient
        {
            OnGetStreaming = (_, _, _) => FakeChatClientFactory.Yielding("新回答")
        };
        using var fixture = new Fixture(fake);
        AiConversation conversation = fixture.Conversation;
        conversation.AddSystemMessage("系统提示");
        conversation.AddUserMessage("第一问");
        var firstAssistant = conversation.AddAssistantMessage();
        firstAssistant.Append("旧回答");
        firstAssistant.Complete();
        conversation.AddUserMessage("第二问");
        var secondAssistant = conversation.AddAssistantMessage();
        secondAssistant.Append("旧回答二");
        secondAssistant.Complete();

        await conversation.RegenerateCommand.ExecuteAsync(firstAssistant).WaitAsync(Timeout);

        Assert.Equal(3, conversation.Messages.Count);
        Assert.Equal(AiChatMessageSender.System, conversation.Messages[0].Sender);
        Assert.Equal(AiChatMessageSender.User, conversation.Messages[1].Sender);
        Assert.Equal(AiChatMessageSender.Assistant, conversation.Messages[2].Sender);
        Assert.NotSame(firstAssistant, conversation.Messages[2]);
        Assert.NotSame(secondAssistant, conversation.Messages[2]);
        Assert.Equal("新回答", Flatten(conversation.LastAssistantMessage.PlainText));
        var call = Assert.Single(fake.Calls);
        Assert.Equal(["系统提示", "第一问"], call.Messages.Select(m => m.FullText));
        Assert.True(conversation.CanUserInput);
    }

    [Fact]
    public async Task Regenerate_MessageNotFound_Throws()
    {
        using var fixture = new Fixture(FakeChatClientFactory.Returning("x"));
        AiChatMessage notInConversation = AiChatMessage.CreateUserMessage("外部消息");

        var ex = await Assert.ThrowsAsync<Exception>(() =>
            fixture.Conversation.RegenerateCommand.ExecuteAsync(notInConversation));

        Assert.Equal("消息不存在", ex.Message);
    }
}
