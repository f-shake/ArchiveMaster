using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArchiveMaster.Enums;
using ArchiveMaster.Models;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;
using ArchiveMaster.ViewModels.FileSystem;
using FzLib.IO;

namespace ArchiveMaster.Tests.WriteOnceArchive;

/// <summary>
/// 覆盖 WriteOnceArchiveHelper 中包信息读取、物理文件匹配、缺失/未引用统计等分支。
/// </summary>
public class WriteOnceArchiveHelperTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly DateTime fileTime = new(2021, 2, 3, 4, 5, 6, DateTimeKind.Local);

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public async Task ReadPackageFiles_DuplicateHash_ReturnsAllEntriesSharingPhysicalFile()
    {
        string packageDir = workspace.Dir("package");
        string hash = Hash("abc");
        File.WriteAllText(Path.Combine(packageDir, hash), "abc");
        var info = new WriteOncePackageInfo(
            [
                new WriteOnceFileInfo("a.txt", hash, 3, fileTime),
                new WriteOnceFileInfo("b.txt", hash, 3, fileTime),
            ],
            3,
            fileTime,
            [hash],
            new FileFilterRule());

        (TreeDirInfo tree, List<WriteOnceFile> files, RebuildInitializeReport report) =
            await WriteOnceArchiveHelper.ReadPackageFilesAsync(info, [packageDir], true,
                TestContext.Current.CancellationToken);

        Assert.Equal(2, files.Count);
        Assert.All(files, file =>
        {
            Assert.True(file.HasPhysicalFile);
            Assert.Equal(Path.Combine(packageDir, hash), file.PhysicalFile);
            Assert.Equal(ProcessStatus.Ready, file.Status);
        });
        Assert.Equal(2, tree.SubFileCount);
        Assert.Equal(2, report.PackageFiles.Count);
        Assert.Equal(2, report.FoundPhysicalFiles.Count);
        Assert.Equal(6, report.FoundPhysicalFiles.TotalLength);
        Assert.Equal(0, report.LostFiles.Count);
        Assert.Equal(0, report.UnreferencedFiles.Count);
    }

    [Fact]
    public async Task ReadPackageFiles_EncryptedPhysicalFile_IsDetected()
    {
        string packageDir = workspace.Dir("package");
        string hash = Hash("secret");
        File.WriteAllBytes(Path.Combine(packageDir, hash + "_enc"), new byte[32]);
        var info = new WriteOncePackageInfo(
            [new WriteOnceFileInfo("a.txt", hash, 6, fileTime)],
            6,
            fileTime,
            [hash],
            new FileFilterRule());

        (_, List<WriteOnceFile> files, RebuildInitializeReport report) =
            await WriteOnceArchiveHelper.ReadPackageFilesAsync(info, [packageDir], true,
                TestContext.Current.CancellationToken);

        WriteOnceFile file = Assert.Single(files);
        Assert.True(file.IsEncrypted);
        Assert.True(file.HasPhysicalFile);
        Assert.Equal(hash, file.Hash);
        Assert.Equal(Path.Combine(packageDir, hash + "_enc"), file.PhysicalFile);
        Assert.Equal(0, report.LostFiles.Count);
        Assert.Equal(1, report.PackageFiles.Count);
    }

    [Fact]
    public async Task ReadPackageFiles_InvalidPhysicalFileNames_AreIgnoredWithoutUnreferenced()
    {
        string packageDir = workspace.Dir("package");
        string missingHash = Hash("missing");
        File.WriteAllText(Path.Combine(packageDir, "not-a-hash.txt"), "foo");
        File.WriteAllText(Path.Combine(packageDir, "ABCD"), "bar");
        var info = new WriteOncePackageInfo(
            [new WriteOnceFileInfo("a.txt", missingHash, 6, fileTime)],
            6,
            fileTime,
            [missingHash],
            new FileFilterRule());

        (_, List<WriteOnceFile> files, RebuildInitializeReport report) =
            await WriteOnceArchiveHelper.ReadPackageFilesAsync(info, [packageDir], true,
                TestContext.Current.CancellationToken);

        WriteOnceFile lost = Assert.Single(files);
        Assert.True(lost.ErrorNoPhysicalFile);
        Assert.Equal(0, report.UnreferencedFiles.Count);
        Assert.Equal(1, report.LostFiles.Count);
    }

    [Fact]
    public async Task ReadPackageFiles_CheckMissingDisabled_ReportsNeitherLostNorUnreferenced()
    {
        string packageDir = workspace.Dir("package");
        string infoHash = Hash("in-info");
        string extraHash = Hash("extra");
        File.WriteAllText(Path.Combine(packageDir, extraHash), "extra");
        var info = new WriteOncePackageInfo(
            [new WriteOnceFileInfo("a.txt", infoHash, 6, fileTime)],
            6,
            fileTime,
            [infoHash],
            new FileFilterRule());

        (TreeDirInfo tree, List<WriteOnceFile> files, RebuildInitializeReport report) =
            await WriteOnceArchiveHelper.ReadPackageFilesAsync(info, [packageDir], false,
                TestContext.Current.CancellationToken);

        Assert.Empty(files);
        Assert.Equal(1, tree.SubFileCount);
        Assert.Equal(0, report.LostFiles.Count);
        Assert.Equal(0, report.UnreferencedFiles.Count);
        Assert.Equal(0, report.PackageFiles.Count);
    }

    [Fact]
    public async Task ReadPackageFiles_MultiplePackageDirs_FindsPhysicalFileInAnyDirectory()
    {
        string dir1 = workspace.Dir("package1");
        string dir2 = workspace.Dir("package2");
        string hash = Hash("abc");
        File.WriteAllText(Path.Combine(dir2, hash), "abc");
        var info = new WriteOncePackageInfo(
            [new WriteOnceFileInfo("a.txt", hash, 3, fileTime)],
            3,
            fileTime,
            [hash],
            new FileFilterRule());

        (_, List<WriteOnceFile> files, RebuildInitializeReport report) =
            await WriteOnceArchiveHelper.ReadPackageFilesAsync(info, [dir1, dir2], true,
                TestContext.Current.CancellationToken);

        WriteOnceFile file = Assert.Single(files);
        Assert.Equal(Path.Combine(dir2, hash), file.PhysicalFile);
        Assert.True(file.HasPhysicalFile);
        Assert.Equal(0, report.LostFiles.Count);
        Assert.Equal(1, report.FoundPhysicalFiles.Count);
    }

    [Fact]
    public async Task ReadPackageInfo_SelectsNewestByLastWriteTimeAndHonorsForceFile()
    {
        string dir1 = workspace.Dir("package1");
        string dir2 = workspace.Dir("package2");
        var older = new WriteOncePackageInfo(
            [new WriteOnceFileInfo("a.txt", Hash("a"), 1, fileTime)],
            1,
            new DateTime(2020, 1, 1, 0, 0, 0),
            [Hash("a")],
            new FileFilterRule());
        var newer = new WriteOncePackageInfo(
            [new WriteOnceFileInfo("b.txt", Hash("b"), 1, fileTime)],
            1,
            new DateTime(2020, 1, 2, 0, 0, 0),
            [Hash("b")],
            new FileFilterRule());
        string olderPath = Path.Combine(dir1, WriteOnceArchiveParameters.PackageInfoFileName);
        string newerPath = Path.Combine(dir2, WriteOnceArchiveParameters.PackageInfoFileName);
        await File.WriteAllTextAsync(olderPath, JsonSerializer.Serialize(older), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(newerPath, JsonSerializer.Serialize(newer), TestContext.Current.CancellationToken);
        File.SetLastWriteTime(olderPath, new DateTime(2021, 1, 1));
        File.SetLastWriteTime(newerPath, new DateTime(2021, 1, 2));

        WriteOncePackageInfo selected =
            await WriteOnceArchiveHelper.ReadPackageInfoAsync([dir1, dir2], null);
        WriteOncePackageInfo forced =
            await WriteOnceArchiveHelper.ReadPackageInfoAsync([dir1, dir2], olderPath);

        Assert.Equal(newer.PackageTime, selected.PackageTime);
        Assert.Equal(older.PackageTime, forced.PackageTime);
    }

    [Fact]
    public async Task ReadPackageInfo_MissingAllFiles_ThrowsFormatError()
    {
        string packageDir = workspace.Dir("package");
        await File.WriteAllTextAsync(
            Path.Combine(packageDir, WriteOnceArchiveParameters.PackageInfoFileName),
            """
            {"AllFiles":null,"TotalLength":0,"PackageTime":"2020-01-01T00:00:00","Hashes":[],"Filter":{}}
            """,
            TestContext.Current.CancellationToken);

        var exception = await Assert.ThrowsAsync<Exception>(() =>
            WriteOnceArchiveHelper.ReadPackageInfoAsync([packageDir], null));

        Assert.Contains("格式错误", exception.Message);
    }

    [Fact]
    public void GetHashFileMap_BuildsNestedTreeAndMapsHash()
    {
        var files = new[]
        {
            new WriteOnceFileInfo("dir/sub/a.txt", "A", 1, fileTime),
            new WriteOnceFileInfo("dir/b.txt", "B", 2, fileTime),
        };

        (TreeDirInfo tree, IDictionary<string, object> map) =
            WriteOnceArchiveHelper.GetHashFileMap(files);

        Assert.Equal(2, tree.SubFileCount);
        Assert.Equal(2, tree.Flatten().Count());
        TreeDirInfo dir = Assert.Single(tree.SubDirs);
        Assert.Equal("dir", dir.Name);
        Assert.Equal(2, dir.SubFileCount);
        TreeDirInfo sub = Assert.Single(dir.SubDirs);
        Assert.Equal("sub", sub.Name);
        var a = Assert.IsType<WriteOnceFile>(map["A"]);
        Assert.Equal("dir/sub/a.txt", a.RelativePath);
    }

    private static string Hash(string text)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
