using System.Text.Json;
using ArchiveMaster.AiAgents;
using ArchiveMaster.AiAgents.Chat;
using ArchiveMaster.AiAgents.ContentTransformation;
using ArchiveMaster.AiAgents.Custom;
using ArchiveMaster.ViewModels;

namespace ArchiveMaster.Tests.TextTools;

public class AiAgentJsonConverterTests
{
    private static readonly JsonSerializerOptions Options = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions();
        options.Converters.Add(new AiAgentListJsonConverter());
        return options;
    }

    [Fact]
    public void Serialize_WritesTypeNameAndConfiguredProperties()
    {
        var agents = new List<AiAgentBase>
        {
            new CustomAiAgent { CustomPrompt = "自定义提示", ExtraPrompt = "额外要求" },
            new TranslationAiAgent { Language = "英文", ExtraPrompt = "正式" },
        };

        string json = JsonSerializer.Serialize(agents, Options);
        using var document = JsonDocument.Parse(json);
        JsonElement array = document.RootElement;

        Assert.Equal(2, array.GetArrayLength());
        Assert.Equal("CustomAiAgent", array[0].GetProperty(AiAgentListJsonConverter.TypeFieldName).GetString());
        Assert.Equal("自定义提示", array[0].GetProperty("CustomPrompt").GetString());
        Assert.Equal("额外要求", array[0].GetProperty("ExtraPrompt").GetString());
        Assert.Equal("TranslationAiAgent", array[1].GetProperty(AiAgentListJsonConverter.TypeFieldName).GetString());
        Assert.Equal("英文", array[1].GetProperty("Language").GetString());
        Assert.Equal("正式", array[1].GetProperty("ExtraPrompt").GetString());
        Assert.Equal("Type", AiAgentListJsonConverter.TypeFieldName);
    }

    [Fact]
    public void Deserialize_RoundTripsTypesAndConfiguredProperties()
    {
        var agents = new List<AiAgentBase>
        {
            new CustomAiAgent { CustomPrompt = "自定义提示", ExtraPrompt = "额外要求" },
            new TranslationAiAgent { Language = "英文", ExtraPrompt = "正式" },
            new TextImitationAiAgent
            {
                ReferenceText = new TextSource { FromFile = false, Text = "参考文段" },
                ExtraPrompt = "仿写要求",
            },
        };
        string json = JsonSerializer.Serialize(agents, Options);

        var result = JsonSerializer.Deserialize<List<AiAgentBase>>(json, Options)!;

        Assert.Equal(3, result.Count);
        var custom = Assert.IsType<CustomAiAgent>(result[0]);
        Assert.Equal("自定义提示", custom.CustomPrompt);
        Assert.Equal("额外要求", custom.ExtraPrompt);
        var translation = Assert.IsType<TranslationAiAgent>(result[1]);
        Assert.Equal("英文", translation.Language);
        Assert.Equal("正式", translation.ExtraPrompt);
        var imitation = Assert.IsType<TextImitationAiAgent>(result[2]);
        Assert.Equal("仿写要求", imitation.ExtraPrompt);
        Assert.False(imitation.ReferenceText.FromFile);
        Assert.Equal("参考文段", imitation.ReferenceText.Text);
    }

    [Fact]
    public void SerializeAndDeserialize_EmptyList()
    {
        string json = JsonSerializer.Serialize(new List<AiAgentBase>(), Options);

        Assert.Equal("[]", json);
        Assert.Empty(JsonSerializer.Deserialize<List<AiAgentBase>>(json, Options)!);
    }

    [Fact]
    public void Deserialize_NotArray_ThrowsJsonException()
    {
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<List<AiAgentBase>>("{}", Options));
    }

    [Fact]
    public void Deserialize_MissingTypeField_ThrowsWithMessage()
    {
        var exception = Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<List<AiAgentBase>>("[{\"CustomPrompt\":\"x\"}]", Options));

        Assert.Contains("找不到AiAgentBase的类型标记", exception.Message);
    }

    [Fact]
    public void Deserialize_UnknownTypeName_ThrowsWithMessage()
    {
        var exception = Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<List<AiAgentBase>>("[{\"Type\":\"NoSuchAgent\"}]", Options));

        Assert.Contains("找不到类型名为NoSuchAgent", exception.Message);
    }

    [Fact]
    public void Serialize_DoesNotWriteJsonIgnoredProperties()
    {
        string json = JsonSerializer.Serialize(new List<AiAgentBase> { new ChatAiAgent() }, Options);
        using var document = JsonDocument.Parse(json);
        JsonElement element = document.RootElement[0];

        Assert.False(element.TryGetProperty("Name", out _));
        Assert.False(element.TryGetProperty("Description", out _));
        Assert.False(element.TryGetProperty("CanUserSetExtraPrompt", out _));
    }
}
