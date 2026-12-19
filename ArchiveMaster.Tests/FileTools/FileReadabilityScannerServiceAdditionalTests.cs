using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;

namespace ArchiveMaster.Tests.FileTools;

public class FileReadabilityScannerServiceAdditionalTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly AppConfig appConfig;

    public FileReadabilityScannerServiceAdditionalTests()
    {
        appConfig = TestAppConfig.Create(workspace);
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public async Task Execute_AllOnesFile_ShouldSucceedWithFullOneRatio()
    {
        string dir = workspace.Dir("source");
        workspace.WriteBytes("source/ones.bin", [0xFF, 0xFF, 0xFF, 0xFF]);
        var service = CreateService(dir);

        await service.InitializeAsync(CancellationToken.None);
        await service.ExecuteAsync(CancellationToken.None);

        var file = Assert.Single(service.Files);
        Assert.True(file.IsReadable);
        Assert.Equal(32, file.BitOneCount);
        Assert.Equal(0, file.BitZeroCount);
        Assert.Equal(ProcessStatus.Success, file.Status);
    }

    [Fact]
    public async Task Execute_FileTruncatedAfterInitialize_IsWarnedAsEmpty()
    {
        string dir = workspace.Dir("source");
        string path = workspace.WriteBytes("source/truncated.bin", [1, 2, 3, 4]);
        var service = CreateService(dir);
        await service.InitializeAsync(CancellationToken.None);
        File.WriteAllBytes(path, []);

        await service.ExecuteAsync(CancellationToken.None);

        var file = Assert.Single(service.Files);
        Assert.True(file.IsReadable);
        Assert.Equal(ProcessStatus.Warn, file.Status);
        Assert.Contains("文件为空", file.Message);
        Assert.Null(file.BitOneCount);
        Assert.Null(file.BitZeroCount);
    }

    [Fact]
    public async Task Execute_FileDeletedAfterInitialize_MarkedUnreadableWithError()
    {
        string dir = workspace.Dir("source");
        string path = workspace.WriteBytes("source/a.bin", [1, 2, 3, 4]);
        var service = CreateService(dir);
        await service.InitializeAsync(CancellationToken.None);
        File.Delete(path);

        await service.ExecuteAsync(CancellationToken.None);

        var file = Assert.Single(service.Files);
        Assert.False(file.IsReadable);
        Assert.Null(file.BitOneCount);
        Assert.Null(file.BitZeroCount);
        Assert.Equal(ProcessStatus.Error, file.Status);
    }

    private FileReadabilityScannerService CreateService(string dir)
    {
        return new FileReadabilityScannerService(appConfig)
        {
            Config = new FileReadabilityScannerConfig { Dir = dir },
        };
    }
}
