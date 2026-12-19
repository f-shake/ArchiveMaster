using ArchiveMaster.Services;

namespace ArchiveMaster.Tests.CoreAI;

public class SimpleMarkdownParserTests
{
    private static List<ArchiveMaster.Models.InlineItem> Parse(string text)
    {
        return SimpleMarkdownParser.ParseSimpleMarkdown(text).ToList();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void ParseSimpleMarkdown_NullOrEmpty_YieldsNothing(string text)
    {
        Assert.Empty(Parse(text));
    }

    [Fact]
    public void ParseSimpleMarkdown_PlainText_YieldsSingleUnformattedItem()
    {
        var items = Parse("hello world");

        var item = Assert.Single(items);
        Assert.Equal("hello world", item.Text);
        Assert.False(item.IsBold);
        Assert.False(item.IsItalic);
        Assert.Equal(0, item.FontSize);
        Assert.Null(item.Foreground);
    }

    [Theory]
    [InlineData("a\r\nb")]
    [InlineData("a\nb")]
    public void ParseSimpleMarkdown_LineBreaks_AreNormalizedToNewlineItems(string text)
    {
        var items = Parse(text);

        Assert.Equal(["a", "\n", "b"], items.Select(p => p.Text));
    }

    [Fact]
    public void ParseSimpleMarkdown_ConsecutiveEmptyLines_ArePreserved()
    {
        var items = Parse("a\n\nb");

        Assert.Equal(["a", "\n", "\n", "b"], items.Select(p => p.Text));
    }

    [Theory]
    [InlineData("# 一级", 24, "一级")]
    [InlineData("## 二级", 20, "二级")]
    [InlineData("### 三级", 18, "三级")]
    [InlineData("#### 四级", 16, "四级")]
    public void ParseSimpleMarkdown_Heading_StripsPrefixAndSetsFontSize(string line, int fontSize, string expected)
    {
        var item = Assert.Single(Parse(line));

        Assert.Equal(expected, item.Text);
        Assert.Equal(fontSize, item.FontSize);
    }

    [Theory]
    [InlineData("#无空格")]
    [InlineData("##### 五级")]
    public void ParseSimpleMarkdown_HeadingWithoutSpace_IsKeptAsPlainText(string line)
    {
        var item = Assert.Single(Parse(line));

        Assert.Equal(line, item.Text);
        Assert.Equal(0, item.FontSize);
    }

    [Fact]
    public void ParseSimpleMarkdown_HeadingFontSize_IsCopiedToTrailingNewline()
    {
        var items = Parse("## 标题\n正文");

        Assert.Equal(["标题", "\n", "正文"], items.Select(p => p.Text));
        Assert.Equal(20, items[0].FontSize);
        Assert.Equal(20, items[1].FontSize);
        Assert.Equal(0, items[2].FontSize);
    }

    [Theory]
    [InlineData("* 项目", "项目")]
    [InlineData("- 项目", "项目")]
    public void ParseSimpleMarkdown_UnorderedList_EmitsBulletAndContent(string line, string expected)
    {
        var items = Parse(line);

        Assert.Equal([" • ", expected], items.Select(p => p.Text));
        Assert.Equal(0, items[1].FontSize);
    }

    [Fact]
    public void ParseSimpleMarkdown_Quote_AddsGrayMarkerAndColorsContent()
    {
        var items = Parse("> 引用内容");

        Assert.Equal(["▌ ", "引用内容"], items.Select(p => p.Text));
        Assert.NotNull(items[0].Foreground);
        Assert.Same(items[0].Foreground, items[1].Foreground);
    }

    [Fact]
    public void ParseSimpleMarkdown_NestedQuote_StripsAllQuoteMarkers()
    {
        var items = Parse(">> 嵌套引用");

        Assert.Equal(["▌ ", "嵌套引用"], items.Select(p => p.Text));
    }

    [Fact]
    public void ParseSimpleMarkdown_QuoteContainingList_CombinesBothMarkers()
    {
        var items = Parse("> - 列表项");

        Assert.Equal(["▌ ", " • ", "列表项"], items.Select(p => p.Text));
        Assert.All(items, item => Assert.NotNull(item.Foreground));
    }

    [Fact]
    public void ParseSimpleMarkdown_QuoteContainingHeading_AppliesHeadingFormatting()
    {
        var items = Parse("> # 标题");

        Assert.Equal(["▌ ", "标题"], items.Select(p => p.Text));
        Assert.Equal(24, items[1].FontSize);
        Assert.Same(items[0].Foreground, items[1].Foreground);
    }

    [Fact]
    public void ParseSimpleMarkdown_Separator_EmitsHorizontalLine()
    {
        var items = Parse("---");

        var item = Assert.Single(items);
        Assert.Equal(new string('─', 32), item.Text);
        Assert.NotNull(item.Foreground);
    }

    [Fact]
    public void ParseSimpleMarkdown_SeparatorWithSurroundingSpaces_IsStillSeparator()
    {
        var items = Parse("  ---  ");

        Assert.Single(items);
        Assert.Equal(new string('─', 32), items[0].Text);
    }

    [Fact]
    public void ParseSimpleMarkdown_Bold_ProducesBoldInline()
    {
        var items = Parse("普通 **加粗** 普通");

        Assert.Equal(["普通 ", "加粗", " 普通"], items.Select(p => p.Text));
        Assert.False(items[0].IsBold);
        Assert.True(items[1].IsBold);
        Assert.False(items[2].IsBold);
    }

    [Fact]
    public void ParseSimpleMarkdown_Italic_ProducesItalicInline()
    {
        var items = Parse("普通 *斜体* 普通");

        Assert.Equal(["普通 ", "斜体", " 普通"], items.Select(p => p.Text));
        Assert.True(items[1].IsItalic);
    }

    [Fact]
    public void ParseSimpleMarkdown_StarSurroundedBySpaces_IsPlainText()
    {
        var items = Parse("2 * 3");

        Assert.Equal("2 * 3", string.Concat(items.Select(p => p.Text)));
        Assert.All(items, item =>
        {
            Assert.False(item.IsItalic);
            Assert.False(item.IsBold);
        });
    }

    [Fact]
    public void ParseSimpleMarkdown_InlineFormattingInHeading_InheritsFontSize()
    {
        var items = Parse("# 标题 **加粗**");

        Assert.Equal(["标题 ", "加粗"], items.Select(p => p.Text));
        Assert.Equal(24, items[0].FontSize);
        Assert.Equal(24, items[1].FontSize);
        Assert.True(items[1].IsBold);
    }

    [Fact]
    public void ParseSimpleMarkdown_BoldBeforeItalic_IsParsedAsBold()
    {
        var items = Parse("**粗体**和*斜体*");

        Assert.Equal(["粗体", "和", "斜体"], items.Select(p => p.Text));
        Assert.True(items[0].IsBold);
        Assert.False(items[0].IsItalic);
        Assert.True(items[2].IsItalic);
        Assert.False(items[2].IsBold);
    }
}
