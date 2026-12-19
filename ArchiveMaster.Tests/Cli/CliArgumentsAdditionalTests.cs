using ArchiveMaster.Cli;

namespace ArchiveMaster.Tests.Cli;

public class CliArgumentsAdditionalTests
{
    [Fact]
    public void Parse_NoArguments_ReturnsEmptyArguments()
    {
        CliArguments args = CliArguments.Parse([]);

        Assert.Null(args.Command);
        Assert.Empty(args.Positionals);
        Assert.False(args.Has("json"));
    }

    [Fact]
    public void Parse_UnknownOption_ThrowsWithExitCode2()
    {
        CliException ex = Assert.Throws<CliException>(() =>
            CliArguments.Parse(["list", "--no-such-option"]));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("未知选项：--no-such-option", ex.Message);
    }

    [Fact]
    public void Parse_FlagWithValue_Throws()
    {
        CliException ex = Assert.Throws<CliException>(() =>
            CliArguments.Parse(["plan", "fileTools.timeClassify", "--json=true"]));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("选项 --json 不接受值", ex.Message);
    }

    [Fact]
    public void Parse_ValueOptionAtEndWithoutValue_Throws()
    {
        CliException ex = Assert.Throws<CliException>(() =>
            CliArguments.Parse(["plan", "fileTools.timeClassify", "--config"]));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("选项 --config 缺少值", ex.Message);
    }

    [Fact]
    public void Parse_DoubleDash_MakesFollowingTokensPositional()
    {
        CliArguments args = CliArguments.Parse(["plan", "--", "--json", "--set", "Dir=x"]);

        Assert.Equal(["--json", "--set", "Dir=x"], args.Positionals);
        Assert.False(args.Has("json"));
        Assert.False(args.Has("set"));
    }

    [Fact]
    public void Parse_EqualsForm_ValueOptionIsAccepted()
    {
        CliArguments args = CliArguments.Parse(["plan", "fileTools.timeClassify", "--config=cfg.json"]);

        Assert.Equal("cfg.json", args.Get("config"));
    }

    [Fact]
    public void Parse_RepeatedValueOption_GetReturnsLastAndGetAllReturnsAll()
    {
        CliArguments args = CliArguments.Parse([
            "plan", "fileTools.timeClassify",
            "--set", "Dir=A",
            "--set=Dir=B",
        ]);

        Assert.Equal(["Dir=A", "Dir=B"], args.GetAll("set"));
        Assert.Equal("Dir=B", args.Get("set"));
        Assert.Equal("Dir=B", args.Get("SET"));
        Assert.Equal(["Dir=A", "Dir=B"], args.GetAll("Set"));
    }

    [Fact]
    public void Parse_MissingValueOption_GetReturnsDefault()
    {
        CliArguments args = CliArguments.Parse(["list"]);

        Assert.Null(args.Get("config"));
        Assert.Equal("fallback", args.Get("config", "fallback"));
        Assert.Empty(args.GetAll("set"));
    }

    [Fact]
    public void Parse_OptionNamesAreCaseInsensitive()
    {
        CliArguments args = CliArguments.Parse(["list", "--JSON", "--Max-Items", "5"]);

        Assert.True(args.Has("json"));
        Assert.Equal("5", args.Get("max-items"));
    }

    [Fact]
    public void GetInt_WhenOptionMissing_ReturnsDefault()
    {
        CliArguments args = CliArguments.Parse(["list"]);

        Assert.Equal(42, args.GetInt("max-items", 42));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("1.5")]
    [InlineData("999999999999999999999")]
    public void GetInt_WhenNotAnInteger_ThrowsWithExitCode2(string raw)
    {
        CliArguments args = CliArguments.Parse(["list", "--max-items", raw]);

        CliException ex = Assert.Throws<CliException>(() => args.GetInt("max-items", 0));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("需要整数", ex.Message);
        Assert.Contains(raw, ex.Message);
    }

    [Fact]
    public void GetInt_WhenOptionPresent_ParsesValue()
    {
        CliArguments args = CliArguments.Parse(["list", "--max-items", "7"]);

        Assert.Equal(7, args.GetInt("max-items", 0));
    }
}
