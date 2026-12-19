using System.ComponentModel;
using System.Globalization;
using ArchiveMaster.Configs;
using ArchiveMaster.Converters;
using ArchiveMaster.Enums;
using ArchiveMaster.Models;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;
using ArchiveMaster.ViewModels.FileSystem;
using FzLib.IO;

namespace ArchiveMaster.Tests.WriteOnceArchive;

/// <summary>
/// 覆盖动态固存备份模块的配置校验、转换器、模块信息与 ViewModel 的简单逻辑。
/// </summary>
public class WriteOnceArchiveConfigAndViewModelTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly AppConfig appConfig;

    public WriteOnceArchiveConfigAndViewModelTests()
    {
        appConfig = TestAppConfig.Create(workspace);
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public void PackingConfig_Check_ValidatesDirectoriesAndPackageSize()
    {
        var config = new PackingConfig
        {
            SourceDir = workspace.PathOf("missing"),
            TargetDir = workspace.PathOf("target"),
        };
        var sourceException = Assert.Throws<Exception>(() => config.Check());
        Assert.Contains("源目录不存在", sourceException.Message);

        config.SourceDir = workspace.Dir("source");
        config.TargetDir = "";
        var targetException = Assert.Throws<Exception>(() => config.Check());
        Assert.Contains("目标目录为空", targetException.Message);

        config.TargetDir = workspace.PathOf("target");
        config.PackageSizeMB = 0;
        var sizeException = Assert.Throws<Exception>(() => config.Check());
        Assert.Contains("单文件包容量过小", sizeException.Message);

        config.PackageSizeMB = 1;
        config.Check();
    }

    [Fact]
    public void PackingConfig_HashCacheFileFollowsTargetDirByDefault()
    {
        var config = new PackingConfig();
        string target1 = workspace.PathOf("target1");
        config.TargetDir = target1;
        Assert.Equal(Path.Combine(target1, WriteOnceArchiveParameters.HashCacheFileName), config.HashCacheFile);

        string target2 = workspace.PathOf("target2");
        config.TargetDir = target2;
        Assert.Equal(Path.Combine(target2, WriteOnceArchiveParameters.HashCacheFileName), config.HashCacheFile);

        string custom = workspace.PathOf("custom.whc");
        config.HashCacheFile = custom;
        string target3 = workspace.PathOf("target3");
        config.TargetDir = target3;
        Assert.Equal(custom, config.HashCacheFile);

        config.HashCacheFile = Path.Combine(target3, WriteOnceArchiveParameters.HashCacheFileName);
        string target4 = workspace.PathOf("target4");
        config.TargetDir = target4;
        Assert.Equal(Path.Combine(target4, WriteOnceArchiveParameters.HashCacheFileName), config.HashCacheFile);
    }

    [Fact]
    public void RebuildConfig_Check_ValidatesSourceTargetAndOptionalPackageInfo()
    {
        string packageInfo = workspace.WriteText("package_info.wpk", "{}");
        var config = new RebuildConfig
        {
            SourceDirs = workspace.Dir("packages"),
            TargetDir = workspace.PathOf("target"),
            PackageInfoFile = "",
        };
        config.Check();

        config.PackageInfoFile = workspace.PathOf("missing.wpk");
        var packageInfoException = Assert.Throws<Exception>(() => config.Check());
        Assert.Contains("包信息文件不存在", packageInfoException.Message);

        config.PackageInfoFile = packageInfo;
        config.TargetDir = "";
        var targetException = Assert.Throws<Exception>(() => config.Check());
        Assert.Contains("目标目录为空", targetException.Message);

        config.TargetDir = workspace.PathOf("target");
        config.SourceDirs = "";
        var sourceEmptyException = Assert.Throws<Exception>(() => config.Check());
        Assert.Contains("源目录为空", sourceEmptyException.Message);
    }

    [Fact]
    public void VerifyConfig_Check_ValidatesPackageDirectory()
    {
        var config = new VerifyConfig { PackageDir = "" };
        var emptyException = Assert.Throws<Exception>(() => config.Check());
        Assert.Contains("源目录为空", emptyException.Message);

        config.PackageDir = workspace.PathOf("missing");
        var missingException = Assert.Throws<Exception>(() => config.Check());
        Assert.Contains("源目录不存在", missingException.Message);

        config.PackageDir = workspace.Dir("package");
        config.Check();
    }

    [Fact]
    public void VerifyErrorTagConverter_ProducesTagsForErrorFlags()
    {
        VerifyErrorTagConverter converter = VerifyErrorTagConverter.Instance;
        Assert.Same(VerifyErrorTagConverter.Instance, converter);
        Assert.Empty((List<string>)converter.Convert(null, typeof(object), null,
            CultureInfo.InvariantCulture));
        Assert.Empty((List<string>)converter.Convert("not a file", typeof(object), null,
            CultureInfo.InvariantCulture));

        var all = new WriteOnceFile
        {
            ErrorNoPhysicalFile = true,
            ErrorHashNotMatched = true,
            ErrorFileReadFailed = true,
            ErrorNotInFileList = true,
        };
        Assert.Equal(
            new[] { "物理文件不存在", "文件Hash不匹配", "文件读取失败", "文件不在包信息中" },
            (List<string>)converter.Convert(all, typeof(object), null, CultureInfo.InvariantCulture));

        var one = new WriteOnceFile { ErrorHashNotMatched = true };
        Assert.Equal("文件Hash不匹配", Assert.Single(
            (List<string>)converter.Convert(one, typeof(object), null, CultureInfo.InvariantCulture)));

        Assert.Throws<NotImplementedException>(() =>
            converter.ConvertBack("x", typeof(object), null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void WriteOnceFile_ReadSpeedReflectsTimeAndRaisesPropertyChanged()
    {
        var file = new WriteOnceFile { Length = 1000, ReadTimeCostSecond = 4 };
        Assert.Equal(250d, file.ReadSpeedBytePerSecond!.Value);

        var changed = new List<string>();
        file.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != null)
            {
                changed.Add(e.PropertyName);
            }
        };
        file.ReadTimeCostSecond = 2;
        Assert.Contains("ReadSpeedBytePerSecond", changed);
        Assert.Equal(500d, file.ReadSpeedBytePerSecond!.Value);

        file.ReadTimeCostSecond = null;
        Assert.Null(file.ReadSpeedBytePerSecond);
    }

    [Fact]
    public void RebuildInitializeReport_MeanReadSpeedReflectsTimeAndRaisesPropertyChanged()
    {
        var report = new RebuildInitializeReport
        {
            FoundPhysicalFiles = new FileCountLength(2, 1000),
            TotalReadTimeCostSecond = 4,
        };
        Assert.Equal(250d, report.MeanReadSpeedBytePerSecond!.Value);

        var changed = new List<string>();
        report.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != null)
            {
                changed.Add(e.PropertyName);
            }
        };
        report.TotalReadTimeCostSecond = 2;
        Assert.Contains("MeanReadSpeedBytePerSecond", changed);
        Assert.Equal(500d, report.MeanReadSpeedBytePerSecond!.Value);

        report.TotalReadTimeCostSecond = null;
        Assert.Null(report.MeanReadSpeedBytePerSecond);
    }

    [Fact]
    public void ModuleInfo_ExposesConfigAndServiceRegistrations()
    {
        var module = new WriteOnceArchiveModuleInfo();

        Assert.Equal("动态固存备份", module.ModuleName);
        Assert.Equal("writeOnce.md", module.HelpFileName);
        Assert.False(string.IsNullOrWhiteSpace(module.ModuleDescription));
        Assert.Null(module.JsonConverters);
        Assert.Null(module.SingletonServices);
        Assert.Collection(module.Configs,
            c =>
            {
                Assert.Equal(typeof(PackingConfig), c.Type);
                Assert.Equal(nameof(PackingConfig), c.Key);
                Assert.Equal("WriteOnceArchive", c.Group);
            },
            c => Assert.Equal(typeof(RebuildConfig), c.Type),
            c => Assert.Equal(typeof(VerifyConfig), c.Type));
        Assert.Equal(
            new[] { typeof(PackingService), typeof(RebuildService), typeof(VerifyService) },
            module.TransientServices);
    }

    [Fact]
    public void PackingViewModel_PresetsAndCommandsUpdateConfigAndSelection()
    {
        var viewModel = new PackingViewModel(CreateServices());

        Assert.Equal(10, PackingViewModel.PresetPackageSizes.Length);
        Assert.Contains(PackingViewModel.PresetPackageSizes,
            preset => preset.sizeGB == 23500 && preset.desc == "BD25");

        viewModel.Config = new PackingConfig { PackageSizeMB = 23500 };
        viewModel.SetPackageSizeCommand.Execute(47000L);
        Assert.Equal(47000, viewModel.Config.PackageSizeMB);

        var packages = new List<WriteOncePackage>
        {
            new() { IsChecked = false },
            new() { IsChecked = false },
        };
        viewModel.WriteOnceFilePackages = packages;
        viewModel.SelectAllCommand.Execute(null);
        Assert.All(packages, package => Assert.True(package.IsChecked));

        viewModel.SelectNoneCommand.Execute(null);
        Assert.All(packages, package => Assert.False(package.IsChecked));
    }

    private ViewModelServices CreateServices()
    {
        return new ViewModelServices(null, null, null, null, appConfig);
    }
}
