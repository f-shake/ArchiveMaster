using System.Reflection;
using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;
using ArchiveMaster.ViewModels.FileSystem;

namespace ArchiveMaster.Tests.VideoTools;

public class TimeAssServiceTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly AppConfig appConfig;
    private readonly List<TimeAssService> services = [];

    public TimeAssServiceTests()
    {
        appConfig = TestAppConfig.Create(workspace);
    }

    public void Dispose()
    {
        foreach (var service in services)
        {
            service.Dispose();
        }

        workspace.Dispose();
        globalState.Dispose();
    }

    private TimeAssService CreateService(Action<TimeAssConfig> configure = null)
    {
        var config = new TimeAssConfig();
        configure?.Invoke(config);
        var service = new TimeAssService(appConfig) { Config = config };
        services.Add(service);
        return service;
    }

    private static TimeAssVideoFileInfo CreateFile(string path, DateTime startTime,
        TimeSpan videoLength, double ratio = 1)
    {
        return new TimeAssVideoFileInfo
        {
            Name = Path.GetFileName(path),
            Path = path,
            StartTime = startTime,
            VideoLength = videoLength,
            Ratio = ratio,
        };
    }

    [Fact]
    public async Task ExecuteAsync_NotCombined_ExportsOneAssNextToEachVideo()
    {
        string dir1 = workspace.Dir("a");
        string dir2 = workspace.Dir("b");
        var file1 = CreateFile(Path.Combine(dir1, "v1.mp4"), new DateTime(2020, 1, 1, 10, 0, 0),
            TimeSpan.FromSeconds(2));
        var file2 = CreateFile(Path.Combine(dir2, "v2.mp4"), new DateTime(2020, 1, 1, 11, 0, 0),
            TimeSpan.FromSeconds(1));
        var service = CreateService(config => config.CombineIntoSingleFile = false);
        service.Files.Add(file1);
        service.Files.Add(file2);

        await service.ExecuteAsync(CancellationToken.None);

        string firstAss = Path.Combine(dir1, "v1.ass");
        string secondAss = Path.Combine(dir2, "v2.ass");
        Assert.True(File.Exists(firstAss));
        Assert.True(File.Exists(secondAss));
        Assert.Equal(ProcessStatus.Success, file1.Status);
        Assert.Equal(ProcessStatus.Success, file2.Status);

        string firstText = await File.ReadAllTextAsync(firstAss, TestContext.Current.CancellationToken);
        Assert.Equal(2, firstText.Split("Dialogue: ").Length - 1);
        Assert.Contains("10:00:00", firstText);
        Assert.Contains("10:00:01", firstText);
        Assert.DoesNotContain("11:00:00", firstText);

        string secondText = await File.ReadAllTextAsync(secondAss, TestContext.Current.CancellationToken);
        Assert.Equal(1, secondText.Split("Dialogue: ").Length - 1);
        Assert.Contains("11:00:00", secondText);
    }

    [Fact]
    public async Task ExecuteAsync_MissingStartTime_Throws()
    {
        var file = new TimeAssVideoFileInfo
        {
            Path = workspace.PathOf("video.mp4"),
            VideoLength = TimeSpan.FromSeconds(1),
        };
        var service = CreateService(config =>
        {
            config.CombineIntoSingleFile = true;
            config.ExportFile = workspace.PathOf("out.ass");
        });
        service.Files.Add(file);

        var exception = await Assert.ThrowsAsync<Exception>(() =>
            service.ExecuteAsync(CancellationToken.None));

        Assert.Contains("没有开始时间", exception.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1000)]
    public async Task ExecuteAsync_NonPositiveInterval_ThrowsBeforeWritingFile(int interval)
    {
        string exportFile = workspace.PathOf("out.ass");
        var service = CreateService(config =>
        {
            config.CombineIntoSingleFile = true;
            config.ExportFile = exportFile;
            config.Format = new TimeAssFormat { Interval = interval };
        });
        service.Files.Add(CreateFile(workspace.PathOf("video.mp4"),
            new DateTime(2020, 1, 1, 10, 0, 0), TimeSpan.FromSeconds(1)));

        var exception = await Assert.ThrowsAsync<Exception>(() =>
            service.ExecuteAsync(CancellationToken.None));

        Assert.Contains("字幕刷新间隔必须大于0", exception.Message);
        Assert.False(File.Exists(exportFile));
    }

    [Fact]
    public async Task ExecuteAsync_Ratio_ScalesSubtitleStartTime()
    {
        string exportFile = workspace.PathOf("ratio.ass");
        var service = CreateService(config =>
        {
            config.CombineIntoSingleFile = true;
            config.ExportFile = exportFile;
            config.Format = new TimeAssFormat { Interval = 1000, TimeFormat = "HH:mm:ss" };
        });
        service.Files.Add(CreateFile(workspace.PathOf("video.mp4"),
            new DateTime(2020, 1, 1, 10, 0, 0), TimeSpan.FromSeconds(2), ratio: 2));

        await service.ExecuteAsync(CancellationToken.None);

        string text = await File.ReadAllTextAsync(exportFile, TestContext.Current.CancellationToken);
        Assert.Equal(2, text.Split("Dialogue: ").Length - 1);
        Assert.Contains("Dialogue: 3,00:00:00:00,00:00:01:00", text);
        Assert.Contains("Dialogue: 3,00:00:01:00,00:00:02:00", text);
        Assert.Contains("Dialogue: 3,00:00:00:00,00:00:01:00,Default,,0000,0000,0000,,10:00:00", text);
        Assert.Contains("Dialogue: 3,00:00:01:00,00:00:02:00,Default,,0000,0000,0000,,10:00:02", text);
    }

    [Fact]
    public async Task ExecuteAsync_Header_ReflectsStyleConfiguration()
    {
        string exportFile = workspace.PathOf("nested", "dir", "styled.ass");
        var service = CreateService(config =>
        {
            config.CombineIntoSingleFile = true;
            config.ExportFile = exportFile;
            config.Format = new TimeAssFormat
            {
                Size = 48,
                HorizontalMargin = 30,
                VerticalMargin = 40,
                HorizontalAlignment = 2,
                VerticalAlignment = 2,
                BorderWidth = 5,
                Bold = true,
                Italic = true,
                Underline = true,
                Font = "Microsoft YaHei",
                TextColor = System.Drawing.Color.FromArgb(255, 0x11, 0x22, 0x33),
                BorderColor = System.Drawing.Color.FromArgb(128, 0xAA, 0xBB, 0xCC),
                Interval = 1000,
            };
        });
        service.Files.Add(CreateFile(workspace.PathOf("video.mp4"),
            new DateTime(2020, 1, 1, 10, 0, 0), TimeSpan.FromSeconds(1)));

        await service.ExecuteAsync(CancellationToken.None);

        Assert.True(File.Exists(exportFile));
        string text = await File.ReadAllTextAsync(exportFile, TestContext.Current.CancellationToken);
        Assert.Contains("; Software=ArchiveMaster", text);
        Assert.Contains("; Author=f-shake", text);
        Assert.Contains("ScriptType: v4.00+", text);
        Assert.Contains("PlayResX: 1920", text);
        Assert.Contains("PlayResY: 1080", text);
        Assert.Contains(
            "Style: Default, Microsoft YaHei, 48, &H00332211, &H00332211, &H7FCCBBAA, &H00000000, 1, 1, 1, 0, 100, 100, 0.00, 0.00, 1, 5, 0, 9, 30, 30, 40, 0",
            text);
    }

    [Fact]
    public async Task ExecuteAsync_ShouldUseConfiguredFontInAssStyle()
    {
        string exportFile = workspace.PathOf("font.ass");
        var service = CreateService(config =>
        {
            config.CombineIntoSingleFile = true;
            config.ExportFile = exportFile;
            config.Format = new TimeAssFormat { Font = "SimSun", Interval = 1000 };
        });
        service.Files.Add(CreateFile(workspace.PathOf("video.mp4"),
            new DateTime(2020, 1, 1, 10, 0, 0), TimeSpan.FromSeconds(1)));

        await service.ExecuteAsync(CancellationToken.None);

        string text = await File.ReadAllTextAsync(exportFile, TestContext.Current.CancellationToken);
        Assert.Contains("Style: Default, SimSun, ", text);
    }

    [Fact]
    public async Task ImportFromAss_RoundTripsFilesAndNonColorFormatProperties()
    {
        string exportFile = workspace.PathOf("roundtrip.ass");
        var start1 = new DateTime(2020, 1, 1, 10, 0, 0);
        var start2 = new DateTime(2020, 1, 1, 11, 30, 0);
        var service = CreateService(config =>
        {
            config.CombineIntoSingleFile = true;
            config.ExportFile = exportFile;
            config.Format = new TimeAssFormat
            {
                Interval = 2500,
                Size = 40,
                Font = "SimSun",
                TimeFormat = "yyyy-MM-dd HH:mm:ss",
                HorizontalAlignment = 1,
                VerticalAlignment = 2,
                HorizontalMargin = 12,
                VerticalMargin = 34,
                BorderWidth = 7,
                Bold = true,
                Italic = true,
                Underline = true,
            };
        });
        service.Files.Add(CreateFile(workspace.PathOf("video1.mp4"), start1,
            TimeSpan.FromSeconds(3), ratio: 1.5));
        service.Files.Add(CreateFile(workspace.PathOf("video2.mp4"), start2,
            TimeSpan.FromMinutes(1), ratio: 0.5));

        await service.ExecuteAsync(CancellationToken.None);

        var (files, format) = InvokeImportFromAss(exportFile);
        Assert.Equal(2, files.Count);
        Assert.Equal("video1.mp4", files[0].Name);
        Assert.Equal(workspace.PathOf("video1.mp4"), files[0].Path);
        Assert.Equal(start1, files[0].StartTime);
        Assert.Equal(TimeSpan.FromSeconds(3), files[0].VideoLength);
        Assert.Equal(1.5, files[0].Ratio);
        Assert.Equal("video2.mp4", files[1].Name);
        Assert.Equal(start2, files[1].StartTime);
        Assert.Equal(TimeSpan.FromMinutes(1), files[1].VideoLength);
        Assert.Equal(0.5, files[1].Ratio);

        Assert.Equal(2500, format.Interval);
        Assert.Equal(40, format.Size);
        Assert.Equal("SimSun", format.Font);
        Assert.Equal("yyyy-MM-dd HH:mm:ss", format.TimeFormat);
        Assert.Equal(1, format.HorizontalAlignment);
        Assert.Equal(2, format.VerticalAlignment);
        Assert.Equal(12, format.HorizontalMargin);
        Assert.Equal(34, format.VerticalMargin);
        Assert.Equal(7, format.BorderWidth);
        Assert.True(format.Bold);
        Assert.True(format.Italic);
        Assert.True(format.Underline);
    }

    [Fact]
    public async Task ImportFromAss_ShouldRoundTripColors()
    {
        string exportFile = workspace.PathOf("colors.ass");
        var service = CreateService(config =>
        {
            config.CombineIntoSingleFile = true;
            config.ExportFile = exportFile;
            config.Format = new TimeAssFormat
            {
                TextColor = System.Drawing.Color.FromArgb(255, 0x11, 0x22, 0x33),
                BorderColor = System.Drawing.Color.FromArgb(128, 0xAA, 0xBB, 0xCC),
            };
        });
        service.Files.Add(CreateFile(workspace.PathOf("video.mp4"),
            new DateTime(2020, 1, 1, 10, 0, 0), TimeSpan.FromSeconds(1)));

        await service.ExecuteAsync(CancellationToken.None);

        var (_, format) = InvokeImportFromAss(exportFile);
        Assert.Equal(System.Drawing.Color.FromArgb(255, 0x11, 0x22, 0x33), format.TextColor);
        Assert.Equal(System.Drawing.Color.FromArgb(128, 0xAA, 0xBB, 0xCC), format.BorderColor);
    }

    [Fact]
    public void ImportFromAss_NonArchiveMasterAss_Throws()
    {
        string path = workspace.WriteText("other.ass", "[Script Info]\nScriptType: v4.00+\n");

        var exception = Assert.Throws<TargetInvocationException>(() => InvokeImportFromAss(path));

        Assert.IsType<Exception>(exception.InnerException);
        Assert.Contains("非本软件生成的ASS不可导入", exception.InnerException!.Message);
    }

    [Fact]
    public void ImportFromAss_MissingFilesLine_Throws()
    {
        string content = "; Software=ArchiveMaster" + Environment.NewLine + "[Script Info]"
                         + Environment.NewLine;
        string path = workspace.WriteText("nofiles.ass", content);

        var exception = Assert.Throws<TargetInvocationException>(() => InvokeImportFromAss(path));

        Assert.Contains("ASS格式错误", exception.InnerException!.Message);
    }

    [Fact]
    public void ImportFromAss_MissingFormatLine_Throws()
    {
        string content = "; Software=ArchiveMaster" + Environment.NewLine
                         + "; Files=[]" + Environment.NewLine;
        string path = workspace.WriteText("noformat.ass", content);

        var exception = Assert.Throws<TargetInvocationException>(() => InvokeImportFromAss(path));

        Assert.Contains("ASS格式错误", exception.InnerException!.Message);
    }

    private static (List<TimeAssVideoFileInfo> files, TimeAssFormat format) InvokeImportFromAss(string path)
    {
        MethodInfo method = typeof(TimeAssService).GetMethod("ImportFromAss",
            BindingFlags.NonPublic | BindingFlags.Static)!;
        return ((List<TimeAssVideoFileInfo>, TimeAssFormat))method.Invoke(null, [path])!;
    }
}
