using System.Text.Json.Serialization;
using ArchiveMaster.Cli;
using ArchiveMaster.Configs;
using ArchiveMaster.Models;
using ArchiveMaster.Services;
using ArchiveMaster.ViewModels;
using ArchiveMaster.ViewModels.FileSystem;

namespace ArchiveMaster.Tests.Core.Cli;

public class ToolCatalogEdgeTests
{
    [Fact]
    public void Build_TwoStepPanel_ProducesDescriptorFromViewModelGenericArguments()
    {
        FakeCatalogModuleInfo module = CreateModule(CreatePanel<FakeCatalogViewModel>());

        IReadOnlyList<ToolDescriptor> tools = ToolCatalog.Build([module]);

        ToolDescriptor tool = Assert.Single(tools);
        Assert.Equal("fakeCatalog.fakeCatalog", tool.Id);
        Assert.Equal("fakeCatalog", tool.ModuleId);
        Assert.Equal("假模块", tool.ModuleName);
        Assert.Equal("标题", tool.Title);
        Assert.Equal("描述", tool.Description);
        Assert.Equal(typeof(FakeCatalogConfig), tool.ConfigType);
        Assert.Equal(typeof(FakeCatalogService), tool.ServiceType);
        Assert.True(tool.HasPrepareStage);
        Assert.False(tool.PrepareUnsafe);
        Assert.True(tool.HasItemResults);
    }

    [Fact]
    public void Build_ViewModelDisablingInitialize_HasNoPrepareStage()
    {
        FakeCatalogModuleInfo module = CreateModule(CreatePanel<FakeCatalogNoPrepareViewModel>());

        ToolDescriptor tool = Assert.Single(ToolCatalog.Build([module]));

        Assert.False(tool.HasPrepareStage);
    }

    [Fact]
    public void Build_SkipsPanelsWhoseViewModelIsNotTwoStep()
    {
        FakeCatalogModuleInfo module = CreateModule(
            new ToolPanelInfo(typeof(object), typeof(object), "普通面板", "不是两步工具", "icon"));

        Assert.Empty(ToolCatalog.Build([module]));
    }

    [Fact]
    public void Build_SkipsNullPanelViewModelAndNullPanels()
    {
        FakeCatalogModuleInfo module = CreateModule(
            new ToolPanelInfo(null, null, "无VM", "无", null),
            null,
            CreatePanel<FakeCatalogViewModel>());

        ToolDescriptor tool = Assert.Single(ToolCatalog.Build([module]));

        Assert.Equal("fakeCatalog.fakeCatalog", tool.Id);
    }

    [Fact]
    public void Build_SkipsNullModuleAndModuleWithoutViews()
    {
        FakeCatalogModuleInfo noViews = CreateModule();
        noViews.Views = null;
        FakeCatalogModuleInfo valid = CreateModule(CreatePanel<FakeCatalogViewModel>());

        ToolDescriptor tool = Assert.Single(ToolCatalog.Build([null, noViews, valid]));

        Assert.Equal("fakeCatalog.fakeCatalog", tool.Id);
    }

    [Fact]
    public void Build_ExcludedModuleType_IsSkipped()
    {
        FakeCatalogModuleInfo module = CreateModule(CreatePanel<FakeCatalogViewModel>());

        IReadOnlyList<ToolDescriptor> tools = ToolCatalog.Build(
            [module], new HashSet<Type> { typeof(FakeCatalogModuleInfo) });

        Assert.Empty(tools);
    }

    [Fact]
    public void Build_DuplicateToolId_Throws()
    {
        FakeCatalogModuleInfo module = CreateModule(
            CreatePanel<FakeCatalogViewModel>(),
            CreatePanel<FakeCatalogViewModel>());

        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(() => ToolCatalog.Build([module]));

        Assert.Contains("工具 ID 冲突：fakeCatalog.fakeCatalog", ex.Message);
    }

    [Fact]
    public void Build_NullModules_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => ToolCatalog.Build(null));
    }

    [Fact]
    public void Build_EmptyModules_ReturnsEmpty()
    {
        Assert.Empty(ToolCatalog.Build([]));
    }

    private static ToolPanelInfo CreatePanel<TViewModel>(string title = "标题", string description = "描述")
    {
        return new ToolPanelInfo(typeof(object), typeof(TViewModel), title, description, "icon");
    }

    private static FakeCatalogModuleInfo CreateModule(params ToolPanelInfo[] panels)
    {
        var module = new FakeCatalogModuleInfo();
        if (panels != null)
        {
            module.Views.Panels.AddRange(panels);
        }

        return module;
    }

    private sealed class FakeCatalogModuleInfo : IModuleInfo
    {
        public IList<ConfigMetadata> Configs { get; } = [];

        public IList<JsonConverter> JsonConverters { get; } = [];

        public string ModuleName => "假模块";

        public string ModuleDescription => "假模块描述";

        public string HelpFileName => "fake.md";

        public IList<Type> SingletonServices { get; } = [];

        public IList<Type> TransientServices { get; } = [];

        public ToolPanelGroupInfo Views { get; set; } = new();
    }

    private sealed class FakeCatalogConfig : ConfigBase
    {
        public override void Check()
        {
        }
    }

    private sealed class FakeCatalogService : TwoStepServiceBase<FakeCatalogConfig>
    {
        public FakeCatalogService(AppConfig appConfig) : base(appConfig)
        {
        }

        public override Task ExecuteAsync(CancellationToken ct = default)
        {
            return Task.CompletedTask;
        }

        public override IEnumerable<SimpleFileInfo> GetInitializedFiles()
        {
            return [];
        }

        public override Task InitializeAsync(CancellationToken ct = default)
        {
            return Task.CompletedTask;
        }
    }

    private sealed class FakeCatalogViewModel : TwoStepViewModelBase<FakeCatalogService, FakeCatalogConfig>
    {
        public FakeCatalogViewModel() : base(null)
        {
        }
    }

    private sealed class FakeCatalogNoPrepareViewModel : TwoStepViewModelBase<FakeCatalogService, FakeCatalogConfig>
    {
        public FakeCatalogNoPrepareViewModel() : base(null)
        {
        }

        public override bool EnableInitialize => false;
    }
}
