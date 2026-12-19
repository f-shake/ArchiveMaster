using ArchiveMaster.Enums;
using ArchiveMaster.Events;
using ArchiveMaster.Models;
using ArchiveMaster.Services;
using ArchiveMaster.ViewModels;

namespace ArchiveMaster.Tests.CoreAI;

public class AiModelsTests
{
    [Fact]
    public void ChatOptions_DefaultsAreUnset()
    {
        var options = new ChatOptions();

        Assert.Null(options.Temperature);
        Assert.Null(options.TopP);
        Assert.Null(options.TopK);
        Assert.Null(options.MaxOutputTokens);
        Assert.False(options.OutputJson);
    }

    [Fact]
    public void ChatOptions_PropertiesRoundTrip()
    {
        var options = new ChatOptions
        {
            Temperature = 0.6,
            TopP = 0.9,
            TopK = 40,
            MaxOutputTokens = 128,
            OutputJson = true
        };

        Assert.Equal(0.6, options.Temperature);
        Assert.Equal(0.9, options.TopP);
        Assert.Equal(40, options.TopK);
        Assert.Equal(128, options.MaxOutputTokens);
        Assert.True(options.OutputJson);
    }

    [Fact]
    public void LlmOutputItem_ImplicitConversionsRoundTrip()
    {
        LlmOutputItem item = "内容";
        Assert.Equal("内容", item.Text);

        string text = item;
        Assert.Equal("内容", text);

        var explicitItem = new LlmOutputItem("显式");
        Assert.Equal("显式", explicitItem.Text);
    }

    [Fact]
    public void AiAssistantEndLineEventArgs_ReplaceLine_UpdatesLineText()
    {
        var args = new AiAssistantEndLineEventArgs("原始");

        Assert.Equal("原始", args.LineText);

        args.ReplaceLine("替换");

        Assert.Equal("替换", args.LineText);
    }

    [Fact]
    public void AiUnexpectedFormatException_ConstructorsPreserveData()
    {
        var defaultException = new AiUnexpectedFormatException();
        var messageException = new AiUnexpectedFormatException("格式错误");
        var inner = new InvalidOperationException("内部");
        var innerException = new AiUnexpectedFormatException("格式错误", inner);

        Assert.IsAssignableFrom<Exception>(defaultException);
        Assert.Equal("格式错误", messageException.Message);
        Assert.Equal("格式错误", innerException.Message);
        Assert.Same(inner, innerException.InnerException);
    }

    [Fact]
    public void AiChatMessageSender_NamesAndValuesAreStable()
    {
        Assert.Equal(["User", "System", "Assistant"], Enum.GetNames<AiChatMessageSender>());
        Assert.Equal(AiChatMessageSender.User, (AiChatMessageSender)0);
        Assert.Equal(AiChatMessageSender.System, (AiChatMessageSender)1);
        Assert.Equal(AiChatMessageSender.Assistant, (AiChatMessageSender)2);
    }

    [Fact]
    public void TextSourceReadUnit_NamesAndValuesAreStable()
    {
        Assert.Equal(["Combined", "PerFile", "PerParagraph"], Enum.GetNames<TextSourceReadUnit>());
        Assert.Equal(TextSourceReadUnit.Combined, (TextSourceReadUnit)0);
        Assert.Equal(TextSourceReadUnit.PerFile, (TextSourceReadUnit)1);
        Assert.Equal(TextSourceReadUnit.PerParagraph, (TextSourceReadUnit)2);
    }

    [Fact]
    public void DocFile_Default_HasEmptyFileAndPassword()
    {
        var file = new DocFile();

        Assert.Equal("", file.File);
        Assert.NotNull(file.Password);
    }

    [Fact]
    public void DocFile_Constructor_SetsFile()
    {
        var file = new DocFile("C:\\temp\\a.txt");

        Assert.Equal("C:\\temp\\a.txt", file.File);
    }

    [Fact]
    public void DocFile_FileProperty_RaisesPropertyChanged()
    {
        var file = new DocFile();
        var changed = new List<string>();
        file.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        file.File = "新路径";

        Assert.Equal(["File"], changed);
        Assert.Equal("新路径", file.File);
    }

    [Fact]
    public void DocFilePart_Constructor_SetsSourceAndText()
    {
        var part = new DocFilePart("来源", "内容");

        Assert.Equal("来源", part.Source);
        Assert.Equal("内容", part.Text);
    }

    [Fact]
    public void DocFilePart_Default_HasNullMembers()
    {
        var part = default(DocFilePart);

        Assert.Null(part.Source);
        Assert.Null(part.Text);
    }
}
