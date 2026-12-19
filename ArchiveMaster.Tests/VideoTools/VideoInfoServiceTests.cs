using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using ArchiveMaster.Configs;
using ArchiveMaster.Models;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels.FileSystem;
using FzLib.IO;

namespace ArchiveMaster.Tests.VideoTools;

public class VideoInfoServiceTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly AppConfig appConfig;
    private readonly List<VideoInfoService> services = [];

    public VideoInfoServiceTests()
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

    private VideoInfoService CreateService(Action<VideoInfoConfig> configure = null)
    {
        var config = new VideoInfoConfig();
        configure?.Invoke(config);
        var service = new VideoInfoService(appConfig) { Config = config };
        services.Add(service);
        return service;
    }

    private static T ParsePart<T>(string json)
    {
        MethodInfo method = typeof(VideoInfoService)
            .GetMethod("ParseVideoInfoPartJson", BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(typeof(T));
        return (T)method.Invoke(null, [JsonNode.Parse(json)!.AsObject()])!;
    }

    [Fact]
    public void ParseNumberFromJson_HandlesLongAndFractionalStrings()
    {
        Assert.Equal(9007199254740993L,
            VideoInfoService.ParseNumberFromJson<long>(JsonValue.Create(9007199254740993L)));
        Assert.Equal(42L, VideoInfoService.ParseNumberFromJson<long>(JsonValue.Create("42")));
        Assert.Equal(-42.5, VideoInfoService.ParseNumberFromJson<double>(JsonValue.Create("-42.5")));
        Assert.Equal(1000, VideoInfoService.ParseNumberFromJson<double>(JsonValue.Create("1e3")));
    }

    [Fact]
    public void ParseNumberFromJson_InvalidKindsAndStrings_ThrowJsonException()
    {
        Assert.Throws<JsonException>(() =>
            VideoInfoService.ParseNumberFromJson<int>(JsonValue.Create(true)));
        Assert.Throws<JsonException>(() =>
            VideoInfoService.ParseNumberFromJson<int>(JsonValue.Create("42.0")));
    }

    [Fact]
    public void ParseVideoInfoPartJson_Format_ReadsNumbersAndNumericStrings()
    {
        const string json = """
                            {
                              "nb_streams": 2,
                              "format_name": "mov,mp4",
                              "format_long_name": "QuickTime / MOV",
                              "duration": "12.5",
                              "bit_rate": 1000000,
                              "unknown_field": true
                            }
                            """;

        var format = ParsePart<VideoFormat>(json);

        Assert.Equal(2, format.StreamCount);
        Assert.Equal("mov,mp4", format.FormatShortName);
        Assert.Equal("QuickTime / MOV", format.FormatLongName);
        Assert.Equal(12.5, format.Duration);
        Assert.Equal(1000000, format.TotalBitRate);
    }

    [Fact]
    public void ParseVideoInfoPartJson_MissingKeys_KeepDefaults()
    {
        var format = ParsePart<VideoFormat>("{}");
        var stream = ParsePart<VideoStream>("{}");

        Assert.Equal(-1, format.StreamCount);
        Assert.True(double.IsNaN(format.Duration));
        Assert.Equal(-1, stream.Index);
        Assert.Equal(-1, stream.Width);
        Assert.True(double.IsNaN(stream.TargetFrameRate));
    }

    [Fact]
    public void ParseVideoInfoPartJson_Stream_ReadsAllTypesAndFraction()
    {
        const string json = """
                            {
                              "index": 0,
                              "codec_type": "video",
                              "codec_name": "h264",
                              "width": 1920,
                              "height": "1080",
                              "r_frame_rate": "30000/1001",
                              "avg_frame_rate": "0/0",
                              "nb_frames": "100",
                              "bit_rate": 1234.5,
                              "sample_rate": "48000",
                              "duration": "10.25"
                            }
                            """;

        var stream = ParsePart<VideoStream>(json);

        Assert.Equal(0, stream.Index);
        Assert.Equal("video", stream.CodecTypeName);
        Assert.Equal("h264", stream.CodecShortName);
        Assert.Equal(1920, stream.Width);
        Assert.Equal(1080, stream.Height);
        Assert.Equal(30000d / 1001, stream.TargetFrameRate, 6);
        Assert.True(double.IsNaN(stream.ActualFrameRate));
        Assert.Equal(100, stream.FrameCount);
        Assert.Equal(1234.5, stream.BitRate);
        Assert.Equal(48000, stream.SampleRate);
        Assert.Equal(10.25, stream.Duration);
    }

    [Fact]
    public void ParseVideoInfoPartJson_InvalidFraction_ThrowsExpectedException()
    {
        var notString = Assert.Throws<TargetInvocationException>(() =>
            ParsePart<VideoStream>("{\"r_frame_rate\": 30}"));
        Assert.IsType<JsonException>(notString.InnerException);
        Assert.Contains("分数值不是字符串", notString.InnerException!.Message);

        var badFormat = Assert.Throws<TargetInvocationException>(() =>
            ParsePart<VideoStream>("{\"r_frame_rate\": \"30000\"}"));
        Assert.Contains("分数值不是“分子/分母”格式", badFormat.InnerException!.Message);

        var notNumbers = Assert.Throws<TargetInvocationException>(() =>
            ParsePart<VideoStream>("{\"r_frame_rate\": \"a/b\"}"));
        Assert.Contains("分数值不是数字的“分子/分母”格式", notNumbers.InnerException!.Message);
    }

    [Fact]
    public async Task InitializeAsync_FiltersVideoFilesAndSortsByTime()
    {
        string dir = workspace.Dir("videos");
        workspace.WriteFile("videos/a.mp4", 10, new DateTime(2020, 1, 2));
        workspace.WriteFile("videos/sub/b.mkv", 10, new DateTime(2020, 1, 1));
        workspace.WriteFile("videos/c.txt", 10);
        workspace.WriteFile("videos/d.webp", 10);
        var service = CreateService(config => config.Dir = dir);

        await service.InitializeAsync(CancellationToken.None);

        Assert.Equal(["b.mkv", "a.mp4", "d.webp"], service.Files.Select(p => p.Name));
        Assert.Equal(3, service.GetInitializedFiles().Count());
        Assert.Equal("sub" + Path.DirectorySeparatorChar + "b.mkv",
            service.Files[0].RelativePath);
    }

    [Fact]
    public async Task InitializeAsync_FilterDisabled_IncludesNonVideoFiles()
    {
        string dir = workspace.Dir("videos");
        workspace.WriteFile("videos/a.mp4", 10);
        workspace.WriteFile("videos/c.txt", 10);
        var service = CreateService(config =>
        {
            config.Dir = dir;
            config.Filter = new FileFilterRule { IsEnabled = false };
        });

        await service.InitializeAsync(CancellationToken.None);

        Assert.Equal(["a.mp4", "c.txt"], service.Files.Select(p => p.Name).OrderBy(p => p));
    }

    [Fact]
    public async Task InitializeAsync_MissingDirectory_ThrowsDirectoryNotFoundException()
    {
        var service = CreateService(config => config.Dir = workspace.PathOf("missing"));

        await Assert.ThrowsAsync<DirectoryNotFoundException>(() =>
            service.InitializeAsync(CancellationToken.None));
    }

    [Fact]
    public async Task InitializeAsync_CanceledToken_ThrowsOperationCanceled()
    {
        string dir = workspace.Dir("videos");
        workspace.WriteFile("videos/a.mp4", 10);
        var service = CreateService(config => config.Dir = dir);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.InitializeAsync(cts.Token));
    }

    [Fact]
    public async Task ExportCsvAsync_NoFiles_WritesFullHeader()
    {
        string output = workspace.PathOf("empty.csv");
        var service = CreateService();

        await service.ExportCsvAsync(output, false);

        string[] lines = (await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken))
            .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        string header = Assert.Single(lines);
        Assert.Contains("文件名", header);
        Assert.Contains("流索引", header);
        Assert.Contains("编解码器短名称", header);
        Assert.Contains("像素格式", header);
        Assert.Contains("目标帧率", header);
        Assert.Contains("通道布局", header);
        Assert.Contains("采样率", header);
    }

    [Fact]
    public async Task ExportCsvAsync_SkipsIncompleteVideoInfo()
    {
        string output = workspace.PathOf("partial.csv");
        var service = CreateService();
        var format = new VideoFormat { StreamCount = 1, FormatShortName = "mp4" };
        var stream = new VideoStream { CodecTypeName = "video" };

        // 完整信息
        service.Files.Add(CreateFile("complete.mp4", new VideoInfo(format, [stream], "{}")));
        // VideoInfo 为空
        service.Files.Add(CreateFile("no-info.mp4", null));
        // 格式为空
        service.Files.Add(CreateFile("no-format.mp4", new VideoInfo(null, [stream], "{}")));
        // 流为空
        service.Files.Add(CreateFile("no-stream.mp4", new VideoInfo(format, [], "{}")));

        await service.ExportCsvAsync(output, true);

        string[] lines = (await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken))
            .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.Contains("complete.mp4", lines[1]);
        Assert.DoesNotContain("no-info.mp4", string.Join(Environment.NewLine, lines));
    }

    private VideoInfoFileInfo CreateFile(string name, VideoInfo videoInfo)
    {
        string path = workspace.WriteFile("export/" + name, 5);
        return new VideoInfoFileInfo(new FileInfo(path), workspace.Root)
        {
            VideoInfo = videoInfo,
        };
    }
}
