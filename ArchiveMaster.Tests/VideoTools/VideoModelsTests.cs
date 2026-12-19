using ArchiveMaster.Dto;
using ArchiveMaster.Enums;
using ArchiveMaster.Models;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;
using ArchiveMaster.ViewModels.FileSystem;

namespace ArchiveMaster.Tests.VideoTools;

public class VideoModelsTests : IDisposable
{
    private readonly TempWorkspace workspace = new();

    public void Dispose()
    {
        workspace.Dispose();
    }

    [Fact]
    public void VideoFormat_DefaultsAndInitializer()
    {
        var defaults = new VideoFormat();
        Assert.Equal(-1, defaults.StreamCount);
        Assert.Null(defaults.FormatShortName);
        Assert.Null(defaults.FormatLongName);
        Assert.True(double.IsNaN(defaults.Duration));
        Assert.True(double.IsNaN(defaults.TotalBitRate));

        var format = new VideoFormat
        {
            StreamCount = 2,
            FormatShortName = "mp4",
            FormatLongName = "MPEG-4",
            Duration = 12.5,
            TotalBitRate = 1000,
        };
        Assert.Equal(2, format.StreamCount);
        Assert.Equal("mp4", format.FormatShortName);
        Assert.Equal("MPEG-4", format.FormatLongName);
        Assert.Equal(12.5, format.Duration);
        Assert.Equal(1000, format.TotalBitRate);
    }

    [Fact]
    public void VideoStream_Defaults()
    {
        var stream = new VideoStream();

        Assert.Equal(-1, stream.Index);
        Assert.Null(stream.CodecTypeName);
        Assert.Equal(StreamCodecType.Unknown, stream.CodecType);
        Assert.Equal(-1, stream.Width);
        Assert.Equal(-1, stream.Height);
        Assert.Equal("", stream.Size);
        Assert.True(double.IsNaN(stream.Duration));
        Assert.True(double.IsNaN(stream.TargetFrameRate));
        Assert.True(double.IsNaN(stream.ActualFrameRate));
        Assert.True(double.IsNaN(stream.BitRate));
        Assert.Equal(-1, stream.FrameCount);
        Assert.Equal(-1, stream.Channels);
        Assert.Equal(0, stream.SampleRate);
        Assert.Null(stream.Format);
        Assert.Null(stream.ColorRange);
        Assert.Null(stream.ColorSpace);
        Assert.Null(stream.Profile);
        Assert.Null(stream.ChannelLayout);
    }

    [Fact]
    public void VideoStream_NullCodecTypeName_IsUnknown()
    {
        var stream = new VideoStream { CodecTypeName = null };

        Assert.Equal(StreamCodecType.Unknown, stream.CodecType);
    }

    [Fact]
    public void VideoStream_Size_OnlyWhenBothDimensionsArePositive()
    {
        Assert.Equal("", new VideoStream { Width = 0, Height = 1080 }.Size);
        Assert.Equal("", new VideoStream { Width = 1920, Height = -1 }.Size);
        Assert.Equal("1 × 1", new VideoStream { Width = 1, Height = 1 }.Size);
        Assert.Equal("3840 × 2160", new VideoStream { Width = 3840, Height = 2160 }.Size);
    }

    [Fact]
    public void VideoInfo_StoresParts()
    {
        var format = new VideoFormat { StreamCount = 1 };
        var streams = new List<VideoStream> { new() { CodecTypeName = "video" } };

        var info = new VideoInfo(format, streams, "{json}");

        Assert.Same(format, info.Format);
        Assert.Same(streams, info.Streams);
        Assert.Equal("{json}", info.RawJson);
    }

    [Fact]
    public void VideoFileDto_MapsFileAndFormatProperties()
    {
        string path = workspace.WriteFile("videos/v.mp4", 5);
        var file = new VideoInfoFileInfo(new FileInfo(path), workspace.Root);
        var format = new VideoFormat
        {
            StreamCount = 2,
            FormatShortName = "mp4",
            FormatLongName = "MPEG-4",
            Duration = 12.5,
            TotalBitRate = 1000,
        };

        var dto = new VideoFileDto(file, format);

        Assert.Equal("v.mp4", dto.Name);
        Assert.Equal(file.Path, dto.Path);
        Assert.Equal(file.Time, dto.Time);
        Assert.Equal(5, dto.Length);
        Assert.Equal(file.RelativePath, dto.RelativePath);
        Assert.Equal(file.TopDirectory, dto.TopDirectory);
        Assert.False(dto.IsDir);
        Assert.Equal(2, dto.StreamCount);
        Assert.Equal("mp4", dto.FormatShortName);
        Assert.Equal("MPEG-4", dto.FormatLongName);
        Assert.Equal(12.5, dto.Duration);
        Assert.Equal(1000, dto.TotalBitRate);
    }

    [Fact]
    public void VideoStreamFileDto_MapsStreamProperties()
    {
        string path = workspace.WriteFile("videos/v.mp4", 5);
        var file = new VideoInfoFileInfo(new FileInfo(path), workspace.Root);
        var format = new VideoFormat { StreamCount = 1, Duration = 100 };
        var stream = new VideoStream
        {
            Index = 0,
            CodecTypeName = "audio",
            CodecShortName = "aac",
            CodecLongName = "AAC",
            Duration = 5,
            Profile = "LC",
            Width = 0,
            Height = 0,
            Format = "fltp",
            ColorRange = "tv",
            ColorSpace = "bt709",
            TargetFrameRate = 29.97,
            ActualFrameRate = 30,
            FrameCount = 100,
            BitRate = 128000,
            Channels = 2,
            ChannelLayout = "stereo",
            SampleRate = 48000,
        };

        var dto = new VideoStreamFileDto(file, format, stream);

        Assert.Equal(0, dto.Index);
        Assert.Equal("audio", dto.CodecTypeName);
        Assert.Equal(StreamCodecType.Audio, dto.CodecType);
        Assert.Equal("aac", dto.CodecShortName);
        Assert.Equal("AAC", dto.CodecLongName);
        Assert.Equal(5, dto.StreamDuration);
        Assert.Equal("LC", dto.Profile);
        Assert.Equal(0, dto.Width);
        Assert.Equal(0, dto.Height);
        Assert.Equal("fltp", dto.Format);
        Assert.Equal("tv", dto.ColorRange);
        Assert.Equal("bt709", dto.ColorSpace);
        Assert.Equal(29.97, dto.TargetFrameRate);
        Assert.Equal(30, dto.ActualFrameRate);
        Assert.Equal(100, dto.FrameCount);
        Assert.Equal(128000, dto.BitRate);
        Assert.Equal(2, dto.Channels);
        Assert.Equal("stereo", dto.ChannelLayout);
        Assert.Equal(48000, dto.SampleRate);
        // 基类 Duration 来自容器格式，StreamDuration 才是流自身的时长
        Assert.Equal(100, dto.Duration);
    }

    [Fact]
    public void TimeAssFormat_Defaults()
    {
        var format = new TimeAssFormat();

        Assert.Equal(2, format.HorizontalAlignment);
        Assert.Equal(0, format.VerticalAlignment);
        Assert.False(format.Bold);
        Assert.False(format.Italic);
        Assert.False(format.Underline);
        Assert.Equal(System.Drawing.Color.Black, format.BorderColor);
        Assert.Equal(System.Drawing.Color.White, format.TextColor);
        Assert.Equal(3, format.BorderWidth);
        Assert.Equal("Microsoft YaHei UI", format.Font);
        Assert.Equal("HH:mm:ss", format.TimeFormat);
        Assert.Equal(1000, format.Interval);
        Assert.Equal(20, format.VerticalMargin);
        Assert.Equal(20, format.HorizontalMargin);
        Assert.Equal(32, format.Size);
    }

    [Fact]
    public void TimeAssVideoFileInfo_EndTime_ReflectsStartLengthAndRatio()
    {
        var start = new DateTime(2020, 1, 1, 10, 0, 0);
        var info = new TimeAssVideoFileInfo
        {
            StartTime = start,
            VideoLength = TimeSpan.FromMinutes(1),
            Ratio = 1.5,
        };

        Assert.Equal(start.AddSeconds(90), info.EndTime);

        info.Ratio = 2;
        Assert.Equal(start.AddMinutes(2), info.EndTime);

        info.VideoLength = null;
        Assert.Null(info.EndTime);

        info.VideoLength = TimeSpan.FromMinutes(1);
        info.StartTime = null;
        Assert.Null(info.EndTime);
    }

    [Fact]
    public void TimeAssVideoFileInfo_FromFile_InitializesFileInformation()
    {
        string path = workspace.WriteFile("video.mp4", 10);

        var info = new TimeAssVideoFileInfo(path);

        Assert.Equal("video.mp4", info.Name);
        Assert.Equal(path, info.Path);
        Assert.Null(info.EndTime);
        Assert.Equal(1, info.Ratio);
    }
}
