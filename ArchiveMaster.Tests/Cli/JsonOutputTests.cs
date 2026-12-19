using System.Text;
using System.Text.Json;
using ArchiveMaster.Cli;
using ArchiveMaster.Tests.Infrastructure;

namespace ArchiveMaster.Tests.Cli;

public class JsonOutputTests
{
    [Fact]
    public void Serialize_UsesCamelCaseOmitsNullAndDoesNotEscapeChinese()
    {
        var result = new ToolRunResult
        {
            Tool = "fileTools.timeClassify",
            Stage = "prepare",
            Summary = new ToolSummary { Total = 2, Success = 1, Bytes = 2048 },
            Notes = ["路径：D:\\输入"],
        };

        string json = JsonOutput.Serialize(result);

        Assert.Contains("\"schemaVersion\":1", json);
        Assert.Contains("\"itemsAvailable\":true", json);
        Assert.Contains("\"itemsTruncated\":false", json);
        Assert.Contains("\"tool\":\"fileTools.timeClassify\"", json);
        Assert.Contains("路径：D:\\\\输入", json);
        Assert.False(json.Contains("\\u8DEF", StringComparison.OrdinalIgnoreCase));
        // Error/Report 为 null，按契约省略；summary.error 是条目统计字段，不能对整个 JSON 做子串判断
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        Assert.False(root.TryGetProperty("error", out _));
        Assert.False(root.TryGetProperty("report", out _));
        Assert.Equal(0, root.GetProperty("summary").GetProperty("error").GetInt32());
    }

    [Fact]
    public void Serialize_DefaultResult_KeepsEmptyCollectionsAndSummary()
    {
        string json = JsonOutput.Serialize(new ToolRunResult());
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;

        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        Assert.True(root.GetProperty("itemsAvailable").GetBoolean());
        Assert.False(root.GetProperty("itemsTruncated").GetBoolean());
        Assert.Equal(JsonValueKind.Array, root.GetProperty("items").ValueKind);
        Assert.Equal(0, root.GetProperty("items").GetArrayLength());
        Assert.Equal(JsonValueKind.Array, root.GetProperty("notes").ValueKind);
        Assert.Equal(JsonValueKind.Object, root.GetProperty("summary").ValueKind);
        Assert.False(root.TryGetProperty("tool", out _));
        Assert.False(root.TryGetProperty("stage", out _));
    }

    [Fact]
    public void ReadAllInput_FromFile_ReadsUtf8WithBom()
    {
        using var workspace = new TempWorkspace();
        string path = workspace.WriteText("config.json", "{\"Dir\":\"中文路径\"}", new UTF8Encoding(true));

        string content = JsonOutput.ReadAllInput(path);

        Assert.Equal("{\"Dir\":\"中文路径\"}", content);
    }

    [Fact]
    public void ReadAllInput_MissingFile_ThrowsCliExceptionWithPath()
    {
        using var workspace = new TempWorkspace();
        string path = workspace.PathOf("missing.json");

        CliException ex = Assert.Throws<CliException>(() => JsonOutput.ReadAllInput(path));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("配置文件不存在", ex.Message);
        Assert.Contains(path, ex.Message);
    }

    [Fact]
    public void ReadAllInput_Dash_ReadsStandardInput()
    {
        using var console = new ConsoleTestScope();
        console.SetInput("{\"Dir\":\"stdin\"}");

        string content = JsonOutput.ReadAllInput("-");

        Assert.Equal("{\"Dir\":\"stdin\"}", content);
    }
}
