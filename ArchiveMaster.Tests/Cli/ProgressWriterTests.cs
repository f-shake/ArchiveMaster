using ArchiveMaster.Cli;

namespace ArchiveMaster.Tests.Cli;

public class ProgressWriterTests
{
    [Fact]
    public void Report_Quiet_DoesNotWriteAnything()
    {
        using var console = new ConsoleTestScope();
        var progress = new ProgressWriter(quiet: true);

        progress.Report(new ToolProgress(0.5, "正在处理"));
        progress.Report(new ToolProgress(0.75, null));

        Assert.Equal(string.Empty, console.Error.ToString());
        Assert.Equal(string.Empty, console.Out.ToString());
    }

    [Fact]
    public void Report_Null_DoesNotWriteAnything()
    {
        using var console = new ConsoleTestScope();
        var progress = new ProgressWriter(quiet: false);

        progress.Report(null);

        Assert.Equal(string.Empty, console.Error.ToString());
    }

    [Fact]
    public void Report_Message_WritesOnlyWhenChanged()
    {
        using var console = new ConsoleTestScope();
        var progress = new ProgressWriter(quiet: false);

        progress.Report(new ToolProgress(null, "正在读取"));
        progress.Report(new ToolProgress(null, "正在读取"));
        progress.Report(new ToolProgress(null, "读取完成"));

        string[] lines = Lines(console.Error.ToString());
        Assert.Equal(["正在读取", "读取完成"], lines);
        Assert.Equal(string.Empty, console.Out.ToString());
    }

    [Fact]
    public void Report_MessageTakesPrecedenceOverPercent()
    {
        using var console = new ConsoleTestScope();
        var progress = new ProgressWriter(quiet: false);

        progress.Report(new ToolProgress(0.5, "处理中"));

        Assert.Equal(["处理中"], Lines(console.Error.ToString()));
    }

    [Fact]
    public void Report_Progress_WritesRoundedPercentAndThrottlesBursts()
    {
        using var console = new ConsoleTestScope();
        var progress = new ProgressWriter(quiet: false);

        progress.Report(new ToolProgress(0.1234, null));
        // 500ms 内的后续进度被节流，即使百分比不同；首条消息也不节流
        progress.Report(new ToolProgress(0.5, null));

        Assert.Equal(["进度：12%"], Lines(console.Error.ToString()));

        Thread.Sleep(550);
        progress.Report(new ToolProgress(0.5, null));
        // 超过节流窗口但百分比未变，仍不重复输出
        progress.Report(new ToolProgress(0.5, null));

        Assert.Equal(["进度：12%", "进度：50%"], Lines(console.Error.ToString()));
    }

    [Fact]
    public void WriteCancel_WritesCancelMessage()
    {
        using var console = new ConsoleTestScope();
        var progress = new ProgressWriter(quiet: false);

        progress.WriteCancel();

        Assert.Equal(["正在取消…"], Lines(console.Error.ToString()));
    }

    private static string[] Lines(string text)
    {
        return text.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries);
    }
}
