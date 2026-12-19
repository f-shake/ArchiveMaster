using System.Reflection;
using System.Text.Json;
using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Models;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;

namespace ArchiveMaster.Tests.TextTools;

public class TypoCheckerTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly AppConfig appConfig;
    private readonly List<TypoCheckerService> services = [];

    public TypoCheckerTests()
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

    private TypoCheckerService CreateService(Action<TypoCheckerConfig> configure = null)
    {
        var config = new TypoCheckerConfig();
        configure?.Invoke(config);
        var service = new TypoCheckerService(appConfig) { Config = config };
        services.Add(service);
        return service;
    }

    private static TypoItem Typo(string context, string original = "原", string corrected = "正")
    {
        return new TypoItem
        {
            Context = context,
            Original = original,
            Corrected = corrected,
            Explanation = "说明",
        };
    }

    [Fact]
    public void SegmentTypos_EmptyOrNullText_ReturnsEmpty()
    {
        Assert.Empty(TypoCheckerService.SegmentTypos("", new List<TypoItem> { Typo("abc") }));
        Assert.Empty(TypoCheckerService.SegmentTypos(null, new List<TypoItem> { Typo("abc") }));
    }

    [Fact]
    public void SegmentTypos_NoTypos_ReturnsSinglePlainSegment()
    {
        var segment = Assert.Single(TypoCheckerService.SegmentTypos("正文内容", new List<TypoItem>()));

        Assert.Equal("正文内容", segment.Text);
        Assert.False(segment.HasTypo);
        Assert.Null(segment.Typo);
    }

    [Fact]
    public void SegmentTypos_NullTypos_TreatsAsNoTypo()
    {
        var segment = Assert.Single(TypoCheckerService.SegmentTypos("正文内容", null));

        Assert.Equal("正文内容", segment.Text);
        Assert.False(segment.HasTypo);
        Assert.Null(segment.Typo);
    }

    [Fact]
    public void SegmentTypos_MarksMatchedContextAndPreservesAllText()
    {
        const string raw = "今天天汽真好";
        var typo = Typo("天汽");

        var segments = TypoCheckerService.SegmentTypos(raw, new List<TypoItem> { typo });

        Assert.Equal(3, segments.Count);
        Assert.False(segments[0].HasTypo);
        Assert.Equal("今天", segments[0].Text);
        Assert.True(segments[1].HasTypo);
        Assert.Equal("天汽", segments[1].Text);
        Assert.Same(typo, segments[1].Typo);
        Assert.False(segments[2].HasTypo);
        Assert.Equal("真好", segments[2].Text);
        Assert.Equal(raw, string.Concat(segments.Select(p => p.Text)));
    }

    [Fact]
    public void SegmentTypos_RepeatedContext_MarksEveryOccurrence()
    {
        var segments = TypoCheckerService.SegmentTypos(
            "错字在这里，错字在那里",
            new List<TypoItem> { Typo("错字") });

        Assert.Equal(2, segments.Count(p => p.HasTypo));
        Assert.Equal("错字在这里，错字在那里", string.Concat(segments.Select(p => p.Text)));
    }

    [Fact]
    public void SegmentTypos_OverlappingContexts_LongerContextWins()
    {
        var shorter = Typo("bc", "bc", "BC");
        var longer = Typo("abc", "abc", "ABC");

        var segments = TypoCheckerService.SegmentTypos(
            "xabcx",
            new List<TypoItem> { shorter, longer });

        Assert.Equal(3, segments.Count);
        Assert.Equal("x", segments[0].Text);
        Assert.True(segments[1].HasTypo);
        Assert.Equal("abc", segments[1].Text);
        Assert.Same(longer, segments[1].Typo);
        Assert.Equal("x", segments[2].Text);
    }

    [Fact]
    public void SegmentTypos_AdjacentContexts_ProducesConsecutiveTypoSegments()
    {
        var first = Typo("abc");
        var second = Typo("def");

        var segments = TypoCheckerService.SegmentTypos(
            "abcdef",
            new List<TypoItem> { first, second });

        Assert.Equal(2, segments.Count);
        Assert.All(segments, p => Assert.True(p.HasTypo));
        Assert.Equal("abc", segments[0].Text);
        Assert.Equal("def", segments[1].Text);
        Assert.Same(first, segments[0].Typo);
        Assert.Same(second, segments[1].Typo);
    }

    [Fact]
    public void SegmentTypos_ConsecutiveDuplicateContext_KeepsFirstItem()
    {
        var first = Typo("abc", corrected: "1");
        var second = Typo("abc", corrected: "2");

        var segments = TypoCheckerService.SegmentTypos(
            "abc",
            new List<TypoItem> { first, second });

        var segment = Assert.Single(segments);
        Assert.True(segment.HasTypo);
        Assert.Same(first, segment.Typo);
    }

    [Fact]
    public void SegmentTypos_ContextNotFoundOrEmpty_ReturnsPlainText()
    {
        var notFound = Assert.Single(TypoCheckerService.SegmentTypos(
            "abcdef",
            new List<TypoItem> { Typo("zzz") }));
        Assert.False(notFound.HasTypo);

        var emptyContext = Assert.Single(TypoCheckerService.SegmentTypos(
            "abcdef",
            new List<TypoItem> { Typo("") }));
        Assert.False(emptyContext.HasTypo);
        Assert.Equal("abcdef", emptyContext.Text);
    }

    [Fact]
    public async Task CheckAsync_NullParts_ThrowsArgumentNullException()
    {
        var service = CreateService();

        await Assert.ThrowsAsync<ArgumentNullException>(async () =>
        {
            await foreach (var _ in service.CheckAsync(null, CancellationToken.None))
            {
            }
        });
    }

    [Fact]
    public async Task CheckAsync_EmptyParts_YieldsNothing()
    {
        var service = CreateService();

        var items = new List<object>();
        await foreach (var item in service.CheckAsync([], CancellationToken.None))
        {
            items.Add(item);
        }

        Assert.Empty(items);
    }

    [Fact]
    public async Task CheckAsync_WhitespaceOnlyText_YieldsNothingWithoutCallingAi()
    {
        var service = CreateService(config => config.MinSegmentLength = 1);
        var parts = new List<DocFilePart> { new("source.txt", "  \n\t  ") };

        var items = new List<object>();
        await foreach (var item in service.CheckAsync(parts, CancellationToken.None))
        {
            items.Add(item);
        }

        Assert.Empty(items);
    }

    [Fact]
    public async Task GetSystemPromptAsync_ReturnsFixedPrompt()
    {
        var service = CreateService();

        string prompt = await service.GetSystemPromptAsync(CancellationToken.None);

        Assert.Equal(TypoCheckerService.SYSTEM_PROMPT, prompt);
        Assert.Contains("\"errors\"", prompt);
        Assert.False(service.ProvideFirstUserPrompt);
    }

    [Fact]
    public async Task NotSupportedMethods_ThrowOrReturnNull()
    {
        var service = CreateService();

        await Assert.ThrowsAsync<NotImplementedException>(async () =>
            await service.GetFirstUserPromptAsync(CancellationToken.None));
        await Assert.ThrowsAsync<NotImplementedException>(() =>
            service.InitializeAsync(CancellationToken.None));
        Assert.Null(service.GetInitializedFiles());
    }

    [Fact]
    public void Parse_ReadsErrorsAndSkipsUnchangedItems()
    {
        var service = CreateService();
        const string json = """
                            {
                              "errors": [
                                {
                                  "context": "她笑的很开心",
                                  "original": "的",
                                  "corrected": "得",
                                  "explanation": "动词在前，应使用得"
                                },
                                {
                                  "context": "没有变化",
                                  "original": "一样",
                                  "corrected": "一样",
                                  "explanation": "无意义"
                                }
                              ]
                            }
                            """;

        var items = InvokeParse(service, json, "来源.txt").ToList();

        var item = Assert.Single(items);
        Assert.Equal("她笑的很开心", item.Context);
        Assert.Equal("的", item.Original);
        Assert.Equal("得", item.Corrected);
        Assert.Equal("动词在前，应使用得", item.Explanation);
        Assert.Equal("来源.txt", item.Source);
    }

    [Theory]
    [InlineData("{\"foo\":[]}", "找不到errors对象")]
    [InlineData("{\"errors\":{}}", "errors不是数组")]
    [InlineData("{\"errors\":[\"x\"]}", "errors数组元素不是对象")]
    [InlineData("{\"errors\":[{\"context\":\"a\",\"original\":\"b\",\"corrected\":\"c\"}]}", "缺少必要字段")]
    public void Parse_MalformedStructures_ThrowsFormatException(string json, string expectedMessage)
    {
        var service = CreateService();

        var exception = Assert.Throws<FormatException>(() =>
            InvokeParse(service, json, "来源.txt").ToList());

        Assert.Contains(expectedMessage, exception.Message);
    }

    [Fact]
    public void Parse_InvalidJson_ThrowsJsonException()
    {
        var service = CreateService();

        Assert.ThrowsAny<JsonException>(() =>
            InvokeParse(service, "not-json", "来源.txt").ToList());
    }

    [Fact]
    public void SplitText_SplitsAtEachDelimiterWhenLongEnough()
    {
        var service = CreateService();

        var segments = InvokeSplitText(service, "第一句。第二句！第三句？", 4);

        Assert.Equal(["第一句。", "第二句！", "第三句？"], segments);
    }

    [Fact]
    public void SplitText_ReachesMinLengthAfterDelimiter_SplitsAtLastDelimiter()
    {
        var service = CreateService();

        var segments = InvokeSplitText(service, "你好。世界。再见朋友。", 7);

        Assert.Equal(["你好。世界。", "再见朋友。"], segments);
    }

    [Fact]
    public void SplitText_KeepsCrLfAsSingleDelimiter()
    {
        var service = CreateService();

        var segments = InvokeSplitText(service, "abc\r\ndef\r\n", 1);

        Assert.Equal(["abc\r\n", "def\r\n"], segments);
    }

    [Fact]
    public void SplitText_TextWithoutDelimiter_ReturnsWholeText()
    {
        var service = CreateService();

        Assert.Equal(["abc"], InvokeSplitText(service, "abc", 2));
    }

    [Fact]
    public void SplitText_FiltersWhitespaceOnlySegments()
    {
        var service = CreateService();

        Assert.Empty(InvokeSplitText(service, "\r\n\r\n", 100));
        Assert.Empty(InvokeSplitText(service, "", 10));
    }

    [Fact]
    public void TypoCheckerConfig_Check_RequiresNonEmptySource()
    {
        var empty = new TypoCheckerConfig();
        var exception = Assert.Throws<ArgumentException>(() => empty.Check());
        Assert.Contains("文本源为空", exception.Message);

        var valid = new TypoCheckerConfig
        {
            Source = new TextSource { FromFile = false, Text = "内容" },
        };
        valid.Check();
    }

    private static IEnumerable<TypoItem> InvokeParse(TypoCheckerService service, string text, string source)
    {
        MethodInfo method = typeof(TypoCheckerService).GetMethod("Parse",
            BindingFlags.NonPublic | BindingFlags.Instance)!;
        return (IEnumerable<TypoItem>)method.Invoke(service, [text, source])!;
    }

    private static List<string> InvokeSplitText(TypoCheckerService service, string text, int minSegmentLength)
    {
        MethodInfo method = typeof(TypoCheckerService).GetMethod("SplitText",
            BindingFlags.NonPublic | BindingFlags.Instance)!;
        return (List<string>)method.Invoke(service, [text, minSegmentLength])!;
    }
}
