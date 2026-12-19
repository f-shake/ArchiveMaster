using System.Globalization;
using ArchiveMaster.Converters;

namespace ArchiveMaster.Tests.FileTools;

public class FileLengthConverterTests
{
    private static readonly FileLengthConverter Converter = new();

    [Fact]
    public void Convert_Null_ReturnsUnlimitedText()
    {
        Assert.Equal("（无限制）", Converter.Convert(null, typeof(string), null, CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(0L, "0 B")]
    [InlineData(1L, "1 B")]
    [InlineData(1023L, "1,023 B")]
    [InlineData(1024L, "1 KB")]
    [InlineData(2048L, "2 KB")]
    [InlineData(1536L, "1,536 B")]
    [InlineData(1024L * 1025L, "1,025 KB")]
    [InlineData(1024L * 1024L, "1 MB")]
    [InlineData(2L * 1024L * 1024L, "2 MB")]
    [InlineData(1024L * 1024L * 1024L, "1 GB")]
    [InlineData(1024L * 1024L * 1024L * 1024L, "1 TB")]
    [InlineData(1024L * 1024L * 1024L * 1024L * 1024L, "1 PB")]
    [InlineData(1024L * 1024L * 1024L * 1024L * 1024L * 1024L, "1 EB")]
    [InlineData(-1024L, "-1,024 B")]
    public void Convert_Long_FormatsWithLargestExactUnit(long value, string expected)
    {
        Assert.Equal(expected, Converter.Convert(value, typeof(string), null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Convert_Long_UsesProvidedCultureForThousandsSeparator()
    {
        Assert.Equal("1.536 B", Converter.Convert(1536L, typeof(string), null, new CultureInfo("de-DE")));
    }

    [Fact]
    public void Convert_UnsupportedType_ReturnsZero()
    {
        Assert.Equal("0", Converter.Convert(123, typeof(string), null, CultureInfo.InvariantCulture));
        Assert.Equal("0", Converter.Convert("1 KB", typeof(string), null, CultureInfo.InvariantCulture));
        Assert.Equal("0", Converter.Convert(1.5, typeof(string), null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Convert_IgnoresParameter()
    {
        Assert.Equal("2 KB", Converter.Convert(2048L, typeof(string), "anything", CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(null, 0L)]
    [InlineData("", 0L)]
    [InlineData("   ", 0L)]
    [InlineData("abc", null)]
    [InlineData("∞", null)]
    [InlineData("（无限制）", null)]
    [InlineData("（无限制）  ", null)]
    [InlineData(".", null)]
    [InlineData("2048", 2048L)]
    [InlineData("1,234", 1234L)]
    [InlineData(" 1,234 ", 1234L)]
    [InlineData("2 B", 2L)]
    [InlineData("2 bytes", 2L)]
    [InlineData("2 字节", 2L)]
    [InlineData("2 KB", 2048L)]
    [InlineData("2KB", 2048L)]
    [InlineData("2 kb", 2048L)]
    [InlineData("3 K", 3072L)]
    [InlineData("1.5 MB", 1572864L)]
    [InlineData("2 GB", 2147483648L)]
    [InlineData("2 TB", 2199023255552L)]
    [InlineData("1 PB", 1125899906842624L)]
    [InlineData("1 EB", 1152921504606846976L)]
    [InlineData("1,234 KB", 1263616L)]
    [InlineData("2 XB", null)]
    public void ConvertBack_String_ParsesUnitsAndLimits(string input, long? expected)
    {
        object result = Converter.ConvertBack(input, typeof(long?), null, CultureInfo.InvariantCulture);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void ConvertBack_NonString_ReturnsZero()
    {
        Assert.Equal(0L, Converter.ConvertBack(1024L, typeof(long?), null, CultureInfo.InvariantCulture));
        Assert.Equal(0L, Converter.ConvertBack(null, typeof(long?), null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void ConvertBack_HugeValueOverflow_ReturnsNullInsteadOfThrowing()
    {
        object result = Converter.ConvertBack("999999999999999999 TB", typeof(long?), null,
            CultureInfo.InvariantCulture);

        Assert.Null(result);
    }

    [Fact]
    public void RoundTrip_CommonSizes()
    {
        foreach (long size in new long[] { 0, 1, 1024, 1536, 1048576, 1073741824 })
        {
            string text = (string)Converter.Convert(size, typeof(string), null, CultureInfo.InvariantCulture);
            object parsed = Converter.ConvertBack(text, typeof(long?), null, CultureInfo.InvariantCulture);

            Assert.Equal(size, parsed);
        }
    }
}
