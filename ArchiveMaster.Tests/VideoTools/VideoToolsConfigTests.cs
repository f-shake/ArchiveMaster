using ArchiveMaster.Configs;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;

namespace ArchiveMaster.Tests.VideoTools;

public class VideoToolsConfigTests : IDisposable
{
    private readonly TempWorkspace workspace = new();

    public void Dispose()
    {
        workspace.Dispose();
    }

    [Fact]
    public void TimeAssConfig_Check_ValidatesRequiredFieldsAndFormat()
    {
        var config = new TimeAssConfig();
        Assert.Contains("文件列表为空", Assert.Throws<Exception>(() => config.Check()).Message);

        config.Files = workspace.PathOf("videos", "first.mp4");
        Assert.Equal(workspace.PathOf("videos", "first.ass"), config.ExportFile);

        config.ExportFile = "";
        Assert.Contains("导出文件为空", Assert.Throws<Exception>(() => config.Check()).Message);

        config.ExportFile = workspace.PathOf("out.ass");
        config.Format = null;
        Assert.Contains("字幕格式配置为空", Assert.Throws<Exception>(() => config.Check()).Message);

        config.Format = new TimeAssFormat();
        config.Check();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(3600001)]
    public void TimeAssConfig_Check_RejectsIntervalOutOfRange(int interval)
    {
        var config = CreateValidConfig();
        config.Format.Interval = interval;

        var exception = Assert.Throws<Exception>(() => config.Check());

        Assert.Contains("字幕刷新间隔超出范围（1~3600000）", exception.Message);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3600000)]
    public void TimeAssConfig_Check_AcceptsIntervalBoundaries(int interval)
    {
        var config = CreateValidConfig();
        config.Format.Interval = interval;

        config.Check();
    }

    [Fact]
    public void TimeAssConfig_OnFilesChanged_DerivesExportFileFromFirstFile()
    {
        var config = new TimeAssConfig
        {
            Files = workspace.PathOf("a", "first.mp4") + Environment.NewLine
                    + workspace.PathOf("b", "second.mkv"),
        };

        Assert.Equal(workspace.PathOf("a", "first.ass"), config.ExportFile);
    }

    [Fact]
    public void TimeAssConfig_OnFilesChanged_NullKeepsExistingExportFile()
    {
        string expected = workspace.PathOf("a", "first.ass");
        var config = new TimeAssConfig { Files = workspace.PathOf("a", "first.mp4") };
        Assert.Equal(expected, config.ExportFile);

        config.Files = null;
        Assert.Equal(expected, config.ExportFile);
    }

    [Fact]
    public void VideoInfoConfig_Check_ValidatesDirectory()
    {
        Assert.Contains("目录为空", Assert.Throws<Exception>(() => new VideoInfoConfig().Check()).Message);
        Assert.Contains("目录不存在", Assert.Throws<Exception>(() =>
            new VideoInfoConfig { Dir = workspace.PathOf("missing") }.Check()).Message);

        new VideoInfoConfig { Dir = workspace.Dir("videos") }.Check();
    }

    [Fact]
    public void VideoInfoConfig_DefaultFilter_IsEnabledAndIncludesVideoExtensions()
    {
        var filter = new VideoInfoConfig().Filter;

        Assert.True(filter.IsEnabled);
        Assert.Contains("*.mp4", filter.IncludeFiles);
        Assert.Contains("*.mkv", filter.IncludeFiles);
        Assert.Contains("*.mov", filter.IncludeFiles);
    }

    private TimeAssConfig CreateValidConfig()
    {
        return new TimeAssConfig
        {
            Files = workspace.PathOf("videos", "first.mp4"),
            ExportFile = workspace.PathOf("out.ass"),
            Format = new TimeAssFormat(),
        };
    }
}
