using System.Globalization;
using ArchiveMaster.Converters;
using ArchiveMaster.Models;

namespace ArchiveMaster.Tests.PhotoTagging;

public class PhotoTaggingConverterTests
{
    [Fact]
    public void OneLineStringConverter_ReplacesLineBreaksWithSpaces()
    {
        var converter = new OneLineStringConverter();

        object result = converter.Convert("a\nb\r\nc", typeof(string), null, CultureInfo.InvariantCulture);

        Assert.Equal("a b  c", result);
    }

    [Fact]
    public void OneLineStringConverter_NonStringOrNull_ReturnsEmptyString()
    {
        var converter = new OneLineStringConverter { EmptyString = "EMPTY" };

        Assert.Equal("EMPTY", converter.Convert(null, typeof(string), null, CultureInfo.InvariantCulture));
        Assert.Equal("EMPTY", converter.Convert(123, typeof(string), null, CultureInfo.InvariantCulture));
        Assert.Equal("（无）", new OneLineStringConverter().Convert(null, typeof(string), null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void OneLineStringConverter_ConvertBack_Throws()
    {
        var converter = new OneLineStringConverter();

        Assert.Throws<InvalidOperationException>(() =>
            converter.ConvertBack("x", typeof(string), null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void TagsToStringConverter_FormatsEachDimension()
    {
        var tags = new PhotoTags(["猫", "狗"], ["室内"], ["暖色"], ["红色"], ["特写"], "文字", "描述");

        object result = TagsToStringConverter.Instance.Convert(tags, typeof(string), null,
            CultureInfo.InvariantCulture);

        Assert.Equal("【对象】猫，狗 【场景】室内 【情绪】暖色 【颜色】红色 【拍摄】特写 ", result);
    }

    [Fact]
    public void TagsToStringConverter_EmptyLists_ShowsPlaceholder()
    {
        var tags = new PhotoTags([], [], [], [], [], null, null);

        object result = TagsToStringConverter.Instance.Convert(tags, typeof(string), null,
            CultureInfo.InvariantCulture);

        Assert.Equal("【对象】（无） 【场景】（无） 【情绪】（无） 【颜色】（无） 【拍摄】（无） ", result);
    }

    [Fact]
    public void TagsToStringConverter_NonPhotoTags_ReturnsNull()
    {
        Assert.Null(TagsToStringConverter.Instance.Convert("not tags", typeof(string), null,
            CultureInfo.InvariantCulture));
        Assert.Null(TagsToStringConverter.Instance.Convert(null, typeof(string), null,
            CultureInfo.InvariantCulture));
    }

    [Fact]
    public void TagsToStringConverter_ConvertBack_Throws()
    {
        Assert.Throws<InvalidOperationException>(() =>
            TagsToStringConverter.Instance.ConvertBack("x", typeof(object), null, CultureInfo.InvariantCulture));
    }
}
