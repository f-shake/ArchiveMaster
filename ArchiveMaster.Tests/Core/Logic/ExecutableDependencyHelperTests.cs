using ArchiveMaster.Configs;
using ArchiveMaster.Helpers;
using ArchiveMaster.Tests.Infrastructure;

namespace ArchiveMaster.Tests.Core.Logic;

public class ExecutableDependencyHelperTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public void GetFFprobeExePath_ConfiguredDirectoryMissing_ThrowsDirectoryNotFound()
    {
        GlobalConfigs.Instance.FFmpegDir = workspace.PathOf("missing");

        var exception = Assert.Throws<DirectoryNotFoundException>(
            () => ExecutableDependencyHelper.GetFFprobeExePath());

        Assert.Contains("FFmpeg 目录不存在", exception.Message);
    }

    [Fact]
    public void GetFFprobeExePath_ConfiguredDirectoryWithoutExe_ThrowsFileNotFound()
    {
        GlobalConfigs.Instance.FFmpegDir = workspace.Dir("ffmpeg");

        var exception = Assert.Throws<FileNotFoundException>(
            () => ExecutableDependencyHelper.GetFFprobeExePath());

        Assert.Contains("FFmpeg 可执行文件不存在", exception.Message);
    }

    [Fact]
    public void GetFFprobeExePath_ConfiguredDirectoryWithExe_ReturnsExePath()
    {
        string dir = workspace.Dir("ffmpeg");
        string exeName = OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe";
        string exePath = workspace.WriteText(Path.Combine("ffmpeg", exeName), "");
        GlobalConfigs.Instance.FFmpegDir = dir;

        Assert.Equal(exePath, ExecutableDependencyHelper.GetFFprobeExePath());
    }

    [Fact]
    public void GetFFprobeExePath_ConfiguredPathIsFile_ThrowsDirectoryNotFound()
    {
        string file = workspace.WriteText("not-a-directory", "x");
        GlobalConfigs.Instance.FFmpegDir = file;

        Assert.Throws<DirectoryNotFoundException>(() => ExecutableDependencyHelper.GetFFprobeExePath());
    }
}
