using System.Text.Json;
using System.Text.Json.Nodes;
using ArchiveMaster.Cli;
using ArchiveMaster.Cli.Commands;
using ArchiveMaster.Configs;
using ArchiveMaster.Models;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels.FileSystem;

namespace ArchiveMaster.Tests.Cli;

public class ToolCommandTests
{
    private const string TimeClassify = "fileTools.timeClassify";
    private const string Readability = "fileTools.fileReadabilityScanner";

    [Fact]
    public async Task ExecuteAsync_MissingToolId_Throws()
    {
        CliException ex = await Assert.ThrowsAsync<CliException>(() =>
            ToolCommand.ExecuteAsync(CliArguments.Parse(["plan"]), false));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("缺少工具 ID", ex.Message);
        Assert.Contains("用法：am plan", ex.Message);
    }

    [Fact]
    public async Task ExecuteAsync_TooManyPositionals_Throws()
    {
        CliException ex = await Assert.ThrowsAsync<CliException>(() =>
            ToolCommand.ExecuteAsync(
                CliArguments.Parse(["plan", TimeClassify, "extra"]), false));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("多余的参数：extra", ex.Message);
        Assert.Contains("配置文件请用 --config", ex.Message);
    }

    [Fact]
    public async Task ExecuteAsync_UnknownTool_Throws()
    {
        CliException ex = await Assert.ThrowsAsync<CliException>(() =>
            ToolCommand.ExecuteAsync(CliArguments.Parse(["plan", "no.such.tool"]), false));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("未知工具：no.such.tool", ex.Message);
        Assert.Contains("运行 am list 查看可用工具", ex.Message);
    }

    [Fact]
    public async Task ExecuteAsync_PlanToolWithoutPrepareStage_Throws()
    {
        CliException ex = await Assert.ThrowsAsync<CliException>(() =>
            ToolCommand.ExecuteAsync(CliArguments.Parse(["plan", "offlineSync.step1"]), false));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("没有准备阶段，请直接 run --yes", ex.Message);
    }

    [Fact]
    public async Task ExecuteAsync_RunWithoutYes_ReturnsExitCode4()
    {
        CliException ex = await Assert.ThrowsAsync<CliException>(() =>
            ToolCommand.ExecuteAsync(CliArguments.Parse(["run", TimeClassify]), true));

        Assert.Equal(4, ex.ExitCode);
        Assert.Contains("拒绝执行", ex.Message);
        Assert.Contains("--yes", ex.Message);
    }

    [Fact]
    public async Task ExecuteAsync_ConfigAndPresetTogether_Throws()
    {
        CliException ex = await Assert.ThrowsAsync<CliException>(() =>
            ToolCommand.ExecuteAsync(
                CliArguments.Parse(["plan", TimeClassify, "--config", "a.json", "--preset", "b"]), false));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("--config 与 --preset 不能同时使用", ex.Message);
    }

    [Fact]
    public async Task ExecuteAsync_PrepareUnsafeTool_WritesWarning()
    {
        using var console = new ConsoleTestScope();

        CliException ex = await Assert.ThrowsAsync<CliException>(() =>
            ToolCommand.ExecuteAsync(
                CliArguments.Parse([
                    "plan", "writeOnceArchive.packing",
                    "--config", "a.json", "--preset", "b",
                ]),
                false));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("准备阶段会写入目标目录", console.Error.ToString());
        Assert.Contains("writeOnceArchive.packing", console.Error.ToString());
    }

    [Fact]
    public async Task ExecuteAsync_InvalidMaxItems_Throws()
    {
        using var workspace = new TempWorkspace();
        string profile = workspace.PathOf("profile");

        CliException ex = await Assert.ThrowsAsync<CliException>(() =>
            ToolCommand.ExecuteAsync(
                CliArguments.Parse([
                    "plan", TimeClassify,
                    "--profile", profile,
                    "--max-items", "abc",
                ]),
                false));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("选项 --max-items 需要整数，实际为：abc", ex.Message);
        Assert.False(File.Exists(Path.Combine(profile, ".am.lock")));
    }

    [Fact]
    public async Task ExecuteAsync_ReportPathIsDirectory_Throws()
    {
        using var workspace = new TempWorkspace();
        string profile = workspace.PathOf("profile");
        string reportDirectory = workspace.Dir("report-dir");

        CliException ex = await Assert.ThrowsAsync<CliException>(() =>
            ToolCommand.ExecuteAsync(
                CliArguments.Parse(["plan", TimeClassify, "--profile", profile, "--report", reportDirectory]),
                false));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("--report 指向的是目录", ex.Message);
    }

    [Fact]
    public async Task ExecuteAsync_ReportOutsideAllowRoot_Throws()
    {
        using var workspace = new TempWorkspace();
        string profile = workspace.PathOf("profile");
        string allowed = workspace.Dir("allowed");
        string outside = workspace.Dir("outside");
        string reportPath = Path.Combine(outside, "report.jsonl");

        CliException ex = await Assert.ThrowsAsync<CliException>(() =>
            ToolCommand.ExecuteAsync(
                CliArguments.Parse([
                    "plan", TimeClassify,
                    "--profile", profile,
                    "--allow-root", allowed,
                    "--report", reportPath,
                ]),
                false));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("路径不在允许范围内", ex.Message);
        Assert.False(File.Exists(reportPath));
    }

    [Fact]
    public async Task ExecuteAsync_ReportDirectoryCannotBeCreated_Throws()
    {
        using var workspace = new TempWorkspace();
        string profile = workspace.PathOf("profile");
        string blocker = workspace.WriteText("blocker", "x");
        string reportPath = Path.Combine(blocker, "report.jsonl");

        CliException ex = await Assert.ThrowsAsync<CliException>(() =>
            ToolCommand.ExecuteAsync(
                CliArguments.Parse([
                    "plan", TimeClassify,
                    "--profile", profile,
                    "--allow-root", workspace.Root,
                    "--report", reportPath,
                ]),
                false));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("--report 目录不可写", ex.Message);
        Assert.Contains(blocker, ex.Message);
    }

    [Fact]
    public async Task ExecuteAsync_MissingConfigFile_Throws()
    {
        using var workspace = new TempWorkspace();
        string profile = workspace.PathOf("profile");
        string missing = workspace.PathOf("missing.json");

        CliException ex = await Assert.ThrowsAsync<CliException>(() =>
            ToolCommand.ExecuteAsync(
                CliArguments.Parse(["plan", TimeClassify, "--profile", profile, "--config", missing]),
                false));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("配置文件不存在：", ex.Message);
        Assert.Contains(missing, ex.Message);
        Assert.False(File.Exists(Path.Combine(profile, ".am.lock")));
    }

    [Fact]
    public async Task ExecuteAsync_InvalidConfigJson_Throws()
    {
        using var workspace = new TempWorkspace();
        string profile = workspace.PathOf("profile");
        string config = workspace.WriteText("bad.json", "{bad json");

        CliException ex = await Assert.ThrowsAsync<CliException>(() =>
            ToolCommand.ExecuteAsync(
                CliArguments.Parse(["plan", TimeClassify, "--profile", profile, "--config", config]),
                false));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("配置 JSON 解析失败", ex.Message);
        Assert.Contains(TimeClassify, ex.Message);
    }

    [Fact]
    public async Task ExecuteAsync_ToolConfigFailsCheck_IsWrappedAsCliException()
    {
        using var workspace = new TempWorkspace();
        string profile = workspace.PathOf("profile");
        string config = workspace.WriteText("empty.json", "{}");

        CliException ex = await Assert.ThrowsAsync<CliException>(() =>
            ToolCommand.ExecuteAsync(
                CliArguments.Parse(["plan", TimeClassify, "--profile", profile, "--config", config]),
                false));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("配置校验失败", ex.Message);
        Assert.Contains("目录为空", ex.Message);
    }

    [Fact]
    public async Task ExecuteAsync_UnknownSetField_Throws()
    {
        using var workspace = new TempWorkspace();
        string profile = workspace.PathOf("profile");
        string config = workspace.WriteText("cfg.json",
            JsonSerializer.Serialize(new { Dir = workspace.Dir("input") }));

        CliException ex = await Assert.ThrowsAsync<CliException>(() =>
            ToolCommand.ExecuteAsync(
                CliArguments.Parse([
                    "plan", TimeClassify,
                    "--profile", profile,
                    "--config", config,
                    "--set", "NoSuchField=1",
                ]),
                false));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("没有配置字段", ex.Message);
    }

    [Fact]
    public async Task ExecuteAsync_PresetNotFound_Throws()
    {
        using var workspace = new TempWorkspace();
        string profile = workspace.PathOf("profile");

        CliException ex = await Assert.ThrowsAsync<CliException>(() =>
            ToolCommand.ExecuteAsync(
                CliArguments.Parse([
                    "plan", TimeClassify,
                    "--profile", profile,
                    "--preset", "不存在的预设",
                ]),
                false));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("预设不存在：不存在的预设", ex.Message);
        Assert.Contains(TimeClassify, ex.Message);
        Assert.False(File.Exists(Path.Combine(profile, "configs.json")));
    }

    [Fact]
    public async Task ExecuteAsync_DescribeOutputUsedAsConfig_UnwrapsConfigSubtree()
    {
        using var workspace = new TempWorkspace();
        using var globals = new GlobalStateScope();
        string profile = workspace.PathOf("profile");
        string input = workspace.Dir("input");
        string report = workspace.PathOf("report.jsonl");

        string describeOutput;
        using (var console = new ConsoleTestScope())
        {
            Assert.Equal(0, DescribeCommand.Execute(
                CliArguments.Parse(["describe", Readability, "--json"])));
            describeOutput = console.Out.ToString();
        }

        JsonNode root = JsonNode.Parse(describeOutput)!;
        root["config"]!["Dir"] = input;
        string config = workspace.WriteText("describe.json", root.ToJsonString());

        (int exitCode, string stdout, _) = await RunAsync([
            "plan", Readability,
            "--profile", profile,
            "--config", config,
            "--report", report,
            "--allow-root", workspace.Root,
            "--json",
        ], false);

        Assert.Equal(0, exitCode);
        using JsonDocument document = JsonDocument.Parse(stdout);
        Assert.Equal("prepare", document.RootElement.GetProperty("stage").GetString());
        Assert.Equal("fileTools.fileReadabilityScanner", document.RootElement.GetProperty("tool").GetString());
        Assert.True(File.Exists(report));
    }

    [Fact]
    public async Task ExecuteAsync_PlanSuccess_WritesJsonReportAndProfileLock()
    {
        using var workspace = new TempWorkspace();
        using var globals = new GlobalStateScope();
        string profile = workspace.PathOf("profile");
        string input = workspace.Dir("input");
        string report = workspace.PathOf("report.jsonl");
        string config = workspace.WriteText("cfg.json",
            JsonSerializer.Serialize(new { Dir = input }));

        (int exitCode, string stdout, string stderr) = await RunAsync([
            "plan", Readability,
            "--profile", profile,
            "--config", config,
            "--report", report,
            "--allow-root", workspace.Root,
            "--json",
        ], false);

        Assert.Equal(0, exitCode);
        using JsonDocument document = JsonDocument.Parse(stdout);
        JsonElement root = document.RootElement;
        Assert.Equal("fileTools.fileReadabilityScanner", root.GetProperty("tool").GetString());
        Assert.Equal("prepare", root.GetProperty("stage").GetString());
        Assert.False(root.GetProperty("canceled").GetBoolean());
        Assert.True(root.GetProperty("itemsAvailable").GetBoolean());
        Assert.Equal(0, root.GetProperty("summary").GetProperty("total").GetInt32());
        Assert.Equal(0, root.GetProperty("items").GetArrayLength());
        Assert.Equal(Path.GetFullPath(report), root.GetProperty("report").GetString());
        Assert.False(root.TryGetProperty("error", out _));
        Assert.True(File.Exists(report));
        Assert.True(File.Exists(Path.Combine(profile, ".am.lock")));
        Assert.False(File.Exists(Path.Combine(profile, "configs.json")));
        Assert.Contains("没有需要处理的条目", stderr);
        Assert.Single(File.ReadAllLines(report));
    }

    [Fact]
    public async Task ExecuteAsync_PlanSuccess_TextOutput()
    {
        using var workspace = new TempWorkspace();
        using var globals = new GlobalStateScope();
        string profile = workspace.PathOf("profile");
        string input = workspace.Dir("input");
        string report = workspace.PathOf("report.jsonl");
        string config = workspace.WriteText("cfg.json",
            JsonSerializer.Serialize(new { Dir = input }));

        (int exitCode, string stdout, _) = await RunAsync([
            "plan", Readability,
            "--profile", profile,
            "--config", config,
            "--report", report,
            "--allow-root", workspace.Root,
        ], false);

        Assert.Equal(0, exitCode);
        Assert.Contains("fileTools.fileReadabilityScanner · 准备", stdout);
        Assert.Contains("共 0 项，0 B；", stdout);
        Assert.Contains($"报告：{Path.GetFullPath(report)}", stdout);
    }

    [Fact]
    public async Task ExecuteAsync_RunSuccess_ReadsFileAndReportsItemWithExtra()
    {
        using var workspace = new TempWorkspace();
        using var globals = new GlobalStateScope();
        string profile = workspace.PathOf("profile");
        string input = workspace.Dir("input");
        workspace.WriteBytes("input/a.bin", [0x0F]);
        string report = workspace.PathOf("report.jsonl");
        string config = workspace.WriteText("cfg.json",
            JsonSerializer.Serialize(new { Dir = input }));

        (int exitCode, string stdout, _) = await RunAsync([
            "run", Readability,
            "--profile", profile,
            "--config", config,
            "--report", report,
            "--allow-root", workspace.Root,
            "--yes", "--json",
        ], true);

        Assert.Equal(0, exitCode);
        using JsonDocument document = JsonDocument.Parse(stdout);
        JsonElement root = document.RootElement;
        Assert.Equal("execute", root.GetProperty("stage").GetString());
        JsonElement summary = root.GetProperty("summary");
        Assert.Equal(1, summary.GetProperty("total").GetInt32());
        Assert.Equal(1, summary.GetProperty("success").GetInt32());
        Assert.Equal(0, summary.GetProperty("warn").GetInt32());
        Assert.Equal(1, summary.GetProperty("bytes").GetInt64());
        JsonElement item = root.GetProperty("items")[0];
        Assert.Equal("a.bin", item.GetProperty("name").GetString());
        Assert.Equal("Success", item.GetProperty("status").GetString());
        Assert.Equal(1, item.GetProperty("length").GetInt64());
        JsonElement extra = item.GetProperty("extra");
        Assert.Equal("True", extra.GetProperty("IsReadable").GetString());
        Assert.Equal("4", extra.GetProperty("BitOneCount").GetString());
        Assert.Equal("4", extra.GetProperty("BitZeroCount").GetString());
        Assert.False(string.IsNullOrWhiteSpace(extra.GetProperty("Ratio").GetString()));
        Assert.Equal(2, File.ReadAllLines(report).Length);
        Assert.True(File.Exists(Path.Combine(profile, ".am.lock")));
    }

    [Fact]
    public async Task ExecuteAsync_RunWithWarnItem_ReturnsExitCode1()
    {
        using var workspace = new TempWorkspace();
        using var globals = new GlobalStateScope();
        string profile = workspace.PathOf("profile");
        string input = workspace.Dir("input");
        workspace.WriteBytes("input/zeros.bin", new byte[4]);
        string report = workspace.PathOf("report.jsonl");
        string config = workspace.WriteText("cfg.json",
            JsonSerializer.Serialize(new { Dir = input }));

        (int exitCode, string stdout, _) = await RunAsync([
            "run", Readability,
            "--profile", profile,
            "--config", config,
            "--report", report,
            "--allow-root", workspace.Root,
            "--yes", "--json",
        ], true);

        Assert.Equal(1, exitCode);
        using JsonDocument document = JsonDocument.Parse(stdout);
        Assert.Equal(1, document.RootElement.GetProperty("summary").GetProperty("warn").GetInt32());
        Assert.Equal(
            "Warn",
            document.RootElement.GetProperty("items")[0].GetProperty("status").GetString());
        Assert.True(File.Exists(report));
    }

    [Fact]
    public async Task ExecuteAsync_MaxItemsTruncatesOutputButNotReport()
    {
        using var workspace = new TempWorkspace();
        using var globals = new GlobalStateScope();
        string profile = workspace.PathOf("profile");
        string input = workspace.Dir("input");
        workspace.WriteBytes("input/a.bin", [0x0F]);
        workspace.WriteBytes("input/b.bin", [0x0F]);
        workspace.WriteBytes("input/c.bin", [0x0F]);
        string report = workspace.PathOf("report.jsonl");
        string config = workspace.WriteText("cfg.json",
            JsonSerializer.Serialize(new { Dir = input }));

        (int exitCode, string stdout, _) = await RunAsync([
            "run", Readability,
            "--profile", profile,
            "--config", config,
            "--report", report,
            "--allow-root", workspace.Root,
            "--max-items", "1",
            "--yes", "--json",
        ], true);

        Assert.Equal(0, exitCode);
        using JsonDocument document = JsonDocument.Parse(stdout);
        JsonElement root = document.RootElement;
        Assert.Equal(3, root.GetProperty("summary").GetProperty("total").GetInt32());
        Assert.Equal(1, root.GetProperty("items").GetArrayLength());
        Assert.True(root.GetProperty("itemsTruncated").GetBoolean());
        Assert.Equal(4, File.ReadAllLines(report).Length);
    }

    [Fact]
    public async Task ExecuteAsync_NegativeMaxItems_ShowsNoItemsButReportsFullResult()
    {
        using var workspace = new TempWorkspace();
        using var globals = new GlobalStateScope();
        string profile = workspace.PathOf("profile");
        string input = workspace.Dir("input");
        workspace.WriteBytes("input/a.bin", [0x0F]);
        workspace.WriteBytes("input/b.bin", [0x0F]);
        string report = workspace.PathOf("report.jsonl");
        string config = workspace.WriteText("cfg.json",
            JsonSerializer.Serialize(new { Dir = input }));

        (int exitCode, string stdout, _) = await RunAsync([
            "run", Readability,
            "--profile", profile,
            "--config", config,
            "--report", report,
            "--allow-root", workspace.Root,
            "--max-items", "-1",
            "--yes", "--json",
        ], true);

        Assert.Equal(0, exitCode);
        using JsonDocument document = JsonDocument.Parse(stdout);
        JsonElement root = document.RootElement;
        Assert.Equal(0, root.GetProperty("items").GetArrayLength());
        Assert.True(root.GetProperty("itemsTruncated").GetBoolean());
        Assert.Equal(3, File.ReadAllLines(report).Length);
    }

    [Fact]
    public async Task ExecuteAsync_WithoutMaxItems_UsesGlobalCliMaxItems()
    {
        using var workspace = new TempWorkspace();
        using var globals = new GlobalStateScope();
        GlobalConfigs.Instance.CliMaxItems = 1;
        string profile = workspace.PathOf("profile");
        string input = workspace.Dir("input");
        workspace.WriteBytes("input/a.bin", [0x0F]);
        workspace.WriteBytes("input/b.bin", [0x0F]);
        string report = workspace.PathOf("report.jsonl");
        string config = workspace.WriteText("cfg.json",
            JsonSerializer.Serialize(new { Dir = input }));

        (int exitCode, string stdout, _) = await RunAsync([
            "run", Readability,
            "--profile", profile,
            "--config", config,
            "--report", report,
            "--allow-root", workspace.Root,
            "--yes", "--json",
        ], true);

        Assert.Equal(0, exitCode);
        using JsonDocument document = JsonDocument.Parse(stdout);
        Assert.Equal(1, document.RootElement.GetProperty("items").GetArrayLength());
        Assert.True(document.RootElement.GetProperty("itemsTruncated").GetBoolean());
    }

    [Fact]
    public async Task ExecuteAsync_RunToolWithoutItemResults_OutputsNotesAndTip()
    {
        using var workspace = new TempWorkspace();
        using var globals = new GlobalStateScope();
        string profile = workspace.PathOf("profile");
        string syncDir = workspace.Dir("sync");
        string snapshot = workspace.PathOf("snapshot.os1");
        string report = workspace.PathOf("report.jsonl");
        string config = workspace.WriteText("cfg.json", JsonSerializer.Serialize(new
        {
            OutputFile = snapshot,
            SyncDirs = new[] { syncDir },
        }));

        (int exitCode, string stdout, string stderr) = await RunAsync([
            "run", "offlineSync.step1",
            "--profile", profile,
            "--config", config,
            "--report", report,
            "--allow-root", workspace.Root,
            "--yes", "--json",
        ], true);

        Assert.Equal(0, exitCode);
        using JsonDocument document = JsonDocument.Parse(stdout);
        JsonElement root = document.RootElement;
        Assert.Equal("offlineSync.step1", root.GetProperty("tool").GetString());
        Assert.False(root.GetProperty("itemsAvailable").GetBoolean());
        Assert.Equal(0, root.GetProperty("items").GetArrayLength());
        Assert.Contains("message=正在保存快照", root.GetProperty("notes")[0].GetString());
        Assert.Contains("不提供条目级结果", stderr);
        Assert.True(File.Exists(snapshot));
        Assert.True(File.Exists(report));
    }

    [Fact]
    public async Task ExecuteAsync_RunToolThrows_ReturnsExitCode1WithJsonError()
    {
        using var workspace = new TempWorkspace();
        using var globals = new GlobalStateScope();
        string profile = workspace.PathOf("profile");
        string duplicateNameA = workspace.Dir("a", "dup");
        string duplicateNameB = workspace.Dir("b", "dup");
        string snapshot = workspace.PathOf("snapshot.os1");
        string report = workspace.PathOf("report.jsonl");
        string config = workspace.WriteText("cfg.json", JsonSerializer.Serialize(new
        {
            OutputFile = snapshot,
            SyncDirs = new[] { duplicateNameA, duplicateNameB },
        }));

        (int exitCode, string stdout, string stderr) = await RunAsync([
            "run", "offlineSync.step1",
            "--profile", profile,
            "--config", config,
            "--report", report,
            "--allow-root", workspace.Root,
            "--yes", "--json",
        ], true);

        Assert.Equal(1, exitCode);
        using JsonDocument document = JsonDocument.Parse(stdout);
        JsonElement root = document.RootElement;
        Assert.False(root.GetProperty("canceled").GetBoolean());
        Assert.False(root.GetProperty("itemsAvailable").GetBoolean());
        Assert.Contains("存在重复的顶级目录名：dup", root.GetProperty("error").GetString());
        Assert.Equal(0, root.GetProperty("summary").GetProperty("total").GetInt32());
        Assert.False(File.Exists(snapshot));
        Assert.True(File.Exists(report));
        Assert.Contains("不提供条目级结果", stderr);
    }

    [Fact]
    public async Task ExecuteAsync_ReportFileLocked_ThrowsCliException()
    {
        using var workspace = new TempWorkspace();
        using var globals = new GlobalStateScope();
        string profile = workspace.PathOf("profile");
        string input = workspace.Dir("input");
        string report = workspace.WriteText("report.jsonl", string.Empty);
        string config = workspace.WriteText("cfg.json",
            JsonSerializer.Serialize(new { Dir = input }));
        using FileStream lockStream = new(report, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        CliException ex = await Assert.ThrowsAsync<CliException>(() =>
            ToolCommand.ExecuteAsync(
                CliArguments.Parse([
                    "plan", Readability,
                    "--profile", profile,
                    "--config", config,
                    "--report", report,
                    "--allow-root", workspace.Root,
                ]),
                false));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("写入报告失败", ex.Message);
    }

    [Fact]
    public async Task ExecuteAsync_PlanOfflineSyncStep2_AutoMatchesLocalDirectories()
    {
        using var workspace = new TempWorkspace();
        using var globals = new GlobalStateScope();
        string profile = workspace.PathOf("profile");
        string offsiteDup = workspace.Dir("offsite", "dup");
        string localRoot = workspace.Dir("local");
        workspace.Dir("local", "dup");
        string snapshot = workspace.PathOf("snapshot.os1");
        string patch = workspace.PathOf("patch");
        var snapshotFile = new SyncFileInfo
        {
            Name = "f.txt",
            Path = Path.Combine(offsiteDup, "f.txt"),
            TopDirectory = offsiteDup,
            Length = 1,
            Time = new DateTime(2026, 1, 2, 3, 4, 5),
        };
        ZipService.WriteToZip(new Step1Model { Files = [snapshotFile] }, snapshot);
        string config = workspace.WriteText("cfg.json", JsonSerializer.Serialize(new
        {
            OffsiteSnapshot = snapshot,
            LocalDir = localRoot,
            PatchDir = patch,
        }));
        string report = workspace.PathOf("report.jsonl");

        (int exitCode, string stdout, _) = await RunAsync([
            "plan", "offlineSync.step2",
            "--profile", profile,
            "--config", config,
            "--report", report,
            "--allow-root", workspace.Root,
            "--json",
        ], false);

        Assert.Equal(0, exitCode);
        using JsonDocument document = JsonDocument.Parse(stdout);
        JsonElement root = document.RootElement;
        Assert.Equal("prepare", root.GetProperty("stage").GetString());
        Assert.Equal(1, root.GetProperty("summary").GetProperty("total").GetInt32());
        JsonElement item = root.GetProperty("items")[0];
        Assert.Equal("f.txt", item.GetProperty("name").GetString());
        Assert.Equal("Ready", item.GetProperty("status").GetString());
        Assert.Equal("Delete", item.GetProperty("extra").GetProperty("UpdateType").GetString());
        Assert.Equal("dup", item.GetProperty("extra").GetProperty("ParentDirName").GetString());
        Assert.True(File.Exists(report));
        Assert.False(Directory.Exists(patch));
    }

    [Fact]
    public async Task ExecuteAsync_SavedPreset_IsUsedWithoutWritingConfigsFile()
    {
        using var workspace = new TempWorkspace();
        using var globals = new GlobalStateScope();
        string profile = workspace.PathOf("profile");
        string input = workspace.Dir("input");
        string report = workspace.PathOf("report.jsonl");

        AppConfig appConfig = CommandContext.LoadAppConfig(profile);
        FileReadabilityScannerConfig presetConfig = appConfig.GetOrCreateConfig<FileReadabilityScannerConfig>(
            nameof(FileReadabilityScannerConfig), "测试预设");
        presetConfig.Dir = input;
        appConfig.Save();
        string configsPath = Path.Combine(profile, "configs.json");
        byte[] before = File.ReadAllBytes(configsPath);

        (int exitCode, string stdout, _) = await RunAsync([
            "plan", Readability,
            "--profile", profile,
            "--preset", "测试预设",
            "--report", report,
            "--allow-root", workspace.Root,
            "--json",
        ], false);

        Assert.Equal(0, exitCode);
        using JsonDocument document = JsonDocument.Parse(stdout);
        Assert.Equal("prepare", document.RootElement.GetProperty("stage").GetString());
        Assert.Equal(0, document.RootElement.GetProperty("summary").GetProperty("total").GetInt32());
        Assert.Equal(before, File.ReadAllBytes(configsPath));
    }

    [Fact]
    public async Task ExecuteAsync_ProfilePathIsFile_ThrowsCliExceptionWithExitCode2()
    {
        using var workspace = new TempWorkspace();
        string profile = workspace.WriteText("profile-is-file", "x");

        CliException ex = await Assert.ThrowsAsync<CliException>(() =>
            ToolCommand.ExecuteAsync(
                CliArguments.Parse(["plan", TimeClassify, "--profile", profile]),
                false));

        Assert.Equal(2, ex.ExitCode);
    }

    private static async Task<(int ExitCode, string StdOut, string StdErr)> RunAsync(
        string[] args, bool execute)
    {
        using var console = new ConsoleTestScope();
        int exitCode = await ToolCommand.ExecuteAsync(CliArguments.Parse(args), execute);
        return (exitCode, console.Out.ToString(), console.Error.ToString());
    }
}
