using ArchiveMaster.Configs;
using ArchiveMaster.Events;
using ArchiveMaster.Models;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;
using ArchiveMaster.ViewModels.FileSystem;
using Avalonia.Media;

namespace ArchiveMaster.Tests.Core.Logic;

public class ModelsEventsTests
{
    [Fact]
    public void InlineItem_ConstructorsAndImplicitConversion()
    {
        var empty = new InlineItem();
        Assert.Null(empty.Text);
        Assert.Null(empty.Foreground);
        Assert.False(empty.IsBold);
        Assert.False(empty.IsItalic);
        Assert.Equal(0, empty.FontSize);

        IBrush brush = Brushes.Red;
        var item = new InlineItem("文本", isBold: true, foreground: brush, isItalic: true, fontSize: 18);
        Assert.Equal("文本", item.Text);
        Assert.True(item.IsBold);
        Assert.Same(brush, item.Foreground);
        Assert.True(item.IsItalic);
        Assert.Equal(18, item.FontSize);

        InlineItem converted = "隐式";
        Assert.Equal("隐式", converted.Text);
        Assert.False(converted.IsBold);

        item.Text = "修改";
        item.IsBold = false;
        item.IsItalic = false;
        item.FontSize = 12;
        item.Foreground = null;
        Assert.Equal("修改", item.Text);
        Assert.Null(item.Foreground);
    }

    [Fact]
    public void PagedList_ExposesItemsAndCounts()
    {
        var items = new List<int> { 10, 20 };

        var page = new PagedList<int>(items, pageIndex: 1, pageSize: 2, totalCount: 5);

        Assert.Same(items, page.Items);
        Assert.Equal(1, page.PageIndex);
        Assert.Equal(2, page.PageSize);
        Assert.Equal(5, page.TotalCount);
        Assert.Equal(3, page.PageCount);

        var exact = new PagedList<int>([], 0, 10, 10);
        Assert.Equal(1, exact.PageCount);
    }

    [Fact]
    public void PropertyFieldInfo_ConstructorsAndProperties()
    {
        var empty = new PropertyFieldInfo();
        Assert.Null(empty.PropertyName);
        Assert.Null(empty.FieldName);
        Assert.Null(empty.Converter);

        Func<object, string> converter = value => value.ToString();
        var named = new PropertyFieldInfo("Name", "姓名", converter);
        Assert.Equal("Name", named.PropertyName);
        Assert.Equal("姓名", named.FieldName);
        Assert.Same(converter, named.Converter);

        var unnamed = new PropertyFieldInfo("Age", converter);
        Assert.Equal("Age", unnamed.PropertyName);
        Assert.Null(unnamed.FieldName);
        Assert.Same(converter, unnamed.Converter);
    }

    [Fact]
    public void ToolPanelInfo_AndGroup_ExposeConfiguredMetadata()
    {
        var panel = new ToolPanelInfo(typeof(object), typeof(int), "标题", "描述", "avares://icon.svg");
        Assert.Equal(typeof(object), panel.ViewType);
        Assert.Equal(typeof(int), panel.ViewModelType);
        Assert.Equal("标题", panel.Title);
        Assert.Equal("描述", panel.Description);
        Assert.Equal("avares://icon.svg", panel.IconUri);
        Assert.False(panel.UseAi);
        Assert.Null(panel.PanelInstance);

        var aiPanel = new ToolPanelInfo(typeof(object), typeof(int), "AI", "描述", "icon", useAi: true);
        Assert.True(aiPanel.UseAi);

        var group = new ToolPanelGroupInfo
        {
            GroupName = "分组",
            GroupDescription = "分组描述",
        };
        group.Panels.Add(panel);
        group.MenuItems.Add(new ModuleMenuItemInfo("菜单", null));
        Assert.Equal("分组", group.GroupName);
        Assert.Equal("分组描述", group.GroupDescription);
        Assert.Same(panel, Assert.Single(group.Panels));
        Assert.Single(group.MenuItems);
    }

    [Fact]
    public void ModuleMenuItemInfo_ConstructorsAndProperties()
    {
        var empty = new ModuleMenuItemInfo();
        Assert.Null(empty.Header);
        Assert.Null(empty.Command);

        var menu = new ModuleMenuItemInfo("菜单项", null);
        Assert.Equal("菜单项", menu.Header);
        Assert.Null(menu.Command);
        menu.Header = "修改";
        Assert.Equal("修改", menu.Header);
    }

    [Fact]
    public void GenericEventArgs_SupportsConstructorsAndDelegate()
    {
        Assert.Equal(0, new GenericEventArgs<int>().Value);
        Assert.Equal("值", new GenericEventArgs<string>("值").Value);
        Assert.Equal(5, new GenericEventArgs<int> { Value = 5 }.Value);

        (object Sender, int Value) observed = default;
        GenericEventHandler<int> handler = (sender, e) => observed = (sender, e.Value);
        handler("发送者", new GenericEventArgs<int>(42));
        Assert.Equal("发送者", observed.Sender);
        Assert.Equal(42, observed.Value);
    }

    [Fact]
    public void MessageUpdateEventArgs_StoresMessage()
    {
        var args = new MessageUpdateEventArgs("消息");
        Assert.Equal("消息", args.Message);
    }

    [Fact]
    public void ProgressUpdateEventArgs_ClampsAndRejectsInfinity()
    {
        Assert.Equal(0.25, new ProgressUpdateEventArgs(0.25).Progress);
        Assert.Equal(0, new ProgressUpdateEventArgs(-0.5).Progress);
        Assert.Equal(1, new ProgressUpdateEventArgs(1.5).Progress);
        Assert.True(double.IsNaN(new ProgressUpdateEventArgs(double.NaN).Progress));
        Assert.Throws<ArgumentException>(() => new ProgressUpdateEventArgs(double.PositiveInfinity));
        Assert.Throws<ArgumentException>(() => new ProgressUpdateEventArgs(double.NegativeInfinity));
    }

    [Fact]
    public async Task TwoStepServiceBase_DefaultGetExecutedFilesDelegatesToInitializedFiles()
    {
        using var workspace = new TempWorkspace();
        var config = new SampleConfig();
        var files = new SimpleFileInfo[]
        {
            new() { Name = "a.txt", Path = workspace.PathOf("a.txt") },
        };
        var service = new TestTwoStepService(TestAppConfig.Create(workspace))
        {
            Config = config,
            InitializedFiles = files,
        };

        Assert.Same(config, service.Config);
        Assert.Same(files, service.GetInitializedFiles());
        Assert.Same(files, service.GetExecutedFiles());

        await service.InitializeAsync();
        Assert.Equal(1, service.InitializeCount);
        await service.ExecuteAsync();
        Assert.Equal(1, service.ExecuteCount);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => service.InitializeAsync(cts.Token));
        await Assert.ThrowsAsync<OperationCanceledException>(() => service.ExecuteAsync(cts.Token));

        service.Dispose();
        service.Dispose();
    }

    private sealed class SampleConfig : ConfigBase
    {
        public override void Check()
        {
        }
    }

    private sealed class TestTwoStepService(AppConfig appConfig)
        : TwoStepServiceBase<SampleConfig>(appConfig)
    {
        public IReadOnlyList<SimpleFileInfo> InitializedFiles { get; init; } = [];
        public int InitializeCount { get; private set; }
        public int ExecuteCount { get; private set; }

        public override IEnumerable<SimpleFileInfo> GetInitializedFiles() => InitializedFiles;

        public override Task InitializeAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            InitializeCount++;
            return Task.CompletedTask;
        }

        public override Task ExecuteAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            ExecuteCount++;
            return Task.CompletedTask;
        }
    }
}
