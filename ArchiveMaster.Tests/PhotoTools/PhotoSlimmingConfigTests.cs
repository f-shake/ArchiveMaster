using ArchiveMaster.Configs;
using ArchiveMaster.Tests.Infrastructure;
using ImageMagick;

namespace ArchiveMaster.Tests.PhotoTools;

public class PhotoSlimmingConfigTests : IDisposable
{
    private readonly TempWorkspace workspace = new();
    private readonly string source;

    public PhotoSlimmingConfigTests()
    {
        source = workspace.Dir("source");
    }

    public void Dispose()
    {
        workspace.Dispose();
    }

    private PhotoSlimmingConfig CreateValidConfig()
    {
        return new PhotoSlimmingConfig
        {
            SourceDir = source,
            DistDir = workspace.PathOf("dist"),
        };
    }

    [Fact]
    public void Check_ValidConfig_DoesNotThrow()
    {
        var config = CreateValidConfig();

        config.Check();
    }

    [Fact]
    public void Check_EmptySourceDir_ThrowsChineseMessage()
    {
        var config = CreateValidConfig();
        config.SourceDir = "";

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Equal("源目录为空", ex.Message);
    }

    [Fact]
    public void Check_NonExistentSourceDir_ThrowsChineseMessage()
    {
        var config = CreateValidConfig();
        config.SourceDir = workspace.PathOf("missing");

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Equal("源目录不存在", ex.Message);
    }

    [Fact]
    public void Check_EmptyDistDir_ThrowsChineseMessage()
    {
        var config = CreateValidConfig();
        config.DistDir = " ";

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Equal("目标目录为空", ex.Message);
    }

    [Fact]
    public void Check_SourceEqualsDist_Throws()
    {
        var config = CreateValidConfig();
        config.DistDir = source;

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Contains("不能与源目录相同", ex.Message);
    }

    [Fact]
    public void Check_DistInsideSource_Throws()
    {
        var config = CreateValidConfig();
        config.DistDir = Path.Combine(source, "out");

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Contains("互相包含", ex.Message);
    }

    [Fact]
    public void Check_SourceInsideDist_Throws()
    {
        string parent = workspace.Dir("parent");
        string nestedSource = workspace.Dir("parent", "photos");
        var config = CreateValidConfig();
        config.SourceDir = nestedSource;
        config.DistDir = parent;

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Contains("互相包含", ex.Message);
    }

    [Fact]
    public void Check_SiblingDirectoriesWithSharedPrefix_DoNotTriggerContainment()
    {
        var config = CreateValidConfig();
        config.DistDir = workspace.PathOf("source2");

        config.Check();
    }

    [Fact]
    public void Check_BothFiltersDisabled_Throws()
    {
        var config = CreateValidConfig();
        config.CopyDirectlyFilter.IsEnabled = false;
        config.CompressFilter.IsEnabled = false;

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Equal("欲复制的文件和欲压缩的文件至少选择一项", ex.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    public void Check_ThreadOutOfRange_Throws(int thread)
    {
        var config = CreateValidConfig();
        config.Thread = thread;

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Contains("处理线程数超出范围", ex.Message);
    }

    [Fact]
    public void Check_FolderNameTemplateWithoutPlaceholder_Throws()
    {
        var config = CreateValidConfig();
        config.FolderNameTemplate = "固定文件夹";

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Equal("文件夹名模板不包含文件夹名占位符", ex.Message);
    }

    [Fact]
    public void Check_FileNameTemplateWithoutPlaceholder_Throws()
    {
        var config = CreateValidConfig();
        config.FileNameTemplate = "固定文件名";

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Equal("文件名模板不包含文件名占位符", ex.Message);
    }

    [Fact]
    public void Check_HeifSettings_AreOnlyValidatedForHeifOutput()
    {
        var jpegConfig = CreateValidConfig();
        jpegConfig.CompressImageFormat = MagickFormat.Jpg;
        jpegConfig.HeifPreset = "not-a-preset";
        jpegConfig.HeifTileSize = 123;

        jpegConfig.Check();
    }

    [Fact]
    public void Check_HeifInvalidPreset_Throws()
    {
        var config = CreateValidConfig();
        config.CompressImageFormat = MagickFormat.Heic;
        config.HeifPreset = "not-a-preset";

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Contains("不支持的 HEIC 编码档位", ex.Message);
    }

    [Fact]
    public void Check_HeifInvalidTileSize_Throws()
    {
        var config = CreateValidConfig();
        config.CompressImageFormat = MagickFormat.Heif;
        config.HeifTileSize = 4096;

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Contains("HEIC 网格的瓦片边长", ex.Message);
    }

    [Fact]
    public void Check_HeifValidSettings_DoesNotThrow()
    {
        var config = CreateValidConfig();
        config.CompressImageFormat = MagickFormat.Heic;
        config.HeifPreset = "slow";
        config.HeifTileSize = 2048;

        config.Check();
    }

    [Theory]
    [InlineData("veryfast", "fast")]
    [InlineData("faster", "fast")]
    [InlineData("slow", "slow")]
    [InlineData("custom", "custom")]
    public void HeifPreset_AssigningAlias_NormalizesValue(string input, string expected)
    {
        var config = new PhotoSlimmingConfig();

        config.HeifPreset = input;

        Assert.Equal(expected, config.HeifPreset);
    }
}
