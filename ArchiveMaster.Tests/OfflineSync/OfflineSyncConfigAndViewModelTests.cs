using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using ArchiveMaster.Configs;
using ArchiveMaster.Converters;
using ArchiveMaster.Enums;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;
using ArchiveMaster.ViewModels.FileSystem;
using FzLib.IO;

namespace ArchiveMaster.Tests.OfflineSync;

/// <summary>
/// 覆盖异地同步模块的配置校验、路径转换器、模块信息与 ViewModel 的计数/勾选逻辑。
/// </summary>
public class OfflineSyncConfigAndViewModelTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly AppConfig appConfig;

    public OfflineSyncConfigAndViewModelTests()
    {
        appConfig = TestAppConfig.Create(workspace);
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public void Step1Config_Check_ValidatesOutputAndDirectories()
    {
        string dir = workspace.Dir("sync");
        var config = new OfflineSyncStep1Config
        {
            OutputFile = workspace.PathOf("snapshot.os1"),
            SyncDirs = new ObservableCollection<string> { dir },
        };
        config.Check();

        config.OutputFile = " ";
        var outputException = Assert.Throws<Exception>(() => config.Check());
        Assert.Contains("快照文件为空", outputException.Message);

        config.OutputFile = workspace.PathOf("snapshot.os1");
        config.SyncDirs = new ObservableCollection<string> { workspace.PathOf("missing-dir") };
        var dirException = Assert.Throws<Exception>(() => config.Check());
        Assert.Contains("不存在", dirException.Message);
    }

    [Fact]
    public void Step2Config_Check_ValidatesSnapshotEncryptionModeAndPatchDir()
    {
        string snapshot = workspace.WriteText("snapshot.os1", "not parsed by Check");
        string patch = workspace.Dir("patch");
        var config = new OfflineSyncStep2Config
        {
            OffsiteSnapshot = snapshot,
            PatchDir = patch,
            EnableEncryption = true,
            EncryptionPassword = "pw",
            ExportMode = ExportMode.Copy,
        };
        config.Check();

        config.EncryptionPassword = new SecurePassword();
        var passwordException = Assert.Throws<Exception>(() => config.Check());
        Assert.Contains("密码为空", passwordException.Message);

        config.EncryptionPassword = "pw";
        config.ExportMode = ExportMode.HardLink;
        var modeException = Assert.Throws<Exception>(() => config.Check());
        Assert.Contains("只有导出模式设置为“复制”时", modeException.Message);

        config.EnableEncryption = false;
        config.ExportMode = ExportMode.Copy;
        config.OffsiteSnapshot = workspace.PathOf("missing.os1");
        var snapshotException = Assert.Throws<Exception>(() => config.Check());
        Assert.Contains("异地快照文件不存在", snapshotException.Message);

        config.OffsiteSnapshot = snapshot;
        config.PatchDir = "";
        var patchException = Assert.Throws<Exception>(() => config.Check());
        Assert.Contains("导出补丁目录为空", patchException.Message);
    }

    [Fact]
    public void Step3Config_Check_ValidatesPatchDirectory()
    {
        var config = new OfflineSyncStep3Config { PatchDir = workspace.Dir("patch") };
        config.Check();

        config.PatchDir = workspace.PathOf("missing");
        var missingException = Assert.Throws<Exception>(() => config.Check());
        Assert.Contains("补丁目录不存在", missingException.Message);

        config.PatchDir = "";
        var emptyException = Assert.Throws<Exception>(() => config.Check());
        Assert.Contains("补丁目录为空", emptyException.Message);
    }

    [Fact]
    public void SyncFilePathConverter_ConvertsPathByUpdateType()
    {
        var converter = new SyncFilePathConverter();
        Assert.Null(converter.Convert(null, typeof(string), null, CultureInfo.InvariantCulture));
        Assert.Throws<ArgumentException>(() =>
            converter.Convert("not a file", typeof(string), null, CultureInfo.InvariantCulture));

        var file = new SyncFileInfo
        {
            TopDirectory = Path.Combine("root", "top"),
            OldRelativePath = Path.Combine("old", "a.txt"),
        };
        file.SetRelativePath(Path.Combine("new", "a.txt"));
        foreach (FileUpdateType type in new[]
                 {
                     FileUpdateType.None, FileUpdateType.Add, FileUpdateType.Modify, FileUpdateType.Delete,
                 })
        {
            file.UpdateType = type;
            Assert.Equal(Path.Combine("top", "new", "a.txt"),
                converter.Convert(file, typeof(string), null, CultureInfo.InvariantCulture));
        }

        file.UpdateType = FileUpdateType.Move;
        Assert.Equal(
            $"{Path.Combine("top", "old", "a.txt")} -> {Path.Combine("top", "new", "a.txt")}",
            converter.Convert(file, typeof(string), null, CultureInfo.InvariantCulture));

        file.UpdateType = (FileUpdateType)99;
        Assert.Throws<InvalidEnumArgumentException>(() =>
            converter.Convert(file, typeof(string), null, CultureInfo.InvariantCulture));
        Assert.Throws<NotImplementedException>(() =>
            converter.ConvertBack("x", typeof(string), null, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void ModuleInfo_ExposesConfigAndServiceRegistrations()
    {
        var module = new OfflineSyncModuleInfo();

        Assert.Equal("异地备份", module.ModuleName);
        Assert.Equal("offline.md", module.HelpFileName);
        Assert.False(string.IsNullOrWhiteSpace(module.ModuleDescription));
        Assert.Null(module.JsonConverters);
        Assert.Null(module.SingletonServices);
        Assert.Collection(module.Configs,
            c =>
            {
                Assert.Equal(typeof(OfflineSyncStep1Config), c.Type);
                Assert.Equal(nameof(OfflineSyncStep1Config), c.Key);
                Assert.Equal("OfflineSync", c.Group);
            },
            c => Assert.Equal(typeof(OfflineSyncStep2Config), c.Type),
            c => Assert.Equal(typeof(OfflineSyncStep3Config), c.Type));
        Assert.Equal(
            new[] { typeof(Step1Service), typeof(Step2Service), typeof(Step3Service) },
            module.TransientServices);
    }

    [Fact]
    public void Step1ViewModel_DisablesInitializeAndSuggestsSnapshotName()
    {
        var viewModel = new Step1ViewModel(CreateServices());

        Assert.False(viewModel.EnableInitialize);
        Assert.Matches(@"^异地备份（\d{8}-\d{6}）$", viewModel.SnapshotSuggestedFileName);
        Assert.Equal(Path.DirectorySeparatorChar, viewModel.DirectorySeparatorChar);
    }

    [Fact]
    public void OfflineSyncViewModel_CountsFilesAndNotifiesOnCheckedChanged()
    {
        var viewModel = new Step2ViewModel(CreateServices());
        var add1 = CreateFile(FileUpdateType.Add, 10);
        var add2 = CreateFile(FileUpdateType.Add, 20, isChecked: false);
        var modify = CreateFile(FileUpdateType.Modify, 30);
        var delete = CreateFile(FileUpdateType.Delete, 40);
        var move = CreateFile(FileUpdateType.Move, 50);
        var none = CreateFile(FileUpdateType.None, 60);
        viewModel.Files = new ObservableCollection<SyncFileInfo>
        {
            add1, add2, modify, delete, move, none,
        };

        Assert.Equal(1L, viewModel.AddedFileCount);
        Assert.Equal(10L, viewModel.AddedFileLength);
        Assert.Equal(1L, viewModel.ModifiedFileCount);
        Assert.Equal(30L, viewModel.ModifiedFileLength);
        Assert.Equal(1L, viewModel.DeletedFileCount);
        Assert.Equal(40L, viewModel.DeletedFileLength);
        Assert.Equal(1, viewModel.MovedFileCount);
        Assert.Equal(5, viewModel.CheckedFileCount);

        var changed = new List<string>();
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != null)
            {
                changed.Add(e.PropertyName);
            }
        };
        add2.IsChecked = true;

        Assert.Contains("AddedFileCount", changed);
        Assert.Contains("AddedFileLength", changed);
        Assert.Contains("CheckedFileCount", changed);
        Assert.Equal(2L, viewModel.AddedFileCount);
        Assert.Equal(30L, viewModel.AddedFileLength);
        Assert.Equal(6, viewModel.CheckedFileCount);

        viewModel.SelectAllCommand.Execute(null);
        Assert.All(viewModel.Files, file => Assert.True(file.IsChecked));
        viewModel.SelectNoneCommand.Execute(null);
        Assert.All(viewModel.Files, file => Assert.False(file.IsChecked));
        Assert.Equal(0, viewModel.CheckedFileCount);

        Assert.Throws<NotSupportedException>(() => viewModel.Files.Add(CreateFile(FileUpdateType.Add, 1)));

        viewModel.ResetCommand.Execute(null);
        Assert.Empty(viewModel.Files);

        viewModel.Files = null;
        Assert.Equal(0L, viewModel.AddedFileCount);
        Assert.Equal(0, viewModel.CheckedFileCount);
    }

    private ViewModelServices CreateServices()
    {
        return new ViewModelServices(null, null, null, null, appConfig);
    }

    private static SyncFileInfo CreateFile(FileUpdateType type, long length, bool isChecked = true)
    {
        return new SyncFileInfo
        {
            Name = "a.txt",
            Length = length,
            Time = new DateTime(2020, 1, 1, 0, 0, 0),
            UpdateType = type,
            IsChecked = isChecked,
        };
    }
}

