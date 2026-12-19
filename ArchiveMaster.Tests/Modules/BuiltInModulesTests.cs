using ArchiveMaster;
using ArchiveMaster.Cli;
using ArchiveMaster.Configs;
using ArchiveMaster.Tests.Infrastructure;

namespace ArchiveMaster.Tests.Modules;

public class BuiltInModulesTests
{
    [Fact]
    public void All_ContainsExactlyTheSevenBuiltInModulesInOrder()
    {
        Type[] expected =
        [
            typeof(FileToolsModuleInfo),
            typeof(PhotoToolsModuleInfo),
            typeof(PhotoTaggingModuleInfo),
            typeof(VideoToolsModuleInfo),
            typeof(TextToolsModuleInfo),
            typeof(OfflineSyncModuleInfo),
            typeof(WriteOnceArchiveModuleInfo),
        ];

        Assert.Equal(expected, BuiltInModules.All.Select(p => p.GetType()).ToArray());
        Assert.Equal(expected.Length, BuiltInModules.All.Count);
        Assert.DoesNotContain(BuiltInModules.All, p => p == null);
    }

    [Fact]
    public void All_ExcludesDiscArchiveAndTestModules()
    {
        Assert.DoesNotContain(BuiltInModules.All, p => p.GetType().Name == "DiscArchiveModuleInfo");
        Assert.DoesNotContain(BuiltInModules.All, p => p.GetType().Name == "TestModuleInfo");
    }

    [Fact]
    public void All_ModulesHaveExpectedNamesAndHelpFiles()
    {
        var expected = new Dictionary<string, (string Name, string Help)>
        {
            [nameof(FileToolsModuleInfo)] = ("文件目录工具", "files.md"),
            [nameof(PhotoToolsModuleInfo)] = ("照片工具", "photos.md"),
            [nameof(PhotoTaggingModuleInfo)] = ("照片标签工具", "photoTagging.md"),
            [nameof(VideoToolsModuleInfo)] = ("视频工具", "video.md"),
            [nameof(TextToolsModuleInfo)] = ("文本工具", "text.md"),
            [nameof(OfflineSyncModuleInfo)] = ("异地备份", "offline.md"),
            [nameof(WriteOnceArchiveModuleInfo)] = ("动态固存备份", "writeOnce.md"),
        };

        foreach (IModuleInfo module in BuiltInModules.All)
        {
            (string name, string help) = expected[module.GetType().Name];
            Assert.Equal(name, module.ModuleName);
            Assert.Equal(help, module.HelpFileName);
            Assert.False(string.IsNullOrWhiteSpace(module.ModuleDescription));
            Assert.NotNull(module.Views);
            Assert.NotEmpty(module.Views.Panels);
        }
    }

    [Fact]
    public void All_ConfigsCanBeRegisteredWithoutDuplicateKeys()
    {
        using var workspace = new TempWorkspace();
        var appConfig = FileConfig(workspace);
        int expectedCount = 0;
        foreach (IModuleInfo module in BuiltInModules.All)
        {
            foreach (ConfigMetadata config in module.Configs ?? [])
            {
                expectedCount++;
                appConfig.RegisterConfig(config);
            }
        }

        Assert.Equal(32, expectedCount);
        foreach (ConfigMetadata config in BuiltInModules.All.SelectMany(p => p.Configs))
        {
            Assert.NotNull(appConfig.GetOrCreateConfig(config.Type, AppConfig.DefaultPresetName));
        }
    }

    [Fact]
    public void All_BuildsTheExpectedToolCatalog()
    {
        IReadOnlyList<ToolDescriptor> tools = ToolCatalog.Build(BuiltInModules.All);

        Assert.Equal(29, tools.Count);
        Assert.Equal(tools.Count, tools.Select(p => p.Id).Distinct().Count());
        Assert.All(tools, tool =>
        {
            Assert.False(string.IsNullOrWhiteSpace(tool.Id));
            Assert.False(string.IsNullOrWhiteSpace(tool.Title));
            Assert.False(string.IsNullOrWhiteSpace(tool.Description));
            Assert.False(string.IsNullOrWhiteSpace(tool.ModuleName));
            Assert.True(typeof(ConfigBase).IsAssignableFrom(tool.ConfigType));
            Assert.True(typeof(ArchiveMaster.Services.ServiceBase).IsAssignableFrom(tool.ServiceType));
        });
        Assert.Contains(tools, p => p.Id == "fileTools.timeClassify");
        Assert.Contains(tools, p => p.Id == "offlineSync.step2");
        Assert.Contains(tools, p => p.Id == "writeOnceArchive.verify");
    }

    private static AppConfig FileConfig(TempWorkspace workspace)
    {
        return new AppConfig(workspace.PathOf("configs.json"));
    }
}
