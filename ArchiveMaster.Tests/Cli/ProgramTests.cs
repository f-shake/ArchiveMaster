using System.Reflection;
using System.Text.Json;
using ArchiveMaster.Cli;
using ArchiveMaster.Tests.Infrastructure;

namespace ArchiveMaster.Tests.Cli;

public class ProgramTests
{
    [Fact]
    public async Task Main_NoArguments_PrintsHelpAndReturnsZero()
    {
        using var console = new ConsoleTestScope();

        int exitCode = await Program.Main([]);

        Assert.Equal(0, exitCode);
        Assert.Contains("用法：", console.Out.ToString());
        Assert.Contains("退出码：", console.Out.ToString());
        Assert.Equal(string.Empty, console.Error.ToString());
    }

    [Theory]
    [InlineData("help")]
    [InlineData("--help")]
    [InlineData("-h")]
    public async Task Main_HelpAliases_PrintHelpAndReturnZero(string help)
    {
        using var console = new ConsoleTestScope();

        int exitCode = await Program.Main([help]);

        Assert.Equal(0, exitCode);
        Assert.Contains("am - ArchiveMaster 命令行", console.Out.ToString());
    }

    [Fact]
    public async Task Main_HelpFlagAfterCommand_PrintsHelpInsteadOfRunningCommand()
    {
        using var console = new ConsoleTestScope();

        int exitCode = await Program.Main(["list", "--help"]);

        Assert.Equal(0, exitCode);
        Assert.Contains("用法：", console.Out.ToString());
        Assert.DoesNotContain("个可用工具：", console.Out.ToString());
    }

    [Theory]
    [InlineData("version")]
    [InlineData("--version")]
    public async Task Main_Version_PrintsAssemblyVersionAndReturnsZero(string command)
    {
        using var console = new ConsoleTestScope();
        Version version = typeof(Program).Assembly.GetName().Version;
        string expected = version == null ? "unknown" : version.ToString(3);

        int exitCode = await Program.Main([command]);

        Assert.Equal(0, exitCode);
        Assert.Equal(expected, console.Out.ToString().Trim());
    }

    [Fact]
    public async Task Main_ListJson_OutputsSchemaVersionAndTools()
    {
        using var console = new ConsoleTestScope();

        int exitCode = await Program.Main(["list", "--json"]);

        Assert.Equal(0, exitCode);
        using JsonDocument document = JsonDocument.Parse(console.Out.ToString());
        JsonElement root = document.RootElement;
        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        JsonElement tools = root.GetProperty("tools");
        Assert.Equal(29, tools.GetArrayLength());
        JsonElement first = tools.EnumerateArray().First();
        Assert.True(first.TryGetProperty("id", out _));
        Assert.True(first.TryGetProperty("moduleId", out _));
        Assert.True(first.TryGetProperty("moduleName", out _));
        Assert.True(first.TryGetProperty("title", out _));
        Assert.True(first.TryGetProperty("description", out _));
        Assert.True(first.TryGetProperty("hasPrepareStage", out _));
        Assert.True(first.TryGetProperty("prepareUnsafe", out _));
        Assert.True(first.TryGetProperty("hasItemResults", out _));
        Assert.Equal(string.Empty, console.Error.ToString());
    }

    [Fact]
    public async Task Main_ListText_OutputsHumanReadableList()
    {
        using var console = new ConsoleTestScope();

        int exitCode = await Program.Main(["list"]);

        Assert.Equal(0, exitCode);
        Assert.Contains("共 29 个可用工具：", console.Out.ToString());
        Assert.Contains("fileTools.timeClassify", console.Out.ToString());
    }

    [Fact]
    public async Task Main_DescribeJson_OutputsContractAndConfig()
    {
        using var console = new ConsoleTestScope();

        int exitCode = await Program.Main(["describe", "fileTools.timeClassify", "--json"]);

        Assert.Equal(0, exitCode);
        using JsonDocument document = JsonDocument.Parse(console.Out.ToString());
        JsonElement root = document.RootElement;
        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("fileTools.timeClassify", root.GetProperty("id").GetString());
        Assert.Equal("fileTools", root.GetProperty("module").GetString());
        JsonElement config = root.GetProperty("config");
        Assert.Equal(JsonValueKind.Object, config.ValueKind);
        Assert.True(config.TryGetProperty("Dir", out _));
        Assert.True(config.TryGetProperty("MinTimeInterval", out _));
    }

    [Fact]
    public async Task Main_DescribeText_OutputsHumanReadableDescription()
    {
        using var console = new ConsoleTestScope();

        int exitCode = await Program.Main(["describe", "fileTools.timeClassify"]);

        Assert.Equal(0, exitCode);
        Assert.Contains("按时间段分类（fileTools.timeClassify）", console.Out.ToString());
        Assert.Contains("配置模板：", console.Out.ToString());
    }

    [Fact]
    public async Task Main_DocsOut_GeneratesSkillAssets()
    {
        using var workspace = new TempWorkspace();
        using var console = new ConsoleTestScope();
        string outDir = workspace.PathOf("generated");

        int exitCode = await Program.Main(["docs", "--out", outDir]);

        Assert.Equal(0, exitCode);
        Assert.Contains("已生成 29 个工具说明", console.Out.ToString());
        Assert.True(File.Exists(Path.Combine(outDir, "assets", "tool-catalog.json")));
        Assert.Equal(29, Directory.GetFiles(Path.Combine(outDir, "assets", "tools"), "*.md").Length);
    }

    [Fact]
    public async Task Main_UnknownCommand_WritesErrorAndReturnsTwo()
    {
        using var console = new ConsoleTestScope();

        int exitCode = await Program.Main(["frobnicate"]);

        Assert.Equal(2, exitCode);
        Assert.Contains("未知命令：frobnicate", console.Error.ToString());
        Assert.Contains("am --help", console.Error.ToString());
        Assert.Equal(string.Empty, console.Out.ToString());
    }

    [Fact]
    public async Task Main_UnknownOption_WritesErrorAndReturnsTwo()
    {
        using var console = new ConsoleTestScope();

        int exitCode = await Program.Main(["list", "--bogus"]);

        Assert.Equal(2, exitCode);
        Assert.Contains("未知选项：--bogus", console.Error.ToString());
    }

    [Fact]
    public async Task Main_SetOnNonToolCommand_ReturnsTwo()
    {
        using var console = new ConsoleTestScope();

        int exitCode = await Program.Main(["list", "--set", "Dir=x"]);

        Assert.Equal(2, exitCode);
        Assert.Contains("--set 只用于 plan 和 run", console.Error.ToString());
    }

    [Fact]
    public async Task Main_PlanWithoutPrepareStage_ReturnsTwo()
    {
        using var console = new ConsoleTestScope();

        int exitCode = await Program.Main(["plan", "offlineSync.step1"]);

        Assert.Equal(2, exitCode);
        Assert.Contains("没有准备阶段", console.Error.ToString());
    }

    [Fact]
    public async Task Main_RunWithoutYes_ReturnsFour()
    {
        using var console = new ConsoleTestScope();

        int exitCode = await Program.Main(["run", "fileTools.timeClassify"]);

        Assert.Equal(4, exitCode);
        Assert.Contains("拒绝执行", console.Error.ToString());
        Assert.Contains("--yes", console.Error.ToString());
    }

    [Fact]
    public async Task Main_PlanWithMissingConfig_ReturnsTwoAndDoesNotLockProfile()
    {
        using var workspace = new TempWorkspace();
        using var console = new ConsoleTestScope();
        string profile = workspace.PathOf("profile");
        string missingConfig = workspace.PathOf("missing.json");

        int exitCode = await Program.Main([
            "plan", "fileTools.timeClassify",
            "--profile", profile,
            "--config", missingConfig,
        ]);

        Assert.Equal(2, exitCode);
        Assert.Contains("配置文件不存在", console.Error.ToString());
        Assert.False(File.Exists(Path.Combine(profile, ".am.lock")));
        Assert.False(File.Exists(Path.Combine(profile, "configs.json")));
    }
}
