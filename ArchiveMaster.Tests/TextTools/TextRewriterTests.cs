using ArchiveMaster.AiAgents;
using ArchiveMaster.AiAgents.ContentTransformation;
using ArchiveMaster.AiAgents.Custom;
using ArchiveMaster.Configs;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;

namespace ArchiveMaster.Tests.TextTools;

public class TextRewriterTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly AppConfig appConfig;
    private readonly List<TextRewriterService> services = [];

    public TextRewriterTests()
    {
        appConfig = TestAppConfig.Create(workspace);
    }

    public void Dispose()
    {
        foreach (var service in services)
        {
            service.Dispose();
        }

        workspace.Dispose();
        globalState.Dispose();
    }

    private TextRewriterService CreateService()
    {
        var service = new TextRewriterService(appConfig) { Config = new TextRewriterConfig() };
        services.Add(service);
        return service;
    }

    [Theory]
    [InlineData("中文 123", "中文123")]
    [InlineData("abc 中文", "abc中文")]
    [InlineData("中文  abc", "中文abc")]
    [InlineData("中文\t123", "中文123")]
    [InlineData("Hello World", "Hello World")]
    [InlineData("\r\n结果\r\n", "结果")]
    [InlineData("\n\n第一行\n第二行\n\n", "第一行\n第二行")]
    public void PostProcessLine_RemovesSpacesAroundChineseAndTrimsNewLines(string input, string expected)
    {
        var service = CreateService();

        Assert.Equal(expected, service.PostProcessLine(input));
    }

    [Fact]
    public void PostProcessLine_WhitespaceOnly_IsReturnedUnchanged()
    {
        var service = CreateService();

        Assert.Equal("  ", service.PostProcessLine("  "));
        Assert.Equal("", service.PostProcessLine(""));
    }

    [Fact]
    public async Task GetSystemPromptAsync_IncludesAgentPromptAndExtraPrompt()
    {
        var service = CreateService();
        service.AiAgent = new TranslationAiAgent
        {
            Language = "英文",
            ExtraPrompt = "保持正式语气",
        };

        string prompt = await service.GetSystemPromptAsync(CancellationToken.None);

        Assert.StartsWith("你是一个文本处理机器人。以下是具体要求：", prompt);
        Assert.Contains("请将文本翻译成英文", prompt);
        Assert.Contains("额外要求：保持正式语气", prompt);
        Assert.Contains("要求输出的时候，仅输出结果，不要输出其他内容。", prompt);
        Assert.Contains("不要添加额外的内容", prompt);
        Assert.Contains("不要输出表格", prompt);
    }

    [Fact]
    public async Task GetSystemPromptAsync_AgentWithoutExtraPromptSupport_IgnoresExtraPrompt()
    {
        var service = CreateService();
        service.AiAgent = new CustomAiAgent
        {
            CustomPrompt = "只做自定义处理",
            ExtraPrompt = "这段额外要求不应出现在提示词中",
        };

        string prompt = await service.GetSystemPromptAsync(CancellationToken.None);

        Assert.Contains("只做自定义处理", prompt);
        Assert.DoesNotContain("这段额外要求不应出现在提示词中", prompt);
        Assert.DoesNotContain("额外要求：", prompt);
    }

    [Fact]
    public async Task GetSystemPromptAsync_EmptyExtraPrompt_IsNotAppended()
    {
        var service = CreateService();
        service.AiAgent = new TranslationAiAgent { Language = "中文", ExtraPrompt = "   " };

        string prompt = await service.GetSystemPromptAsync(CancellationToken.None);

        Assert.DoesNotContain("额外要求：", prompt);
    }

    [Fact]
    public async Task AllAiAgents_BuildNonEmptyPrompts()
    {
        var agentTypes = typeof(TextRewriterService).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract)
            .Where(t => t.Namespace?.StartsWith("ArchiveMaster.AiAgents") == true)
            .Where(t => typeof(AiAgentBase).IsAssignableFrom(t))
            .ToList();
        Assert.NotEmpty(agentTypes);

        foreach (var type in agentTypes)
        {
            var agent = (AiAgentBase)Activator.CreateInstance(type)!;
            Assert.False(string.IsNullOrWhiteSpace(agent.Name), $"{type.Name} 的名称为空");
            Assert.False(string.IsNullOrWhiteSpace(agent.Description), $"{type.Name} 的说明为空");

            switch (agent)
            {
                case CustomAiAgent custom:
                    custom.CustomPrompt = "自定义要求";
                    break;
                case TranslationAiAgent translation:
                    translation.Language = "英文";
                    break;
                case TextImitationAiAgent imitation:
                    imitation.ReferenceText = new TextSource { FromFile = false, Text = "参考文段内容" };
                    break;
            }

            string prompt = await agent.BuildSystemPromptAsync(CancellationToken.None);
            Assert.False(string.IsNullOrWhiteSpace(prompt), $"{type.Name} 的提示词为空");
        }
    }

    [Fact]
    public async Task TextImitationAgent_IncludesReferenceTextFromInlineSource()
    {
        var agent = new TextImitationAiAgent
        {
            ReferenceText = new TextSource { FromFile = false, Text = "参考内容" },
        };

        string prompt = await agent.BuildSystemPromptAsync(CancellationToken.None);

        Assert.Contains("参考内容", prompt);
        Assert.Contains("请根据参考文段", prompt);
        Assert.Contains("#####", prompt);
        Assert.Contains("$$$$$", prompt);
    }

    [Fact]
    public async Task AgentBase_PostProcessAsync_ReturnsInputUnchanged()
    {
        AiAgentBase agent = new TranslationAiAgent { Language = "英文" };

        string result = await agent.PostProcessAsync(ValueTask.FromResult("原始结果"));

        Assert.Equal("原始结果", result);
    }

    [Fact]
    public void AiAgentGroup_StoresKeyNameAndAgents()
    {
        var group = new AiAgentGroup("key", "名称");
        var agent = new CustomAiAgent();

        group.Agents.Add(agent);

        Assert.Equal("key", group.Key);
        Assert.Equal("名称", group.Name);
        Assert.Same(agent, Assert.Single(group.Agents));
    }

    [Fact]
    public void AiAgentConfigAttribute_StoresNameAndType()
    {
        var attribute = new ArchiveMaster.Attributes.AiAgentConfigAttribute("标签",
            ArchiveMaster.Enums.AiAgentConfigType.TextSource);

        Assert.Equal("标签", attribute.Name);
        Assert.Equal(ArchiveMaster.Enums.AiAgentConfigType.TextSource, attribute.Type);
    }

    [Fact]
    public async Task Service_ConstantsAndUnsupportedMembers()
    {
        var service = CreateService();

        Assert.Equal(10_000, TextRewriterService.MaxRefLength);
        Assert.False(service.ProvideFirstUserPrompt);
        await Assert.ThrowsAsync<NotImplementedException>(async () =>
            await service.GetFirstUserPromptAsync(CancellationToken.None));
        service.Reset();
    }
}
