using System.Text;
using System.Text.Json;
using ArchiveMaster.Cli;
using ArchiveMaster.Cli.Commands;
using ArchiveMaster.Tests.Infrastructure;

namespace ArchiveMaster.Tests.Cli;

public class DocsCommandTests
{
    [Fact]
    public void Execute_Out_GeneratesCatalogAndMarkdownForAllTools()
    {
        using var workspace = new TempWorkspace();
        using var console = new ConsoleTestScope();
        string outDir = workspace.PathOf("generated");
        workspace.WriteText("generated/assets/tools/stale-tool.md", "stale");
        workspace.WriteText("generated/assets/tools/keep.txt", "keep");

        int exitCode = DocsCommand.Execute(CliArguments.Parse(["docs", "--out", outDir]));

        Assert.Equal(0, exitCode);
        Assert.Contains("已生成 29 个工具说明", console.Out.ToString());
        string assets = Path.Combine(outDir, "assets");
        string tools = Path.Combine(assets, "tools");
        Assert.True(File.Exists(Path.Combine(assets, "tool-catalog.json")));
        Assert.Equal(29, Directory.GetFiles(tools, "*.md").Length);
        Assert.False(File.Exists(Path.Combine(tools, "stale-tool.md")));
        Assert.True(File.Exists(Path.Combine(tools, "keep.txt")));

        string catalogJson = File.ReadAllText(Path.Combine(assets, "tool-catalog.json"), Encoding.UTF8);
        using JsonDocument document = JsonDocument.Parse(catalogJson);
        JsonElement root = document.RootElement;
        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        JsonElement catalogTools = root.GetProperty("tools");
        Assert.Equal(29, catalogTools.GetArrayLength());

        JsonElement timeClassify = catalogTools.EnumerateArray()
            .Single(p => p.GetProperty("id").GetString() == "fileTools.timeClassify");
        Assert.Equal("fileTools", timeClassify.GetProperty("module").GetString());
        Assert.Equal("按时间段分类", timeClassify.GetProperty("title").GetString());
        Assert.True(timeClassify.GetProperty("hasPrepareStage").GetBoolean());
        Assert.False(timeClassify.GetProperty("prepareUnsafe").GetBoolean());
        Assert.True(timeClassify.GetProperty("hasItemResults").GetBoolean());
        JsonElement timeClassifyConfig = timeClassify.GetProperty("config");
        Assert.Equal(JsonValueKind.Null, timeClassifyConfig.GetProperty("Dir").ValueKind);
        Assert.Equal("01:00:00", timeClassifyConfig.GetProperty("MinTimeInterval").GetString());

        Assert.True(catalogTools.EnumerateArray()
            .Single(p => p.GetProperty("id").GetString() == "writeOnceArchive.packing")
            .GetProperty("prepareUnsafe").GetBoolean());
        Assert.False(catalogTools.EnumerateArray()
            .Single(p => p.GetProperty("id").GetString() == "offlineSync.step1")
            .GetProperty("hasItemResults").GetBoolean());
    }

    [Fact]
    public void Execute_Out_GeneratesExpectedMarkdownWithLfAndNoBom()
    {
        using var workspace = new TempWorkspace();
        using var console = new ConsoleTestScope();
        string outDir = workspace.PathOf("generated");

        DocsCommand.Execute(CliArguments.Parse(["docs", "--out", outDir]));

        string tools = Path.Combine(outDir, "assets", "tools");
        string path = Path.Combine(tools, "fileTools.timeClassify.md");
        byte[] bytes = File.ReadAllBytes(path);
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        string markdown = Encoding.UTF8.GetString(bytes);
        Assert.DoesNotContain("\r\n", markdown);
        Assert.Contains("# 按时间段分类", markdown);
        Assert.Contains("- 工具 ID：`fileTools.timeClassify`", markdown);
        Assert.Contains("- 模块：文件目录工具（`fileTools`）", markdown);
        Assert.Contains("- 准备阶段：有", markdown);
        Assert.Contains("- 准备阶段会写文件：否", markdown);
        Assert.Contains("- 提供条目级结果：是", markdown);
        Assert.Contains("## 配置模板", markdown);
        Assert.Contains("| `Dir` | String | `null` |", markdown);
        Assert.Contains("| `MinTimeInterval` | TimeSpan | `\"01:00:00\"` |", markdown);

        string genericMarkdown = File.ReadAllText(
            Path.Combine(tools, "offlineSync.step1.md"), Encoding.UTF8);
        Assert.Contains("| `SyncDirs` | ObservableCollection<String> |", genericMarkdown);
        Assert.DoesNotContain("\r\n", genericMarkdown);
    }

    [Fact]
    public void Execute_WithoutOutOrInstall_DefaultsToSkillUnderCurrentDirectory()
    {
        using var workspace = new TempWorkspace();
        using var console = new ConsoleTestScope();
        string cwd = workspace.Dir("cwd");
        using var cwdScope = new CurrentDirectoryScope(cwd);

        int exitCode = DocsCommand.Execute(CliArguments.Parse(["docs"]));

        Assert.Equal(0, exitCode);
        Assert.True(File.Exists(Path.Combine(cwd, "skill", "assets", "tool-catalog.json")));
        Assert.Equal(29, Directory.GetFiles(Path.Combine(cwd, "skill", "assets", "tools"), "*.md").Length);
    }

    [Fact]
    public void Execute_RelativeOut_ResolvesAgainstCurrentDirectory()
    {
        using var workspace = new TempWorkspace();
        using var console = new ConsoleTestScope();
        string cwd = workspace.Dir("cwd");
        using var cwdScope = new CurrentDirectoryScope(cwd);

        int exitCode = DocsCommand.Execute(CliArguments.Parse(["docs", "--out", "relative-output"]));

        Assert.Equal(0, exitCode);
        Assert.True(File.Exists(Path.Combine(cwd, "relative-output", "assets", "tool-catalog.json")));
    }

    [Fact]
    public void Execute_WithPositionals_Throws()
    {
        CliException ex = Assert.Throws<CliException>(() =>
            DocsCommand.Execute(CliArguments.Parse(["docs", "extra"])));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("docs 不接受位置参数：extra", ex.Message);
    }

    [Fact]
    public void Execute_WithSet_ThrowsBeforeGenerating()
    {
        using var workspace = new TempWorkspace();
        string outDir = workspace.PathOf("not-created");

        CliException ex = Assert.Throws<CliException>(() =>
            DocsCommand.Execute(CliArguments.Parse(["docs", "--out", outDir, "--set", "Dir=x"])));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("--set 只用于 plan 和 run", ex.Message);
        Assert.False(Directory.Exists(outDir));
    }

    [Fact]
    public void Execute_InstallWithoutSkillDefinition_ThrowsBeforeCopying()
    {
        using var workspace = new TempWorkspace();
        string source = workspace.Dir("empty-skill");

        CliException ex = Assert.Throws<CliException>(() =>
            DocsCommand.Execute(CliArguments.Parse(["docs", "--install", "--source", source])));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("未找到技能定义", ex.Message);
        Assert.Contains(Path.Combine(source, "SKILL.md"), ex.Message);
        Assert.Empty(Directory.EnumerateFiles(source));
    }
}
