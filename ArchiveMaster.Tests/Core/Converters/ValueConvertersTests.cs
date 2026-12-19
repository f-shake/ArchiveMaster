using System.Globalization;
using System.Text.Json;
using ArchiveMaster.Converters;
using ArchiveMaster.Enums;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels.FileSystem;
using Avalonia.Media;
using FzLib.Numeric;
using DrawingColor = System.Drawing.Color;

namespace ArchiveMaster.Tests.Core.Converters;

public class ValueConvertersTests : IDisposable
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    private readonly TempWorkspace workspace = new();

    public void Dispose()
    {
        workspace.Dispose();
    }

    [Fact]
    public void DateTimeConverter_ConvertsDatesAndRejectsInvalidInput()
    {
        var converter = new DateTimeConverter();
        var date = new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Unspecified);

        Assert.Equal("", converter.Convert(null, typeof(string), null, Culture));
        Assert.Equal("", converter.Convert(default(DateTime), typeof(string), null, Culture));
        Assert.Equal(date.ToString(CultureInfo.CurrentCulture.DateTimeFormat),
            converter.Convert(date, typeof(string), null, Culture));
        Assert.Throws<ArgumentException>(() => converter.Convert("2024-01-02", typeof(string), null, Culture));
        Assert.Throws<InvalidOperationException>(() =>
            converter.ConvertBack("2024-01-02", typeof(DateTime), null, Culture));
    }

    [Fact]
    public void FileDirLength2StringConverter_HandlesDirectoriesFilesAndNull()
    {
        var converter = new FileDirLength2StringConverter();
        var directory = new SimpleFileInfo { IsDir = true, Length = 2048 };
        var file = new SimpleFileInfo { IsDir = false, Length = 1024 };
        string expectedFileLength = 1.ToString("N2", CultureInfo.CurrentCulture) + " KB";

        Assert.Null(converter.Convert(null, typeof(string), null, Culture));
        Assert.Equal("文件夹", converter.Convert(directory, typeof(string), null, Culture));
        Assert.Equal("自定义目录",
            new FileDirLength2StringConverter { DirString = "自定义目录" }
                .Convert(directory, typeof(string), null, Culture));
        Assert.Equal(expectedFileLength, converter.Convert(file, typeof(string), null, Culture));
        Assert.Equal("0 B", FileDirLength2StringConverter.Convert(0));
        Assert.Equal(expectedFileLength, FileDirLength2StringConverter.Convert(1024));
        Assert.Equal("", FileDirLength2StringConverter.Convert(-1));
        Assert.Throws<Exception>(() => converter.Convert("不是文件", typeof(string), null, Culture));
        Assert.Throws<NotImplementedException>(() => converter.ConvertBack("1 KB", typeof(long), null, Culture));
    }

    [Fact]
    public void FilePropertyConverter_ReadsNameExtensionAndLength()
    {
        string path = workspace.WriteFile("dir/测试.txt", 12);
        var nameConverter = new FilePropertyConverter();
        var extensionConverter = new FilePropertyConverter
        {
            PropertyType = FilePropertyConverter.FilePropertyType.Extension,
        };
        var lengthConverter = new FilePropertyConverter
        {
            PropertyType = FilePropertyConverter.FilePropertyType.Length,
        };
        var lengthTextConverter = new FilePropertyConverter
        {
            PropertyType = FilePropertyConverter.FilePropertyType.LengthText,
        };

        Assert.Null(nameConverter.Convert(null, typeof(string), null, Culture));
        Assert.Equal("测试.txt", nameConverter.Convert(path, typeof(string), null, Culture));
        Assert.Equal("测试.txt", nameConverter.Convert(new FileInfo(path), typeof(string), null, Culture));
        Assert.Equal("测试.txt", nameConverter.Convert(new SimpleFileInfo { Path = path }, typeof(string), null, Culture));
        Assert.Equal(".txt", extensionConverter.Convert(path, typeof(string), null, Culture));
        Assert.Equal("", extensionConverter.Convert("没有扩展名", typeof(string), null, Culture));
        Assert.Equal(12L, lengthConverter.Convert(path, typeof(long), null, Culture));
        Assert.Equal(NumberConverter.ByteToFitString(12), lengthTextConverter.Convert(path, typeof(string), null, Culture));
        Assert.Throws<Exception>(() => nameConverter.Convert(123, typeof(string), null, Culture));
        Assert.Throws<NotImplementedException>(() => nameConverter.ConvertBack("a", typeof(string), null, Culture));
    }

    [Fact]
    public void FilePropertyConverter_LastWriteTime_IsImplemented()
    {
        var lastWriteTime = new DateTime(2024, 5, 6, 7, 8, 9, DateTimeKind.Local);
        string path = workspace.WriteFile("a.txt", 1, lastWriteTime);
        var converter = new FilePropertyConverter
        {
            PropertyType = FilePropertyConverter.FilePropertyType.LastWriteTime,
        };

        Assert.Equal(new FileInfo(path).LastWriteTime, converter.Convert(path, typeof(DateTime), null, Culture));
    }

    [Fact]
    public void ProcessStatusColorConverter_MapsStatusesToColorsAndBrushes()
    {
        var converter = new ProcessStatusColorConverter();
        var expected = new Dictionary<ProcessStatus, Color>
        {
            [ProcessStatus.Ready] = Colors.Transparent,
            [ProcessStatus.Warn] = Colors.Orange,
            [ProcessStatus.Error] = Colors.Red,
            [ProcessStatus.Processing] = Colors.Gray,
            [ProcessStatus.Success] = Colors.Green,
            [ProcessStatus.Skip] = Colors.GreenYellow,
            [ProcessStatus.Cancel] = Colors.LightPink,
        };

        foreach (var (status, color) in expected)
        {
            Assert.Equal(color, converter.Convert(status, typeof(Color), null, Culture));
            var brush = Assert.IsType<SolidColorBrush>(converter.Convert(status, typeof(Brush), null, Culture));
            Assert.Equal(color, brush.Color);
            var interfaceBrush = Assert.IsType<SolidColorBrush>(
                converter.Convert(status, typeof(IBrush), null, Culture));
            Assert.Equal(color, interfaceBrush.Color);
        }

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            converter.Convert((ProcessStatus)999, typeof(Color), null, Culture));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            converter.Convert(ProcessStatus.Error, typeof(string), null, Culture));
        Assert.Throws<NotImplementedException>(() =>
            converter.ConvertBack(Colors.Red, typeof(ProcessStatus), null, Culture));
    }

    [Fact]
    public void TupleConverter_SupportsIndexesAndFieldNames()
    {
        var converter = new TupleConverter();
        var tuple = (123, "内容");

        Assert.Equal(123, converter.Convert(tuple, typeof(object), "0", Culture));
        Assert.Equal("内容", converter.Convert(tuple, typeof(object), "1", Culture));
        Assert.Equal(123, converter.Convert(tuple, typeof(object), 0, Culture));
        Assert.Equal("内容", converter.Convert(tuple, typeof(object), "Item2", Culture));
        Assert.Null(converter.Convert(null, typeof(object), "0", Culture));
        Assert.Null(converter.Convert(tuple, typeof(object), null, Culture));
        Assert.Null(converter.Convert(tuple, typeof(object), 2, Culture));
        Assert.Null(converter.Convert(tuple, typeof(object), "不存在", Culture));
        Assert.Null(converter.Convert(tuple, typeof(object), new object(), Culture));
        Assert.Throws<NotImplementedException>(() =>
            converter.ConvertBack(123, typeof(int), "0", Culture));
    }

    [Fact]
    public void TreeFileDirLengthConverter_FormatsDirectoriesAndFiles()
    {
        var converter = new TreeFileDirLengthConverter();
        var directory = new TreeDirInfo
        {
            SubFolderCount = 2,
            SubFileCount = 3,
            Length = 0,
        };
        var file = new TreeFileInfo
        {
            Length = 12,
        };

        Assert.Null(converter.Convert(null, typeof(string), null, Culture));
        Assert.Equal("2个子文件夹，3个子文件", converter.Convert(directory, typeof(string), null, Culture));
        Assert.Equal("自定义2-3-0 B",
            converter.Convert(directory, typeof(string), "自定义{D}-{F}-{L}", Culture));
        Assert.Equal("12 B", converter.Convert(file, typeof(string), null, Culture));
        Assert.Throws<ArgumentException>(() =>
            converter.Convert(directory, typeof(string), 123, Culture));
        Assert.Throws<Exception>(() =>
            converter.Convert(new SimpleFileInfo(), typeof(string), null, Culture));
        Assert.Throws<NotImplementedException>(() =>
            converter.ConvertBack("1", typeof(string), null, Culture));
    }

    [Fact]
    public void TreeFileDirLengthConverter_DefaultFormatConstant()
    {
        Assert.Equal("{D}个子文件夹，{F}个子文件", TreeFileDirLengthConverter.DefaultFormat);
    }

    [Fact]
    public void TreeFileDataGridStatisticsConverter_CountsFoldersAndFiles()
    {
        var root = TreeDirInfo.CreateEmptyTree();
        root.SubFolderCount = 2;
        root.SubFileCount = 3;
        var child = TreeDirInfo.CreateEmptyTree();
        child.SubFolderCount = 1;
        child.SubFileCount = 2;
        var items = new List<object>
        {
            root,
            child,
            new SimpleFileInfo { IsDir = false },
            new SimpleFileInfo { IsDir = true },
        };

        var result = TreeFileDataGridStatisticsConverter.Instance.Convert(items, typeof(string), null, Culture);

        Assert.Equal("共5个文件夹，6个文件", result);
        Assert.Null(TreeFileDataGridStatisticsConverter.Instance.Convert(null, typeof(string), null, Culture));
        Assert.Equal("共0个文件夹，0个文件",
            TreeFileDataGridStatisticsConverter.Instance.Convert(new List<object>(), typeof(string), null, Culture));
        Assert.Throws<Exception>(() =>
            TreeFileDataGridStatisticsConverter.Instance.Convert(42, typeof(string), null, Culture));
        Assert.Throws<NotImplementedException>(() =>
            TreeFileDataGridStatisticsConverter.Instance.ConvertBack("x", typeof(string), null, Culture));
    }

    [Fact]
    public void TreeFileCheckBoxVisibleConverter_NullValueIsInvisibleAndMissingCollectorThrows()
    {
        var converter = new TreeFileCheckBoxVisibleConverter();

        Assert.False((bool)converter.Convert(null, typeof(bool), null, Culture));
        Assert.Throws<Exception>(() =>
            converter.Convert(new SimpleFileInfo(), typeof(bool), null, Culture));
        Assert.Throws<NotImplementedException>(() =>
            converter.ConvertBack(true, typeof(bool), null, Culture));
    }

    [Fact]
    public void ColorJsonConverter_RoundTripsOpaqueAndAlphaColors()
    {
        var options = new JsonSerializerOptions
        {
            Converters = { new ColorJsonConverter() },
        };
        var opaque = DrawingColor.FromArgb(255, 0x12, 0x34, 0x56);
        var withAlpha = DrawingColor.FromArgb(0x80, 0x12, 0x34, 0x56);

        string opaqueJson = JsonSerializer.Serialize(opaque, options);
        string alphaJson = JsonSerializer.Serialize(withAlpha, options);

        Assert.Equal("\"#123456\"", opaqueJson);
        Assert.Equal("\"#80123456\"", alphaJson);
        Assert.Equal(opaque, JsonSerializer.Deserialize<DrawingColor>(opaqueJson, options));
        Assert.Equal(withAlpha, JsonSerializer.Deserialize<DrawingColor>(alphaJson, options));
        Assert.Equal(DrawingColor.Empty, JsonSerializer.Deserialize<DrawingColor>("\"\"", options));
        Assert.Equal(DrawingColor.Empty, JsonSerializer.Deserialize<DrawingColor>("null", options));
        Assert.Equal(DrawingColor.Red, JsonSerializer.Deserialize<DrawingColor>("\"Red\"", options));
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<DrawingColor>("\"不是颜色\"", options));
    }
}
