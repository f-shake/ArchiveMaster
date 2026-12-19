using System.Globalization;
using ArchiveMaster.Converters;

namespace ArchiveMaster.Tests.FileTools;

public class LenientDateTimeConverterTests
{
    private static readonly LenientDateTimeConverter Converter = new();

    [Fact]
    public void Convert_Null_ReturnsUnlimitedText()
    {
        Assert.Equal("（无限制）", Converter.Convert(null, typeof(string), null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Convert_DateTime_UsesDefaultFormat()
    {
        var value = new DateTime(2020, 1, 2, 3, 4, 5);

        Assert.Equal("2020-01-02 03:04:05",
            Converter.Convert(value, typeof(string), null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Convert_DateTime_UsesParameterAsFormat()
    {
        var value = new DateTime(2020, 1, 2, 3, 4, 5);

        Assert.Equal("2020/01/02", Converter.Convert(value, typeof(string), "yyyy/MM/dd", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Convert_DateTime_WhitespaceParameterFallsBackToDefault()
    {
        var value = new DateTime(2020, 1, 2, 3, 4, 5);

        Assert.Equal("2020-01-02 03:04:05",
            Converter.Convert(value, typeof(string), "   ", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Convert_InvalidType_ReturnsInvalidDateText()
    {
        Assert.Equal("（无效日期）", Converter.Convert("2020-01-02", typeof(string), null, CultureInfo.InvariantCulture));
        Assert.Equal("（无效日期）", Converter.Convert(12345, typeof(string), null, CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("∞")]
    [InlineData("（无限制）")]
    [InlineData(".")]
    [InlineData("不是日期")]
    [InlineData("2020-13-45")]
    public void ConvertBack_UnlimitedOrInvalid_ReturnsNull(string input)
    {
        Assert.Null(Converter.ConvertBack(input, typeof(DateTime?), null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void ConvertBack_NonString_ReturnsNull()
    {
        Assert.Null(Converter.ConvertBack(new DateTime(2020, 1, 1), typeof(DateTime?), null,
            CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("2020-01-02 03:04:05")]
    [InlineData("  2020-01-02 03:04:05  ")]
    [InlineData("2020/01/02 03:04:05")]
    public void ConvertBack_ValidDate_ParsesWithCulture(string input)
    {
        Assert.Equal(new DateTime(2020, 1, 2, 3, 4, 5),
            Converter.ConvertBack(input, typeof(DateTime?), null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void ConvertBack_CanBeShownAgainAsDateTime()
    {
        var value = new DateTime(2021, 12, 31, 23, 59, 58);
        string text = (string)Converter.Convert(value, typeof(string), null, CultureInfo.InvariantCulture);

        Assert.Equal(value, Converter.ConvertBack(text, typeof(DateTime?), null, CultureInfo.InvariantCulture));
    }
}
