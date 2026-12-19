using System.Collections.ObjectModel;
using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels.FileSystem;
using FzLib.IO;

namespace ArchiveMaster.Tests.OfflineSync;

/// <summary>
/// 覆盖 Step2Service.InitializeAsync 中 Step1Service 已覆盖之外的差异判定分支。
/// </summary>
public class OfflineSyncStep2InitializeTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly AppConfig appConfig;

    public OfflineSyncStep2InitializeTests()
    {
        appConfig = TestAppConfig.Create(workspace);
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public async Task Initialize_DuplicateOffsiteDir_Throws()
    {
        string remote = workspace.Dir("offsite", "remote");
        string local = workspace.Dir("local", "remote");
        string file = workspace.WriteText("offsite/remote/a.txt", "a");
        string snapshot = DataFactory.WriteSnapshot(workspace.PathOf("snapshot.os1"), SnapshotOf(file, remote));
        var service = new Step2Service(appConfig)
        {
            Config = new OfflineSyncStep2Config
            {
                OffsiteSnapshot = snapshot,
                PatchDir = workspace.Dir("patch"),
                MatchingDirs = new ObservableCollection<LocalAndOffsiteDir> { new LocalAndOffsiteDir { OffsiteDir = remote, LocalDir = local }, new LocalAndOffsiteDir { OffsiteDir = remote, LocalDir = local }, },
            },
        };

        var exception = await Assert.ThrowsAsync<ArgumentException>(() =>
            service.InitializeAsync(TestContext.Current.CancellationToken));

        Assert.Contains("重复", exception.Message);
    }

    [Fact]
    public async Task Initialize_EmptyLocalDir_Throws()
    {
        string remote = workspace.Dir("offsite", "remote");
        string file = workspace.WriteText("offsite/remote/a.txt", "a");
        string snapshot = DataFactory.WriteSnapshot(workspace.PathOf("snapshot.os1"), SnapshotOf(file, remote));
        var service = new Step2Service(appConfig)
        {
            Config = new OfflineSyncStep2Config
            {
                OffsiteSnapshot = snapshot,
                PatchDir = workspace.Dir("patch"),
                MatchingDirs = new ObservableCollection<LocalAndOffsiteDir> { new LocalAndOffsiteDir { OffsiteDir = remote, LocalDir = "" },
                },
            },
        };

        var exception = await Assert.ThrowsAsync<ArgumentException>(() =>
            service.InitializeAsync(TestContext.Current.CancellationToken));

        Assert.Contains("目录匹配未完成", exception.Message);
    }

    [Fact]
    public async Task Initialize_SnapshotTopDirMissingFromMatching_Throws()
    {
        string remote = workspace.Dir("offsite", "remote");
        string file = workspace.WriteText("offsite/remote/a.txt", "a");
        string snapshot = DataFactory.WriteSnapshot(workspace.PathOf("snapshot.os1"), SnapshotOf(file, remote));
        var service = new Step2Service(appConfig)
        {
            Config = new OfflineSyncStep2Config
            {
                OffsiteSnapshot = snapshot,
                PatchDir = workspace.Dir("patch"),
                MatchingDirs = new ObservableCollection<LocalAndOffsiteDir> { new LocalAndOffsiteDir
                    {
                        OffsiteDir = workspace.Dir("offsite", "other"),
                        LocalDir = workspace.Dir("local", "other"),
                    },
                },
            },
        };

        var exception = await Assert.ThrowsAsync<ArgumentException>(() =>
            service.InitializeAsync(TestContext.Current.CancellationToken));

        Assert.Contains(remote, exception.Message);
        Assert.Contains("未提供", exception.Message);
    }

    [Fact]
    public async Task Initialize_MoveDetection_IgnoringFileName_ProducesMoveAndNoDelete()
    {
        DateTime time = new(2021, 2, 3, 4, 5, 6, DateTimeKind.Local);
        string remote = workspace.PathOf("offsite", "remote");
        string local = workspace.Dir("local", "remote");
        string remoteFile = workspace.WriteText("offsite/remote/old.txt", "same");
        string localFile = workspace.WriteText("local/remote/new.txt", "same");
        File.SetLastWriteTime(remoteFile, time);
        File.SetLastWriteTime(localFile, time);
        string snapshot = DataFactory.WriteSnapshot(workspace.PathOf("snapshot.os1"), SnapshotOf(remoteFile, remote));
        var service = new Step2Service(appConfig)
        {
            Config = new OfflineSyncStep2Config
            {
                OffsiteSnapshot = snapshot,
                PatchDir = workspace.Dir("patch"),
                MatchingDirs = new ObservableCollection<LocalAndOffsiteDir> { new LocalAndOffsiteDir { OffsiteDir = remote, LocalDir = local } },
                MaxTimeToleranceSecond = 0,
            },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);

        SyncFileInfo update = Assert.Single(service.UpdateFiles);
        Assert.Equal(FileUpdateType.Move, update.UpdateType);
        Assert.Equal("old.txt", update.OldRelativePath);
        Assert.Equal("new.txt", update.Name);
        Assert.Equal("new.txt", update.RelativePath);
        Assert.Equal(Path.Combine(remote, "new.txt"), update.Path);
        Assert.Equal(remote, update.TopDirectory);
    }

    [Fact]
    public async Task Initialize_MoveDetection_RequiringSameName_FindsMoveAtDifferentPath()
    {
        DateTime time = new(2021, 2, 3, 4, 5, 6, DateTimeKind.Local);
        string remote = workspace.PathOf("offsite", "remote");
        string local = workspace.Dir("local", "remote");
        string remoteFile = workspace.WriteText("offsite/remote/dir1/old.txt", "same");
        string localFile = workspace.WriteText("local/remote/dir2/old.txt", "same");
        File.SetLastWriteTime(remoteFile, time);
        File.SetLastWriteTime(localFile, time);
        string snapshot = DataFactory.WriteSnapshot(workspace.PathOf("snapshot.os1"), SnapshotOf(remoteFile, remote));
        var service = new Step2Service(appConfig)
        {
            Config = new OfflineSyncStep2Config
            {
                OffsiteSnapshot = snapshot,
                PatchDir = workspace.Dir("patch"),
                MatchingDirs = new ObservableCollection<LocalAndOffsiteDir> { new LocalAndOffsiteDir { OffsiteDir = remote, LocalDir = local } },
                MaxTimeToleranceSecond = 0,
                CheckMoveIgnoreFileName = false,
            },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);

        SyncFileInfo update = Assert.Single(service.UpdateFiles);
        Assert.Equal(FileUpdateType.Move, update.UpdateType);
        Assert.Equal(Path.Combine("dir1", "old.txt"), update.OldRelativePath);
        Assert.Equal(Path.Combine("dir2", "old.txt"), update.RelativePath);
    }

    [Fact]
    public async Task Initialize_MoveDetection_RequiringSameName_DifferentNameBecomesAddAndDelete()
    {
        DateTime time = new(2021, 2, 3, 4, 5, 6, DateTimeKind.Local);
        string remote = workspace.PathOf("offsite", "remote");
        string local = workspace.Dir("local", "remote");
        string remoteFile = workspace.WriteText("offsite/remote/old.txt", "same");
        string localFile = workspace.WriteText("local/remote/new.txt", "same");
        File.SetLastWriteTime(remoteFile, time);
        File.SetLastWriteTime(localFile, time);
        string snapshot = DataFactory.WriteSnapshot(workspace.PathOf("snapshot.os1"), SnapshotOf(remoteFile, remote));
        var service = new Step2Service(appConfig)
        {
            Config = new OfflineSyncStep2Config
            {
                OffsiteSnapshot = snapshot,
                PatchDir = workspace.Dir("patch"),
                MatchingDirs = new ObservableCollection<LocalAndOffsiteDir> { new LocalAndOffsiteDir { OffsiteDir = remote, LocalDir = local } },
                MaxTimeToleranceSecond = 0,
                CheckMoveIgnoreFileName = false,
            },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);

        Assert.Contains(service.UpdateFiles,
            p => p.Name == "new.txt" && p.UpdateType == FileUpdateType.Add);
        Assert.Contains(service.UpdateFiles,
            p => p.Name == "old.txt" && p.UpdateType == FileUpdateType.Delete);
        Assert.Equal(2, service.UpdateFiles.Count);
    }

    [Fact]
    public async Task Initialize_SamePathWithinTimeTolerance_IsUnchanged()
    {
        DateTime remoteTime = new(2021, 2, 3, 4, 5, 6, DateTimeKind.Local);
        string remote = workspace.PathOf("offsite", "remote");
        string local = workspace.Dir("local", "remote");
        string remoteFile = workspace.WriteText("offsite/remote/a.txt", "same");
        string localFile = workspace.WriteText("local/remote/a.txt", "same");
        File.SetLastWriteTime(remoteFile, remoteTime);
        File.SetLastWriteTime(localFile, remoteTime.AddSeconds(2));
        string snapshot = DataFactory.WriteSnapshot(workspace.PathOf("snapshot.os1"), SnapshotOf(remoteFile, remote));
        var service = new Step2Service(appConfig)
        {
            Config = new OfflineSyncStep2Config
            {
                OffsiteSnapshot = snapshot,
                PatchDir = workspace.Dir("patch"),
                MatchingDirs = new ObservableCollection<LocalAndOffsiteDir> { new LocalAndOffsiteDir { OffsiteDir = remote, LocalDir = local } },
                MaxTimeToleranceSecond = 3,
            },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);

        Assert.Empty(service.UpdateFiles);
    }

    [Fact]
    public async Task Initialize_ModifiedWithNewerRemoteTime_AddsWarning()
    {
        DateTime remoteTime = new(2021, 2, 3, 10, 0, 0, DateTimeKind.Local);
        string remote = workspace.PathOf("offsite", "remote");
        string local = workspace.Dir("local", "remote");
        string remoteFile = workspace.WriteText("offsite/remote/a.txt", "same");
        string localFile = workspace.WriteText("local/remote/a.txt", "same");
        File.SetLastWriteTime(remoteFile, remoteTime);
        File.SetLastWriteTime(localFile, remoteTime.AddHours(-1));
        string snapshot = DataFactory.WriteSnapshot(workspace.PathOf("snapshot.os1"), SnapshotOf(remoteFile, remote));
        var service = new Step2Service(appConfig)
        {
            Config = new OfflineSyncStep2Config
            {
                OffsiteSnapshot = snapshot,
                PatchDir = workspace.Dir("patch"),
                MatchingDirs = new ObservableCollection<LocalAndOffsiteDir> { new LocalAndOffsiteDir { OffsiteDir = remote, LocalDir = local } },
                MaxTimeToleranceSecond = 0,
            },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);

        SyncFileInfo update = Assert.Single(service.UpdateFiles);
        Assert.Equal(FileUpdateType.Modify, update.UpdateType);
        Assert.Equal(ProcessStatus.Warn, update.Status);
        Assert.Contains("晚于", update.Message);
    }

    [Fact]
    public async Task Initialize_Filter_ExcludesLocalAddAndRemoteDelete()
    {
        DateTime time = new(2021, 2, 3, 4, 5, 6, DateTimeKind.Local);
        string remote = workspace.PathOf("offsite", "remote");
        string local = workspace.Dir("local", "remote");
        string remoteA = workspace.WriteText("offsite/remote/a.txt", "a");
        string localA = workspace.WriteText("local/remote/a.txt", "a");
        string remoteRemoved = workspace.WriteText("offsite/remote/removed.log", "r");
        workspace.WriteText("local/remote/ignored.log", "i");
        File.SetLastWriteTime(remoteA, time);
        File.SetLastWriteTime(localA, time);
        string snapshot = DataFactory.WriteSnapshot(workspace.PathOf("snapshot.os1"),
            SnapshotOf(remoteA, remote), SnapshotOf(remoteRemoved, remote));
        var service = new Step2Service(appConfig)
        {
            Config = new OfflineSyncStep2Config
            {
                OffsiteSnapshot = snapshot,
                PatchDir = workspace.Dir("patch"),
                MatchingDirs = new ObservableCollection<LocalAndOffsiteDir> { new LocalAndOffsiteDir { OffsiteDir = remote, LocalDir = local } },
                MaxTimeToleranceSecond = 0,
                Filter = new FileFilterRule { IncludeFiles = "*.txt" },
            },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);

        Assert.Empty(service.UpdateFiles);
    }

    [Fact]
    public async Task Initialize_RecordsLocalSubDirectories()
    {
        string remote = workspace.PathOf("offsite", "remote");
        string local = workspace.Dir("local", "remote");
        workspace.Dir("local/remote/sub1/nested");
        workspace.Dir("local/remote/sub2");
        string remoteFile = workspace.WriteText("offsite/remote/a.txt", "a");
        string snapshot = DataFactory.WriteSnapshot(workspace.PathOf("snapshot.os1"), SnapshotOf(remoteFile, remote));
        var service = new Step2Service(appConfig)
        {
            Config = new OfflineSyncStep2Config
            {
                OffsiteSnapshot = snapshot,
                PatchDir = workspace.Dir("patch"),
                MatchingDirs = new ObservableCollection<LocalAndOffsiteDir> { new LocalAndOffsiteDir { OffsiteDir = remote, LocalDir = local } },
                MaxTimeToleranceSecond = 0,
            },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);

        Assert.True(service.LocalDirectories.ContainsKey(remote));
        List<string> dirs = service.LocalDirectories[remote];
        Assert.Equal(3, dirs.Count);
        Assert.Contains("sub1", dirs);
        Assert.Contains("sub2", dirs);
        Assert.Contains(Path.Combine("sub1", "nested"), dirs);
    }

    [Fact]
    public async Task Initialize_PreCanceledToken_ThrowsOperationCanceled()
    {
        var service = new Step2Service(appConfig)
        {
            Config = new OfflineSyncStep2Config
            {
                OffsiteSnapshot = workspace.PathOf("snapshot.os1"),
                PatchDir = workspace.Dir("patch"),
                MatchingDirs = new ObservableCollection<LocalAndOffsiteDir> { new LocalAndOffsiteDir() },
            },
        };
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.InitializeAsync(cts.Token));
    }

    private static SyncFileInfo SnapshotOf(string file, string topDir)
    {
        return new SyncFileInfo(new FileInfo(file), topDir);
    }
}
