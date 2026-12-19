using System.Text;
using System.Text.Json;
using ArchiveMaster.Cli;
using ArchiveMaster.Cli.Commands;
using ArchiveMaster.Tests.Infrastructure;

namespace ArchiveMaster.Tests.Cli;

public class HumanOutputTests
{
    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(1, "1 B")]
    [InlineData(1023, "1023 B")]
    [InlineData(1024, "1 KB")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(1048576, "1 MB")]
    [InlineData(1073741824, "1 GB")]
    [InlineData(1099511627776, "1 TB")]
    [InlineData(1125899906842624, "1024 TB")]
    public void FormatBytes_FormatsWithBinaryUnits(long bytes, string expected)
    {
        Assert.Equal(expected, HumanOutput.FormatBytes(bytes));
    }

    [Fact]
    public void WriteToolList_OutputsCountAndEveryToolId()
    {
        using var workspace = new TempWorkspace();
        using var console = new ConsoleTestScope();
        IReadOnlyList<ToolDescriptor> tools = CommandContext.CreateCatalog();

        HumanOutput.WriteToolList(tools);

        string output = console.Out.ToString();
        Assert.Contains($"共 {tools.Count} 个可用工具：", output);
        foreach (ToolDescriptor tool in tools)
        {
            Assert.Contains(tool.Id, output);
            Assert.Contains(tool.Title, output);
        }
    }

    [Fact]
    public void WriteDescribe_OutputsMetadataConfigTemplateAndHint()
    {
        using var console = new ConsoleTestScope();
        IReadOnlyList<ToolDescriptor> tools = CommandContext.CreateCatalog();
        ToolDescriptor tool = tools.Single(p => p.Id == "fileTools.timeClassify");
        object config = CommandContext.CreateDefaultConfig(tool);

        HumanOutput.WriteDescribe(tool, config);

        string output = console.Out.ToString();
        Assert.Contains(tool.Title, output);
        Assert.Contains($"（{tool.Id}）", output);
        Assert.Contains(tool.Description, output);
        Assert.Contains($"模块：{tool.ModuleName}", output);
        Assert.Contains("准备阶段：有", output);
        Assert.Contains("配置模板：", output);
        Assert.Contains("\"Dir\": null", output);
        Assert.Contains("提示：在 plan / run 中可用 --set 覆盖上述字段", output);
    }

    [Fact]
    public void WriteResult_OutputsSummaryStatusesExtraTruncationAndReport()
    {
        using var console = new ConsoleTestScope();
        var result = new ToolRunResult
        {
            Tool = "fileTools.timeClassify",
            Stage = "prepare",
            Canceled = true,
            Error = "部分失败",
            Summary = new ToolSummary
            {
                Total = 7,
                Success = 1,
                Warn = 1,
                Error = 1,
                Skip = 1,
                Cancel = 1,
                Bytes = 2048,
            },
            Items =
            [
                new ToolItemResult
                {
                    Name = "a.txt",
                    RelativePath = "sub/a.txt",
                    Path = "Z:\\ignored\\a.txt",
                    Message = "完成消息",
                    Status = "Success",
                    Extra = new Dictionary<string, string> { ["Encoding"] = "UTF-8" },
                },
                new ToolItemResult { Name = "b.txt", Path = "D:\\full\\b.txt", Status = "Warn" },
                new ToolItemResult { Name = "c.txt", Status = "Error" },
                new ToolItemResult { Name = "d.txt", Status = "Skip" },
                new ToolItemResult { Name = "e.txt", Status = "Cancel" },
                new ToolItemResult { Name = "f.txt", Status = "Ready" },
                new ToolItemResult { Name = "g.txt", Status = "Processing" },
            ],
            ItemsTruncated = true,
            Report = "D:\\reports\\run.jsonl",
        };

        HumanOutput.WriteResult(result);

        string output = console.Out.ToString();
        Assert.Contains("fileTools.timeClassify · 准备（已取消）", output);
        Assert.Contains("错误：部分失败", output);
        Assert.Contains("共 7 项，2 KB；成功 1，警告 1，错误 1，跳过 1，取消 1", output);
        Assert.Contains("  [完成] sub/a.txt（完成消息）", output);
        Assert.Contains("      Encoding=UTF-8", output);
        Assert.Contains("  [警告] D:\\full\\b.txt", output);
        Assert.Contains("  [错误] c.txt", output);
        Assert.Contains("  [跳过] d.txt", output);
        Assert.Contains("  [取消] e.txt", output);
        Assert.Contains("  [就绪] f.txt", output);
        Assert.Contains("  [处理中] g.txt", output);
        Assert.Contains("（仅显示前 7 项，完整结果见报告）", output);
        Assert.Contains("报告：D:\\reports\\run.jsonl", output);
    }

    [Fact]
    public void WriteResult_WithoutItemResults_OutputsNotesInsteadOfSummary()
    {
        using var console = new ConsoleTestScope();
        var result = new ToolRunResult
        {
            Tool = "writeOnceArchive.packing",
            Stage = "execute",
            ItemsAvailable = false,
            Notes = ["Packages.Count=3", "message=打包完成"],
        };

        HumanOutput.WriteResult(result);

        string output = console.Out.ToString();
        Assert.Contains("writeOnceArchive.packing · 执行", output);
        Assert.Contains("条目级结果：无（工具只返回聚合信息）", output);
        Assert.Contains("  Packages.Count=3", output);
        Assert.Contains("  message=打包完成", output);
        Assert.DoesNotContain("共 0 项", output);
        Assert.DoesNotContain("报告：", output);
    }

    [Theory]
    [InlineData("Ready", "就绪")]
    [InlineData("Processing", "处理中")]
    [InlineData("Success", "完成")]
    [InlineData("Warn", "警告")]
    [InlineData("Error", "错误")]
    [InlineData("Skip", "跳过")]
    [InlineData("Cancel", "取消")]
    [InlineData("Custom", "Custom")]
    public void WriteResult_MapsStatusNamesToChinese(string status, string expected)
    {
        using var console = new ConsoleTestScope();
        var result = new ToolRunResult
        {
            Tool = "test.tool",
            Stage = "execute",
            Items = [new ToolItemResult { Name = "x", Status = status }],
        };

        HumanOutput.WriteResult(result);

        Assert.Contains($"[{expected}] x", console.Out.ToString());
    }
}

public class ReportWriterTests
{
    [Fact]
    public void CreateDefaultPath_IsUnderTempArchivemasterAndUsesToolId()
    {
        string path = ReportWriter.CreateDefaultPath("fileTools.timeClassify");

        Assert.Equal(
            Path.GetFullPath(Path.Combine(Path.GetTempPath(), "archivemaster")),
            Path.GetDirectoryName(Path.GetFullPath(path)));
        Assert.EndsWith("-fileTools.timeClassify.jsonl", path);
        Assert.Matches(@"\d{8}-\d{6}-\d{3}-fileTools\.timeClassify\.jsonl$", path);
    }

    [Fact]
    public void Write_CreatesDirectoryAndWritesSummaryThenItemsAsUtf8JsonLines()
    {
        using var workspace = new TempWorkspace();
        string path = workspace.PathOf("reports", "nested", "run.jsonl");
        var result = new ToolRunResult
        {
            Tool = "fileTools.timeClassify",
            Stage = "execute",
            Summary = new ToolSummary { Total = 1, Success = 1, Bytes = 128 },
            Items =
            [
                new ToolItemResult
                {
                    Name = "中文文件.txt",
                    Path = "D:\\输入\\中文文件.txt",
                    Length = 128,
                    Status = "Success",
                    Extra = new Dictionary<string, string> { ["Encoding"] = "UTF-8" },
                },
            ],
            Notes = ["message=完成"],
        };

        string written = ReportWriter.Write(result, path);

        Assert.Equal(Path.GetFullPath(path), written);
        Assert.True(File.Exists(path));
        byte[] bytes = File.ReadAllBytes(path);
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);

        string[] lines = File.ReadAllLines(path, Encoding.UTF8);
        Assert.Equal(2, lines.Length);

        using JsonDocument summaryDocument = JsonDocument.Parse(lines[0]);
        JsonElement summary = summaryDocument.RootElement;
        Assert.Equal("summary", summary.GetProperty("type").GetString());
        Assert.Equal("fileTools.timeClassify", summary.GetProperty("tool").GetString());
        Assert.Equal("execute", summary.GetProperty("stage").GetString());
        Assert.False(summary.GetProperty("canceled").GetBoolean());
        Assert.True(summary.GetProperty("itemsAvailable").GetBoolean());
        Assert.Equal(1, summary.GetProperty("summary").GetProperty("total").GetInt32());
        Assert.Equal(128, summary.GetProperty("summary").GetProperty("bytes").GetInt64());
        Assert.Equal("message=完成", summary.GetProperty("notes")[0].GetString());
        Assert.False(summary.TryGetProperty("error", out _));

        using JsonDocument itemDocument = JsonDocument.Parse(lines[1]);
        JsonElement item = itemDocument.RootElement;
        Assert.Equal("中文文件.txt", item.GetProperty("name").GetString());
        Assert.Equal(128, item.GetProperty("length").GetInt64());
        Assert.Equal("Success", item.GetProperty("status").GetString());
        Assert.Equal("UTF-8", item.GetProperty("extra").GetProperty("Encoding").GetString());
        Assert.False(item.TryGetProperty("message", out _));
        Assert.False(lines[1].Contains("\\u4E2D", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Write_WithoutItems_StillWritesSummaryLine()
    {
        using var workspace = new TempWorkspace();
        string path = workspace.PathOf("empty.jsonl");
        var result = new ToolRunResult
        {
            Tool = "writeOnceArchive.packing",
            Stage = "prepare",
            Canceled = true,
            Error = "失败",
            ItemsAvailable = false,
            Notes = ["Packages.Count=0"],
        };

        ReportWriter.Write(result, path);

        string[] lines = File.ReadAllLines(path, Encoding.UTF8);
        Assert.Single(lines);
        using JsonDocument document = JsonDocument.Parse(lines[0]);
        JsonElement summary = document.RootElement;
        Assert.True(summary.GetProperty("canceled").GetBoolean());
        Assert.Equal("失败", summary.GetProperty("error").GetString());
        Assert.False(summary.GetProperty("itemsAvailable").GetBoolean());
        Assert.Equal("Packages.Count=0", summary.GetProperty("notes")[0].GetString());
    }
}
