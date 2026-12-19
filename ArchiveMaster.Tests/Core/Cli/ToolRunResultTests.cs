using System.Text.Json;
using ArchiveMaster.Cli;

namespace ArchiveMaster.Tests.Core.Cli;

public class ToolRunResultTests
{
    [Fact]
    public void Defaults_MatchOutputContract()
    {
        var result = new ToolRunResult();

        Assert.Equal(1, result.SchemaVersion);
        Assert.True(result.ItemsAvailable);
        Assert.NotNull(result.Summary);
        Assert.Empty(result.Items);
        Assert.Empty(result.Notes);
        Assert.False(result.ItemsTruncated);
        Assert.False(result.Canceled);
        Assert.Null(result.Tool);
        Assert.Null(result.Stage);
        Assert.Null(result.Error);
        Assert.Null(result.Report);
        Assert.Equal(0, result.DurationMs);
    }

    [Fact]
    public void SummaryAndItem_DefaultsAreZeroOrNull()
    {
        var summary = new ToolSummary();
        var item = new ToolItemResult();

        Assert.Equal(0, summary.Total);
        Assert.Equal(0, summary.Success);
        Assert.Equal(0, summary.Warn);
        Assert.Equal(0, summary.Error);
        Assert.Equal(0, summary.Skip);
        Assert.Equal(0, summary.Cancel);
        Assert.Equal(0, summary.Bytes);
        Assert.Null(item.ChildCount);
        Assert.Null(item.Extra);
        Assert.Null(item.Status);
    }

    [Fact]
    public void Serialize_ProducesDocumentedCamelCaseContract()
    {
        var result = new ToolRunResult
        {
            Tool = "fileTools.timeClassify",
            Stage = "execute",
            Canceled = false,
            Error = "部分失败",
            StartedAt = new DateTimeOffset(2026, 10, 23, 5, 0, 0, TimeSpan.FromHours(8)),
            DurationMs = 123,
            Summary = new ToolSummary
            {
                Total = 2,
                Success = 1,
                Warn = 1,
                Bytes = 1024,
            },
            ItemsAvailable = true,
            Items =
            [
                new ToolItemResult
                {
                    Name = "分组",
                    Length = 1024,
                    IsDir = true,
                    ChildCount = 3,
                    Status = "Success",
                    Extra = new Dictionary<string, string> { ["Encoding"] = "UTF-8" },
                },
            ],
            Notes = [],
            ItemsTruncated = false,
            Report = "D:\\reports\\run.jsonl",
        };

        string json = JsonOutput.Serialize(result);
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;

        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("fileTools.timeClassify", root.GetProperty("tool").GetString());
        Assert.Equal("execute", root.GetProperty("stage").GetString());
        Assert.False(root.GetProperty("canceled").GetBoolean());
        Assert.Equal("部分失败", root.GetProperty("error").GetString());
        Assert.Equal(
            new DateTimeOffset(2026, 10, 23, 5, 0, 0, TimeSpan.FromHours(8)),
            root.GetProperty("startedAt").GetDateTimeOffset());
        Assert.Equal(123, root.GetProperty("durationMs").GetInt64());
        JsonElement summary = root.GetProperty("summary");
        Assert.Equal(2, summary.GetProperty("total").GetInt32());
        Assert.Equal(1, summary.GetProperty("success").GetInt32());
        Assert.Equal(1, summary.GetProperty("warn").GetInt32());
        Assert.Equal(1024, summary.GetProperty("bytes").GetInt64());
        Assert.True(root.GetProperty("itemsAvailable").GetBoolean());
        JsonElement item = root.GetProperty("items")[0];
        Assert.Equal("分组", item.GetProperty("name").GetString());
        Assert.Equal(1024, item.GetProperty("length").GetInt64());
        Assert.True(item.GetProperty("isDir").GetBoolean());
        Assert.Equal(3, item.GetProperty("childCount").GetInt32());
        Assert.Equal("Success", item.GetProperty("status").GetString());
        Assert.Equal("UTF-8", item.GetProperty("extra").GetProperty("Encoding").GetString());
        Assert.Equal(JsonValueKind.Array, root.GetProperty("notes").ValueKind);
        Assert.False(root.GetProperty("itemsTruncated").GetBoolean());
        Assert.Equal("D:\\reports\\run.jsonl", root.GetProperty("report").GetString());
    }
}
