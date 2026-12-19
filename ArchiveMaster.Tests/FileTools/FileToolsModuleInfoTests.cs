using ArchiveMaster.Configs;
using ArchiveMaster.Services;

namespace ArchiveMaster.Tests.FileTools;

public class FileToolsModuleInfoTests
{
    [Fact]
    public void Module_ExposesExpectedMetadata()
    {
        var info = new FileToolsModuleInfo();

        Assert.Equal("文件目录工具", info.ModuleName);
        Assert.Equal("解决对文件和目录进行批量操作的需求", info.ModuleDescription);
        Assert.Equal("files.md", info.HelpFileName);
        Assert.Equal("文件目录工具", info.Views.GroupName);
    }

    [Fact]
    public void Module_RegistersAllConfigsAndServices()
    {
        var info = new FileToolsModuleInfo();

        Assert.Equal(11, info.Configs.Count);
        Assert.All(info.Configs, config =>
        {
            Assert.True(typeof(ConfigBase).IsAssignableFrom(config.Type));
            Assert.Equal(config.Type.Name, config.Key);
        });
        Assert.Equal(11, info.TransientServices.Count);
        Assert.All(info.TransientServices, service =>
            Assert.True(typeof(ITwoStepService).IsAssignableFrom(service)));
        Assert.Equal(info.Configs.Count, info.TransientServices.Count);
    }

    [Fact]
    public void Module_PanelsUseDistinctViewModelsAndModuleAssets()
    {
        var info = new FileToolsModuleInfo();
        var panels = info.Views.Panels;

        Assert.Equal(11, panels.Count);
        Assert.Equal(panels.Count, panels.Select(p => p.ViewModelType).Distinct().Count());
        Assert.All(panels, panel =>
        {
            Assert.NotNull(panel.ViewType);
            Assert.False(string.IsNullOrWhiteSpace(panel.Title));
            Assert.False(string.IsNullOrWhiteSpace(panel.Description));
            Assert.StartsWith("avares://ArchiveMaster.Module.FileTools/Assets/", panel.IconUri);
            Assert.True(typeof(ArchiveMaster.ViewModels.ITwoStepViewModel)
                .IsAssignableFrom(panel.ViewModelType));
        });
    }
}
