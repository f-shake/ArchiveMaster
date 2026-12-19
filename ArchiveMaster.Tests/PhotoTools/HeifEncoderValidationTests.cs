using ArchiveMaster.Helpers;

namespace ArchiveMaster.Tests.PhotoTools;

/// <summary>
/// 只覆盖在访问原生库之前就能完成的参数校验；真实 HEIC 编码按测试边界不覆盖。
/// </summary>
public class HeifEncoderValidationTests
{
    private const string OutputPath = "unused-output.heic";

    [Fact]
    public void Encode_NullPixels_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() =>
            HeifEncoder.Encode(null, 16, 16, 50, null, null, null, OutputPath));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Encode_BlankOutputPath_ThrowsArgumentException(string outputPath)
    {
        Assert.Throws<ArgumentException>(() =>
            HeifEncoder.Encode(new byte[16 * 16 * 3], 16, 16, 50, null, null, null, outputPath));
    }

    [Theory]
    [InlineData(0, 16)]
    [InlineData(16, 0)]
    [InlineData(-1, 16)]
    public void Encode_NonPositiveSize_ThrowsArgumentOutOfRangeException(int width, int height)
    {
        byte[] pixels = new byte[Math.Max(0, width) * Math.Max(0, height) * 3];

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            HeifEncoder.Encode(pixels, width, height, 50, null, null, null, OutputPath));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void Encode_QualityOutOfRange_ThrowsArgumentOutOfRangeException(int quality)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            HeifEncoder.Encode(new byte[16 * 16 * 3], 16, 16, quality, null, null, null, OutputPath));
    }

    [Fact]
    public void Encode_PixelBufferTooSmall_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() =>
            HeifEncoder.Encode(new byte[10], 16, 16, 50, null, null, null, OutputPath));

        Assert.Contains("RGB 数据长度不足", ex.Message);
    }
}
