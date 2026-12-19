using ArchiveMaster.Configs;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels.FileSystem;
using FzLib.IO;

namespace ArchiveMaster.Tests.Core.Logic;

public class FilesLoopStatesTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly TestService service;

    public FilesLoopStatesTests()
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
    public void Constructor_InitializesCountersAndFlagsFromOptions()
    {
        var options = FilesLoopOptions.Builder()
            .SetCount(3, 10)
            .SetLength(100, 1000)
            .Build();
        var states = new FilesLoopStates(service, options);

        Assert.Same(service, states.Service);
        Assert.Same(options, states.Options);
        Assert.Equal(3, states.FileIndex);
        Assert.Equal(10, states.FileCount);
        Assert.Equal(100, states.AccumulatedLength);
        Assert.Equal(1000, states.TotalLength);
    }

    [Fact]
    public void GetFileNumberMessage_UsesCountWhenAvailable()
    {
        var counted = new FilesLoopStates(service, FilesLoopOptions.Builder().SetCount(5, 10).Build());
        var uncounted = new FilesLoopStates(service, FilesLoopOptions.DoNothing());

        Assert.Equal("（6/10）", counted.GetFileNumberMessage());
        Assert.Equal("[6/10]", counted.GetFileNumberMessage("[{0}/{1}]"));
        Assert.Equal("（1个）", uncounted.GetFileNumberMessage());
        Assert.Equal("[1个]", uncounted.GetFileNumberMessage("[{0}个]"));
    }

    [Fact]
    public void FileCount_UninitializedErrorMessage_NamesFileCount()
    {
        var states = new FilesLoopStates(service, FilesLoopOptions.DoNothing());

        var exception = Assert.Throws<ArgumentException>(() => _ = states.FileCount);

        Assert.Contains("FileCount", exception.Message);
    }

    [Fact]
    public void IncreaseFileIndexAndLength_WorkInSingleAndMultiThreadModes()
    {
        var single = new FilesLoopStates(service, FilesLoopOptions.DoNothing());
        single.IncreaseFileIndex();
        single.IncreaseFileLength(5);
        single.IncreaseFileIndex();
        single.IncreaseFileLength(1);
        Assert.Equal(2, single.FileIndex);
        Assert.Equal(6, single.AccumulatedLength);

        var parallel = new FilesLoopStates(service,
            FilesLoopOptions.Builder().WithMultiThreads(2).Build());
        Parallel.For(0, 100, _ => parallel.IncreaseFileIndex());
        Parallel.For(0, 100, _ => parallel.IncreaseFileLength(3));
        Assert.Equal(100, parallel.FileIndex);
        Assert.Equal(300, parallel.AccumulatedLength);
    }

    [Fact]
    public void CreateFileProgressMessage_FormatsIndexSizeAndFile()
    {
        var states = new FilesLoopStates(service, FilesLoopOptions.Builder().SetCount(0, 2).Build());
        var progress = new FileProcessProgress
        {
            SourceFilePath = workspace.PathOf("a.txt"),
            ProcessedBytes = 1024 * 1024,
            TotalBytes = 2 * 1024 * 1024,
        };

        Assert.Equal("导入（1/2，当前文件1MB/2MB）：a.txt",
            states.CreateFileProgressMessage("导入", progress, "a.txt"));
    }

    [Fact]
    public void CreateFileProgressReporter_ReportsProgressAndMessage()
    {
        var messages = new List<string>();
        var progresses = new List<double>();
        service.MessageUpdate += (_, e) => messages.Add(e.Message);
        service.ProgressUpdate += (_, e) => progresses.Add(e.Progress);
        var states = new FilesLoopStates(service,
            FilesLoopOptions.Builder().SetCount(0, 2).SetLength(0, 2 * 1024 * 1024).Build());

        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new InlineSynchronizationContext());
        try
        {
            var reporter = states.CreateFileProgressReporter("导入");
            ((IProgress<FileProcessProgress>)reporter).Report(new FileProcessProgress
            {
                SourceFilePath = workspace.PathOf("a.txt"),
                ProcessedBytes = 1024 * 1024,
                TotalBytes = 2 * 1024 * 1024,
            });
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        Assert.Equal("导入（1/2，当前文件1MB/2MB）：a.txt", Assert.Single(messages));
        Assert.Equal(0.5, Assert.Single(progresses), 6);
    }

    [Fact]
    public void CreateFileProgressReporter_CustomProjectionUsesSuppliedFuncs()
    {
        var messages = new List<string>();
        var progresses = new List<double>();
        service.MessageUpdate += (_, e) => messages.Add(e.Message);
        service.ProgressUpdate += (_, e) => progresses.Add(e.Progress);
        var states = new FilesLoopStates(service, FilesLoopOptions.Builder().SetCount(0, 2).Build());

        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new InlineSynchronizationContext());
        try
        {
            var reporter = states.CreateFileProgressReporter<int>("自定义",
                p => (int)p.ProcessedBytes,
                () => 100,
                _ => "指定文件");
            ((IProgress<FileProcessProgress>)reporter).Report(new FileProcessProgress
            {
                SourceFilePath = "ignored",
                ProcessedBytes = 25,
                TotalBytes = 50,
            });
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        string message = Assert.Single(messages);
        Assert.StartsWith("自定义（1/2，当前文件", message);
        Assert.EndsWith("）：指定文件", message);
        Assert.Equal(0.25, Assert.Single(progresses), 6);
    }

    [Fact]
    public void Builder_SetsAllOptions()
    {
        Action<SimpleFileInfo, Exception> catchAction = (_, _) => { };
        Action<SimpleFileInfo> finallyAction = _ => { };
        var options = FilesLoopOptions.Builder()
            .AutoApplyStatus()
            .AutoApplyFileLengthProgress()
            .Catch(catchAction)
            .Finally(finallyAction)
            .SetCount(1, 2)
            .SetLength(3, 4)
            .ThrowExceptions()
            .WithMultiThreads()
            .Build();

        Assert.True(options.AutoApplyStatus);
        Assert.Equal(AutoApplyProgressMode.FileLength, options.AutoApplyProgress);
        Assert.Same(catchAction, options.CatchAction);
        Assert.Same(finallyAction, options.FinallyAction);
        Assert.Equal(1, options.InitialCount);
        Assert.Equal(2, options.TotalCount);
        Assert.Equal(3, options.InitialLength);
        Assert.Equal(4, options.TotalLength);
        Assert.True(options.ThrowExceptions);
        Assert.Equal(0, options.Threads);
        Assert.Equal(2, FilesLoopOptions.Builder().WithMultiThreads(2).Build().Threads);
    }

    private sealed class TestService(AppConfig appConfig) : ServiceBase(appConfig)
    {
    }

    private sealed class InlineSynchronizationContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object state)
        {
            d(state);
        }
    }
}
