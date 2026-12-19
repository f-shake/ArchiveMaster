using ArchiveMaster.Configs;
using ArchiveMaster.Tests.Infrastructure;

namespace ArchiveMaster.Tests.Core.Logic;

public class ConfigBaseTests : IDisposable
{
    private readonly TempWorkspace workspace = new();

    public void Dispose()
    {
        workspace.Dispose();
    }

    [Fact]
    public void CheckEmpty_RejectsNullOrWhitespace()
    {
        Assert.Throws<Exception>(() => ExposedConfig.Empty(null, "值"));
        Assert.Throws<Exception>(() => ExposedConfig.Empty("", "值"));
        var exception = Assert.Throws<Exception>(() => ExposedConfig.Empty("  ", "值"));

        Assert.Equal("值为空", exception.Message);
        ExposedConfig.Empty(0, "值");
        ExposedConfig.Empty("x", "值");
    }

    [Fact]
    public void CheckFile_ValidatesExistenceAndOptionalEmpty()
    {
        string file = workspace.WriteText("a.txt", "x");

        ExposedConfig.File(file, "文件");
        ExposedConfig.File("", "文件", true);
        ExposedConfig.File("   ", "文件", true);

        Assert.Contains("为空", Assert.Throws<Exception>(() => ExposedConfig.File("", "文件")).Message);
        Assert.Contains("不存在",
            Assert.Throws<Exception>(() => ExposedConfig.File(workspace.PathOf("missing.txt"), "文件")).Message);
        Assert.Throws<Exception>(() => ExposedConfig.File(workspace.PathOf("missing.txt"), "文件", true));
    }

    [Fact]
    public void CheckDir_ValidatesExistenceAndOptionalEmpty()
    {
        string dir = workspace.Dir("folder");

        ExposedConfig.Dir(dir, "目录");

        Assert.Contains("为空", Assert.Throws<Exception>(() => ExposedConfig.Dir(" ", "目录")).Message);
        Assert.Contains("不存在",
            Assert.Throws<Exception>(() => ExposedConfig.Dir(workspace.PathOf("missing"), "目录")).Message);
    }

    [Fact]
    public void CheckRange_IncludesBoundsAndRejectsOutside()
    {
        ExposedConfig.Range(0, 0, 10, "数量");
        ExposedConfig.Range(10, 0, 10, "数量");
        ExposedConfig.Range(1.5, 0.0, 2.0, "比例");

        var low = Assert.Throws<Exception>(() => ExposedConfig.Range(-1, 0, 10, "数量"));
        var high = Assert.Throws<Exception>(() => ExposedConfig.Range(11, 0, 10, "数量"));

        Assert.Equal("数量超出范围（0~10）", low.Message);
        Assert.Equal("数量超出范围（0~10）", high.Message);
    }

    private sealed class ExposedConfig : ConfigBase
    {
        public override void Check()
        {
        }

        public static void Empty(object value, string name) => CheckEmpty(value, name);
        public static void File(string path, string name, bool checkWhenNotEmptyOnly = false) =>
            CheckFile(path, name, checkWhenNotEmptyOnly);
        public static void Dir(string path, string name) => CheckDir(path, name);
        public static void Range<T>(T value, T min, T max, string name) where T : IComparable, System.Numerics.INumber<T> =>
            CheckRange(value, min, max, name);
    }
}
