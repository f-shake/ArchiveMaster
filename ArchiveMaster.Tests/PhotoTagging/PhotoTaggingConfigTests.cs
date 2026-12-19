using ArchiveMaster.Configs;
using ArchiveMaster.Tests.Infrastructure;

namespace ArchiveMaster.Tests.PhotoTagging;

public class PhotoTaggingConfigTests : IDisposable
{
    private readonly TempWorkspace workspace = new();
    private readonly string dir;
    private readonly string tagFile;

    public PhotoTaggingConfigTests()
    {
        dir = workspace.Dir("photos");
        tagFile = workspace.WriteText("tags.ampt", "{}");
    }

    public void Dispose()
    {
        workspace.Dispose();
    }

    [Fact]
    public void GeneratorCheck_ValidConfig_DoesNotThrow()
    {
        var config = new PhotoTagGeneratorConfig
        {
            Dir = dir,
            TagFile = workspace.PathOf("new.ampt"),
        };

        config.Check();
    }

    [Fact]
    public void GeneratorCheck_MissingDir_Throws()
    {
        var config = new PhotoTagGeneratorConfig
        {
            Dir = workspace.PathOf("missing"),
            TagFile = workspace.PathOf("new.ampt"),
        };

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Equal("目录不存在", ex.Message);
    }

    [Fact]
    public void GeneratorCheck_EmptyTagFile_Throws()
    {
        var config = new PhotoTagGeneratorConfig { Dir = dir, TagFile = "" };

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Equal("标签文件为空", ex.Message);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(51)]
    public void GeneratorCheck_TargetTagCountOutOfRange_Throws(int value)
    {
        var config = new PhotoTagGeneratorConfig { Dir = dir, TagFile = tagFile, TargetTagCount = value };

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Contains("目标标签数量超出范围", ex.Message);
    }

    [Theory]
    [InlineData(19)]
    [InlineData(201)]
    public void GeneratorCheck_DescriptionLengthOutOfRange_Throws(int value)
    {
        var config = new PhotoTagGeneratorConfig { Dir = dir, TagFile = tagFile, DescriptionLength = value };

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Contains("描述长度超出范围", ex.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    public void GeneratorCheck_MaxDegreeOfParallelismOutOfRange_Throws(int value)
    {
        var config = new PhotoTagGeneratorConfig
        {
            Dir = dir,
            TagFile = tagFile,
            MaxDegreeOfParallelism = value,
        };

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Contains("最大并行数量超出范围", ex.Message);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void GeneratorCheck_AutoSaveIntervalOutOfRange_Throws(int value)
    {
        var config = new PhotoTagGeneratorConfig
        {
            Dir = dir,
            TagFile = tagFile,
            AutoSaveInterval = value,
        };

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Contains("自动保存间隔超出范围", ex.Message);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(11)]
    public void GeneratorCheck_RetryCountOutOfRange_Throws(int value)
    {
        var config = new PhotoTagGeneratorConfig { Dir = dir, TagFile = tagFile, RetryCount = value };

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Contains("错误重试次数超出范围", ex.Message);
    }

    [Fact]
    public void GeneratorCheck_ValidBoundaries_DoesNotThrow()
    {
        var config = new PhotoTagGeneratorConfig
        {
            Dir = dir,
            TagFile = tagFile,
            TargetTagCount = 10,
            DescriptionLength = 20,
            MaxDegreeOfParallelism = 1,
            AutoSaveInterval = 0,
            RetryCount = 0,
        };
        config.Check();

        config.TargetTagCount = 50;
        config.DescriptionLength = 200;
        config.MaxDegreeOfParallelism = 8;
        config.AutoSaveInterval = 100;
        config.RetryCount = 10;
        config.Check();
    }

    [Fact]
    public void SearcherCheck_ValidConfig_DoesNotThrow()
    {
        var config = new PhotoTagSearcherConfig { RootDir = dir, TagFile = tagFile };

        config.Check();
    }

    [Fact]
    public void SearcherCheck_MissingTagFile_Throws()
    {
        var config = new PhotoTagSearcherConfig
        {
            RootDir = dir,
            TagFile = workspace.PathOf("missing.ampt"),
        };

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Equal("标签文件不存在", ex.Message);
    }

    [Fact]
    public void SearcherCheck_EmptyTagFile_Throws()
    {
        var config = new PhotoTagSearcherConfig { RootDir = dir, TagFile = "" };

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Equal("标签文件为空", ex.Message);
    }

    [Fact]
    public void SearcherCheck_MissingRootDir_Throws()
    {
        var config = new PhotoTagSearcherConfig
        {
            RootDir = workspace.PathOf("missing"),
            TagFile = tagFile,
        };

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Equal("根目录不存在", ex.Message);
    }

    [Fact]
    public void ManagerCheck_ValidConfig_DoesNotThrow()
    {
        var config = new PhotoTagManagerConfig { RootDir = dir, TagFile = tagFile };

        config.Check();
    }

    [Fact]
    public void ManagerCheck_MissingTagFile_Throws()
    {
        var config = new PhotoTagManagerConfig
        {
            RootDir = dir,
            TagFile = workspace.PathOf("missing.ampt"),
        };

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Equal("标签文件不存在", ex.Message);
    }

    [Fact]
    public void ManagerCheck_MissingRootDir_Throws()
    {
        var config = new PhotoTagManagerConfig
        {
            RootDir = workspace.PathOf("missing"),
            TagFile = tagFile,
        };

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Equal("根目录不存在", ex.Message);
    }
}
