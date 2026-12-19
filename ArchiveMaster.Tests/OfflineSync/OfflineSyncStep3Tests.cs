using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Models;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels.FileSystem;

namespace ArchiveMaster.Tests.OfflineSync;

/// <summary>
/// 覆盖 Step3Service 的初始化校验、应用补丁、错误上报与空目录清理。
/// </summary>
public class OfflineSyncStep3Tests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly AppConfig appConfig;

    public OfflineSyncStep3Tests()
    {
        appConfig = TestAppConfig.Create(workspace);
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public async Task Initialize_MissingManifest_ThrowsFileNotFound()
    {
        var service = new Step3Service(appConfig)
        {
            Config = new OfflineSyncStep3Config { PatchDir = workspace.Dir("empty") },
        };

        var exception = await Assert.ThrowsAsync<FileNotFoundException>(() =>
            service.InitializeAsync(TestContext.Current.CancellationToken));

        Assert.Contains("os2", exception.Message);
    }

    [Fact]
    public async Task Initialize_EncryptedPatchWithoutPassword_Throws()
    {
        string root = workspace.Dir("root");
        string patchDir = workspace.Dir("patch");
        var file = Entry(root, "a.txt", FileUpdateType.Add, tempName: "x_enc");
        WriteManifest(patchDir, file);
        var service = new Step3Service(appConfig)
        {
            Config = new OfflineSyncStep3Config { PatchDir = patchDir },
        };

        var exception = await Assert.ThrowsAsync<ArgumentException>(() =>
            service.InitializeAsync(TestContext.Current.CancellationToken));

        Assert.Contains("已加密", exception.Message);
    }

    [Fact]
    public async Task Initialize_ValidatesTargetStateAndPatchPresence()
    {
        string root = workspace.Dir("root");
        string patchDir = workspace.Dir("patch");
        workspace.WriteText("root/add-existing.txt", "old");
        workspace.WriteText("patch/tempAdd", "new");
        workspace.WriteText("patch/tempMod", "modified");
        workspace.WriteText("root/mod-valid.txt", "old");
        workspace.WriteText("patch/tempModValid", "modified");
        workspace.WriteText("root/del-valid.txt", "del");
        workspace.WriteText("root/move-src.txt", "move");
        workspace.WriteText("root/move-target.txt", "exists");
        workspace.WriteText("root/move-ok-src.txt", "move-ok");
        workspace.WriteText("patch/tempAddValid", "add");

        var addExisting = Entry(root, "add-existing.txt", FileUpdateType.Add, tempName: "tempAdd");
        var addMissingPatch = Entry(root, "add-missing.txt", FileUpdateType.Add, tempName: "not-there");
        var modifyMissingTarget = Entry(root, "mod-missing.txt", FileUpdateType.Modify, tempName: "tempMod");
        var deleteMissing = Entry(root, "del-missing.txt", FileUpdateType.Delete);
        var moveMissingSource = Entry(root, Path.Combine("sub", "move-dst.txt"), FileUpdateType.Move,
            oldRelativePath: "move-src-missing.txt");
        var moveTargetExists = Entry(root, "move-target.txt", FileUpdateType.Move,
            oldRelativePath: "move-src.txt");
        var moveValid = Entry(root, "move-ok-dst.txt", FileUpdateType.Move,
            oldRelativePath: "move-ok-src.txt");
        var addValid = Entry(root, "add-valid.txt", FileUpdateType.Add, tempName: "tempAddValid");
        var modifyValid = Entry(root, "mod-valid.txt", FileUpdateType.Modify, tempName: "tempModValid");
        var deleteValid = Entry(root, "del-valid.txt", FileUpdateType.Delete);
        WriteManifest(patchDir, addExisting, addMissingPatch, modifyMissingTarget, deleteMissing,
            moveMissingSource, moveTargetExists, moveValid, addValid, modifyValid, deleteValid);
        var service = new Step3Service(appConfig)
        {
            Config = new OfflineSyncStep3Config { PatchDir = patchDir },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);

        SyncFileInfo Actual(SyncFileInfo local) => service.UpdateFiles.Single(file =>
            file.Name == local.Name && file.UpdateType == local.UpdateType);

        AssertWarned(Actual(addExisting), "应当为新增文件，但文件已存在", shouldBeUnchecked: true);
        AssertWarned(Actual(addMissingPatch), "补丁文件不存在", shouldBeUnchecked: true);
        AssertWarned(Actual(modifyMissingTarget), "应当为修改后文件，但文件不存在",
            shouldBeUnchecked: false);
        AssertWarned(Actual(deleteMissing), "应当为待删除文件，但文件不存在", shouldBeUnchecked: true);
        AssertWarned(Actual(moveMissingSource), "应当为移动后文件，但源文件不存在",
            shouldBeUnchecked: true);
        AssertWarned(Actual(moveTargetExists), "应当为移动后文件，但目标文件已存在",
            shouldBeUnchecked: true);

        foreach (SyncFileInfo valid in new[] { moveValid, addValid, modifyValid, deleteValid })
        {
            SyncFileInfo actual = Actual(valid);
            Assert.True(actual.IsChecked);
            Assert.Equal(ProcessStatus.Ready, actual.Status);
        }
    }

    [Fact]
    public async Task Execute_AppliesAddModifyDeleteAndMove()
    {
        string root = workspace.Dir("root");
        string patchDir = workspace.Dir("patch");
        DateTime time = new(2021, 2, 3, 4, 5, 6, DateTimeKind.Local);
        workspace.WriteText("root/mod.txt", "old");
        workspace.WriteText("root/del.txt", "del");
        workspace.WriteText("root/move-src.txt", "move");
        File.WriteAllText(Path.Combine(patchDir, "tempAdd"), "add");
        File.WriteAllText(Path.Combine(patchDir, "tempMod"), "modified");

        var add = Entry(root, "add.txt", FileUpdateType.Add, tempName: "tempAdd");
        add.Length = "add".Length;
        add.Time = time;
        var modify = Entry(root, "mod.txt", FileUpdateType.Modify, tempName: "tempMod");
        modify.Length = "modified".Length;
        modify.Time = time;
        var delete = Entry(root, "del.txt", FileUpdateType.Delete);
        var move = Entry(root, Path.Combine("sub", "move-dst.txt"), FileUpdateType.Move,
            oldRelativePath: "move-src.txt");
        WriteManifest(patchDir, add, modify, delete, move);
        var service = new Step3Service(appConfig)
        {
            Config = new OfflineSyncStep3Config { PatchDir = patchDir },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);
        Assert.All(service.UpdateFiles, file => Assert.True(file.IsChecked));
        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        Assert.Equal("add", await File.ReadAllTextAsync(Path.Combine(root, "add.txt"), TestContext.Current.CancellationToken));
        Assert.Equal(time, File.GetLastWriteTime(Path.Combine(root, "add.txt")));
        Assert.Equal("modified", await File.ReadAllTextAsync(Path.Combine(root, "mod.txt"), TestContext.Current.CancellationToken));
        Assert.False(File.Exists(Path.Combine(root, "del.txt")));
        Assert.False(File.Exists(Path.Combine(root, "move-src.txt")));
        Assert.Equal("move",
            await File.ReadAllTextAsync(Path.Combine(root, "sub", "move-dst.txt"), TestContext.Current.CancellationToken));
        Assert.All(service.UpdateFiles, file => Assert.Equal(ProcessStatus.Success, file.Status));
    }

    [Fact]
    public async Task Execute_RecheckedFilesWithMissingPrerequisites_ReportErrors()
    {
        string root = workspace.Dir("root");
        string patchDir = workspace.Dir("patch");
        workspace.WriteText("root/move-src.txt", "move");
        workspace.WriteText("root/move-target.txt", "exists");
        var add = Entry(root, "add.txt", FileUpdateType.Add, tempName: "missing-add");
        var modify = Entry(root, "mod.txt", FileUpdateType.Modify, tempName: "missing-mod");
        var delete = Entry(root, "del.txt", FileUpdateType.Delete);
        var moveMissingSource = Entry(root, "move-dst.txt", FileUpdateType.Move,
            oldRelativePath: "missing-src.txt");
        var moveTargetExists = Entry(root, "move-target.txt", FileUpdateType.Move,
            oldRelativePath: "move-src.txt");
        WriteManifest(patchDir, add, modify, delete, moveMissingSource, moveTargetExists);
        var service = new Step3Service(appConfig)
        {
            Config = new OfflineSyncStep3Config { PatchDir = patchDir },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);
        Assert.All(service.UpdateFiles, file => Assert.False(file.IsChecked));
        foreach (var file in service.UpdateFiles)
        {
            file.IsChecked = true;
        }

        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        SyncFileInfo Actual(SyncFileInfo local) => service.UpdateFiles.Single(file =>
            file.Name == local.Name && file.UpdateType == local.UpdateType);

        Assert.Equal(ProcessStatus.Error, Actual(add).Status);
        Assert.Contains("补丁文件不存在", Actual(add).Message);
        Assert.Equal(ProcessStatus.Error, Actual(modify).Status);
        Assert.Contains("补丁文件不存在", Actual(modify).Message);
        Assert.Equal(ProcessStatus.Error, Actual(delete).Status);
        Assert.Contains("应当为待删除文件，但文件不存在", Actual(delete).Message);
        Assert.Equal(ProcessStatus.Error, Actual(moveMissingSource).Status);
        Assert.Contains("应当为移动后文件，但源文件不存在", Actual(moveMissingSource).Message);
        Assert.Equal(ProcessStatus.Error, Actual(moveTargetExists).Status);
        Assert.Contains("应当为移动后文件，但目标文件已存在", Actual(moveTargetExists).Message);
    }

    [Fact]
    public async Task Execute_EmptyDirectoryAnalysis_QueuesAndDeletesEmptySubtrees()
    {
        string topDir = workspace.Dir("top");
        workspace.Dir("top/emptyOnly");
        workspace.Dir("top/nested/child");
        workspace.WriteText("top/withFile/file.txt", "x");
        workspace.WriteText("top/onlyThumb/Thumbs.db", "");
        workspace.Dir("top/localKept");
        workspace.WriteText("top/parentWithFile/file.txt", "x");
        workspace.Dir("top/parentWithFile/subEmpty");
        string patchDir = workspace.Dir("patch");
        var localDirs = new Dictionary<string, List<string>>
        {
            [topDir] = ["localKept"],
        };
        WriteManifest(patchDir, localDirs, Array.Empty<SyncFileInfo>());
        var service = new Step3Service(appConfig)
        {
            Config = new OfflineSyncStep3Config { PatchDir = patchDir },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);
        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        HashSet<string> actual = service.DeletingDirectories
            .Select(p => Path.GetRelativePath(topDir, p.Path))
            .ToHashSet();
        HashSet<string> expected = new()
        {
            "emptyOnly",
            "nested",
            "onlyThumb",
            Path.Combine("parentWithFile", "subEmpty"),
        };
        Assert.True(expected.SetEquals(actual),
            "实际待删除目录：" + string.Join("; ", actual));

        await service.DeleteEmptyDirectoriesAsync();

        foreach (string deleted in expected)
        {
            Assert.False(Directory.Exists(Path.Combine(topDir, deleted)),
                $"目录应已删除：{deleted}");
        }

        Assert.True(Directory.Exists(Path.Combine(topDir, "localKept")));
        Assert.True(Directory.Exists(Path.Combine(topDir, "withFile")));
        Assert.True(Directory.Exists(Path.Combine(topDir, "parentWithFile")));
        Assert.True(File.Exists(Path.Combine(topDir, "withFile", "file.txt")));
    }

    [Fact]
    public async Task Execute_EmptySiblingDirectoriesWithPrefixNames_AreBothDeleted()
    {
        string topDir = workspace.Dir("top");
        workspace.Dir("top/ab");
        workspace.Dir("top/abc");
        string patchDir = workspace.Dir("patch");
        WriteManifest(patchDir, new Dictionary<string, List<string>> { [topDir] = [] }, Array.Empty<SyncFileInfo>());
        var service = new Step3Service(appConfig)
        {
            Config = new OfflineSyncStep3Config { PatchDir = patchDir },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);
        await service.ExecuteAsync(TestContext.Current.CancellationToken);
        await service.DeleteEmptyDirectoriesAsync();

        Assert.False(Directory.Exists(Path.Combine(topDir, "ab")));
        Assert.False(Directory.Exists(Path.Combine(topDir, "abc")));
    }

    [Fact]
    public async Task Execute_DeleteTargetOutsideTopDirectory_IsRejected()
    {
        string root = workspace.Dir("root");
        string victim = workspace.WriteText("root2/victim.txt", "keep");
        string patchDir = workspace.Dir("patch");
        var file = Entry(root, Path.Combine("..", "root2", "victim.txt"), FileUpdateType.Delete);
        WriteManifest(patchDir, file);
        var service = new Step3Service(appConfig)
        {
            Config = new OfflineSyncStep3Config { PatchDir = patchDir },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);
        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        SyncFileInfo actual = Assert.Single(service.UpdateFiles);
        Assert.Equal(ProcessStatus.Error, actual.Status);
        Assert.Contains("文件不在目录中", actual.Message);
        Assert.True(File.Exists(victim));
        Assert.Equal("keep",
            await File.ReadAllTextAsync(victim, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Execute_CorruptedEncryptedPatch_ReportsCryptographicError()
    {
        string root = workspace.Dir("root");
        string patchDir = workspace.Dir("patch");
        File.WriteAllBytes(Path.Combine(patchDir, "temp_enc"), new byte[17]);
        var file = Entry(root, "a.txt", FileUpdateType.Add, tempName: "temp_enc");
        file.Length = 6;
        WriteManifest(patchDir, file);
        var service = new Step3Service(appConfig)
        {
            Config = new OfflineSyncStep3Config { PatchDir = patchDir, Password = "pw" },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);
        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        SyncFileInfo actual = Assert.Single(service.UpdateFiles);
        Assert.Equal(ProcessStatus.Error, actual.Status);
        Assert.Contains("加解密操作失败", actual.Message);
        Assert.False(File.Exists(Path.Combine(root, "a.txt")));
    }

    [Fact]
    public async Task Execute_EncryptedPatchWithoutPasswordAfterInitialize_ReportsError()
    {
        string root = workspace.Dir("root");
        string patchDir = workspace.Dir("patch");
        File.WriteAllBytes(Path.Combine(patchDir, "temp_enc"), new byte[32]);
        var file = Entry(root, "a.txt", FileUpdateType.Add, tempName: "temp_enc");
        file.Length = 1;
        WriteManifest(patchDir, file);
        var config = new OfflineSyncStep3Config { PatchDir = patchDir, Password = "pw" };
        var service = new Step3Service(appConfig) { Config = config };
        await service.InitializeAsync(TestContext.Current.CancellationToken);
        config.Password = new SecurePassword();

        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        SyncFileInfo actual = Assert.Single(service.UpdateFiles);
        Assert.Equal(ProcessStatus.Error, actual.Status);
        Assert.Contains("备份文件已加密，但没有提供密码", actual.Message);
    }

    private static SyncFileInfo Entry(string topDir, string relativePath, FileUpdateType type,
        string tempName = null, string oldRelativePath = null)
    {
        var file = new SyncFileInfo
        {
            Name = Path.GetFileName(relativePath),
            TopDirectory = topDir,
            Path = Path.Combine(topDir, relativePath),
            UpdateType = type,
            TempName = tempName,
            OldRelativePath = oldRelativePath,
        };
        file.SetRelativePath(relativePath);
        return file;
    }

    private static void WriteManifest(string patchDir, params SyncFileInfo[] files)
    {
        WriteManifest(patchDir, new Dictionary<string, List<string>>(), files);
    }

    private static void WriteManifest(string patchDir, Dictionary<string, List<string>> localDirectories,
        IEnumerable<SyncFileInfo> files)
    {
        ZipService.WriteToZip(new Step2Model
        {
            Files = files.ToList(),
            LocalDirectories = localDirectories,
        }, Path.Combine(patchDir, "file.os2"));
    }

    private static void AssertWarned(SyncFileInfo file, string message, bool shouldBeUnchecked)
    {
        Assert.Equal(ProcessStatus.Warn, file.Status);
        Assert.Contains(message, file.Message);
        Assert.Equal(!shouldBeUnchecked, file.IsChecked);
    }
}
