using System.Text;
using ArchiveMaster.Enums;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;
using DocumentFormat.OpenXml.Spreadsheet;

namespace ArchiveMaster.Tests.CoreAI;

public class DocFileExtensionsTests : IDisposable
{
    private readonly TempWorkspace workspace = new();

    public void Dispose()
    {
        workspace.Dispose();
    }

    private static async Task<List<DocFilePart>> CollectAsync(IEnumerable<DocFile> files,
        TextSourceReadUnit unit = TextSourceReadUnit.PerFile, CancellationToken ct = default)
    {
        var list = new List<DocFilePart>();
        await foreach (DocFilePart part in files.GetPlainTextAsync(unit, ct))
        {
            list.Add(part);
        }

        return list;
    }

    [Fact]
    public async Task GetPlainTextAsync_TextFile_PerFile_ReturnsWholeText()
    {
        string path = workspace.WriteText("a.txt", "第一行\n第二行");
        var files = new[] { new DocFile(path) };

        var parts = await CollectAsync(files);

        var part = Assert.Single(parts);
        Assert.Equal(path, part.Source);
        Assert.Equal("第一行\n第二行", part.Text);
    }

    [Fact]
    public async Task GetPlainTextAsync_TextFile_PerParagraph_SplitsLines()
    {
        string path = workspace.WriteText("a.txt", "第一行\n第二行");
        var files = new[] { new DocFile(path) };

        var parts = await CollectAsync(files, TextSourceReadUnit.PerParagraph);

        Assert.Equal(["第一行", "第二行"], parts.Select(p => p.Text));
        Assert.All(parts, part => Assert.Equal(path, part.Source));
    }

    [Fact]
    public async Task GetPlainTextAsync_TextFile_Combined_ReturnsSinglePartWithoutSource()
    {
        string path = workspace.WriteText("a.txt", "第一行\n第二行");
        var files = new[] { new DocFile(path) };

        var parts = await CollectAsync(files, TextSourceReadUnit.Combined);

        var part = Assert.Single(parts);
        Assert.Null(part.Source);
        Assert.Equal("第一行\n第二行" + Environment.NewLine, part.Text);
    }

    [Fact]
    public async Task GetCombinedPlainTextAsync_MultipleFiles_JoinsWithLineBreaks()
    {
        string first = workspace.WriteText("a.txt", "第一行\n第二行");
        string second = workspace.WriteText("b.txt", "第三行\n第四行");
        var files = new[] { new DocFile(first), new DocFile(second) };

        string text = await files.GetCombinedPlainTextAsync();

        Assert.Equal(
            "第一行\n第二行" + Environment.NewLine + "第三行\n第四行" + Environment.NewLine,
            text);
    }

    [Fact]
    public async Task GetCombinedPlainTextAsync_EmptySequence_ReturnsEmptyString()
    {
        string text = await Array.Empty<DocFile>().GetCombinedPlainTextAsync();

        Assert.Equal("", text);
    }

    [Fact]
    public async Task GetPlainTextAsync_NullSequence_ThrowsArgumentNullException()
    {
        IEnumerable<DocFile> files = null;

        await Assert.ThrowsAsync<ArgumentNullException>(() => CollectAsync(files));
    }

    [Fact]
    public async Task GetPlainTextAsync_MissingFile_ThrowsFileNotFoundException()
    {
        var files = new[] { new DocFile(workspace.PathOf("不存在.txt")) };

        await Assert.ThrowsAsync<FileNotFoundException>(() => CollectAsync(files));
    }

    [Fact]
    public async Task GetPlainTextAsync_EmptyFile_ThrowsInvalidOperationException()
    {
        string path = workspace.WriteFile("empty.txt", 0);
        var files = new[] { new DocFile(path) };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => CollectAsync(files));
        Assert.Contains("大小为0", ex.Message);
    }

    [Fact]
    public async Task GetPlainTextAsync_UnknownExtension_FallsBackToText()
    {
        string path = workspace.WriteText("a.log", "纯文本内容");
        var files = new[] { new DocFile(path) };

        var parts = await CollectAsync(files);

        Assert.Equal("纯文本内容", Assert.Single(parts).Text);
    }

    [Fact]
    public async Task GetPlainTextAsync_Utf16WithBom_IsDetectedAndDecoded()
    {
        const string content = "这是一段UTF-16编码的中文文本，用于验证编码检测。";
        byte[] payload = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(content)).ToArray();
        string path = workspace.WriteBytes("utf16.txt", payload);
        var files = new[] { new DocFile(path) };

        var parts = await CollectAsync(files);

        Assert.Equal(content, Assert.Single(parts).Text);
    }

    [Fact]
    public async Task GetPlainTextAsync_Markdown_ConvertsToPlainText()
    {
        string path = workspace.WriteText("readme.md", "# 标题\n\n正文 **粗体**");
        var files = new[] { new DocFile(path) };

        var parts = await CollectAsync(files);

        string text = Assert.Single(parts).Text;
        Assert.Contains("标题", text);
        Assert.Contains("正文", text);
        Assert.Contains("粗体", text);
        Assert.DoesNotContain("#", text);
        Assert.DoesNotContain("**", text);
    }

    [Fact]
    public async Task GetPlainTextAsync_MarkdownPerParagraph_ReturnsLines()
    {
        string path = workspace.WriteText("readme.md", "# 标题\n\n正文 **粗体**");
        var files = new[] { new DocFile(path) };

        var parts = await CollectAsync(files, TextSourceReadUnit.PerParagraph);

        Assert.Contains(parts, p => p.Text.Contains("标题"));
        Assert.Contains(parts, p => p.Text.Contains("正文 粗体"));
    }

    [Fact]
    public async Task GetPlainTextAsync_UppercaseMarkdownExtension_IsTreatedAsMarkdown()
    {
        string path = workspace.WriteText("README.MD", "# 标题\n\n正文 **粗体**");
        var files = new[] { new DocFile(path) };

        var parts = await CollectAsync(files);

        string text = Assert.Single(parts).Text;
        Assert.Contains("标题", text);
        Assert.DoesNotContain("#", text);
        Assert.DoesNotContain("**", text);
    }

    [Fact]
    public async Task GetPlainTextAsync_Docx_PerParagraph_ReturnsParagraphsAndTableRows()
    {
        string path = DocumentFileFactory.CreateDocx(workspace.PathOf("a.docx"));
        var files = new[] { new DocFile(path) };

        var parts = await CollectAsync(files, TextSourceReadUnit.PerParagraph);

        Assert.Equal(["段落一", "段落二", "A\tB", "C\tD"], parts.Select(p => p.Text));
        Assert.All(parts, part => Assert.Equal(path, part.Source));
    }

    [Fact]
    public async Task GetPlainTextAsync_Docx_PerFile_ReturnsSingleCombinedText()
    {
        string path = DocumentFileFactory.CreateDocx(workspace.PathOf("a.docx"));
        var files = new[] { new DocFile(path) };

        var parts = await CollectAsync(files);

        var part = Assert.Single(parts);
        Assert.Equal(
            "段落一" + Environment.NewLine + "段落二" + Environment.NewLine +
            "A\tB" + Environment.NewLine + "C\tD" + Environment.NewLine,
            part.Text);
    }

    [Fact]
    public async Task GetPlainTextAsync_Xlsx_PerParagraph_ReturnsRowsWithTabs()
    {
        string path = DocumentFileFactory.CreateXlsx(workspace.PathOf("a.xlsx"), [
            DocumentFileFactory.Row(
                DocumentFileFactory.NumberCell("42", "A1"),
                DocumentFileFactory.StringCell("文本", "B1")),
            DocumentFileFactory.Row(
                DocumentFileFactory.NumberCell("7", "A2"),
                DocumentFileFactory.StringCell("x", "B2"))
        ]);
        var files = new[] { new DocFile(path) };

        var parts = await CollectAsync(files, TextSourceReadUnit.PerParagraph);

        Assert.Equal(["42\t文本", "7\tx"], parts.Select(p => p.Text));
    }

    [Fact]
    public async Task GetPlainTextAsync_Xlsx_PerFile_ReturnsCombinedRows()
    {
        string path = DocumentFileFactory.CreateXlsx(workspace.PathOf("a.xlsx"), [
            DocumentFileFactory.Row(DocumentFileFactory.NumberCell("1", "A1")),
            DocumentFileFactory.Row(DocumentFileFactory.NumberCell("2", "A2"))
        ]);
        var files = new[] { new DocFile(path) };

        var parts = await CollectAsync(files);

        Assert.Equal(
            "1" + Environment.NewLine + "2" + Environment.NewLine,
            Assert.Single(parts).Text);
    }

    [Fact]
    public async Task GetPlainTextAsync_Xlsx_EmptySheet_ProducesNoParagraphsAndEmptyText()
    {
        string path = DocumentFileFactory.CreateXlsx(workspace.PathOf("empty.xlsx"), []);
        var files = new[] { new DocFile(path) };

        var perParagraph = await CollectAsync(files, TextSourceReadUnit.PerParagraph);
        var perFile = await CollectAsync(files);

        Assert.Empty(perParagraph);
        Assert.Equal("", Assert.Single(perFile).Text);
    }

    [Fact]
    public async Task GetPlainTextAsync_Xlsx_SharedStringCell_ReturnsTextWithoutIndex()
    {
        string path = DocumentFileFactory.CreateXlsx(workspace.PathOf("shared.xlsx"), [
            DocumentFileFactory.Row(DocumentFileFactory.SharedStringCell("0", "A1"))
        ], "共享文本");
        var files = new[] { new DocFile(path) };

        var parts = await CollectAsync(files, TextSourceReadUnit.PerParagraph);

        Assert.Equal(["共享文本"], parts.Select(p => p.Text));
    }

    [Fact]
    public async Task GetPlainTextAsync_Xlsx_InlineStringCell_ReturnsText()
    {
        string path = DocumentFileFactory.CreateXlsx(workspace.PathOf("inline.xlsx"), [
            DocumentFileFactory.Row(DocumentFileFactory.InlineStringCell("内联文本", "A1"))
        ]);
        var files = new[] { new DocFile(path) };

        var parts = await CollectAsync(files, TextSourceReadUnit.PerParagraph);

        Assert.Equal(["内联文本"], parts.Select(p => p.Text));
    }

    [Fact]
    public async Task GetPlainTextAsync_Xlsx_RowWithoutCells_DoesNotThrow()
    {
        string path = DocumentFileFactory.CreateXlsx(workspace.PathOf("emptyrow.xlsx"), [
            new Row()
        ]);
        var files = new[] { new DocFile(path) };

        var parts = await CollectAsync(files, TextSourceReadUnit.PerParagraph);

        Assert.All(parts, part => Assert.Equal("", part.Text));
    }

    [Fact]
    public async Task GetPlainTextAsync_Pdf_PerFile_ContainsText()
    {
        string path = DocumentFileFactory.CreatePdf(workspace.PathOf("a.pdf"), "Hello PDF");
        var files = new[] { new DocFile(path) };

        var parts = await CollectAsync(files);

        Assert.Contains("Hello PDF", Assert.Single(parts).Text);
    }

    [Fact]
    public async Task GetPlainTextAsync_Pdf_PerParagraph_ContainsTextLine()
    {
        string path = DocumentFileFactory.CreatePdf(workspace.PathOf("a.pdf"), "Hello PDF");
        var files = new[] { new DocFile(path) };

        var parts = await CollectAsync(files, TextSourceReadUnit.PerParagraph);

        Assert.Contains(parts, p => p.Text.Contains("Hello PDF"));
    }

    [Fact]
    public async Task GetPlainTextAsync_CanceledToken_ThrowsOperationCanceledException()
    {
        string path = workspace.WriteText("a.txt", "内容");
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var files = new[] { new DocFile(path) };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CollectAsync(files, TextSourceReadUnit.PerFile, cts.Token));
    }

    [Fact]
    public async Task GetPlainTextAsync_MultipleFiles_PerFile_KeepsOrderAndSource()
    {
        string first = workspace.WriteText("a.txt", "第一行\n第二行");
        string second = workspace.WriteText("b.txt", "第三行\n第四行");
        var files = new[] { new DocFile(first), new DocFile(second) };

        var parts = await CollectAsync(files);

        Assert.Equal([first, second], parts.Select(p => p.Source));
        Assert.Equal(["第一行\n第二行", "第三行\n第四行"], parts.Select(p => p.Text));
    }
}
