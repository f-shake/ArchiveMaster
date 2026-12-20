using ArchiveMaster.Enums;
using ArchiveMaster.ViewModels;

namespace ArchiveMaster.Tests.CoreAI;

public class AiChatMessageTests
{
    private static readonly string NewLine = Environment.NewLine;

    [Fact]
    public void CreateSystemMessage_IsFrozenAndContainsPrompt()
    {
        var message = AiChatMessage.CreateSystemMessage("系统提示");

        Assert.Equal(AiChatMessageSender.System, message.Sender);
        Assert.True(message.IsFrozen);
        Assert.Equal("系统提示", message.FullText);
        Assert.Equal("系统提示", Assert.Single(message.Inlines).Text);
    }

    [Fact]
    public void CreateUserMessage_IsFrozenAndContainsPrompt()
    {
        var message = AiChatMessage.CreateUserMessage("用户输入");

        Assert.Equal(AiChatMessageSender.User, message.Sender);
        Assert.True(message.IsFrozen);
        Assert.Equal("用户输入", message.FullText);
        Assert.Null(message.Images);
    }

    [Fact]
    public void CreateUserMessage_WithImages_PreservesOrder()
    {
        byte[] first = [1, 2, 3];
        byte[] second = [4, 5];

        var message = AiChatMessage.CreateUserMessage("看图", [first, second]);

        Assert.Equal(2, message.Images.Count);
        Assert.Same(first, message.Images[0]);
        Assert.Same(second, message.Images[1]);
        Assert.Equal("看图", message.FullText);
    }

    [Fact]
    public void CreateUserMessage_WithNullImages_HasNoImages()
    {
        var message = AiChatMessage.CreateUserMessage("无图", null);

        Assert.Null(message.Images);
    }

    [Fact]
    public void UserMessage_AddImageAfterFreeze_Throws()
    {
        var message = AiChatMessage.CreateUserMessage("已冻结");

        Assert.Throws<InvalidOperationException>(() => message.AddImage([1]));
    }

    [Fact]
    public void AssistantMessage_Unfrozen_TextPropertiesThrow()
    {
        var message = AiChatMessage.CreateAssistantMessage();
        try
        {
            Assert.Equal(AiChatMessageSender.Assistant, message.Sender);
            Assert.False(message.IsFrozen);
            Assert.Throws<InvalidOperationException>(() => _ = message.FullText);
            Assert.Throws<InvalidOperationException>(() => _ = message.PlainText);
            Assert.Throws<InvalidOperationException>(() => _ = message.ThinkText);
        }
        finally
        {
            message.Complete();
        }
    }

    [Fact]
    public void AssistantMessage_AppendAndComplete_BuildsFullTextAndPlainText()
    {
        var message = AiChatMessage.CreateAssistantMessage();

        message.Append("# 标题" + "\n" + "正文 **粗体**");
        message.Complete();

        Assert.True(message.IsFrozen);
        Assert.Equal("# 标题" + NewLine + "正文 **粗体**" + NewLine, message.FullText);
        Assert.Equal("标题" + NewLine + "正文 粗体" + NewLine, message.PlainText);
        Assert.Equal("", message.ThinkText);
        Assert.Equal(["标题", "\n", "正文 ", "粗体", "\n"], message.Inlines.Select(p => p.Text));
        Assert.Equal(24, message.Inlines[0].FontSize);
        Assert.True(message.Inlines[3].IsBold);
    }

    [Fact]
    public void AssistantMessage_AppendWithoutNewlineThenComplete_AddsFinalLine()
    {
        var message = AiChatMessage.CreateAssistantMessage();

        message.Append("hello");
        message.Complete();

        Assert.Equal("hello" + NewLine, message.FullText);
        Assert.Equal("hello" + NewLine, message.PlainText);
        Assert.Equal(["hello", "\n"], message.Inlines.Select(p => p.Text));
    }

    [Fact]
    public void AssistantMessage_ThinkBlock_IsSeparatedFromPlainText()
    {
        var message = AiChatMessage.CreateAssistantMessage();

        message.Append("<THINK>" + "\n" + "思考过程" + "\n" + "</THINK>" + "\n" + "最终答案");
        message.Complete();

        Assert.Equal("最终答案" + NewLine, message.FullText);
        Assert.Equal("最终答案" + NewLine, message.PlainText);
        Assert.Equal("思考过程" + NewLine, message.ThinkText);
    }

    [Fact]
    public void AssistantMessage_EndLineEvent_CanReplaceLineBeforeFormatting()
    {
        var message = AiChatMessage.CreateAssistantMessage();
        var seenLines = new List<string>();
        message.AiAssistantEndLine += (_, e) =>
        {
            seenLines.Add(e.LineText);
            e.ReplaceLine(e.LineText.Replace("敏感", "脱敏"));
        };

        message.Append("敏感内容" + "\n" + "下一行");
        message.Complete();

        Assert.Equal(["敏感内容", "下一行"], seenLines);
        Assert.Equal("脱敏内容" + NewLine + "下一行" + NewLine, message.FullText);
        Assert.Equal("脱敏内容" + NewLine + "下一行" + NewLine, message.PlainText);
    }

    [Fact]
    public void AssistantMessage_Complete_RaisesFrozenAndFullTextNotifications()
    {
        var message = AiChatMessage.CreateAssistantMessage();
        var changed = new List<string>();
        message.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        message.Append("x");
        message.Complete();

        Assert.Contains(nameof(AiChatMessage.IsFrozen), changed);
        Assert.Contains(nameof(AiChatMessage.FullText), changed);
    }

    [Fact]
    public async Task AssistantMessage_TimerTick_FlushesQueuedChunkBeforeCompletion()
    {
        var message = AiChatMessage.CreateAssistantMessage();
        var appended = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        message.MessageAppended += (_, _) => appended.TrySetResult(true);
        try
        {
            message.Append("流式片段");

            // Inlines是UI绑定的可变集合，必须等后台计时器完成追加后再枚举
            await appended.Task.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.False(message.IsFrozen);
            Assert.Contains(message.Inlines, item => item.Text == "流式片段");
        }
        finally
        {
            message.Complete();
        }
    }

    [Fact]
    public void AssistantMessage_ListAndQuoteMarkers_AreKeptInPlainText()
    {
        var message = AiChatMessage.CreateAssistantMessage();

        message.Append("- 项目" + "\n" + "> 引用");
        message.Complete();

        Assert.Equal("- 项目" + NewLine + "> 引用" + NewLine, message.FullText);
        Assert.Equal(" • 项目" + NewLine + "▌ 引用" + NewLine, message.PlainText);
    }

    [Theory]
    [InlineData("answer", "answer")]
    [InlineData("<Think>思考</Think>\n答案", "答案")]
    [InlineData("<think>思考</think>\r\n答案", "答案")]
    [InlineData("前缀\n<Think>思考</Think>\n答案", "前缀\n答案")]
    [InlineData("<Think>思考</Think>", "")]
    [InlineData("  <Think>思考</Think>  \n答案", "答案")]
    [InlineData("<Think>第一行\n第二行</Think>\n答案", "答案")]
    [InlineData("答案<Think>思考</Think>", "答案<Think>思考</Think>")]
    public void RemoveThink_RemovesThinkBlockAtLineStart(string input, string expected)
    {
        Assert.Equal(expected, AiChatMessage.RemoveThink(input));
    }
}
