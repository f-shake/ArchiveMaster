using System.Collections.Concurrent;
using System.Numerics;
using System.Security.Cryptography;
using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels.FileSystem;

namespace ArchiveMaster.Tests.Core.Logic;

public class ServiceBaseAsyncTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly TestService service;

    public ServiceBaseAsyncTests()
    {
        service = new TestService(TestAppConfig.Create(workspace));
    }

    public void Dispose()
    {
        service.Dispose();
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public async Task TryForFilesAsync_SyncBody_ProcessesFilesAndReportsProgress()
    {
        var files = CreateFiles(3);
        var percents = new List<double>();
        service.ProgressUpdate += (_, e) => percents.Add(e.Progress);

        var states = await service.RunAsync(files, (file, _) => file.ProcessedByTest = true,
            CancellationToken.None,
            FilesLoopOptions.Builder().AutoApplyStatus().AutoApplyFileNumberProgress().Build());

        Assert.Equal(3, states.FileCount);
        Assert.Equal(3, states.FileIndex);
        Assert.All(files, file => Assert.Equal(ProcessStatus.Success, file.Status));
        Assert.All(files, file => Assert.True(file.ProcessedByTest));
        Assert.Contains(1.0, percents);
    }

    [Fact]
    public async Task TryForFilesAsync_AsyncBodyWithMultiThreads_ProcessesEveryFile()
    {
        var files = CreateFiles(8);
        var processed = new ConcurrentBag<string>();

        var states = await service.RunAsync(files, async (file, _) =>
        {
            await Task.Yield();
            processed.Add(file.Name);
        }, CancellationToken.None,
            FilesLoopOptions.Builder().AutoApplyStatus().WithMultiThreads(2).Build());

        Assert.Equal(8, processed.Count);
        Assert.Equal(8, states.FileCount);
        Assert.Equal(8, states.FileIndex);
        Assert.All(files, file => Assert.Equal(ProcessStatus.Success, file.Status));
    }

    [Fact]
    public async Task TryForFilesAsync_AsyncBody_CryptographicExceptionIsWrapped()
    {
        var file = CreateFiles(1)[0];
        Exception caught = null;

        var exception = await Assert.ThrowsAsync<Exception>(() => service.RunAsync([file],
            async (_, _) =>
            {
                await Task.Yield();
                throw new CryptographicException("坏密钥");
            }, CancellationToken.None,
            FilesLoopOptions.Builder()
                .AutoApplyStatus()
                .Catch((_, ex) => caught = ex)
                .ThrowExceptions()
                .Build()));

        Assert.Contains("加解密操作失败", exception.Message);
        Assert.Contains("坏密钥", exception.Message);
        Assert.IsType<CryptographicException>(exception.InnerException);
        Assert.Same(exception, caught);
        Assert.Equal(ProcessStatus.Error, file.Status);
    }

    [Fact]
    public async Task TryForFilesAsync_AsyncBody_CancellationMarksFileAndRethrows()
    {
        var file = CreateFiles(1)[0];
        using var cts = new CancellationTokenSource();

        await Assert.ThrowsAsync<OperationCanceledException>(() => service.RunAsync([file],
            async (_, _) =>
            {
                cts.Cancel();
                await Task.Yield();
                cts.Token.ThrowIfCancellationRequested();
            }, cts.Token,
            FilesLoopOptions.Builder().AutoApplyStatus().Build()));

        Assert.Equal(ProcessStatus.Cancel, file.Status);
    }

    [Fact]
    public async Task TryForFilesAsync_SyncBody_CancellationMarksFileAndRethrows()
    {
        var file = CreateFiles(1)[0];
        using var cts = new CancellationTokenSource();

        await Assert.ThrowsAsync<OperationCanceledException>(() => service.RunAsync([file],
            (_, _) =>
            {
                cts.Cancel();
                cts.Token.ThrowIfCancellationRequested();
            }, cts.Token,
            FilesLoopOptions.Builder().AutoApplyStatus().Build()));

        Assert.Equal(ProcessStatus.Cancel, file.Status);
    }

    [Fact]
    public async Task TryForFilesAsync_SyncBody_ThrowExceptionsRethrowsOriginal()
    {
        var file = CreateFiles(1)[0];
        Action<TestFile, FilesLoopStates> body =
            (_, _) => throw new InvalidOperationException("需要抛出");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => service.RunAsync([file],
            body, CancellationToken.None,
            FilesLoopOptions.Builder().ThrowExceptions().Build()));

        Assert.Equal("需要抛出", exception.Message);
    }

    [Fact]
    public async Task TryForFilesAsync_NegativeThreads_ThrowsForBothOverloads()
    {
        var files = CreateFiles(1);
        var options = FilesLoopOptions.Builder().WithMultiThreads(-1).Build();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            service.RunAsync(files, (_, _) => { }, CancellationToken.None, options));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            service.RunAsync(files, (_, _) => Task.CompletedTask, CancellationToken.None, options));
    }

    [Fact]
    public async Task TryForFilesAsync_FileNumberProgressOnLazyEnumerable_Throws()
    {
        IEnumerable<TestFile> LazyFiles()
        {
            foreach (var file in CreateFiles(2))
            {
                yield return file;
            }
        }

        var exception = await Assert.ThrowsAsync<ArgumentException>(() =>
            service.RunAsync(LazyFiles(), (_, _) => { }, CancellationToken.None,
                FilesLoopOptions.Builder().AutoApplyFileNumberProgress().Build()));

        Assert.Contains("必须为集合", exception.Message);
    }

    [Fact]
    public async Task TryForFilesAsync_FileLengthProgressOnLazyEnumerable_ComputesTotal()
    {
        var files = CreateFiles(3);
        files[0].Length = 10;
        files[1].Length = 20;
        files[2].Length = 30;
        IEnumerable<TestFile> LazyFiles()
        {
            foreach (var file in files)
            {
                yield return file;
            }
        }

        var percents = new List<double>();
        service.ProgressUpdate += (_, e) => percents.Add(e.Progress);
        var states = await service.RunAsync(LazyFiles(), (file, _) => file.ProcessedByTest = true,
            CancellationToken.None,
            FilesLoopOptions.Builder().AutoApplyStatus().AutoApplyFileLengthProgress().Build());

        Assert.Equal(60, states.TotalLength);
        Assert.Equal(60, states.AccumulatedLength);
        Assert.Equal(3, states.FileIndex);
        Assert.All(files, file => Assert.True(file.ProcessedByTest));
        Assert.All(files, file => Assert.Equal(ProcessStatus.Success, file.Status));
        Assert.Contains(1.0, percents);
    }

    [Fact]
    public async Task TryForFilesAsync_ExplicitTotals_StartFromInitialValues()
    {
        var files = CreateFiles(1);
        files[0].Length = 20;
        var percents = new List<double>();
        service.ProgressUpdate += (_, e) => percents.Add(e.Progress);

        var states = await service.RunAsync(files, (_, _) => { }, CancellationToken.None,
            FilesLoopOptions.Builder()
                .SetCount(2, 5)
                .SetLength(10, 100)
                .AutoApplyFileLengthProgress()
                .Build());

        Assert.Equal(5, states.FileCount);
        Assert.Equal(3, states.FileIndex);
        Assert.Equal(100, states.TotalLength);
        Assert.Equal(30, states.AccumulatedLength);
        Assert.Contains(percents, p => Math.Abs(p - 0.3) < 1e-9);
    }

    [Fact]
    public void TryForFiles_AutoApplyStatus_OnlyOverridesReadyAndProcessing()
    {
        var files = CreateFiles(3);
        files[0].Success();
        files[1].Skip();
        var observed = new ProcessStatus[3];

        service.Run(files, (file, _) => observed[files.IndexOf(file)] = file.Status,
            CancellationToken.None, FilesLoopOptions.Builder().AutoApplyStatus().Build());

        Assert.Equal([ProcessStatus.Success, ProcessStatus.Skip, ProcessStatus.Processing], observed);
        Assert.Equal([ProcessStatus.Success, ProcessStatus.Skip, ProcessStatus.Success],
            files.Select(p => p.Status));
    }

    [Fact]
    public void NotifyProgress_ClampsOutOfRangeAndAllowsNaN()
    {
        var percents = new List<double>();
        service.ProgressUpdate += (_, e) => percents.Add(e.Progress);

        service.Report(-0.5);
        service.Report(1.5);
        service.Report(double.NaN);
        service.ReportIndeterminate();
        service.Report(5, 10);

        Assert.Equal(0, percents[0]);
        Assert.Equal(1, percents[1]);
        Assert.True(double.IsNaN(percents[2]));
        Assert.True(double.IsNaN(percents[3]));
        Assert.Equal(0.5, percents[4], 6);
    }

    [Fact]
    public void NotifyMessage_AndCurrentProcessingFile_AreExposed()
    {
        string message = null;
        service.MessageUpdate += (_, e) => message = e.Message;
        var file = CreateFiles(1)[0];

        service.Notify("测试消息");
        service.SetCurrent(file, true);

        Assert.Equal("测试消息", message);
        Assert.Same(file, service.CurrentProcessingFile);
        Assert.Equal(ProcessStatus.Processing, file.Status);
    }

    [Fact]
    public void Dispose_CanBeCalledMultipleTimes()
    {
        service.Dispose();
        service.Dispose();
    }

    private List<TestFile> CreateFiles(int count)
    {
        return Enumerable.Range(0, count)
            .Select(i => new TestFile
            {
                Name = $"file{i}.txt",
                Path = workspace.PathOf($"file{i}.txt"),
                TopDirectory = workspace.Root,
            })
            .ToList();
    }

    private sealed class TestService(AppConfig appConfig) : ServiceBase(appConfig)
    {
        public FilesLoopStates Run<T>(IEnumerable<T> files, Action<T, FilesLoopStates> body,
            CancellationToken cancellationToken, FilesLoopOptions options)
            where T : SimpleFileInfo
        {
            return TryForFiles(files, body, cancellationToken, options);
        }

        public Task<FilesLoopStates> RunAsync<T>(IEnumerable<T> files, Action<T, FilesLoopStates> body,
            CancellationToken cancellationToken, FilesLoopOptions options)
            where T : SimpleFileInfo
        {
            return TryForFilesAsync(files, body, cancellationToken, options);
        }

        public Task<FilesLoopStates> RunAsync<T>(IEnumerable<T> files,
            Func<T, FilesLoopStates, Task> body,
            CancellationToken cancellationToken, FilesLoopOptions options)
            where T : SimpleFileInfo
        {
            return TryForFilesAsync(files, body, cancellationToken, options);
        }

        public void Report(double percent) => NotifyProgress(percent);

        public void Report<T>(T current, T total) where T : struct, INumber<T> =>
            NotifyProgress(current, total);

        public void ReportIndeterminate() => NotifyProgressIndeterminate();

        public void Notify(string message) => NotifyMessage(message);

        public void SetCurrent(SimpleFileInfo file, bool setProcessing) =>
            UpdateCurrentProcessingFile(file, setProcessing);
    }

    private sealed class TestFile : SimpleFileInfo
    {
        public bool ProcessedByTest { get; set; }
    }
}
