using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;

namespace ArchiveMaster.Tests.Core.ViewModels;

public class GlobalCommandsTests : IDisposable
{
    private readonly TempWorkspace workspace = new();
    private readonly FakeClipboardService clipboard = new();
    private readonly FakeDialogService dialog = new();
    private readonly GlobalCommands commands;

    public GlobalCommandsTests()
    {
        commands = new GlobalCommands(clipboard, dialog);
    }

    public void Dispose()
    {
        workspace.Dispose();
    }

    [Fact]
    public async Task CopyText_SetsClipboardText()
    {
        await commands.CopyTextCommand.ExecuteAsync("需要复制的文本");

        Assert.Equal("需要复制的文本", clipboard.Text);
        Assert.Equal(["需要复制的文本"], clipboard.SetTextHistory);
        Assert.Empty(dialog.ErrorDialogs);
    }

    [Fact]
    public async Task OpenFile_EmptyPath_DoesNothing()
    {
        await commands.OpenFileCommand.ExecuteAsync("");
        await commands.OpenFileCommand.ExecuteAsync(null);

        Assert.Empty(dialog.ErrorDialogs);
    }

    [Fact]
    public async Task OpenFile_MissingPath_ShowsError()
    {
        string path = workspace.PathOf("missing.txt");

        await commands.OpenFileCommand.ExecuteAsync(path);

        var error = Assert.Single(dialog.ErrorDialogs);
        Assert.Equal("打开文件失败", error.Title);
        Assert.Contains(path, error.Message);
        Assert.Contains("不存在", error.Message);
    }

    [Fact]
    public async Task OpenParentDir_EmptyPath_DoesNothing()
    {
        await commands.OpenParentDirCommand.ExecuteAsync("");
        await commands.OpenParentDirCommand.ExecuteAsync(null);

        Assert.Empty(dialog.ErrorDialogs);
    }

    [Fact]
    public async Task OpenParentDir_MissingPath_ShowsError()
    {
        string path = workspace.PathOf("missing", "file.txt");

        await commands.OpenParentDirCommand.ExecuteAsync(path);

        var error = Assert.Single(dialog.ErrorDialogs);
        Assert.Equal("打开文件失败", error.Title);
        Assert.Contains(path, error.Message);
        Assert.Contains("不存在", error.Message);
    }

    // 说明：OpenFile/OpenParentDir 在路径存在时会 Process.Start（打开文件或启动 explorer），
    // 测试边界不允许启动外部进程，因此存在路径分支未覆盖，见 findings。
}
