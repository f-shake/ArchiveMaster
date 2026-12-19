using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Text;
using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Models;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels.FileSystem;

namespace ArchiveMaster.Tests.OfflineSync;

/// <summary>
/// 覆盖 Step2Service.ExecuteAsync 的复制、跳过、脚本导出、加密与清单写出分支。
/// </summary>
public class OfflineSyncStep2ExecuteTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly AppConfig appConfig;

    public OfflineSyncStep2ExecuteTests()
    {
        appConfig = TestAppConfig.Create(workspace);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public async Task Execute_CopyMode_WritesPatchAndManifest()
    {
        (Step2Service service, SyncFileInfo file, string patchDir, string source) = CreateAddService();
        DateTime time = timeValue;
        File.SetLastWriteTime(source, time);
        file.Time = time;
        file.Length = new FileInfo(source).Length;

        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        Assert.Matches("^[0-9A-F]{64}$", file.TempName);
        string patchFile = Path.Combine(patchDir, file.TempName);
        Assert.True(File.Exists(patchFile));
        Assert.Equal("alpha", await File.ReadAllTextAsync(patchFile, TestContext.Current.CancellationToken));
        Assert.Equal(ProcessStatus.Success, file.Status);

        Step2Model model = ZipService.ReadFromZip<Step2Model>(Path.Combine(patchDir, "file.os2"));
        SyncFileInfo manifestFile = Assert.Single(model.Files);
        Assert.Equal(file.RelativePath, manifestFile.RelativePath);
        Assert.Equal(file.TempName, manifestFile.TempName);
        Assert.Equal(FileUpdateType.Add, manifestFile.UpdateType);
        Assert.NotNull(model.LocalDirectories);
        Assert.Contains(file, service.GetInitializedFiles());
    }

    [Fact]
    public async Task Execute_UnchangedExistingPatch_IsSkipped()
    {
        (Step2Service service, SyncFileInfo file, string patchDir, _) = CreateAddService();

        await service.ExecuteAsync(TestContext.Current.CancellationToken);
        string patchFile = Path.Combine(patchDir, file.TempName);
        DateTime before = File.GetLastWriteTimeUtc(patchFile);
        var messages = new ConcurrentQueue<string>();
        service.MessageUpdate += (_, e) => messages.Enqueue(e.Message);

        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        Assert.Contains(messages, m => m.Contains("已存在，跳过"));
        Assert.Equal(before, File.GetLastWriteTimeUtc(patchFile));
    }

    [Fact]
    public async Task Execute_ExistingPatchTimestampWithinTolerance_IsSkipped()
    {
        (Step2Service service, SyncFileInfo file, string patchDir, string source) = CreateAddService();
        await service.ExecuteAsync(TestContext.Current.CancellationToken);
        string patchFile = Path.Combine(patchDir, file.TempName);
        File.SetLastWriteTimeUtc(patchFile, File.GetLastWriteTimeUtc(source).AddSeconds(-1));
        var messages = new ConcurrentQueue<string>();
        service.MessageUpdate += (_, e) => messages.Enqueue(e.Message);

        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        Assert.Contains(messages, m => m.Contains("已存在，跳过"));
    }

    [Fact]
    public async Task Execute_ExistingPatchWithMatchingTimestamp_IsSkipped()
    {
        (Step2Service service, SyncFileInfo file, string patchDir, string source) = CreateAddService();

        await service.ExecuteAsync(TestContext.Current.CancellationToken);
        string patchFile = Path.Combine(patchDir, file.TempName);
        // 手动构造“补丁已存在且时间、长度与源文件一致”的前置条件，独立覆盖跳过分支
        File.SetLastWriteTimeUtc(patchFile, File.GetLastWriteTimeUtc(source));
        DateTime before = File.GetLastWriteTimeUtc(patchFile);
        var messages = new ConcurrentQueue<string>();
        service.MessageUpdate += (_, e) => messages.Enqueue(e.Message);

        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        Assert.Contains(messages, m => m.Contains("已存在，跳过"));
        Assert.Equal(before, File.GetLastWriteTimeUtc(patchFile));
    }

    [Fact]
    public async Task Execute_CopyMode_PreservesSourceLastWriteTime()
    {
        (Step2Service service, SyncFileInfo file, string patchDir, string source) = CreateAddService();
        DateTime sourceTime = File.GetLastWriteTime(source);

        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        Assert.Equal(sourceTime,
            File.GetLastWriteTime(Path.Combine(patchDir, file.TempName)));
    }

    [Fact]
    public async Task Execute_ExistingPatchWithDifferentLength_IsCopiedAgain()
    {
        (Step2Service service, SyncFileInfo file, string patchDir, string source) = CreateAddService();

        await service.ExecuteAsync(TestContext.Current.CancellationToken);
        string patchFile = Path.Combine(patchDir, file.TempName);
        await File.WriteAllTextAsync(patchFile, "stale-content", TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(patchFile, File.GetLastWriteTimeUtc(source));

        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        Assert.Equal("alpha", await File.ReadAllTextAsync(patchFile, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Execute_UncheckedFile_IsNotCopiedOrWrittenToManifest()
    {
        (Step2Service service, SyncFileInfo file, string patchDir, _) = CreateAddService();
        file.IsChecked = false;

        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        Assert.Null(file.TempName);
        Step2Model model = ZipService.ReadFromZip<Step2Model>(Path.Combine(patchDir, "file.os2"));
        Assert.Empty(model.Files);
        Assert.Equal(new[] { "file.os2" }, Directory.EnumerateFiles(patchDir).Select(Path.GetFileName).ToArray());
    }

    [Fact]
    public async Task Execute_ScriptMode_WritesBatchAndPowerShellScripts()
    {
        (Step2Service service, SyncFileInfo file, string patchDir, string source) = CreateAddService(
            localTopDirName: "100% backup",
            configure: config => config.ExportMode = ExportMode.Script);

        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        string batPath = Path.Combine(patchDir, "CopyToHere.bat");
        string ps1Path = Path.Combine(patchDir, "CopyToHere.ps1");
        Assert.True(File.Exists(batPath));
        Assert.True(File.Exists(ps1Path));
        Assert.False(File.Exists(Path.Combine(patchDir, file.TempName)));

        string bat = await File.ReadAllTextAsync(batPath, TestContext.Current.CancellationToken);
        Assert.Contains("@echo off", bat);
        Assert.Contains(source.Replace("%", "%%"), bat);
        Assert.Contains(file.TempName, bat);
        Assert.Contains("pause", bat);

        string ps1 = await File.ReadAllTextAsync(ps1Path, TestContext.Current.CancellationToken);
        Assert.Contains("Import-Module BitsTransfer", ps1);
        Assert.Contains("Start-BitsTransfer", ps1);
        Assert.Contains(file.TempName, ps1);
        Assert.Contains("pause", ps1);

        Assert.Matches("^[0-9A-F]{64}$", file.TempName);
        Assert.Equal(ProcessStatus.Success, file.Status);
        Step2Model model = ZipService.ReadFromZip<Step2Model>(Path.Combine(patchDir, "file.os2"));
        Assert.Single(model.Files);
    }

    [Fact]
    public async Task Execute_ScriptMode_SourcePathWithSingleQuote_IsEscapedInPowerShell()
    {
        const string dirName = "O'Brien";
        (Step2Service service, _, string patchDir, _) = CreateAddService(
            localTopDirName: dirName,
            configure: config => config.ExportMode = ExportMode.Script);

        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        string ps1 = await File.ReadAllTextAsync(Path.Combine(patchDir, "CopyToHere.ps1"), TestContext.Current.CancellationToken);
        string transferLine = ps1.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Single(line => line.StartsWith("Start-BitsTransfer"));
        string expected = workspace.PathOf("local", dirName, "dir", "a.txt").Replace("'", "''");
        Assert.Contains(expected, transferLine);
    }

    [Fact]
    public async Task Execute_Encryption_ProducesEncryptedPatchAndStep3RestoresIt()
    {
        string localDir = workspace.Dir("local", "remote");
        string offsiteDir = workspace.PathOf("offsite", "remote");
        string source = workspace.WriteText("local/remote/secret.txt", "hello");
        DateTime time = new(2021, 2, 3, 4, 5, 6, DateTimeKind.Local);
        File.SetLastWriteTime(source, time);
        string patchDir = workspace.Dir("patch");
        string targetDir = workspace.Dir("target");
        var file = new SyncFileInfo
        {
            Name = "secret.txt",
            TopDirectory = offsiteDir,
            Length = new FileInfo(source).Length,
            Time = time,
            UpdateType = FileUpdateType.Add,
            Path = Path.Combine(targetDir, "secret.txt"),
        };
        file.SetRelativePath("secret.txt");
        var service = new Step2Service(appConfig)
        {
            Config = new OfflineSyncStep2Config
            {
                PatchDir = patchDir,
                ExportMode = ExportMode.Copy,
                EnableEncryption = true,
                EncryptionPassword = "pw",
                MatchingDirs = new ObservableCollection<LocalAndOffsiteDir>
                {
                    new() { OffsiteDir = offsiteDir, LocalDir = localDir },
                },
            },
        };
        service.UpdateFiles.Add(file);

        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        Assert.EndsWith(Step2Service.EncryptionFileSuffix, file.TempName);
        string encryptedPatch = Path.Combine(patchDir, file.TempName);
        Assert.True(File.Exists(encryptedPatch));
        Assert.True(new FileInfo(encryptedPatch).Length > file.Length);

        var step3 = new Step3Service(appConfig)
        {
            Config = new OfflineSyncStep3Config { PatchDir = patchDir, Password = "pw" },
        };
        await step3.InitializeAsync(TestContext.Current.CancellationToken);
        await step3.ExecuteAsync(TestContext.Current.CancellationToken);

        string restored = Path.Combine(targetDir, "secret.txt");
        Assert.Equal("hello", await File.ReadAllTextAsync(restored, TestContext.Current.CancellationToken));
        Assert.Equal(time, File.GetLastWriteTime(restored));
        Assert.Equal(ProcessStatus.Success, Assert.Single(step3.UpdateFiles).Status);
    }

    [Fact]
    public async Task Execute_DeleteAndMove_AreKeptInManifestWithoutPatchFiles()
    {
        string offsiteDir = workspace.PathOf("offsite", "remote");
        string patchDir = workspace.Dir("patch");
        var delete = new SyncFileInfo
        {
            Name = "del.txt",
            TopDirectory = offsiteDir,
            UpdateType = FileUpdateType.Delete,
            Path = Path.Combine(offsiteDir, "del.txt"),
        };
        delete.SetRelativePath("del.txt");
        var move = new SyncFileInfo
        {
            Name = "moved.txt",
            TopDirectory = offsiteDir,
            OldRelativePath = "old.txt",
            UpdateType = FileUpdateType.Move,
            Path = Path.Combine(offsiteDir, "moved.txt"),
        };
        move.SetRelativePath("moved.txt");
        var service = new Step2Service(appConfig)
        {
            Config = new OfflineSyncStep2Config
            {
                PatchDir = patchDir,
                ExportMode = ExportMode.Copy,
                MatchingDirs = new ObservableCollection<LocalAndOffsiteDir>
                {
                    new() { OffsiteDir = offsiteDir, LocalDir = workspace.Dir("local", "remote") },
                },
            },
        };
        service.UpdateFiles.Add(delete);
        service.UpdateFiles.Add(move);

        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        Assert.Null(delete.TempName);
        Assert.Null(move.TempName);
        Step2Model model = ZipService.ReadFromZip<Step2Model>(Path.Combine(patchDir, "file.os2"));
        Assert.Equal(2, model.Files.Count);
        Assert.Contains(model.Files, p => p.UpdateType == FileUpdateType.Delete);
        Assert.Contains(model.Files, p => p.UpdateType == FileUpdateType.Move);
        Assert.Equal(new[] { "file.os2" }, Directory.EnumerateFiles(patchDir).Select(Path.GetFileName).ToArray());
    }

    private readonly DateTime timeValue = new(2021, 2, 3, 4, 5, 6, DateTimeKind.Local);

    private (Step2Service Service, SyncFileInfo File, string PatchDir, string Source) CreateAddService(
        string localTopDirName = "remote",
        string relativePath = "dir/a.txt",
        Action<OfflineSyncStep2Config> configure = null)
    {
        string localDir = workspace.Dir("local", localTopDirName);
        string offsiteDir = workspace.PathOf("offsite", localTopDirName);
        relativePath = relativePath.Replace('/', Path.DirectorySeparatorChar)
            .Replace('\\', Path.DirectorySeparatorChar);
        string source = workspace.WriteText(Path.Combine("local", localTopDirName, relativePath), "alpha");
        File.SetLastWriteTime(source, timeValue);
        string patchDir = workspace.Dir("patch");
        var file = new SyncFileInfo
        {
            Name = Path.GetFileName(relativePath),
            TopDirectory = offsiteDir,
            Length = new FileInfo(source).Length,
            Time = timeValue,
            UpdateType = FileUpdateType.Add,
            Path = Path.Combine(offsiteDir, relativePath),
        };
        file.SetRelativePath(relativePath);
        var config = new OfflineSyncStep2Config
        {
            PatchDir = patchDir,
            ExportMode = ExportMode.Copy,
            MatchingDirs = new ObservableCollection<LocalAndOffsiteDir>
            {
                new() { OffsiteDir = offsiteDir, LocalDir = localDir },
            },
        };
        configure?.Invoke(config);
        var service = new Step2Service(appConfig) { Config = config };
        service.UpdateFiles.Add(file);
        return (service, file, patchDir, source);
    }
}
