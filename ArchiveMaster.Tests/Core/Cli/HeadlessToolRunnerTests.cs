using ArchiveMaster.Cli;
using ArchiveMaster.Configs;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels.FileSystem;

namespace ArchiveMaster.Tests.Core.Cli;

public class HeadlessToolRunnerTests
{
    private const string ToolId = "test.fake";

    [Fact]
    public async Task RunAsync_NullToolOrConfig_ThrowsArgumentNullException()
    {
        using var workspace = new TempWorkspace();
        var runner = new HeadlessToolRunner(TestAppConfig.Create(workspace));
        ConfigBase config = new HeadlessFakeConfig();

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            runner.RunAsync(null, config, false, null, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            runner.RunAsync(CreateTool(), null, false, null, CancellationToken.None));
    }

    [Fact]
    public async Task RunAsync_Prepare_MapsItemsSummaryStatusesExtraAndGroups()
    {
        using var workspace = new TempWorkspace();
        HeadlessFakeService.Behavior = new HeadlessBehavior
        {
            InitializedFiles = CreateMappedFiles(),
        };
        var runner = new HeadlessToolRunner(TestAppConfig.Create(workspace));

        ToolRunResult result = await runner.RunAsync(
            CreateTool(), new HeadlessFakeConfig(), false, null, CancellationToken.None);

        Assert.Equal(ToolId, result.Tool);
        Assert.Equal("prepare", result.Stage);
        Assert.False(result.Canceled);
        Assert.Null(result.Error);
        Assert.True(result.ItemsAvailable);
        Assert.False(result.ItemsTruncated);
        Assert.Equal(8, result.Summary.Total);
        Assert.Equal(288, result.Summary.Bytes);
        Assert.Equal(1, result.Summary.Success);
        Assert.Equal(1, result.Summary.Warn);
        Assert.Equal(1, result.Summary.Error);
        Assert.Equal(1, result.Summary.Skip);
        Assert.Equal(1, result.Summary.Cancel);
        Assert.True(result.StartedAt > DateTimeOffset.MinValue);
        Assert.True(result.DurationMs >= 0);
        Assert.Empty(result.Notes);
        Assert.Equal(8, result.Items.Count);

        ToolItemResult success = result.Items[0];
        Assert.Equal("success.txt", success.Name);
        Assert.Equal("D:\\root\\success.txt", success.Path);
        Assert.Equal("sub/success.txt", success.RelativePath);
        Assert.Equal(100, success.Length);
        Assert.False(success.IsDir);
        Assert.Null(success.ChildCount);
        Assert.Equal("Success", success.Status);
        Assert.Null(success.Message);
        Assert.NotNull(success.Extra);
        Assert.Equal(3, success.Extra.Count);
        Assert.Equal("UTF-8", success.Extra["Encoding"]);
        Assert.Equal("5", success.Extra["Number"]);
        Assert.True(success.Extra.ContainsKey("When"));
        Assert.False(success.Extra.ContainsKey("Tags"));
        Assert.False(success.Extra.ContainsKey("Broken"));
        Assert.False(success.Extra.ContainsKey("Name"));
        Assert.False(success.Extra.ContainsKey("Length"));

        Assert.Equal("Warn", result.Items[1].Status);
        Assert.Equal("警告消息", result.Items[1].Message);
        Assert.Equal("Error", result.Items[2].Status);
        Assert.Equal("错误消息", result.Items[2].Message);
        Assert.Equal("Skip", result.Items[3].Status);
        Assert.Equal("文件已存在，跳过", result.Items[3].Message);
        Assert.Equal("Cancel", result.Items[4].Status);
        Assert.Null(result.Items[4].Message);
        Assert.Equal("Ready", result.Items[5].Status);
        Assert.Equal("Processing", result.Items[6].Status);

        ToolItemResult group = result.Items[7];
        Assert.Equal("group", group.Name);
        Assert.True(group.IsDir);
        Assert.Equal("Ready", group.Status);
        Assert.Equal(2, group.ChildCount);
        Assert.Equal(100, group.Length);
        Assert.Null(group.Extra);
    }

    [Fact]
    public async Task RunAsync_ToolWithoutItemResults_SetsItemsAvailableFalse()
    {
        using var workspace = new TempWorkspace();
        HeadlessFakeService.Behavior = new HeadlessBehavior
        {
            InitializedFiles = [new SimpleFileInfo { Name = "a", Length = 1 }],
        };
        var runner = new HeadlessToolRunner(TestAppConfig.Create(workspace));

        ToolRunResult result = await runner.RunAsync(
            CreateTool(hasItemResults: false), new HeadlessFakeConfig(), false, null, CancellationToken.None);

        Assert.False(result.ItemsAvailable);
        Assert.Single(result.Items);
    }

    [Fact]
    public async Task RunAsync_PrepareOnly_DoesNotExecuteAndInvokesOnPrepared()
    {
        using var workspace = new TempWorkspace();
        HeadlessFakeService.Behavior = new HeadlessBehavior
        {
            InitializedFiles = [new SimpleFileInfo { Name = "initial", Length = 1 }],
            ExecutedFiles = [new SimpleFileInfo { Name = "executed", Length = 2 }],
        };
        var runner = new HeadlessToolRunner(TestAppConfig.Create(workspace));
        List<string> preparedNames = [];

        ToolRunResult result = await runner.RunAsync(
            CreateTool(), new HeadlessFakeConfig(), false, null, CancellationToken.None,
            files => preparedNames.AddRange(files.Select(p => p.Name)));

        Assert.Equal("prepare", result.Stage);
        Assert.Equal(["initial"], preparedNames);
        Assert.Equal("initial", result.Items.Single().Name);
        Assert.Equal(1, HeadlessFakeService.Behavior.InitializeCount);
        Assert.Equal(0, HeadlessFakeService.Behavior.ExecuteCount);
    }

    [Fact]
    public async Task RunAsync_ExecuteWithoutPrepareStage_SkipsInitialize()
    {
        using var workspace = new TempWorkspace();
        HeadlessFakeService.Behavior = new HeadlessBehavior
        {
            InitializedFiles = [new SimpleFileInfo { Name = "initial", Length = 1 }],
            ExecutedFiles = [new SimpleFileInfo { Name = "executed", Length = 2 }],
        };
        var runner = new HeadlessToolRunner(TestAppConfig.Create(workspace));
        bool prepared = false;

        ToolRunResult result = await runner.RunAsync(
            CreateTool(hasPrepare: false), new HeadlessFakeConfig(), true, null, CancellationToken.None,
            _ => prepared = true);

        Assert.Equal("execute", result.Stage);
        Assert.Equal("executed", result.Items.Single().Name);
        Assert.False(prepared);
        Assert.Equal(0, HeadlessFakeService.Behavior.InitializeCount);
        Assert.Equal(1, HeadlessFakeService.Behavior.ExecuteCount);
    }

    [Fact]
    public async Task RunAsync_ExecuteWithPrepareStage_UsesExecutedFiles()
    {
        using var workspace = new TempWorkspace();
        HeadlessFakeService.Behavior = new HeadlessBehavior
        {
            InitializedFiles = [new SimpleFileInfo { Name = "initial", Length = 1 }],
            ExecutedFiles = [new SimpleFileInfo { Name = "executed", Length = 2 }],
        };
        var runner = new HeadlessToolRunner(TestAppConfig.Create(workspace));
        List<string> preparedNames = [];

        ToolRunResult result = await runner.RunAsync(
            CreateTool(), new HeadlessFakeConfig(), true, null, CancellationToken.None,
            files => preparedNames.AddRange(files.Select(p => p.Name)));

        Assert.Equal("execute", result.Stage);
        Assert.Equal(["initial"], preparedNames);
        Assert.Equal("executed", result.Items.Single().Name);
        Assert.Equal(2, result.Summary.Bytes);
        Assert.Equal(1, HeadlessFakeService.Behavior.InitializeCount);
        Assert.Equal(1, HeadlessFakeService.Behavior.ExecuteCount);
    }

    [Fact]
    public async Task RunAsync_PrepareWithoutPrepareStage_ReturnsErrorResult()
    {
        using var workspace = new TempWorkspace();
        HeadlessFakeService.Behavior = new HeadlessBehavior();
        var runner = new HeadlessToolRunner(TestAppConfig.Create(workspace));

        ToolRunResult result = await runner.RunAsync(
            CreateTool(hasPrepare: false), new HeadlessFakeConfig(), false, null, CancellationToken.None);

        Assert.Equal("prepare", result.Stage);
        Assert.NotNull(result.Error);
        Assert.Contains("没有准备阶段，不能单独执行 prepare", result.Error);
        Assert.False(result.Canceled);
        Assert.Equal(0, HeadlessFakeService.Behavior.InitializeCount);
        Assert.Equal(0, HeadlessFakeService.Behavior.ExecuteCount);
    }

    [Fact]
    public async Task RunAsync_PrepareException_ReturnsErrorAndPartialFiles()
    {
        using var workspace = new TempWorkspace();
        HeadlessFakeService.Behavior = new HeadlessBehavior
        {
            InitializedFiles = [new SimpleFileInfo { Name = "partial", Length = 3 }],
            PrepareException = new InvalidOperationException("工具失败"),
        };
        var runner = new HeadlessToolRunner(TestAppConfig.Create(workspace));

        ToolRunResult result = await runner.RunAsync(
            CreateTool(), new HeadlessFakeConfig(), false, null, CancellationToken.None);

        Assert.Equal("工具失败", result.Error);
        Assert.False(result.Canceled);
        Assert.Equal(1, result.Summary.Total);
        Assert.Equal("partial", result.Items.Single().Name);
    }

    [Fact]
    public async Task RunAsync_ExceptionWithEmptyFiles_UsesLastMessageAsNote()
    {
        using var workspace = new TempWorkspace();
        HeadlessFakeService.Behavior = new HeadlessBehavior
        {
            InitializedFiles = [],
            PrepareMessage = "只有消息",
            PrepareException = new InvalidOperationException("失败"),
        };
        var runner = new HeadlessToolRunner(TestAppConfig.Create(workspace));

        ToolRunResult result = await runner.RunAsync(
            CreateTool(), new HeadlessFakeConfig(), false, null, CancellationToken.None);

        Assert.Equal("失败", result.Error);
        Assert.Equal(["message=只有消息"], result.Notes);
    }

    [Fact]
    public async Task RunAsync_LongLastMessageNote_IsTruncated()
    {
        using var workspace = new TempWorkspace();
        HeadlessFakeService.Behavior = new HeadlessBehavior
        {
            InitializedFiles = [],
            PrepareMessage = new string('x', 200),
        };
        var runner = new HeadlessToolRunner(TestAppConfig.Create(workspace));

        ToolRunResult result = await runner.RunAsync(
            CreateTool(), new HeadlessFakeConfig(), false, null, CancellationToken.None);

        Assert.Equal("message=" + new string('x', 120) + "…", result.Notes.Single());
    }

    [Fact]
    public async Task RunAsync_PrepareCanceled_ReturnsCanceledResultAndFiles()
    {
        using var workspace = new TempWorkspace();
        HeadlessFakeService.Behavior = new HeadlessBehavior
        {
            InitializedFiles = [new SimpleFileInfo { Name = "partial", Length = 3 }],
            PrepareCanceled = true,
        };
        var runner = new HeadlessToolRunner(TestAppConfig.Create(workspace));

        ToolRunResult result = await runner.RunAsync(
            CreateTool(), new HeadlessFakeConfig(), false, null, CancellationToken.None);

        Assert.True(result.Canceled);
        Assert.Null(result.Error);
        Assert.Equal("prepare", result.Stage);
        Assert.Equal("partial", result.Items.Single().Name);
    }

    [Fact]
    public async Task RunAsync_ExecuteCanceled_ReturnsCanceledExecuteResult()
    {
        using var workspace = new TempWorkspace();
        HeadlessFakeService.Behavior = new HeadlessBehavior
        {
            InitializedFiles = [new SimpleFileInfo { Name = "initial", Length = 1 }],
            ExecutedFiles = [new SimpleFileInfo { Name = "executed", Length = 2 }],
            ExecuteCanceled = true,
        };
        var runner = new HeadlessToolRunner(TestAppConfig.Create(workspace));

        ToolRunResult result = await runner.RunAsync(
            CreateTool(), new HeadlessFakeConfig(), true, null, CancellationToken.None);

        Assert.True(result.Canceled);
        Assert.Null(result.Error);
        Assert.Equal("execute", result.Stage);
        Assert.Equal("executed", result.Items.Single().Name);
    }

    [Fact]
    public async Task RunAsync_CliException_IsNotWrapped()
    {
        using var workspace = new TempWorkspace();
        HeadlessFakeService.Behavior = new HeadlessBehavior
        {
            PrepareException = new CliException(2, "路径不在允许范围内"),
        };
        var runner = new HeadlessToolRunner(TestAppConfig.Create(workspace));

        CliException ex = await Assert.ThrowsAsync<CliException>(() =>
            runner.RunAsync(CreateTool(), new HeadlessFakeConfig(), false, null, CancellationToken.None));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("路径不在允许范围内", ex.Message);
    }

    [Fact]
    public async Task RunAsync_ServiceWithoutConfigProperty_ReturnsError()
    {
        using var workspace = new TempWorkspace();
        var runner = new HeadlessToolRunner(TestAppConfig.Create(workspace));

        ToolRunResult result = await runner.RunAsync(
            CreateTool(serviceType: typeof(HeadlessNoConfigService)),
            new HeadlessFakeConfig(), false, null, CancellationToken.None);

        Assert.NotNull(result.Error);
        Assert.Contains("没有 Config 属性", result.Error);
    }

    [Fact]
    public async Task RunAsync_ReportsMessageAndProgress()
    {
        using var workspace = new TempWorkspace();
        HeadlessFakeService.Behavior = new HeadlessBehavior
        {
            InitializedFiles = [],
            PrepareMessage = "正在准备",
            PrepareProgress = 0.5,
        };
        var runner = new HeadlessToolRunner(TestAppConfig.Create(workspace));
        var progress = new CollectingProgress();

        await runner.RunAsync(
            CreateTool(), new HeadlessFakeConfig(), false, progress, CancellationToken.None);

        Assert.Contains(new ToolProgress(null, "正在准备"), progress.Reports);
        Assert.Contains(new ToolProgress(0.5, null), progress.Reports);
    }

    [Fact]
    public async Task RunAsync_ReportsIndeterminateProgressAsNullPercent()
    {
        using var workspace = new TempWorkspace();
        HeadlessFakeService.Behavior = new HeadlessBehavior
        {
            InitializedFiles = [],
            PrepareProgress = double.NaN,
        };
        var runner = new HeadlessToolRunner(TestAppConfig.Create(workspace));
        var progress = new CollectingProgress();

        await runner.RunAsync(
            CreateTool(), new HeadlessFakeConfig(), false, progress, CancellationToken.None);

        Assert.Contains(new ToolProgress(null, null), progress.Reports);
    }

    [Fact]
    public async Task RunAsync_EmptyResult_WithoutServiceProperties_HasNoNotes()
    {
        using var workspace = new TempWorkspace();
        HeadlessFakeService.Behavior = new HeadlessBehavior { InitializedFiles = [] };
        var runner = new HeadlessToolRunner(TestAppConfig.Create(workspace));

        ToolRunResult result = await runner.RunAsync(
            CreateTool(), new HeadlessFakeConfig(), false, null, CancellationToken.None);

        Assert.Empty(result.Notes);
        Assert.Equal(0, result.Summary.Total);
        Assert.Empty(result.Items);
    }

    [Fact]
    public async Task RunAsync_ServiceProperties_AreCollectedAsNotesWithLimits()
    {
        using var workspace = new TempWorkspace();
        var runner = new HeadlessToolRunner(TestAppConfig.Create(workspace));

        ToolRunResult result = await runner.RunAsync(
            CreateTool(serviceType: typeof(HeadlessNotesService), hasItemResults: false),
            new HeadlessFakeConfig(), false, null, CancellationToken.None);

        Assert.False(result.ItemsAvailable);
        Assert.Empty(result.Items);
        Assert.Equal(8, result.Notes.Count);
        Assert.Contains("Count=3", result.Notes);
        Assert.Contains("Status=完成", result.Notes);
        Assert.Contains("Items.Count=2", result.Notes);
        Assert.Contains(result.Notes, p => p.StartsWith("LongText=", StringComparison.Ordinal)
                                           && p.EndsWith("…", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Notes, p => p.StartsWith("Empty=", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Notes, p => p.StartsWith("NullText=", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Notes, p => p.StartsWith("Broken=", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Notes, p => p.StartsWith("Complex=", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RunAsync_ItemExtra_IsLimitedToTwentyFields()
    {
        using var workspace = new TempWorkspace();
        HeadlessFakeService.Behavior = new HeadlessBehavior
        {
            InitializedFiles = [new HeadlessManyFieldsFileInfo()],
        };
        var runner = new HeadlessToolRunner(TestAppConfig.Create(workspace));

        ToolRunResult result = await runner.RunAsync(
            CreateTool(), new HeadlessFakeConfig(), false, null, CancellationToken.None);

        ToolItemResult item = result.Items.Single();
        Assert.NotNull(item.Extra);
        Assert.Equal(20, item.Extra.Count);
        Assert.False(item.Extra.ContainsKey("Name"));
    }

    private static List<SimpleFileInfo> CreateMappedFiles()
    {
        var success = new HeadlessFancyFileInfo
        {
            Name = "success.txt",
            Path = "D:\\root\\success.txt",
            Length = 100,
            Encoding = "UTF-8",
            Number = 5,
            When = new DateTime(2026, 1, 2, 3, 4, 5),
            Tags = ["a", "b"],
        };
        success.SetRelativePath("sub/success.txt");
        success.Success();

        var warn = new SimpleFileInfo { Name = "warn.txt", Path = "D:\\root\\warn.txt", Length = 50 };
        warn.Warn("警告消息");
        var error = new SimpleFileInfo { Name = "error.txt", Path = "D:\\root\\error.txt", Length = 20 };
        error.Error("错误消息");
        var skip = new SimpleFileInfo { Name = "skip.txt", Length = 10 };
        skip.Skip();
        var cancel = new SimpleFileInfo { Name = "cancel.txt", Length = 5 };
        cancel.Cancel();
        var ready = new SimpleFileInfo { Name = "ready.txt", Length = 1 };
        var processing = new SimpleFileInfo { Name = "processing.txt", Length = 2 };
        processing.Processing();
        var group = new HeadlessGroupFileInfo { Name = "group", IsDir = true };
        group.Subs.Add(new SimpleFileInfo { Name = "child1", Length = 30 });
        group.Subs.Add(new SimpleFileInfo { Name = "child2", Length = 70 });

        return [success, warn, error, skip, cancel, ready, processing, group];
    }

    private static ToolDescriptor CreateTool(Type serviceType = null, bool hasPrepare = true,
        bool hasItemResults = true)
    {
        return new ToolDescriptor
        {
            Id = ToolId,
            ModuleId = "test",
            ModuleName = "测试模块",
            Title = "假工具",
            Description = "假工具描述",
            ConfigType = typeof(HeadlessFakeConfig),
            ServiceType = serviceType ?? typeof(HeadlessFakeService),
            HasPrepareStage = hasPrepare,
            HasItemResults = hasItemResults,
        };
    }

    private sealed class CollectingProgress : IProgress<ToolProgress>
    {
        public List<ToolProgress> Reports { get; } = [];

        public void Report(ToolProgress value)
        {
            Reports.Add(value);
        }
    }
}

public sealed class HeadlessBehavior
{
    public List<SimpleFileInfo> InitializedFiles { get; set; }

    public List<SimpleFileInfo> ExecutedFiles { get; set; }

    public Exception PrepareException { get; set; }

    public Exception ExecuteException { get; set; }

    public bool PrepareCanceled { get; set; }

    public bool ExecuteCanceled { get; set; }

    public string PrepareMessage { get; set; }

    public double? PrepareProgress { get; set; }

    public string ExecuteMessage { get; set; }

    public double? ExecuteProgress { get; set; }

    public int InitializeCount { get; set; }

    public int ExecuteCount { get; set; }
}

public sealed class HeadlessFakeConfig : ConfigBase
{
    public string Value { get; set; }

    public override void Check()
    {
    }
}

public sealed class HeadlessFakeService : ServiceBase<HeadlessFakeConfig>, ITwoStepService
{
    private List<SimpleFileInfo> initialized = [];
    private List<SimpleFileInfo> executed;

    public HeadlessFakeService(AppConfig appConfig) : base(appConfig)
    {
    }

    public static HeadlessBehavior Behavior { get; set; } = new();

    public Task InitializeAsync(CancellationToken ct = default)
    {
        Behavior.InitializeCount++;
        if (Behavior.PrepareMessage != null)
        {
            NotifyMessage(Behavior.PrepareMessage);
        }

        if (Behavior.PrepareProgress.HasValue)
        {
            NotifyProgress(Behavior.PrepareProgress.Value);
        }

        initialized = Behavior.InitializedFiles?.ToList() ?? [];
        if (Behavior.PrepareCanceled)
        {
            throw new OperationCanceledException("取消");
        }

        if (Behavior.PrepareException != null)
        {
            throw Behavior.PrepareException;
        }

        return Task.CompletedTask;
    }

    public Task ExecuteAsync(CancellationToken ct = default)
    {
        Behavior.ExecuteCount++;
        if (Behavior.ExecuteMessage != null)
        {
            NotifyMessage(Behavior.ExecuteMessage);
        }

        if (Behavior.ExecuteProgress.HasValue)
        {
            NotifyProgress(Behavior.ExecuteProgress.Value);
        }

        executed = Behavior.ExecutedFiles?.ToList();
        if (Behavior.ExecuteCanceled)
        {
            throw new OperationCanceledException("取消");
        }

        if (Behavior.ExecuteException != null)
        {
            throw Behavior.ExecuteException;
        }

        return Task.CompletedTask;
    }

    public IEnumerable<SimpleFileInfo> GetInitializedFiles()
    {
        return initialized;
    }

    public IEnumerable<SimpleFileInfo> GetExecutedFiles()
    {
        return executed ?? initialized;
    }
}

public sealed class HeadlessNoConfigService : ServiceBase
{
    public HeadlessNoConfigService(AppConfig appConfig) : base(appConfig)
    {
    }
}

public sealed class HeadlessNotesService : ServiceBase<HeadlessFakeConfig>, ITwoStepService
{
    public HeadlessNotesService(AppConfig appConfig) : base(appConfig)
    {
    }

    public int Count => 3;

    public string Status => "完成";

    public bool Flag => true;

    public DateTime When => new(2026, 1, 2, 3, 4, 5);

    public decimal Amount => 1.5m;

    public Guid Id => Guid.Parse("6f9619ff-8b86-d011-b42d-00c04fc964ff");

    public string Empty => "   ";

    public string NullText => null;

    public string LongText => new('长', 200);

    public List<string> Items { get; } = ["a", "b"];

    public object Complex => new();

    public string Broken => throw new InvalidOperationException("不应读取");

    public int Extra01 => 1;

    public int Extra02 => 2;

    public int Extra03 => 3;

    public int Extra04 => 4;

    public int Extra05 => 5;

    public int Extra06 => 6;

    public int Extra07 => 7;

    public int Extra08 => 8;

    public int Extra09 => 9;

    public int Extra10 => 10;

    public Task InitializeAsync(CancellationToken ct = default)
    {
        return Task.CompletedTask;
    }

    public Task ExecuteAsync(CancellationToken ct = default)
    {
        return Task.CompletedTask;
    }

    public IEnumerable<SimpleFileInfo> GetInitializedFiles()
    {
        return [];
    }

    public IEnumerable<SimpleFileInfo> GetExecutedFiles()
    {
        return [];
    }
}

public sealed class HeadlessFancyFileInfo : SimpleFileInfo
{
    public string Encoding { get; set; }

    public int? Number { get; set; }

    public DateTime When { get; set; }

    public string[] Tags { get; set; }

    public string Broken => throw new InvalidOperationException("不应读取");
}

public sealed class HeadlessGroupFileInfo : SimpleFileInfo
{
    public List<SimpleFileInfo> Subs { get; } = [];
}

public sealed class HeadlessManyFieldsFileInfo : SimpleFileInfo
{
    public string Field01 { get; set; } = "v";
    public string Field02 { get; set; } = "v";
    public string Field03 { get; set; } = "v";
    public string Field04 { get; set; } = "v";
    public string Field05 { get; set; } = "v";
    public string Field06 { get; set; } = "v";
    public string Field07 { get; set; } = "v";
    public string Field08 { get; set; } = "v";
    public string Field09 { get; set; } = "v";
    public string Field10 { get; set; } = "v";
    public string Field11 { get; set; } = "v";
    public string Field12 { get; set; } = "v";
    public string Field13 { get; set; } = "v";
    public string Field14 { get; set; } = "v";
    public string Field15 { get; set; } = "v";
    public string Field16 { get; set; } = "v";
    public string Field17 { get; set; } = "v";
    public string Field18 { get; set; } = "v";
    public string Field19 { get; set; } = "v";
    public string Field20 { get; set; } = "v";
    public string Field21 { get; set; } = "v";
    public string Field22 { get; set; } = "v";
}
