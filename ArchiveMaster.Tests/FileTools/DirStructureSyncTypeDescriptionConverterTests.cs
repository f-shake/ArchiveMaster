using System.Globalization;
using ArchiveMaster.Converters;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels.FileSystem;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using FluentIcons.Avalonia;
using FluentIcons.Common;
using MatchingFileInfo = ArchiveMaster.ViewModels.FileSystem.MatchingFileInfo;

namespace ArchiveMaster.Tests.FileTools;

public class DirStructureSyncTypeDescriptionConverterTests : IDisposable
{
    private readonly TempWorkspace workspace = new();
    private readonly DirStructureSyncTypeDescriptionConverter converter =
        DirStructureSyncTypeDescriptionConverter.Instance;

    public void Dispose()
    {
        workspace.Dispose();
    }

    [Fact]
    public void Instance_IsAvailable()
    {
        Assert.NotNull(DirStructureSyncTypeDescriptionConverter.Instance);
    }

    [Fact]
    public void Convert_Null_ReturnsNullForEveryParameter()
    {
        Assert.Null(converter.Convert(null, typeof(object), nameof(ContentPresenter.Content),
            CultureInfo.InvariantCulture));
        Assert.Null(converter.Convert(null, typeof(object), nameof(ContentPresenter.Foreground),
            CultureInfo.InvariantCulture));
        Assert.Null(converter.Convert(null, typeof(object), nameof(ToolTip), CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Convert_RightPosition_ShowsCheckmarkGreenAndSuccessToolTip()
    {
        MatchingFileInfo file = Create(rightPosition: true, multipleMatches: false);

        var icon = Assert.IsType<FluentIcon>(
            converter.Convert(file, typeof(object), nameof(ContentPresenter.Content), CultureInfo.InvariantCulture));
        Assert.Equal(Icon.Checkmark, icon.Icon);
        Assert.Same(Brushes.Green,
            converter.Convert(file, typeof(object), nameof(ContentPresenter.Foreground), CultureInfo.InvariantCulture));
        Assert.Equal("文件已经位于正确的位置，无需进行处理",
            converter.Convert(file, typeof(object), nameof(ToolTip), CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Convert_WrongPositionSingleMatch_ShowsErrorCircleYellowAndMismatchToolTip()
    {
        MatchingFileInfo file = Create(rightPosition: false, multipleMatches: false);

        var icon = Assert.IsType<FluentIcon>(
            converter.Convert(file, typeof(object), nameof(ContentPresenter.Content), CultureInfo.InvariantCulture));
        Assert.Equal(Icon.ErrorCircle, icon.Icon);
        Assert.Same(Brushes.Yellow,
            converter.Convert(file, typeof(object), nameof(ContentPresenter.Foreground), CultureInfo.InvariantCulture));
        Assert.Equal("文件位置不匹配",
            converter.Convert(file, typeof(object), nameof(ToolTip), CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Convert_WrongPositionMultipleMatches_ShowsWarningRedAndMultipleMatchToolTip()
    {
        MatchingFileInfo file = Create(rightPosition: false, multipleMatches: true);

        var icon = Assert.IsType<FluentIcon>(
            converter.Convert(file, typeof(object), nameof(ContentPresenter.Content), CultureInfo.InvariantCulture));
        Assert.Equal(Icon.Warning, icon.Icon);
        Assert.Same(Brushes.Red,
            converter.Convert(file, typeof(object), nameof(ContentPresenter.Foreground), CultureInfo.InvariantCulture));
        Assert.Equal("源文件对应多个模板文件，请仔细甄别",
            converter.Convert(file, typeof(object), nameof(ToolTip), CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Convert_UnknownParameter_Throws()
    {
        MatchingFileInfo file = Create(rightPosition: true, multipleMatches: false);

        var exception = Assert.Throws<ArgumentException>(() =>
            converter.Convert(file, typeof(object), "Unknown", CultureInfo.InvariantCulture));

        Assert.Contains("未知的返回类型", exception.Message);
    }

    [Fact]
    public void ConvertBack_IsNotSupported()
    {
        Assert.Throws<NotImplementedException>(() =>
            converter.ConvertBack(null, typeof(object), null, CultureInfo.InvariantCulture));
    }

    private MatchingFileInfo Create(bool rightPosition, bool multipleMatches)
    {
        string dir = workspace.Dir("source");
        string path = workspace.WriteText("source/a.txt", "content");
        return new MatchingFileInfo(new FileInfo(path), dir)
        {
            RightPosition = rightPosition,
            MultipleMatches = multipleMatches,
        };
    }
}
