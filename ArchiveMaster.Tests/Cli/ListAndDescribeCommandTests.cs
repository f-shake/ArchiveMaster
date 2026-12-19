using System.Text.Json;
using ArchiveMaster.Cli;
using ArchiveMaster.Cli.Commands;

namespace ArchiveMaster.Tests.Cli;

public class ListCommandTests
{
    [Fact]
    public void Execute_Json_OutputsContractAndAllTools()
    {
        using var console = new ConsoleTestScope();

        int exitCode = ListCommand.Execute(CliArguments.Parse(["list", "--json"]));

        Assert.Equal(0, exitCode);
        using JsonDocument document = JsonDocument.Parse(console.Out.ToString());
        JsonElement tools = document.RootElement.GetProperty("tools");
        Assert.Equal(29, tools.GetArrayLength());
        Assert.Equal(
            tools.GetArrayLength(),
            tools.EnumerateArray().Select(p => p.GetProperty("id").GetString()).Distinct().Count());
        Assert.Contains(
            tools.EnumerateArray(),
            p => p.GetProperty("id").GetString() == "fileTools.timeClassify");
        Assert.Equal(string.Empty, console.Error.ToString());
    }

    [Fact]
    public void Execute_Text_OutputsHumanReadableList()
    {
        using var console = new ConsoleTestScope();

        int exitCode = ListCommand.Execute(CliArguments.Parse(["list"]));

        Assert.Equal(0, exitCode);
        Assert.Contains("共 29 个可用工具：", console.Out.ToString());
        Assert.Contains("按时间段分类", console.Out.ToString());
    }

    [Fact]
    public void Execute_WithPositionals_Throws()
    {
        CliException ex = Assert.Throws<CliException>(() =>
            ListCommand.Execute(CliArguments.Parse(["list", "extra", "more"])));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("list 不接受位置参数：extra more", ex.Message);
    }

    [Fact]
    public void Execute_WithSet_Throws()
    {
        CliException ex = Assert.Throws<CliException>(() =>
            ListCommand.Execute(CliArguments.Parse(["list", "--set", "Dir=x"])));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("--set 只用于 plan 和 run", ex.Message);
    }
}

public class DescribeCommandTests
{
    [Fact]
    public void Execute_Json_OutputsContractAndConfigSubtree()
    {
        using var console = new ConsoleTestScope();

        int exitCode = DescribeCommand.Execute(
            CliArguments.Parse(["describe", "fileTools.timeClassify", "--json"]));

        Assert.Equal(0, exitCode);
        using JsonDocument document = JsonDocument.Parse(console.Out.ToString());
        JsonElement root = document.RootElement;
        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("fileTools.timeClassify", root.GetProperty("id").GetString());
        Assert.Equal("fileTools", root.GetProperty("module").GetString());
        Assert.Equal("文件目录工具", root.GetProperty("moduleName").GetString());
        Assert.Equal("按时间段分类", root.GetProperty("title").GetString());
        Assert.True(root.GetProperty("hasPrepareStage").GetBoolean());
        Assert.False(root.GetProperty("prepareUnsafe").GetBoolean());
        Assert.True(root.GetProperty("hasItemResults").GetBoolean());
        JsonElement config = root.GetProperty("config");
        Assert.Equal(JsonValueKind.Null, config.GetProperty("Dir").ValueKind);
        Assert.Equal("01:00:00", config.GetProperty("MinTimeInterval").GetString());
        Assert.Equal(string.Empty, console.Error.ToString());
    }

    [Fact]
    public void Execute_Text_OutputsHumanReadableDescription()
    {
        using var console = new ConsoleTestScope();

        int exitCode = DescribeCommand.Execute(CliArguments.Parse(["describe", "fileTools.timeClassify"]));

        Assert.Equal(0, exitCode);
        string output = console.Out.ToString();
        Assert.Contains("按时间段分类（fileTools.timeClassify）", output);
        Assert.Contains("准备阶段：有", output);
        Assert.Contains("\"MinTimeInterval\": \"01:00:00\"", output);
    }

    [Fact]
    public void Execute_ToolIdIsCaseInsensitive()
    {
        using var console = new ConsoleTestScope();

        int exitCode = DescribeCommand.Execute(
            CliArguments.Parse(["describe", "FILETOOLS.TIMECLASSIFY", "--json"]));

        Assert.Equal(0, exitCode);
        using JsonDocument document = JsonDocument.Parse(console.Out.ToString());
        Assert.Equal("fileTools.timeClassify", document.RootElement.GetProperty("id").GetString());
    }

    [Fact]
    public void Execute_WithoutToolId_Throws()
    {
        CliException ex = Assert.Throws<CliException>(() =>
            DescribeCommand.Execute(CliArguments.Parse(["describe"])));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("缺少工具 ID", ex.Message);
    }

    [Fact]
    public void Execute_WithMultiplePositionals_Throws()
    {
        CliException ex = Assert.Throws<CliException>(() =>
            DescribeCommand.Execute(CliArguments.Parse(["describe", "a", "b"])));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("describe 只接受一个工具 ID", ex.Message);
    }

    [Fact]
    public void Execute_UnknownTool_Throws()
    {
        CliException ex = Assert.Throws<CliException>(() =>
            DescribeCommand.Execute(CliArguments.Parse(["describe", "no.such.tool"])));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("未知工具：no.such.tool", ex.Message);
    }

    [Fact]
    public void Execute_WithSet_Throws()
    {
        CliException ex = Assert.Throws<CliException>(() =>
            DescribeCommand.Execute(CliArguments.Parse(["describe", "fileTools.timeClassify", "--set", "Dir=x"])));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("--set 只用于 plan 和 run", ex.Message);
    }
}
