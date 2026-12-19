using System.Globalization;
using Avalonia.Data.Converters;
using FzLib.Avalonia.Converters;
using AmConverters = ArchiveMaster.Converters.Converters;
using FzConverters = FzLib.Avalonia.Converters.Converters;

namespace ArchiveMaster.Tests.Core.Converters;

/// <summary>
/// ArchiveMaster.Converters 只是 FzLib 转换器的门面，这里锁定 UI 依赖的关键语义。
/// </summary>
public class ConvertersFacadeTests
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    [Fact]
    public void BoolZeroOne_LocksTrueToOneFalseToZero()
    {
        // ArchiveMaster 的 RadioButtonGroup.SelectedIndex 绑定依赖 BoolZeroOne：true 对应索引 1、false 对应索引 0。
        // 如果未来升级 FzLib 把 BoolZeroOne 改成 true=0/false=1，本测试会失败；
        // 那时必须先把这些绑定迁移到语义稳定的 BoolOneZero，再升级依赖。
        Assert.Equal(1, (int)AmConverters.BoolZeroOne.Convert(true, typeof(int), null, Culture));
        Assert.Equal(0, (int)AmConverters.BoolZeroOne.Convert(false, typeof(int), null, Culture));

        // 双向绑定时 ConvertBack 也需要保持 true->1 / false->0 的互逆关系。
        Assert.True((bool)AmConverters.BoolZeroOne.ConvertBack(1, typeof(bool), null, Culture));
        Assert.False((bool)AmConverters.BoolZeroOne.ConvertBack(0, typeof(bool), null, Culture));

        // 迁移目标的当前语义同样锁定，方便升级时判断能否安全切换。
        Assert.Equal(1, (int)FzConverters.BoolOneZero.Convert(true, typeof(int), null, Culture));
        Assert.Equal(0, (int)FzConverters.BoolOneZero.Convert(false, typeof(int), null, Culture));
    }

    [Fact]
    public void Facade_ReusesFzLibStatelessConverters()
    {
        Assert.Same(FzConverters.BoolZeroOne, AmConverters.BoolZeroOne);
        Assert.Same(FzConverters.AndLogic, AmConverters.AndLogic);
        Assert.Same(FzConverters.OrLogic, AmConverters.OrLogic);
        Assert.Same(FzConverters.XorLogic, AmConverters.XorLogic);
        Assert.Same(FzConverters.InverseBool, AmConverters.InverseBool);
        Assert.Same(FzConverters.IsNotNull, AmConverters.IsNotNull);
        Assert.Same(FzConverters.IsNull, AmConverters.IsNull);
        Assert.Same(FzConverters.EqualWithParameter, AmConverters.EqualWithParameter);
        Assert.Same(FzConverters.NotEqualWithParameter, AmConverters.NotEqualWithParameter);
    }

    [Fact]
    public void CountGreaterThanOne_RequiresMoreThanOneElement()
    {
        Assert.False((bool)AmConverters.CountGreaterThanOne.Convert(new[] { 1 }, typeof(bool), null, Culture));
        Assert.True((bool)AmConverters.CountGreaterThanOne.Convert(new[] { 1, 2 }, typeof(bool), null, Culture));
        Assert.True((bool)AmConverters.CountGreaterThanOne.Convert(new[] { 1, 2, 3 }, typeof(bool), null, Culture));
    }

    [Fact]
    public void LogMap_TranslatesSerilogLevelNames()
    {
        Assert.Equal("细节", (string)AmConverters.LogMap.Convert("Trace", typeof(string), null, Culture));
        Assert.Equal("调试", (string)AmConverters.LogMap.Convert("Debug", typeof(string), null, Culture));
        Assert.Equal("信息", (string)AmConverters.LogMap.Convert("Information", typeof(string), null, Culture));
        Assert.Equal("警告", (string)AmConverters.LogMap.Convert("Warning", typeof(string), null, Culture));
        Assert.Equal("错误", (string)AmConverters.LogMap.Convert("Error", typeof(string), null, Culture));
        Assert.Equal("关键", (string)AmConverters.LogMap.Convert("Critical", typeof(string), null, Culture));
        Assert.Equal("全部", (string)AmConverters.LogMap.Convert("None", typeof(string), null, Culture));
        Assert.Equal("未知级别", (string)AmConverters.LogMap.Convert("未知级别", typeof(string), null, Culture));
    }

    [Fact]
    public void SecondsToTimeSpanString_UsesTimeSpanDefaultFormat()
    {
        var value = (string)AmConverters.SecondsToTimeSpanString.Convert(90.5, typeof(string), null, Culture);

        Assert.Equal(TimeSpan.FromSeconds(90.5).ToString(), value);
    }

    [Fact]
    public void TimeSpanMs_UsesMillisecondFormat()
    {
        Assert.Equal("00:00:01.234",
            (string)AmConverters.TimeSpanMs.Convert(TimeSpan.FromMilliseconds(1234), typeof(string), null, Culture));
        Assert.Equal("01:02:03.004",
            (string)AmConverters.TimeSpanMs.Convert(new TimeSpan(0, 1, 2, 3, 4), typeof(string), null, Culture));
    }

    [Fact]
    public void CustomConverters_AreExpectedTypes()
    {
        Assert.IsType<ArchiveMaster.Converters.FileFilterDescriptionConverter>(AmConverters.FileFilter);
        Assert.IsType<ArchiveMaster.Converters.TupleConverter>(AmConverters.Tuple);
        Assert.IsType<ArchiveMaster.Converters.DateTimeConverter>(AmConverters.DateTime);
        Assert.IsType<ArchiveMaster.Converters.FilePropertyConverter>(AmConverters.FileName);
        Assert.Equal(ArchiveMaster.Converters.FilePropertyConverter.FilePropertyType.Name,
            AmConverters.FileName.PropertyType);
    }

    [Fact]
    public void InverseBool_And_NullChecks_BehaveAsExpected()
    {
        Assert.False((bool)AmConverters.InverseBool.Convert(true, typeof(bool), null, Culture));
        Assert.True((bool)AmConverters.InverseBool.Convert(false, typeof(bool), null, Culture));
        Assert.False((bool)AmConverters.IsNotNull.Convert(null, typeof(bool), null, Culture));
        Assert.True((bool)AmConverters.IsNotNull.Convert("x", typeof(bool), null, Culture));
        Assert.True((bool)AmConverters.IsNull.Convert(null, typeof(bool), null, Culture));
        Assert.False((bool)AmConverters.IsNull.Convert("x", typeof(bool), null, Culture));
    }

    [Fact]
    public void EqualAndNotEqualWithParameter_AreInverse()
    {
        Assert.True((bool)AmConverters.EqualWithParameter.Convert("a", typeof(bool), "a", Culture));
        Assert.False((bool)AmConverters.EqualWithParameter.Convert("a", typeof(bool), "b", Culture));
        Assert.False((bool)AmConverters.NotEqualWithParameter.Convert("a", typeof(bool), "a", Culture));
        Assert.True((bool)AmConverters.NotEqualWithParameter.Convert("a", typeof(bool), "b", Culture));
    }
}
