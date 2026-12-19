using System.Reflection;
using ArchiveMaster.Configs;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;

namespace ArchiveMaster.Tests.TextTools;

public class LineByLineProcessorTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly AppConfig appConfig;
    private readonly List<LineByLineProcessorService> services = [];

    public LineByLineProcessorTests()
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

    private LineByLineProcessorService CreateService(Action<LineByLineProcessorConfig> configure = null)
    {
        var config = new LineByLineProcessorConfig();
        configure?.Invoke(config);
        var service = new LineByLineProcessorService(appConfig) { Config = config };
        services.Add(service);
        return service;
    }

    [Fact]
    public async Task InitializeAsync_SkipsEmptyLinesAndNumbersItems()
    {
        var service = CreateService(config =>
        {
            config.Source = new TextSource { FromFile = false, Text = "第一行\n\n  \n第二行" };
            config.SkipEmptyLine = true;
        });

        await service.InitializeAsync();

        Assert.Equal(["第一行", "第二行"], service.Items.Select(p => p.Input));
        Assert.Equal([1, 2], service.Items.Select(p => p.Index));

        // 再次初始化应当清空旧结果并重新编号
        await service.InitializeAsync();
        Assert.Equal(2, service.Items.Count);
        Assert.Equal(1, service.Items[0].Index);
    }

    [Fact]
    public async Task InitializeAsync_KeepsWhitespaceLinesWhenSkipDisabled()
    {
        var service = CreateService(config =>
        {
            config.Source = new TextSource { FromFile = false, Text = "第一行\n  \n第二行" };
            config.SkipEmptyLine = false;
        });

        await service.InitializeAsync();

        Assert.Equal(["第一行", "  ", "第二行"], service.Items.Select(p => p.Input));
        Assert.Equal([1, 2, 3], service.Items.Select(p => p.Index));
    }

    [Fact]
    public async Task InitializeAsync_WithSkipDisabled_ShouldPreserveTrulyEmptyLines()
    {
        var service = CreateService(config =>
        {
            config.Source = new TextSource { FromFile = false, Text = "第一行\n\n第二行" };
            config.SkipEmptyLine = false;
        });

        await service.InitializeAsync();

        Assert.Equal(["第一行", "", "第二行"], service.Items.Select(p => p.Input));
        Assert.Equal([1, 2, 3], service.Items.Select(p => p.Index));
    }

    [Fact]
    public async Task InitializeAsync_FromTextFile_ReadsLines()
    {
        string path = workspace.WriteText("lines.txt", "line1\nline2");
        var service = CreateService(config =>
        {
            config.Source = new TextSource
            {
                FromFile = true,
                Files = [new DocFile(path)],
            };
        });

        await service.InitializeAsync();

        Assert.Equal(["line1", "line2"], service.Items.Select(p => p.Input));
    }

    [Fact]
    public void Config_Check_ValidatesPromptSourceAndExamples()
    {
        var valid = new LineByLineProcessorConfig
        {
            Prompt = "转换要求",
            Source = new TextSource { FromFile = false, Text = "内容" },
        };
        valid.Check();

        var noPrompt = new LineByLineProcessorConfig
        {
            Source = new TextSource { FromFile = false, Text = "内容" },
        };
        Assert.Contains("要求为空", Assert.Throws<Exception>(() => noPrompt.Check()).Message);

        var noSource = new LineByLineProcessorConfig { Prompt = "转换要求" };
        Assert.Contains("文本源为空", Assert.Throws<ArgumentException>(() => noSource.Check()).Message);

        var emptyInput = new LineByLineProcessorConfig
        {
            Prompt = "转换要求",
            Source = new TextSource { FromFile = false, Text = "内容" },
            Examples = [new LineByLineItem { Input = " ", Output = "输出" }],
        };
        Assert.Contains("示例1的输入为空", Assert.Throws<ArgumentException>(() => emptyInput.Check()).Message);

        var emptyOutput = new LineByLineProcessorConfig
        {
            Prompt = "转换要求",
            Source = new TextSource { FromFile = false, Text = "内容" },
            Examples = [new LineByLineItem { Input = "输入", Output = "" }],
        };
        Assert.Contains("示例1的输出为空", Assert.Throws<ArgumentException>(() => emptyOutput.Check()).Message);

        valid.Examples = [new LineByLineItem { Input = "输入", Output = "输出" }];
        valid.Check();
    }

    [Fact]
    public void LineByLineItem_Initialize_ResetsOutputAndVotes()
    {
        var item = new LineByLineItem
        {
            Output = "旧输出",
            Message = "旧说明",
            VoteResultNotInconsistent = true,
        };

        item.Initialize(3);

        Assert.Equal(3, item.EachVote.Length);
        Assert.All(item.EachVote, v => Assert.Null(v));
        Assert.Equal("", item.Output);
        Assert.Equal("", item.Message);
        Assert.False(item.VoteResultNotInconsistent);
        Assert.False(item.Complete);
    }

    [Fact]
    public void LineByLineItem_Defaults()
    {
        var item = new LineByLineItem();

        Assert.Equal("", item.Input);
        Assert.Equal("", item.Output);
        Assert.Equal("", item.Explain);
        Assert.Equal(0, item.Index);
        Assert.False(item.Complete);
        Assert.False(item.VoteResultNotInconsistent);
        Assert.Null(item.EachVote);
    }

    [Fact]
    public void GetSystemPrompt_WithoutExamples_ContainsPromptAndOutputRules()
    {
        var service = CreateService(config => config.Prompt = "把每行改为英文");

        string prompt = InvokeGetSystemPrompt(service, 0);

        Assert.Contains("【转换要求】：", prompt);
        Assert.Contains("把每行改为英文", prompt);
        Assert.DoesNotContain("【示例输入】", prompt);
        Assert.DoesNotContain("【示例输出】", prompt);
        Assert.DoesNotContain("【示例解释】", prompt);
        Assert.Contains("输出规则：", prompt);
        Assert.Contains("使用【序号】标明序号", prompt);
    }

    [Fact]
    public void GetSystemPrompt_WithExamples_OnlyIncludesExplainedExamplesInExplainSection()
    {
        var service = CreateService(config =>
        {
            config.Prompt = "要求";
            config.Examples =
            [
                new LineByLineItem { Index = 1, Input = "输入一", Output = "输出一" },
                new LineByLineItem { Index = 2, Input = "输入二", Output = "输出二", Explain = "解释二" },
            ];
        });

        string prompt = InvokeGetSystemPrompt(service, 2);

        Assert.Contains("【示例输入】：", prompt);
        Assert.Contains("【1】输入一", prompt);
        Assert.Contains("【2】输入二", prompt);
        Assert.Contains("【示例输出】：", prompt);
        Assert.Contains("【1】输出一", prompt);
        Assert.Contains("【2】输出二", prompt);
        Assert.Contains("【示例解释】：", prompt);
        string explainSection = prompt[prompt.IndexOf("【示例解释】：", StringComparison.Ordinal)..];
        Assert.Contains("【2】解释二", explainSection);
        Assert.DoesNotContain("【1】", explainSection);
    }

    [Fact]
    public void GetSystemPrompt_ExamplesWithoutExplain_OmitsExplainSection()
    {
        var service = CreateService(config =>
        {
            config.Prompt = "要求";
            config.Examples =
            [
                new LineByLineItem { Index = 1, Input = "输入", Output = "输出", Explain = "  " },
            ];
        });

        string prompt = InvokeGetSystemPrompt(service, 1);

        Assert.Contains("【示例输入】：", prompt);
        Assert.DoesNotContain("【示例解释】：", prompt);
    }

    [Fact]
    public void ProcessVoteResult_AllVotesAgree_SetsOutputWithoutWarning()
    {
        var service = CreateService(config =>
        {
            config.EnableMajorityVote = true;
            config.VoteCount = 3;
        });
        var item = new LineByLineItem();
        item.Initialize(3);
        item.EachVote = ["结果", "结果", "结果"];

        InvokeProcessVoteResult(service, item);

        Assert.Equal("结果", item.Output);
        Assert.False(item.VoteResultNotInconsistent);
        Assert.Equal("", item.Message);
    }

    [Fact]
    public void ProcessVoteResult_DifferentVotes_ChoosesMajorityAndDescribesResults()
    {
        var service = CreateService(config =>
        {
            config.EnableMajorityVote = true;
            config.VoteCount = 3;
        });
        var item = new LineByLineItem();
        item.Initialize(3);
        item.EachVote = ["甲", "乙", "甲"];

        InvokeProcessVoteResult(service, item);

        Assert.Equal("甲", item.Output);
        Assert.True(item.VoteResultNotInconsistent);
        Assert.Equal("3次投票存在2个结果：“甲”2次，“乙”1次", item.Message);
    }

    [Fact]
    public void ProcessVoteResult_Tie_MarksInconsistentAndKeepsOneVote()
    {
        var service = CreateService(config =>
        {
            config.EnableMajorityVote = true;
            config.VoteCount = 2;
        });
        var item = new LineByLineItem();
        item.Initialize(2);
        item.EachVote = ["甲", "乙"];

        InvokeProcessVoteResult(service, item);

        Assert.Contains(item.Output, new[] { "甲", "乙" });
        Assert.True(item.VoteResultNotInconsistent);
        Assert.Equal("2次投票存在2个结果：“甲”1次，“乙”1次", item.Message);
    }

    [Fact]
    public async Task AiPromptMethods_AreNotImplementedAndNoFiles()
    {
        var service = CreateService();

        Assert.False(service.ProvideFirstUserPrompt);
        await Assert.ThrowsAsync<NotImplementedException>(async () =>
            await service.GetFirstUserPromptAsync(CancellationToken.None));
        await Assert.ThrowsAsync<NotImplementedException>(async () =>
            await service.GetSystemPromptAsync(CancellationToken.None));
        Assert.Null(service.GetInitializedFiles());
    }

    private static string InvokeGetSystemPrompt(LineByLineProcessorService service, int count)
    {
        MethodInfo method = typeof(LineByLineProcessorService).GetMethod("GetSystemPrompt",
            BindingFlags.NonPublic | BindingFlags.Instance)!;
        return (string)method.Invoke(service, [count])!;
    }

    private static void InvokeProcessVoteResult(LineByLineProcessorService service, LineByLineItem item)
    {
        MethodInfo method = typeof(LineByLineProcessorService).GetMethod("ProcessVoteResult",
            BindingFlags.NonPublic | BindingFlags.Instance)!;
        method.Invoke(service, [item]);
    }
}
