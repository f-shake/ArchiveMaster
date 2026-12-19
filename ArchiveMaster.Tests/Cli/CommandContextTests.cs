using ArchiveMaster.Cli;
using ArchiveMaster.Configs;
using ArchiveMaster.Tests.Infrastructure;

namespace ArchiveMaster.Tests.Cli;

public class CommandContextTests
{
    [Fact]
    public void CreateCatalog_ReturnsAllBuiltInTools()
    {
        IReadOnlyList<ToolDescriptor> tools = CommandContext.CreateCatalog();

        Assert.Equal(29, tools.Count);
        Assert.Equal(tools.Count, tools.Select(p => p.Id).Distinct().Count());
        Assert.Contains(tools, p => p.Id == "fileTools.timeClassify");
        Assert.Contains(tools, p => p.Id == "offlineSync.step1");
        Assert.Contains(tools, p => p.Id == "writeOnceArchive.packing");
    }

    [Fact]
    public void RequireTool_IsCaseInsensitive()
    {
        IReadOnlyList<ToolDescriptor> tools = CommandContext.CreateCatalog();

        ToolDescriptor tool = CommandContext.RequireTool(tools, "FILETOOLS.TIMECLASSIFY", "用法");

        Assert.Equal("fileTools.timeClassify", tool.Id);
    }

    [Fact]
    public void RequireTool_UnknownId_ThrowsWithUsage()
    {
        IReadOnlyList<ToolDescriptor> tools = CommandContext.CreateCatalog();

        CliException ex = Assert.Throws<CliException>(() =>
            CommandContext.RequireTool(tools, "no.such", "（用法：示例）"));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("未知工具：no.such", ex.Message);
        Assert.Contains("运行 am list 查看可用工具", ex.Message);
        Assert.EndsWith("（用法：示例）", ex.Message);
    }

    [Fact]
    public void ResolveProfile_ExplicitPath_ReturnsFullPath()
    {
        using var workspace = new TempWorkspace();
        string profile = workspace.PathOf("profile");

        string resolved = CommandContext.ResolveProfile(
            CliArguments.Parse(["plan", "fileTools.timeClassify", "--profile", profile]));

        Assert.Equal(Path.GetFullPath(profile), resolved);
    }

    [Fact]
    public void ResolveProfile_RelativePath_ResolvesAgainstCurrentDirectory()
    {
        string resolved = CommandContext.ResolveProfile(
            CliArguments.Parse(["plan", "fileTools.timeClassify", "--profile", "relative-profile"]));

        Assert.Equal(Path.GetFullPath("relative-profile"), resolved);
    }

    [Fact]
    public void ResolveProfile_Default_UsesUserDataDirectory()
    {
        string resolved = CommandContext.ResolveProfile(
            CliArguments.Parse(["plan", "fileTools.timeClassify"]));
        string baseDirectory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(baseDirectory))
        {
            baseDirectory = Path.GetTempPath();
        }

        Assert.Equal(Path.Combine(baseDirectory, "ArchiveMaster", "cli"), resolved);
    }

    [Fact]
    public void LoadAppConfig_FreshProfile_RegistersConfigsAndDoesNotWriteConfigFile()
    {
        using var workspace = new TempWorkspace();
        using var globals = new GlobalStateScope();
        string profile = workspace.PathOf("profile");

        AppConfig appConfig = CommandContext.LoadAppConfig(profile);

        Assert.True(Directory.Exists(profile));
        Assert.False(File.Exists(Path.Combine(profile, "configs.json")));
        Assert.False(File.Exists(Path.Combine(profile, ".am.lock")));
        Assert.Null(appConfig.LoadError);
        Assert.IsType<TimeClassifyConfig>(
            appConfig.GetOrCreateConfig(typeof(TimeClassifyConfig), AppConfig.DefaultPresetName));
        Assert.IsType<FileReadabilityScannerConfig>(
            appConfig.GetOrCreateConfig(typeof(FileReadabilityScannerConfig), AppConfig.DefaultPresetName));
        Assert.False(appConfig.HasPreset(typeof(TimeClassifyConfig), "不存在的预设"));
    }

    [Fact]
    public void LoadAppConfig_InvalidConfigsJson_SetsLoadErrorAndWritesWarning()
    {
        using var workspace = new TempWorkspace();
        using var globals = new GlobalStateScope();
        using var console = new ConsoleTestScope();
        string profile = workspace.Dir("profile");
        workspace.WriteText("profile/configs.json", "{ this is not json");

        AppConfig appConfig = CommandContext.LoadAppConfig(profile);

        Assert.NotNull(appConfig.LoadError);
        Assert.Contains("警告：", console.Error.ToString());
        Assert.Contains("加载配置文件失败", console.Error.ToString());
    }

    [Fact]
    public void EnsureModuleConverters_CanBeCalledRepeatedly()
    {
        CommandContext.EnsureModuleConverters();
        CommandContext.EnsureModuleConverters();
    }

    [Fact]
    public void EnsureNoOverrides_RejectsSetOnList()
    {
        CliException ex = Assert.Throws<CliException>(() =>
            CommandContext.EnsureNoOverrides(CliArguments.Parse(["list", "--set", "Dir=x"]), "list"));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("--set 只用于 plan 和 run", ex.Message);
    }

    [Fact]
    public void EnsureNoOverrides_AllowsSetOnPlan()
    {
        CommandContext.EnsureNoOverrides(
            CliArguments.Parse(["plan", "fileTools.timeClassify", "--set", "Dir=x"]), "plan");
    }

    [Fact]
    public void CreateDefaultConfig_ReturnsInstanceOfToolConfigType()
    {
        IReadOnlyList<ToolDescriptor> tools = CommandContext.CreateCatalog();
        ToolDescriptor tool = tools.Single(p => p.Id == "fileTools.timeClassify");

        object config = CommandContext.CreateDefaultConfig(tool);

        Assert.Equal(tool.ConfigType, config.GetType());
        Assert.IsAssignableFrom<ConfigBase>(config);
    }
}
