using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using S = DocumentFormat.OpenXml.Spreadsheet;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace ArchiveMaster.Tests.CoreAI;

/// <summary>
/// 在临时目录生成最小但结构合法的 docx / xlsx / pdf，用于文档读取测试。
/// </summary>
internal static class DocumentFileFactory
{
    public static string CreateDocx(string path)
    {
        using var doc = WordprocessingDocument.Create(path, WordprocessingDocumentType.Document);
        var mainPart = doc.AddMainDocumentPart();
        mainPart.Document = new W.Document(
            new W.Body(
                new W.Paragraph(new W.Run(new W.Text("段落一"))),
                new W.Paragraph(new W.Run(new W.Text("段落二"))),
                new W.Table(
                    new W.TableRow(
                        new W.TableCell(new W.Paragraph(new W.Run(new W.Text("A")))),
                        new W.TableCell(new W.Paragraph(new W.Run(new W.Text("B"))))),
                    new W.TableRow(
                        new W.TableCell(new W.Paragraph(new W.Run(new W.Text("C")))),
                        new W.TableCell(new W.Paragraph(new W.Run(new W.Text("D"))))))));
        mainPart.Document.Save();
        return path;
    }

    public static string CreateXlsx(string path, IEnumerable<S.Row> rows, params string[] sharedStrings)
    {
        using var doc = SpreadsheetDocument.Create(path, SpreadsheetDocumentType.Workbook);
        WorkbookPart workbookPart = doc.AddWorkbookPart();
        workbookPart.Workbook = new S.Workbook();

        if (sharedStrings.Length > 0)
        {
            var sharedStringPart = workbookPart.AddNewPart<SharedStringTablePart>();
            sharedStringPart.SharedStringTable = new S.SharedStringTable(
                sharedStrings.Select(text => new S.SharedStringItem(new S.Text(text))));
        }

        var worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
        worksheetPart.Worksheet = new S.Worksheet(new S.SheetData(rows));
        workbookPart.Workbook.AppendChild(new S.Sheets(
            new S.Sheet
            {
                Id = workbookPart.GetIdOfPart(worksheetPart),
                SheetId = 1,
                Name = "Sheet1"
            }));
        workbookPart.Workbook.Save();
        return path;
    }

    public static S.Row Row(params S.Cell[] cells)
    {
        return new S.Row(cells);
    }

    public static S.Cell NumberCell(string value, string reference = null)
    {
        return new S.Cell
        {
            CellReference = reference,
            DataType = S.CellValues.Number,
            CellValue = new S.CellValue(value)
        };
    }

    public static S.Cell StringCell(string value, string reference = null)
    {
        return new S.Cell
        {
            CellReference = reference,
            DataType = S.CellValues.String,
            CellValue = new S.CellValue(value)
        };
    }

    public static S.Cell SharedStringCell(string index, string reference = null)
    {
        return new S.Cell
        {
            CellReference = reference,
            DataType = S.CellValues.SharedString,
            CellValue = new S.CellValue(index)
        };
    }

    public static S.Cell InlineStringCell(string value, string reference = null)
    {
        return new S.Cell
        {
            CellReference = reference,
            DataType = S.CellValues.InlineString,
            InlineString = new S.InlineString(new S.Text(value))
        };
    }

    public static string CreatePdf(string path, string text)
    {
        var builder = new PdfDocumentBuilder();
        PdfDocumentBuilder.AddedFont font = builder.AddStandard14Font(Standard14Font.Helvetica);
        PdfPageBuilder page = builder.AddPage(PageSize.A4);
        page.AddText(text, 12, new PdfPoint(25, 750), font);
        File.WriteAllBytes(path, builder.Build());
        return path;
    }
}
