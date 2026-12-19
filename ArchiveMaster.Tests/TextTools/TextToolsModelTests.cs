using System.Text;
using ArchiveMaster.Enums;
using ArchiveMaster.Models;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;
using ArchiveMaster.ViewModels.FileSystem;

namespace ArchiveMaster.Tests.TextTools;

public class TextToolsModelTests : IDisposable
{
    private readonly TempWorkspace workspace = new();

    public void Dispose()
    {
        workspace.Dispose();
    }

    private EncodingFileInfo CreateEncodingFile(string name)
    {
        string path = workspace.WriteFile(name, 1);
        return new EncodingFileInfo(new FileInfo(path), workspace.Root);
    }

    [Fact]
    public void TextSource_IsEmpty_RespectsFromFileAndText()
    {
        var source = new TextSource();
        Assert.True(source.IsEmpty());

        source.Files.Add(new DocFile(workspace.WriteFile("a.txt", 1)));
        Assert.False(source.IsEmpty());

        var inline = new TextSource { FromFile = false };
        Assert.True(inline.IsEmpty());
        inline.Text = "   ";
        Assert.True(inline.IsEmpty());
        inline.Text = "内容";
        Assert.False(inline.IsEmpty());
    }

    [Fact]
    public void TextSearchResult_BeforeGenerateContext_ThrowsWhenAccessingGeneratedMembers()
    {
        var result = new TextSearchResult
        {
            SourceParagraph = "abc",
            ContextStartIndex = 0,
            ContextEndIndex = 3,
        };

        var contextException = Assert.Throws<InvalidOperationException>(() => result.Context);
        Assert.Contains(nameof(TextSearchResult.GenerateContext), contextException.Message);
        var inlineException = Assert.Throws<InvalidOperationException>(() => result.Inlines);
        Assert.Contains(nameof(TextSearchResult.GenerateContext), inlineException.Message);
    }

    [Fact]
    public void TextSearchResult_GenerateContext_ClampsIndexes()
    {
        var result = new TextSearchResult
        {
            SourceParagraph = "0123456789",
            ContextStartIndex = -5,
            ContextEndIndex = 4,
        };

        result.GenerateContext();

        Assert.Equal("0123", result.Context);

        result.ContextStartIndex = 8;
        result.ContextEndIndex = 100;
        result.GenerateContext();

        Assert.Equal("89", result.Context);
    }

    [Fact]
    public void TextSearchResult_GenerateContext_SortsKeywordsByLengthForHighlighting()
    {
        var result = new TextSearchResult
        {
            SourceParagraph = "abcd",
            ContextStartIndex = 0,
            ContextEndIndex = 4,
            Keywords = new HashSet<string> { "a", "ab" },
        };

        result.GenerateContext();

        Assert.Equal(["ab", "cd"], result.Inlines.Select(p => p.Text));
        Assert.Equal([true, false], result.Inlines.Select(p => p.IsBold));
    }

    [Fact]
    public void TextSearchResult_GenerateContext_HighlightsKeywordInMiddleAndAtEnd()
    {
        var result = new TextSearchResult
        {
            SourceParagraph = "xxabcxx",
            ContextStartIndex = 0,
            ContextEndIndex = 7,
            Keywords = new HashSet<string> { "abc" },
        };

        result.GenerateContext();

        Assert.Equal(["xx", "abc", "xx"], result.Inlines.Select(p => p.Text));
        Assert.Equal([false, true, false], result.Inlines.Select(p => p.IsBold));
        Assert.Equal("xxabcxx", string.Concat(result.Inlines.Select(p => p.Text)));
    }

    [Fact]
    public void TextSearchResult_GenerateContext_WithoutKeywords_ReturnsSinglePlainInline()
    {
        var result = new TextSearchResult
        {
            SourceParagraph = "普通文本",
            ContextStartIndex = 0,
            ContextEndIndex = 4,
        };

        result.GenerateContext();

        var inline = Assert.Single(result.Inlines);
        Assert.Equal("普通文本", inline.Text);
        Assert.False(inline.IsBold);
        Assert.Equal("普通文本", result.Context);
    }

    [Fact]
    public void TextSearchResult_GenerateContext_EmptyContext_ReturnsSingleEmptyInline()
    {
        var result = new TextSearchResult
        {
            SourceParagraph = "abc",
            ContextStartIndex = 2,
            ContextEndIndex = 2,
            Keywords = new HashSet<string> { "abc" },
        };

        result.GenerateContext();

        Assert.Equal("", result.Context);
        Assert.Equal("", Assert.Single(result.Inlines).Text);
    }

    [Fact]
    public void TextSearchResult_GenerateContext_KeywordNotPresent_DoesNotHighlight()
    {
        var result = new TextSearchResult
        {
            SourceParagraph = "abc",
            ContextStartIndex = 0,
            ContextEndIndex = 3,
            Keywords = new HashSet<string> { "z" },
        };

        result.GenerateContext();

        Assert.Equal("abc", Assert.Single(result.Inlines).Text);
        Assert.False(result.Inlines.Single().IsBold);
    }

    [Fact]
    public void TextSearchResult_KeyWordsString_JoinsKeywords()
    {
        Assert.Equal("", new TextSearchResult().KeyWordsString);

        var result = new TextSearchResult
        {
            Keywords = new HashSet<string> { "天气", "风景" },
        };

        var parts = result.KeyWordsString.Split('、');
        Assert.Equal(2, parts.Length);
        Assert.Equal(new HashSet<string> { "天气", "风景" }, parts.ToHashSet());
    }

    [Fact]
    public async Task TextSourceExtensions_InlinePerFileAndCombined()
    {
        var source = new TextSource { FromFile = false, Text = "abc\ndef" };

        var parts = new List<DocFilePart>();
        await foreach (var part in source.GetPlainTextAsync(TextSourceReadUnit.PerFile,
                           TestContext.Current.CancellationToken))
        {
            parts.Add(part);
        }

        var single = Assert.Single(parts);
        Assert.Equal("abc\ndef", single.Text);
        Assert.Null(single.Source);
        Assert.Equal("abc\ndef", await source.GetCombinedPlainTextAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TextSourceExtensions_InvalidReadUnit_Throws()
    {
        var source = new TextSource { FromFile = false, Text = "abc" };

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
        {
            await foreach (var _ in source.GetPlainTextAsync((TextSourceReadUnit)999,
                               TestContext.Current.CancellationToken))
            {
            }
        });
    }

    [Fact]
    public async Task TextSourceExtensions_EmptyInlineText_ReturnsEmptyPart()
    {
        var source = new TextSource { FromFile = false, Text = "" };

        Assert.Equal("", await source.GetCombinedPlainTextAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void EncodingFilesGroup_AllChecked_ReportsChecked()
    {
        var group = new EncodingFilesGroup(Encoding.UTF8,
            [CreateEncodingFile("a.txt"), CreateEncodingFile("b.txt")]);

        Assert.Equal(2, group.Files.Count);
        Assert.True(group.IsChecked);
    }

    [Fact]
    public void EncodingFilesGroup_Empty_ReportsUnchecked()
    {
        var group = new EncodingFilesGroup(Encoding.UTF8, []);

        Assert.False(group.IsChecked);
        Assert.Empty(group.Files);
    }

    [Fact]
    public void EncodingFilesGroup_MixedInitialState_ReportsIndeterminate()
    {
        var checkedFile = CreateEncodingFile("a.txt");
        var uncheckedFile = CreateEncodingFile("b.txt");
        uncheckedFile.IsChecked = false;

        var group = new EncodingFilesGroup(Encoding.UTF8, [checkedFile, uncheckedFile]);

        Assert.Null(group.IsChecked);
    }

    [Fact]
    public void EncodingFilesGroup_SettingGroupChecked_UpdatesAllFilesButNotCounts()
    {
        var first = CreateEncodingFile("a.txt");
        var second = CreateEncodingFile("b.txt");
        var group = new EncodingFilesGroup(Encoding.UTF8, [first, second]);
        Assert.True(group.IsChecked);

        group.IsChecked = false;

        Assert.False(group.IsChecked);
        Assert.All(group.Files, p => Assert.False(p.IsChecked));

        group.IsChecked = true;

        Assert.True(group.IsChecked);
        Assert.All(group.Files, p => Assert.True(p.IsChecked));
    }

    [Fact]
    public void EncodingFilesGroup_FileCheckChanges_UpdateTriState()
    {
        var first = CreateEncodingFile("a.txt");
        var second = CreateEncodingFile("b.txt");
        var group = new EncodingFilesGroup(Encoding.UTF8, [first, second]);

        first.IsChecked = false;
        Assert.Null(group.IsChecked);

        second.IsChecked = false;
        Assert.False(group.IsChecked);

        first.IsChecked = true;
        Assert.Null(group.IsChecked);

        second.IsChecked = true;
        Assert.True(group.IsChecked);
    }

    [Fact]
    public void EncodingFilesGroup_SingleFile_TogglesBetweenCheckedAndUnchecked()
    {
        var file = CreateEncodingFile("a.txt");
        var group = new EncodingFilesGroup(Encoding.UTF8, [file]);
        Assert.True(group.IsChecked);

        file.IsChecked = false;
        Assert.False(group.IsChecked);

        file.IsChecked = true;
        Assert.True(group.IsChecked);
    }
}
