using System.Globalization;
using ArchiveMaster.Converters;
using Avalonia;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniaColor = Avalonia.Media.Color;
using DrawingColor = System.Drawing.Color;

namespace ArchiveMaster.Tests.VideoTools;

public class VideoConvertersTests
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    [Fact]
    public void ColorConverter_Null_ReturnsNull()
    {
        var converter = new ArchiveMaster.Converters.ColorConverter();

        Assert.Null(converter.Convert(null, typeof(AvaloniaColor), null, Culture));
        Assert.Null(converter.ConvertBack(null, typeof(DrawingColor), null, Culture));
    }

    [Fact]
    public void ColorConverter_SameType_ReturnsOriginalInstance()
    {
        var converter = new ArchiveMaster.Converters.ColorConverter();
        object boxed = DrawingColor.FromArgb(10, 20, 30, 40);

        Assert.Same(boxed, converter.Convert(boxed, typeof(DrawingColor), null, Culture));
        Assert.Same(boxed, converter.ConvertBack(boxed, typeof(DrawingColor), null, Culture));
    }

    [Fact]
    public void ColorConverter_Convert_DrawingColorToAvaloniaTargets()
    {
        var converter = new ArchiveMaster.Converters.ColorConverter();
        var source = DrawingColor.FromArgb(128, 1, 2, 3);

        var color = (AvaloniaColor)converter.Convert(source, typeof(AvaloniaColor), null, Culture);
        Assert.Equal(new AvaloniaColor(128, 1, 2, 3), color);

        var brush = (SolidColorBrush)converter.Convert(source, typeof(SolidColorBrush), null, Culture);
        Assert.Equal(new AvaloniaColor(128, 1, 2, 3), brush.Color);

        var brushInterface = (SolidColorBrush)converter.Convert(source, typeof(IBrush), null, Culture);
        Assert.Equal(new AvaloniaColor(128, 1, 2, 3), brushInterface.Color);
    }

    [Fact]
    public void ColorConverter_Convert_AvaloniaColorAndBrushToDrawingColor()
    {
        var converter = new ArchiveMaster.Converters.ColorConverter();
        var expected = DrawingColor.FromArgb(255, 10, 20, 30);

        object fromColor = new AvaloniaColor(255, 10, 20, 30);
        Assert.Equal(expected, converter.Convert(fromColor, typeof(DrawingColor), null, Culture));

        object fromBrush = new SolidColorBrush(new AvaloniaColor(255, 10, 20, 30));
        Assert.Equal(expected, converter.Convert(fromBrush, typeof(DrawingColor), null, Culture));
        Assert.Equal(expected, converter.ConvertBack(fromBrush, typeof(DrawingColor), null, Culture));

        object fromDrawing = DrawingColor.FromArgb(255, 10, 20, 30);
        Assert.Equal(new AvaloniaColor(255, 10, 20, 30),
            converter.ConvertBack(fromDrawing, typeof(AvaloniaColor), null, Culture));
    }

    [Fact]
    public void ColorConverter_UnsupportedValueOrTarget_Throws()
    {
        var converter = new ArchiveMaster.Converters.ColorConverter();

        var valueException = Assert.Throws<ArgumentOutOfRangeException>(() =>
            converter.Convert("red", typeof(AvaloniaColor), null, Culture));
        Assert.Equal("value", valueException.ParamName);

        var targetException = Assert.Throws<ArgumentOutOfRangeException>(() =>
            converter.Convert(DrawingColor.Red, typeof(string), null, Culture));
        Assert.Equal("targetType", targetException.ParamName);
    }

    [Fact]
    public void ColorToBrushConverter_ConvertsSupportedColors()
    {
        var converter = new ColorToBrushConverter();

        var fromDrawing = (SolidColorBrush)converter.Convert(
            DrawingColor.FromArgb(1, 2, 3, 4), typeof(IBrush), null, Culture);
        Assert.Equal(new AvaloniaColor(1, 2, 3, 4), fromDrawing.Color);

        var fromAvalonia = (SolidColorBrush)converter.Convert(
            new AvaloniaColor(255, 5, 6, 7), typeof(SolidColorBrush), null, Culture);
        Assert.Equal(new AvaloniaColor(255, 5, 6, 7), fromAvalonia.Color);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            converter.Convert("red", typeof(IBrush), null, Culture));
        Assert.Throws<NotImplementedException>(() =>
            converter.ConvertBack(new AvaloniaColor(), typeof(AvaloniaColor), null, Culture));
    }

    [Fact]
    public void NumbersToMarginConverter_ConvertsTwoValuesToSymmetricThickness()
    {
        var converter = new NumbersToMarginConverter();

        var thickness = (Thickness)converter.Convert(new object[] { 1.5, 2.5 },
            typeof(Thickness), null, Culture);
        Assert.Equal(new Thickness(1.5, 2.5, 1.5, 2.5), thickness);

        var integerThickness = (Thickness)converter.Convert(new object[] { 1, 2 },
            typeof(Thickness), null, Culture);
        Assert.Equal(new Thickness(1, 2, 1, 2), integerThickness);
    }

    [Fact]
    public void NumbersToMarginConverter_UnsetValue_ReturnsZeroThickness()
    {
        var converter = new NumbersToMarginConverter();

        var thickness = (Thickness)converter.Convert(
            new object[] { AvaloniaProperty.UnsetValue, 1.0 }, typeof(Thickness), null, Culture);

        Assert.Equal(new Thickness(), thickness);
    }

    [Fact]
    public void NumbersToMarginConverter_InvalidValues_ThrowArgumentException()
    {
        var converter = new NumbersToMarginConverter();

        Assert.Contains("提供的值必须为2个", Assert.Throws<ArgumentException>(() =>
            converter.Convert(Array.Empty<object>(), typeof(Thickness), null, Culture)).Message);
        Assert.Contains("提供的值必须为2个", Assert.Throws<ArgumentException>(() =>
            converter.Convert(new object[] { 1.0, 2.0, 3.0 }, typeof(Thickness), null, Culture)).Message);
        Assert.Contains("提供的值必须为数字", Assert.Throws<ArgumentException>(() =>
            converter.Convert(new object[] { "1", 2.0 }, typeof(Thickness), null, Culture)).Message);
        Assert.Contains("提供的值必须为数字", Assert.Throws<ArgumentException>(() =>
            converter.Convert(new object[] { null, 2.0 }, typeof(Thickness), null, Culture)).Message);
    }

    [Fact]
    public void NumberToAlignmentConverter_Convert_MapsHorizontalAndVerticalValues()
    {
        var converter = new NumberToAlignmentConverter();

        Assert.Equal(HorizontalAlignment.Left,
            converter.Convert(0, typeof(HorizontalAlignment), null, Culture));
        Assert.Equal(HorizontalAlignment.Center,
            converter.Convert(1, typeof(HorizontalAlignment), null, Culture));
        Assert.Equal(HorizontalAlignment.Right,
            converter.Convert(2, typeof(HorizontalAlignment), null, Culture));

        Assert.Equal(VerticalAlignment.Bottom,
            converter.Convert(0, typeof(VerticalAlignment), null, Culture));
        Assert.Equal(VerticalAlignment.Center,
            converter.Convert(1, typeof(VerticalAlignment), null, Culture));
        Assert.Equal(VerticalAlignment.Top,
            converter.Convert(2, typeof(VerticalAlignment), null, Culture));
        Assert.Equal(VerticalAlignment.Stretch,
            converter.Convert(3, typeof(VerticalAlignment), null, Culture));
    }

    [Fact]
    public void NumberToAlignmentConverter_ConvertBack_IsInverse()
    {
        var converter = new NumberToAlignmentConverter();

        Assert.Equal(0, Convert.ToInt32(
            converter.ConvertBack(HorizontalAlignment.Left, typeof(int), null, Culture)));
        Assert.Equal(1, Convert.ToInt32(
            converter.ConvertBack(HorizontalAlignment.Center, typeof(int), null, Culture)));
        Assert.Equal(2, Convert.ToInt32(
            converter.ConvertBack(HorizontalAlignment.Right, typeof(int), null, Culture)));
        Assert.Equal(0, Convert.ToInt32(
            converter.ConvertBack(VerticalAlignment.Bottom, typeof(int), null, Culture)));
        Assert.Equal(1, Convert.ToInt32(
            converter.ConvertBack(VerticalAlignment.Center, typeof(int), null, Culture)));
        Assert.Equal(2, Convert.ToInt32(
            converter.ConvertBack(VerticalAlignment.Top, typeof(int), null, Culture)));
        Assert.Equal(3, Convert.ToInt32(
            converter.ConvertBack(VerticalAlignment.Stretch, typeof(int), null, Culture)));
    }

    [Fact]
    public void NumberToAlignmentConverter_InvalidInputs_Throw()
    {
        var converter = new NumberToAlignmentConverter();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            converter.Convert("0", typeof(HorizontalAlignment), null, Culture));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            converter.Convert(0, typeof(string), null, Culture));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            converter.ConvertBack(0, typeof(int), null, Culture));
    }

    [Fact]
    public void NumberToMarginConverter_Convert_ReturnsDoubleAndRejectsNull()
    {
        var converter = new NumberToMarginConverter();
        object boxed = 3.5d;

        Assert.Equal(3.5, Assert.IsType<double>(
            converter.Convert(boxed, typeof(double), null, Culture)));
        Assert.Throws<ArgumentNullException>(() =>
            converter.Convert(null, typeof(double), null, Culture));
        Assert.Throws<NotSupportedException>(() =>
            converter.ConvertBack(3.5, typeof(double), null, Culture));
    }

    [Fact]
    public void VideoInfoValidNumberConverter_HandlesEmptyAndNumbers()
    {
        var converter = VideoInfoValidNumberConverter.Instance;

        Assert.Same(converter, VideoInfoValidNumberConverter.Instance);
        Assert.Equal("", converter.Convert(null, typeof(string), null, Culture));
        Assert.Equal("", converter.Convert(double.NaN, typeof(string), null, Culture));
        Assert.Equal("29.97", converter.Convert(29.97, typeof(string), null, Culture));
        Assert.Equal("2", converter.Convert(2.0, typeof(string), null, Culture));
        Assert.Equal("1.5", converter.Convert(1.5, typeof(string), null, Culture));
        Assert.Equal("123", converter.Convert(123, typeof(string), null, Culture));
        Assert.Equal("0", converter.Convert(0, typeof(string), null, Culture));
        Assert.Equal("", converter.Convert(-1, typeof(string), null, Culture));
        Assert.Equal("1234567890123", converter.Convert(1234567890123L, typeof(string), null, Culture));
        Assert.Equal("", converter.Convert(-5L, typeof(string), null, Culture));
    }

    [Fact]
    public void VideoInfoValidNumberConverter_CustomFormatAndInvalidInput()
    {
        var converter = new VideoInfoValidNumberConverter { DoubleFormat = "0.000" };

        Assert.Equal("1.500", converter.Convert(1.5, typeof(string), null, Culture));
        Assert.Throws<ArgumentException>(() =>
            converter.Convert(1.5f, typeof(string), null, Culture));
        Assert.Throws<ArgumentException>(() =>
            converter.Convert("123", typeof(string), null, Culture));
        Assert.Throws<InvalidOperationException>(() =>
            converter.ConvertBack("123", typeof(double), null, Culture));
    }
}
