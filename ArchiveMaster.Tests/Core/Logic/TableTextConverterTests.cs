using ArchiveMaster.Enums;
using ArchiveMaster.Helpers;
using ArchiveMaster.Models;

namespace ArchiveMaster.Tests.Core.Logic;

public class TableTextConverterTests
{
    [Theory]
    [InlineData(TableTextType.TabDelimited)]
    [InlineData(TableTextType.Csv)]
    [InlineData(TableTextType.SpaceDelimited)]
    [InlineData(TableTextType.Json)]
    [InlineData(TableTextType.Xml)]
    [InlineData(TableTextType.Html)]
    public void ConvertToTableText_NullData_ReturnsEmpty(TableTextType type)
    {
        var converter = new TableTextConverter(typeof(Row), null);

        Assert.Equal("", converter.ConvertToTableText(null, type));
    }

    [Fact]
    public void Properties_NullOrEmpty_ExportsAllPublicProperties()
    {
        var converter = new TableTextConverter(typeof(Row), []);

        Assert.Empty(converter.Properties);
        string result = converter.ConvertToTableText(new[] { new Row { Name = "a", Age = 1, Note = "n" } },
            TableTextType.Csv);

        Assert.StartsWith("Name,Age,Note", result);
    }

    [Fact]
    public void Csv_QuotesFieldsThatNeedEscaping()
    {
        var converter = new TableTextConverter(typeof(Row), null);

        foreach (var (value, expected) in new[]
                 {
                     ("plain", "plain"),
                     ("a b", "\"a b\""),
                     ("a\tb", "\"a\tb\""),
                     ("a\nb", "\"a\nb\""),
                     ("a\rb", "\"a\rb\""),
                     ("a,b", "\"a,b\""),
                     ("a\"b", "\"a\"\"b\""),
                 })
        {
            string result = converter.ConvertToTableText(
                new[] { new Row { Name = value, Age = 1, Note = "n" } }, TableTextType.Csv);

            string expectedLine = $"{expected},1,n";
            Assert.Contains(expectedLine, result);
        }
    }

    [Fact]
    public void Csv_UsesFieldNamesAndWritesNullAsEmpty()
    {
        var converter = new TableTextConverter(typeof(Row),
        [
            new PropertyFieldInfo("Name", "姓名"),
            new PropertyFieldInfo("Age", "年龄"),
            new PropertyFieldInfo("Note", "备注"),
        ]);
        string result = converter.ConvertToTableText(
            new[] { new Row { Name = "张三", Age = 20, Note = null } }, TableTextType.Csv);

        string[] lines = result.TrimEnd('\r', '\n').Split(Environment.NewLine);
        Assert.Equal(["姓名,年龄,备注", "张三,20,"], lines);
    }

    [Fact]
    public void Csv_AppliesFieldConverter()
    {
        var converter = new TableTextConverter(typeof(Row),
        [
            new PropertyFieldInfo("Age", "年龄", value => $"{value}岁"),
        ]);

        string result = converter.ConvertToTableText(new[] { new Row { Age = 20 } }, TableTextType.Csv);

        // ConvertToCsv 只在每条记录前换行，最后一行不带行尾换行
        Assert.Equal("年龄" + Environment.NewLine + "20岁", result);
    }

    [Fact]
    public void Csv_HeaderWithComma_IsEscapedLikeData()
    {
        var converter = new TableTextConverter(typeof(Row),
        [
            new PropertyFieldInfo("Name", "姓,名"),
            new PropertyFieldInfo("Age", "年龄"),
        ]);

        string result = converter.ConvertToTableText(
            new[] { new Row { Name = "x", Age = 1 } }, TableTextType.Csv);

        Assert.Equal("\"姓,名\",年龄", result.Split(Environment.NewLine)[0]);
    }

    [Fact]
    public void TabAndSpaceDelimited_QuoteAllStructuralWhitespace()
    {
        var converter = new TableTextConverter(typeof(Row), null);

        string tab = converter.ConvertToTableText(
            new[] { new Row { Name = "a\rb", Age = 1, Note = "x\ty" } }, TableTextType.TabDelimited);
        string space = converter.ConvertToTableText(
            new[] { new Row { Name = "a\nb", Age = 1, Note = "x\ty" } }, TableTextType.SpaceDelimited);

        Assert.Contains("\"a\rb\"\t1\t\"x\ty\"", tab);
        Assert.Contains("\"a\nb\" 1 \"x\ty\"", space);
    }

    [Fact]
    public void TabDelimited_QuotesWhitespaceAndTabContainingValues()
    {
        var converter = new TableTextConverter(typeof(Row), null);

        string result = converter.ConvertToTableText(
            new[] { new Row { Name = "a b", Age = 3, Note = "x\ty" } }, TableTextType.TabDelimited);

        Assert.Equal(
            "Name\tAge\tNote" + Environment.NewLine + "\"a b\"\t3\t\"x\ty\"" + Environment.NewLine,
            result);
    }

    [Fact]
    public void SpaceDelimited_QuotesValuesContainingSpace()
    {
        var converter = new TableTextConverter(typeof(Row), null);

        string result = converter.ConvertToTableText(
            new[] { new Row { Name = "a b", Age = 3, Note = "n" } }, TableTextType.SpaceDelimited);

        Assert.Equal(
            "Name Age Note" + Environment.NewLine + "\"a b\" 3 n" + Environment.NewLine,
            result);
    }

    [Fact]
    public void Html_EncodesValuesAndIncludesHeadersAndStyle()
    {
        var converter = new TableTextConverter(typeof(Row),
        [
            new PropertyFieldInfo("Name", "姓名"),
            new PropertyFieldInfo("Note", "备注"),
        ]);

        string result = converter.ConvertToTableText(
            new[] { new Row { Name = "<b>&\"x\"", Note = "a'b" } }, TableTextType.Html);

        Assert.Contains("<table cellspacing=\"0\">", result);
        Assert.Contains("<th>姓名</th>", result);
        Assert.Contains("<th>备注</th>", result);
        Assert.Contains("<td>&lt;b&gt;&amp;&quot;x&quot;</td>", result);
        Assert.Contains("a&#39;b", result);
        Assert.Contains("<style>", result);
    }

    [Fact]
    public void Xml_EscapesValuesAndUsesArrayRoot()
    {
        var converter = new TableTextConverter(typeof(Row), null);

        string result = converter.ConvertToTableText(
            new[] { new Row { Name = "a&b<c>", Age = 1 } }, TableTextType.Xml);

        Assert.Contains("<ArrayOfRow", result);
        Assert.Contains("<Name>a&amp;b&lt;c&gt;</Name>", result);
        Assert.Contains("<Age>1</Age>", result);
    }

    [Fact]
    public void Json_SerializesWholeRowsAsIndentedArray()
    {
        var converter = new TableTextConverter(typeof(Row), null);

        string result = converter.ConvertToTableText(new[] { new Row { Name = "A", Age = 1 } }, TableTextType.Json);

        Assert.Contains("\"Name\": \"A\"", result);
        Assert.Contains("\"Age\": 1", result);
        Assert.Contains("\"Note\": \"\"", result);
        Assert.StartsWith("[", result);
        Assert.Contains("\n", result);
    }

    [Fact]
    public void InvalidFormat_ThrowsArgumentOutOfRangeException()
    {
        var converter = new TableTextConverter(typeof(Row), null);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => converter.ConvertToTableText(new[] { new Row() }, (TableTextType)999));
    }

    [Fact]
    public void UnknownProperty_ThrowsArgumentException()
    {
        var converter = new TableTextConverter(typeof(Row),
        [
            new PropertyFieldInfo("NoSuchProperty", "不存在"),
        ]);

        var exception = Assert.Throws<ArgumentException>(
            () => converter.ConvertToTableText(new[] { new Row() }, TableTextType.Csv));

        Assert.Contains("无法找到属性NoSuchProperty", exception.Message);
    }

    public sealed class Row
    {
        public string Name { get; set; } = "";
        public int Age { get; set; }
        public string Note { get; set; } = "";
    }
}
