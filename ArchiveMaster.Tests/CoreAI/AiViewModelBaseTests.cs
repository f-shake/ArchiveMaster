using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace ArchiveMaster.Tests.CoreAI;

public class AiViewModelBaseTests
{
    private static AiProviderConfig CreateProvider(string name)
    {
        return new AiProviderConfig
        {
            Name = name,
            Type = AiProviderType.OpenAI,
            Url = "http://fake.test",
            Model = "test-model"
        };
    }

    [Fact]
    public void AiChatViewModelBase_Constructor_BindsServiceAndResetsConversation()
    {
        using var workspace = new TempWorkspace();
        using var globalState = new GlobalStateScope();
        using var providerScope = new AiProviderGlobalScope(CreateProvider("甲"));
        var dialog = new RecordingDialogService();
        var appConfig = TestAppConfig.Create(workspace);
        var service = new TestAiService(appConfig)
        {
            ProvideFirstUserPromptOption = true
        };
        var conversation = new AiConversation(TestViewModelServices.Create(appConfig, dialog));
        conversation.InputText = "旧文本";
        conversation.AddUserMessage("旧消息");
        using var hostScope = new HostServicesScope(services =>
        {
            services.AddSingleton(service);
            services.AddSingleton(conversation);
        });
        try
        {
            var viewModel = new TestChatViewModel(TestViewModelServices.Create(appConfig, dialog));

            Assert.Same(service, viewModel.ServiceInstance);
            Assert.Same(service, conversation.Service);
            Assert.Empty(conversation.Messages);
            Assert.False(conversation.CanUserInput);
            Assert.Equal("（自动生成）", conversation.InputText);
        }
        finally
        {
            service.Dispose();
        }
    }

    [Fact]
    public void AiChatViewModelBase_OnConfigChanged_AssignsServiceConfig()
    {
        using var workspace = new TempWorkspace();
        using var globalState = new GlobalStateScope();
        using var providerScope = new AiProviderGlobalScope(CreateProvider("甲"));
        var dialog = new RecordingDialogService();
        var appConfig = TestAppConfig.Create(workspace);
        var service = new TestAiService(appConfig);
        var conversation = new AiConversation(TestViewModelServices.Create(appConfig, dialog));
        using var hostScope = new HostServicesScope(services =>
        {
            services.AddSingleton(service);
            services.AddSingleton(conversation);
        });
        try
        {
            var viewModel = new TestChatViewModel(TestViewModelServices.Create(appConfig, dialog));
            var config = new TestAiConfig();

            viewModel.Config = config;
            viewModel.InvokeOnConfigChanged();

            Assert.Same(config, service.Config);
            Assert.Same(config, viewModel.Config);
        }
        finally
        {
            service.Dispose();
        }
    }

    [Fact]
    public void AiChatViewModelBase_AI_FollowsGlobalCurrentProvider()
    {
        AiProviderConfig first = CreateProvider("甲");
        AiProviderConfig second = CreateProvider("乙");
        using var workspace = new TempWorkspace();
        using var globalState = new GlobalStateScope();
        using var providerScope = new AiProviderGlobalScope(first, second);
        var dialog = new RecordingDialogService();
        var appConfig = TestAppConfig.Create(workspace);
        var service = new TestAiService(appConfig);
        var conversation = new AiConversation(TestViewModelServices.Create(appConfig, dialog));
        using var hostScope = new HostServicesScope(services =>
        {
            services.AddSingleton(service);
            services.AddSingleton(conversation);
        });
        try
        {
            var viewModel = new TestChatViewModel(TestViewModelServices.Create(appConfig, dialog));
            var changed = new List<string>();
            viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
            Assert.Same(first, viewModel.AI);

            providerScope.Config.CurrentProviderIndex = 1;

            Assert.Same(second, viewModel.AI);
            Assert.Contains("AI", changed);
        }
        finally
        {
            service.Dispose();
        }
    }

    [Fact]
    public void AiTwoStepViewModelBase_AI_FollowsGlobalCurrentProvider()
    {
        AiProviderConfig first = CreateProvider("甲");
        AiProviderConfig second = CreateProvider("乙");
        using var globalState = new GlobalStateScope();
        using var providerScope = new AiProviderGlobalScope(first, second);
        var viewModel = new TestTwoStepViewModel(TestViewModelServices.Create());
        var changed = new List<string>();
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Assert.Same(first, viewModel.AI);

        providerScope.Config.CurrentProviderIndex = 1;

        Assert.Same(second, viewModel.AI);
        Assert.Contains("AI", changed);
    }
}
