using System.Text;
using ArchiveMaster.Configs;
using ArchiveMaster.Models;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;
using FzLib.Text;

namespace ArchiveMaster.Tests.TextTools;

public class SmartDocSearchTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly AppConfig appConfig;
    private readonly List<SmartDocSearchService> services = [];

    public SmartDocSearchTests()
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

    private SmartDocSearchService CreateService(Action<SmartDocSearchConfig> configure)
    {
        var config = new SmartDocSearchConfig();
        configure(config);
        var service = new SmartDocSearchService(appConfig) { Config = config };
        services.Add(service);
        return service;
    }

    private static TextSource Inline(string text)
    {
        return new TextSource { FromFile = false, Text = text };
    }

    [Fact]
    public async Task SearchAsync_CaseInsensitiveMatches_MergesOverlappingContexts()
    {
        const string text = "Hello world, HELLO again";
        var service = CreateService(config =>
        {
            config.Source = Inline(text);
            config.Keywords = new ObservableStringList(["hello"]);
            config.ContextLength = 50;
        });

        await service.SearchAsync(CancellationToken.None);

        var result = Assert.Single(service.SearchResults);
        Assert.Equal([0, 13], result.Indexes);
        Assert.Equal(["hello"], result.Keywords);
        Assert.Equal(-25, result.ContextStartIndex);
        Assert.Equal(38, result.ContextEndIndex);
        // GenerateContext 会把起止位置裁剪到段落范围内
        Assert.Equal(text, result.Context);
    }

    [Fact]
    public async Task SearchAsync_MultipleKeywords_SortsByPositionAndKeepsSeparateContexts()
    {
        string text = new string('x', 50) + "alpha" + new string('x', 50) + "beta" + new string('x', 50);
        var service = CreateService(config =>
        {
            config.Source = Inline(text);
            config.Keywords = new ObservableStringList(["beta", "alpha"]);
            config.ContextLength = 20;
        });

        await service.SearchAsync(CancellationToken.None);

        Assert.Equal(2, service.SearchResults.Count);
        Assert.Equal([50], service.SearchResults[0].Indexes);
        Assert.Equal(["alpha"], service.SearchResults[0].Keywords);
        Assert.Equal([105], service.SearchResults[1].Indexes);
        Assert.Equal(["beta"], service.SearchResults[1].Keywords);
        Assert.Equal(40, service.SearchResults[0].ContextStartIndex);
        Assert.Equal(60, service.SearchResults[0].ContextEndIndex);
        Assert.Equal(95, service.SearchResults[1].ContextStartIndex);
        Assert.Equal(115, service.SearchResults[1].ContextEndIndex);
        Assert.Contains("alpha", service.SearchResults[0].Context);
        Assert.Contains("beta", service.SearchResults[1].Context);
    }

    [Fact]
    public async Task SearchAsync_OverlappingKeywords_MergesKeywordsAndHighlightsBoth()
    {
        const string text = "abcdef alpha beta ghi";
        var service = CreateService(config =>
        {
            config.Source = Inline(text);
            config.Keywords = new ObservableStringList(["beta", "alpha"]);
            config.ContextLength = 40;
        });

        await service.SearchAsync(CancellationToken.None);

        var result = Assert.Single(service.SearchResults);
        Assert.Equal([7, 13], result.Indexes);
        Assert.Equal(["alpha", "beta"], result.Keywords.OrderBy(p => p, StringComparer.Ordinal));
        Assert.Equal(-13, result.ContextStartIndex);
        Assert.Equal(33, result.ContextEndIndex);
        Assert.Equal(text, result.Context);
        Assert.Equal(["alpha", "beta"], result.Inlines.Where(p => p.IsBold).Select(p => p.Text));
        Assert.Equal(text, string.Concat(result.Inlines.Select(p => p.Text)));
    }

    [Fact]
    public async Task SearchAsync_UseRegex_FindsEveryMatchIndex()
    {
        const string text = "a1 b22 c333";
        var service = CreateService(config =>
        {
            config.Source = Inline(text);
            config.Keywords = new ObservableStringList(["[0-9]+"]);
            config.UseRegex = true;
            config.ContextLength = 2;
        });

        await service.SearchAsync(CancellationToken.None);

        Assert.Equal(3, service.SearchResults.Count);
        Assert.Equal([1], service.SearchResults[0].Indexes);
        Assert.Equal([4], service.SearchResults[1].Indexes);
        Assert.Equal([8], service.SearchResults[2].Indexes);
        Assert.Equal(["a1", "b2", "c3"], service.SearchResults.Select(p => p.Context));
    }

    [Fact]
    public async Task SearchAsync_InvalidRegex_ThrowsArgumentException()
    {
        var service = CreateService(config =>
        {
            config.Source = Inline("text");
            config.Keywords = new ObservableStringList(["("]);
            config.UseRegex = true;
        });

        await Assert.ThrowsAnyAsync<ArgumentException>(() => service.SearchAsync(CancellationToken.None));
        Assert.Null(service.SearchResults);
    }

    [Fact]
    public async Task SearchAsync_NoMatch_ReturnsEmptyResultList()
    {
        var service = CreateService(config =>
        {
            config.Source = Inline("没有要找的内容");
            config.Keywords = new ObservableStringList(["zzz"]);
        });

        await service.SearchAsync(CancellationToken.None);

        Assert.NotNull(service.SearchResults);
        Assert.Empty(service.SearchResults);
        Assert.Equal("", await service.GetFirstUserPromptAsync(CancellationToken.None));
    }

    [Fact]
    public async Task SearchAsync_FileSource_SetsSourceAndFilenameInPrompt()
    {
        string path = workspace.WriteText("docs/搜索.txt", "这是 target 关键字所在的行",
            new UTF8Encoding(true));
        var service = CreateService(config =>
        {
            config.Source = new TextSource
            {
                FromFile = true,
                Files = [new DocFile(path)],
            };
            config.Keywords = new ObservableStringList(["target"]);
            config.ContextLength = 200;
        });

        await service.SearchAsync(CancellationToken.None);

        var result = Assert.Single(service.SearchResults);
        Assert.Equal(path, result.Source);
        Assert.Contains("target", result.Context);

        string prompt = await service.GetFirstUserPromptAsync(CancellationToken.None);
        Assert.Contains("第1条搜索结果(来源：搜索.txt)", prompt);
        Assert.Contains("这是 target 关键字所在的行", prompt);
    }

    [Fact]
    public async Task SearchAsync_CanceledToken_ThrowsOperationCanceled()
    {
        var service = CreateService(config =>
        {
            config.Source = Inline("text");
            config.Keywords = new ObservableStringList(["text"]);
        });
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.SearchAsync(cts.Token));
        Assert.Null(service.SearchResults);
    }

    [Fact]
    public async Task GetFirstUserPromptAsync_BeforeSearch_ThrowsInvalidOperationException()
    {
        var service = CreateService(config =>
        {
            config.Source = Inline("text");
            config.Keywords = new ObservableStringList(["text"]);
        });

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.GetFirstUserPromptAsync(CancellationToken.None).AsTask());

        Assert.Contains("请先执行搜索", exception.Message);
    }

    [Fact]
    public async Task GetSystemPromptAsync_IncludesKeywordsLengthAndOptionalExtraPrompt()
    {
        var service = CreateService(config =>
        {
            config.Source = Inline("text");
            config.Keywords = new ObservableStringList(["天气", "  ", "风景"]);
            config.ExpectedAiConcludeLength = 123;
        });

        string prompt = await service.GetSystemPromptAsync(CancellationToken.None);

        Assert.Contains("当前，用户以“天气 风景”为关键词", prompt);
        Assert.Contains("123", prompt);
        Assert.DoesNotContain("用户的额外要求", prompt);

        service.Config.ExtraAiPrompt = "请用英文回答";
        prompt = await service.GetSystemPromptAsync(CancellationToken.None);
        Assert.Contains("用户的额外要求，你需要尽可能满足，除非与上文冲突：请用英文回答", prompt);
    }

    [Fact]
    public async Task Reset_ClearsSearchResults()
    {
        var service = CreateService(config =>
        {
            config.Source = Inline("text");
            config.Keywords = new ObservableStringList(["text"]);
        });
        await service.SearchAsync(CancellationToken.None);
        Assert.NotNull(service.SearchResults);

        service.Reset();

        Assert.Null(service.SearchResults);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.GetFirstUserPromptAsync(CancellationToken.None).AsTask());
    }

    [Fact]
    public void RandomSelect_ReturnsSortedDistinctSubset()
    {
        var source = Enumerable.Range(0, 10).ToList();

        var selected = SmartDocSearchService.RandomSelect(source, 4);

        Assert.Equal(4, selected.Count);
        Assert.Equal(selected.OrderBy(p => p).ToList(), selected);
        Assert.Equal(4, selected.Distinct().Count());
        Assert.All(selected, p => Assert.Contains(p, source));
    }

    [Fact]
    public void RandomSelect_CountNotSmallerThanSource_ReturnsAllItems()
    {
        var source = Enumerable.Range(0, 10).ToList();

        Assert.Empty(SmartDocSearchService.RandomSelect(source, 0));
        Assert.Equal(source, SmartDocSearchService.RandomSelect(source, 10));
        Assert.Equal(source, SmartDocSearchService.RandomSelect(source, 99));
    }

    [Fact]
    public async Task SearchAsync_NonRegexCaseInsensitiveMatch_ShouldBeHighlighted()
    {
        var service = CreateService(config =>
        {
            config.Source = Inline("Hello");
            config.Keywords = new ObservableStringList(["hello"]);
            config.ContextLength = 100;
        });

        await service.SearchAsync(CancellationToken.None);

        var result = Assert.Single(service.SearchResults);
        Assert.Contains(result.Inlines, p => p.IsBold && p.Text.Equals("Hello", StringComparison.Ordinal));
    }

    [Fact]
    public void Config_Check_RequiresSourceAndKeyword()
    {
        var noSource = new SmartDocSearchConfig
        {
            Keywords = new ObservableStringList(["关键词"]),
        };
        Assert.Contains("文本源为空", Assert.Throws<ArgumentException>(() => noSource.Check()).Message);

        var noKeyword = new SmartDocSearchConfig { Source = Inline("text") };
        Assert.Contains("请添加至少一个关键词", Assert.Throws<ArgumentException>(() => noKeyword.Check()).Message);

        var whitespaceKeyword = new SmartDocSearchConfig
        {
            Source = Inline("text"),
            Keywords = new ObservableStringList(["  "]),
        };
        Assert.Contains("请添加至少一个关键词",
            Assert.Throws<ArgumentException>(() => whitespaceKeyword.Check()).Message);

        var valid = new SmartDocSearchConfig
        {
            Source = Inline("text"),
            Keywords = new ObservableStringList(["关键词"]),
        };
        valid.Check();
    }
}
