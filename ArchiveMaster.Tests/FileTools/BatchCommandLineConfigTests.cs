using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Tests.Infrastructure;

namespace ArchiveMaster.Tests.FileTools;

public class BatchCommandLineConfigTests : IDisposable
{
    private readonly TempWorkspace workspace = new();

    public void Dispose()
    {
        workspace.Dispose();
    }

    [Fact]
    public void Check_ValidConfig_DoesNotThrow()
    {
        CreateConfig().Check();
    }

    [Fact]
    public void Check_MissingDir_Throws()
    {
        var config = CreateConfig();
        config.Dir = null;

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("目录为空", exception.Message);
    }

    [Fact]
    public void Check_NonexistentDir_Throws()
    {
        var config = CreateConfig();
        config.Dir = workspace.PathOf("missing");

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("目录不存在", exception.Message);
    }

    [Fact]
    public void Check_EmptyProgram_Throws()
    {
        var config = CreateConfig();
        config.Program = " ";

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("程序为空", exception.Message);
    }

    [Fact]
    public void Check_EmptyArguments_Throws()
    {
        var config = CreateConfig();
        config.Arguments = null;

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("参数为空", exception.Message);
    }

    [Theory]
    [InlineData(BatchTarget.SpecialLevelDirs, 0)]
    [InlineData(BatchTarget.SpecialLevelDirs, 101)]
    [InlineData(BatchTarget.SpecialLevelFiles, 0)]
    [InlineData(BatchTarget.SpecialLevelFiles, 101)]
    [InlineData(BatchTarget.SpecialLevelElements, -1)]
    [InlineData(BatchTarget.SpecialLevelElements, 101)]
    public void Check_SpecialLevelTargetWithInvalidLevel_Throws(BatchTarget target, int level)
    {
        var config = CreateConfig();
        config.Target = target;
        config.Level = level;

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("层数应当在1-100之间", exception.Message);
    }

    [Theory]
    [InlineData(BatchTarget.SpecialLevelDirs, 1)]
    [InlineData(BatchTarget.SpecialLevelDirs, 100)]
    [InlineData(BatchTarget.SpecialLevelFiles, 1)]
    [InlineData(BatchTarget.SpecialLevelFiles, 100)]
    [InlineData(BatchTarget.SpecialLevelElements, 1)]
    [InlineData(BatchTarget.SpecialLevelElements, 100)]
    public void Check_SpecialLevelTargetWithValidLevel_DoesNotThrow(BatchTarget target, int level)
    {
        var config = CreateConfig();
        config.Target = target;
        config.Level = level;

        config.Check();
    }

    [Theory]
    [InlineData(BatchTarget.EachFiles)]
    [InlineData(BatchTarget.TopFiles)]
    [InlineData(BatchTarget.EachDirs)]
    [InlineData(BatchTarget.TopDirs)]
    [InlineData(BatchTarget.EachElement)]
    [InlineData(BatchTarget.TopElements)]
    public void Check_LevelIsIgnoredForNonSpecialTargets(BatchTarget target)
    {
        var config = CreateConfig();
        config.Target = target;
        config.Level = 0;

        config.Check();
    }

    private BatchCommandLineConfig CreateConfig()
    {
        return new BatchCommandLineConfig
        {
            Dir = workspace.Dir("source"),
            Program = "cmd",
            Arguments = "echo <Name>",
            Target = BatchTarget.EachFiles,
            Level = 1,
        };
    }
}
