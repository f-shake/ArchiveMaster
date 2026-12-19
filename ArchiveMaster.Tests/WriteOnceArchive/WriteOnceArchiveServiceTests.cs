using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Models;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;
using ArchiveMaster.ViewModels.FileSystem;
using FzLib.IO;

namespace ArchiveMaster.Tests.WriteOnceArchive;

/// <summary>
/// 覆盖打包、重建、验证三个服务的缓存、增量、加密、路径校验与错误处理分支。
/// </summary>
public class WriteOnceArchiveServiceTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly AppConfig appConfig;
    private readonly DateTime fileTime = new(2021, 2, 3, 4, 5, 6, DateTimeKind.Local);

    public WriteOnceArchiveServiceTests()
    {
        appConfig = TestAppConfig.Create(workspace);
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    #region 打包

    [Fact]
    public async Task Packing_InitializeAndExecute_PacksFilesIntoCapacityLimitedPackages()
    {
        string source = workspace.Dir("source");
        workspace.WriteBytes("source/a.bin", CreateBytes(400 * 1024, 1));
        workspace.WriteBytes("source/b.bin", CreateBytes(400 * 1024, 2));
        workspace.WriteBytes("source/c.bin", CreateBytes(400 * 1024, 3));
        string target = workspace.Dir("target");
        var service = new PackingService(appConfig)
        {
            Config = new PackingConfig
            {
                SourceDir = source,
                TargetDir = target,
                PackingType = PackingType.Copy,
                PackageSizeMB = 1,
            },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, service.Packages.Packages.Count);
        Assert.Empty(service.Packages.OutOfSizeFiles);
        Assert.Equal(3, service.Packages.Packages.Sum(p => p.Files.Count));
        Assert.All(service.Packages.Packages, package =>
        {
            Assert.True(package.IsChecked);
            Assert.True(package.TotalLength <= 1024 * 1024);
            Assert.Equal(package.Files.Sum(f => f.Length), package.TotalLength);
            Assert.All(package.Files, file => Assert.Matches("^[0-9A-F]{64}$", file.Hash));
        });
        Assert.Equal(new[] { 1, 2 },
            service.Packages.Packages.Select(p => p.Index).OrderBy(i => i).ToArray());
        Assert.True(File.Exists(service.Config.HashCacheFile));
        Assert.Equal(3, File.ReadAllLines(service.Config.HashCacheFile).Length);

        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        WriteOncePackageInfo rootInfo =
            await WriteOnceArchiveHelper.ReadPackageInfoAsync([target], null);
        Assert.Equal(3, rootInfo.AllFiles.Count);
        Assert.Equal(3, rootInfo.Hashes.Count);
        Assert.Equal(3 * 400 * 1024, rootInfo.TotalLength);
        foreach (WriteOncePackage package in service.Packages.Packages)
        {
            string packageDir = Path.Combine(target, package.Index.ToString());
            Assert.True(File.Exists(Path.Combine(packageDir, WriteOnceArchiveParameters.PackageInfoFileName)));
            Assert.All(package.Files, file =>
                Assert.True(File.Exists(Path.Combine(packageDir, file.Hash))));
        }
    }

    [Fact]
    public async Task Packing_FileLargerThanPackage_IsReportedAsOutOfSize()
    {
        string source = workspace.Dir("source");
        workspace.WriteBytes("source/big.bin", CreateBytes(2 * 1024 * 1024, 1));
        workspace.WriteText("source/small.txt", "tiny");
        string target = workspace.Dir("target");
        var service = new PackingService(appConfig)
        {
            Config = new PackingConfig
            {
                SourceDir = source,
                TargetDir = target,
                PackingType = PackingType.Copy,
                PackageSizeMB = 1,
            },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);

        WriteOnceFile outOfSize = Assert.Single(service.Packages.OutOfSizeFiles);
        Assert.Equal("big.bin", outOfSize.Name);
        WriteOncePackage package = Assert.Single(service.Packages.Packages);
        WriteOnceFile packaged = Assert.Single(package.Files);
        Assert.Equal("small.txt", packaged.Name);

        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        WriteOncePackageInfo rootInfo =
            await WriteOnceArchiveHelper.ReadPackageInfoAsync([target], null);
        Assert.Equal(2, rootInfo.AllFiles.Count);
        Assert.Single(rootInfo.Hashes);
        Assert.Equal(4, rootInfo.TotalLength);
    }

    [Fact]
    public async Task Packing_HashCache_RecomputesWhenLengthDiffersAndSkipsCorruptLines()
    {
        string source = workspace.Dir("source");
        string sourceFile = workspace.WriteText("source/a.txt", "real");
        string realHash = Hash("real");
        string target = workspace.Dir("target");
        var config = new PackingConfig
        {
            SourceDir = source,
            TargetDir = target,
            PackingType = PackingType.Copy,
            PackageSizeMB = 1,
        };
        long length = new FileInfo(sourceFile).Length;
        long ticks = new FileInfo(sourceFile).LastWriteTime.Ticks;
        await File.WriteAllTextAsync(config.HashCacheFile,
            $"{new string('A', 64)}\t{length + 1}\t{ticks}\ta.txt{Environment.NewLine}garbage{Environment.NewLine}",
            TestContext.Current.CancellationToken);
        var service = new PackingService(appConfig) { Config = config };

        await service.InitializeAsync(TestContext.Current.CancellationToken);

        WriteOnceFile packaged = Assert.Single(Assert.Single(service.Packages.Packages).Files);
        Assert.Equal(realHash, packaged.Hash);
    }

    [Fact]
    public async Task Packing_PreviousPackageHashes_AreSkipped()
    {
        workspace.WriteText("source/a.txt", "A");
        workspace.WriteText("source/b.txt", "B");
        string hashA = Hash("A");
        string hashB = Hash("B");
        string target = workspace.Dir("target");
        string previousPackage = workspace.WriteText("previous.wpk", JsonSerializer.Serialize(
            new WriteOncePackageInfo([], 0, fileTime, [hashA], new FileFilterRule())));
        var service = new PackingService(appConfig)
        {
            Config = new PackingConfig
            {
                SourceDir = workspace.Dir("source"),
                TargetDir = target,
                PackingType = PackingType.Copy,
                PackageSizeMB = 1,
                PreviousPackageInfoFiles = previousPackage,
            },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);

        WriteOnceFile packaged = Assert.Single(
            Assert.Single(service.Packages.Packages).Files);
        Assert.Equal(hashB, packaged.Hash);

        await service.ExecuteAsync(TestContext.Current.CancellationToken);
        WriteOncePackageInfo rootInfo =
            await WriteOnceArchiveHelper.ReadPackageInfoAsync([target], null);
        Assert.Equal(2, rootInfo.AllFiles.Count);
        Assert.Equal(hashB, Assert.Single(rootInfo.Hashes));
    }

    [Fact]
    public async Task Packing_DuplicateContent_IsListedTwiceButPackagedOnce()
    {
        workspace.WriteText("source/a.txt", "dup");
        workspace.WriteText("source/b.txt", "dup");
        string target = workspace.Dir("target");
        var service = new PackingService(appConfig)
        {
            Config = new PackingConfig
            {
                SourceDir = workspace.Dir("source"),
                TargetDir = target,
                PackingType = PackingType.Copy,
                PackageSizeMB = 1,
            },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);

        Assert.Single(Assert.Single(service.Packages.Packages).Files);

        await service.ExecuteAsync(TestContext.Current.CancellationToken);
        WriteOncePackageInfo rootInfo =
            await WriteOnceArchiveHelper.ReadPackageInfoAsync([target], null);
        Assert.Equal(2, rootInfo.AllFiles.Count);
        Assert.Single(rootInfo.Hashes);
    }

    #endregion

    #region 重建

    [Fact]
    public async Task Rebuild_CheckOnly_VerifiesHashWithoutWritingFiles()
    {
        string package = await CreatePackage("package", fileTime, ("a.txt", "hello", fileTime));
        string target = workspace.Dir("target");
        var service = new RebuildService(appConfig)
        {
            Config = new RebuildConfig
            {
                SourceDirs = package,
                TargetDir = target,
                CheckOnly = true,
            },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);
        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        WriteOnceFile file = Assert.Single(service.MatchedFiles);
        Assert.Equal(ProcessStatus.Success, file.Status);
        Assert.Empty(Directory.EnumerateFiles(target, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Rebuild_CheckOnly_WithExistingTarget_StillVerifiesHash()
    {
        string package = await CreatePackage("package", fileTime, ("a.txt", "new", fileTime));
        string target = workspace.Dir("target");
        workspace.WriteText("target/a.txt", "old");
        var service = new RebuildService(appConfig)
        {
            Config = new RebuildConfig
            {
                SourceDirs = package,
                TargetDir = target,
                CheckOnly = true,
            },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);
        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        WriteOnceFile file = Assert.Single(service.MatchedFiles);
        Assert.Equal(ProcessStatus.Success, file.Status);
        Assert.Equal("old", await File.ReadAllTextAsync(Path.Combine(target, "a.txt"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Rebuild_CheckOnly_WithExistingTarget_DoesNotDeleteIt()
    {
        string package = await CreatePackage("package", fileTime, ("a.txt", "new", fileTime));
        string target = workspace.Dir("target");
        workspace.WriteText("target/a.txt", "old");
        var service = new RebuildService(appConfig)
        {
            Config = new RebuildConfig
            {
                SourceDirs = package,
                TargetDir = target,
                CheckOnly = true,
                SkipIfExisted = false,
            },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);
        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        string targetFile = Path.Combine(target, "a.txt");
        Assert.True(File.Exists(targetFile));
        Assert.Equal("old", await File.ReadAllTextAsync(targetFile, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Rebuild_HashMismatch_ReportsError()
    {
        string package = await CreatePackage("package", fileTime, ("a.txt", "good", fileTime));
        string target = workspace.Dir("target");
        var service = new RebuildService(appConfig)
        {
            Config = new RebuildConfig
            {
                SourceDirs = package,
                TargetDir = target,
            },
        };
        await service.InitializeAsync(TestContext.Current.CancellationToken);
        WriteOnceFile file = Assert.Single(service.MatchedFiles);
        await File.WriteAllTextAsync(file.PhysicalFile, "bad!", TestContext.Current.CancellationToken);

        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        Assert.Equal(ProcessStatus.Error, file.Status);
        Assert.Contains("Hash", file.Message);
        Assert.Equal("bad!", await File.ReadAllTextAsync(Path.Combine(target, "a.txt"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Rebuild_SkipIfExisted_SkipsExistingTarget()
    {
        string package = await CreatePackage("package", fileTime, ("a.txt", "new", fileTime));
        string target = workspace.Dir("target");
        workspace.WriteText("target/a.txt", "old");
        var service = new RebuildService(appConfig)
        {
            Config = new RebuildConfig
            {
                SourceDirs = package,
                TargetDir = target,
                SkipIfExisted = true,
            },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);
        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        WriteOnceFile file = Assert.Single(service.MatchedFiles);
        Assert.Equal(ProcessStatus.Skip, file.Status);
        Assert.Equal("old", await File.ReadAllTextAsync(Path.Combine(target, "a.txt"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Rebuild_SkipIfExistedFalse_OverwritesExistingTarget()
    {
        string package = await CreatePackage("package", fileTime, ("a.txt", "new", fileTime));
        string target = workspace.Dir("target");
        workspace.WriteText("target/a.txt", "old");
        var service = new RebuildService(appConfig)
        {
            Config = new RebuildConfig
            {
                SourceDirs = package,
                TargetDir = target,
                SkipIfExisted = false,
            },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);
        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        WriteOnceFile file = Assert.Single(service.MatchedFiles);
        Assert.Equal(ProcessStatus.Success, file.Status);
        Assert.Equal("new", await File.ReadAllTextAsync(Path.Combine(target, "a.txt"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Rebuild_PathTraversalInPackageInfo_IsRejected()
    {
        string package = await CreatePackage("package", fileTime, ("../escape.txt", "evil", fileTime));
        string target = workspace.Dir("target");
        var service = new RebuildService(appConfig)
        {
            Config = new RebuildConfig
            {
                SourceDirs = package,
                TargetDir = target,
            },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);
        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        WriteOnceFile file = Assert.Single(service.MatchedFiles);
        Assert.Equal(ProcessStatus.Error, file.Status);
        Assert.Contains("超出目标目录", file.Message);
        Assert.False(File.Exists(workspace.PathOf("escape.txt")));
    }

    [Fact]
    public async Task Rebuild_AbsolutePathInPackageInfo_IsRejected()
    {
        string absolute = workspace.PathOf("absolute-escape.txt");
        string package = await CreatePackage("package", fileTime, (absolute, "evil", fileTime));
        string target = workspace.Dir("target");
        var service = new RebuildService(appConfig)
        {
            Config = new RebuildConfig
            {
                SourceDirs = package,
                TargetDir = target,
            },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);
        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        WriteOnceFile file = Assert.Single(service.MatchedFiles);
        Assert.Equal(ProcessStatus.Error, file.Status);
        Assert.Contains("绝对路径", file.Message);
        Assert.False(File.Exists(absolute));
    }

    [Fact]
    public async Task Rebuild_EncryptedPackage_RestoresPlaintext()
    {
        string package = await PackEncryptedSourceAsync("enc-restore-source", "top secret", "pw");
        string restored = workspace.Dir("restored");
        var service = new RebuildService(appConfig)
        {
            Config = new RebuildConfig
            {
                SourceDirs = package,
                TargetDir = restored,
                Password = "pw",
            },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);
        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        WriteOnceFile file = Assert.Single(service.MatchedFiles);
        Assert.True(file.IsEncrypted);
        Assert.Equal(ProcessStatus.Success, file.Status);
        Assert.Equal("top secret",
            await File.ReadAllTextAsync(Path.Combine(restored, "a.txt"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Rebuild_EncryptedPackageWithoutPassword_Throws()
    {
        string package = await PackEncryptedSourceAsync("enc-no-password-source", "secret", "pw");
        var service = new RebuildService(appConfig)
        {
            Config = new RebuildConfig
            {
                SourceDirs = package,
                TargetDir = workspace.Dir("restored"),
            },
        };
        await service.InitializeAsync(TestContext.Current.CancellationToken);

        var exception = await Assert.ThrowsAsync<Exception>(() =>
            service.ExecuteAsync(TestContext.Current.CancellationToken));

        Assert.Contains("部分文件被加密", exception.Message);
    }

    #endregion

    #region 验证

    [Fact]
    public async Task Verify_InitializeAndExecute_ReportsCountsAndVerifiesHashes()
    {
        string package = await CreatePackage("package", fileTime, ("a.txt", "alpha", fileTime),
            ("b.txt", "beta", fileTime));
        var service = new VerifyService(appConfig)
        {
            Config = new VerifyConfig { PackageDir = package },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, service.Files.Count);
        Assert.Equal(2, service.Report.TotalFiles.Count);
        Assert.Equal(2, service.Report.FoundPhysicalFiles.Count);
        Assert.Equal(9, service.Report.FoundPhysicalFiles.TotalLength);
        Assert.Equal(0, service.Report.LostFiles.Count);
        Assert.Equal(0, service.Report.UnreferencedFiles.Count);
        Assert.All(service.Files, file => Assert.Equal(ProcessStatus.Ready, file.Status));
        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        Assert.All(service.Files, file => Assert.Equal(ProcessStatus.Success, file.Status));
        Assert.All(service.Files, file => Assert.NotNull(file.ReadTimeCostSecond));
        Assert.NotNull(service.Report.TotalReadTimeCostSecond);
        Assert.True(service.Report.TotalReadTimeCostSecond >= 0);
    }

    [Fact]
    public async Task Verify_HashMismatch_SetsErrorFlag()
    {
        string package = await CreatePackage("package", fileTime, ("a.txt", "alpha", fileTime),
            ("b.txt", "beta", fileTime));
        var service = new VerifyService(appConfig)
        {
            Config = new VerifyConfig { PackageDir = package },
        };
        await service.InitializeAsync(TestContext.Current.CancellationToken);
        WriteOnceFile a = service.Files.Single(file => file.RelativePath == "a.txt");
        await File.WriteAllTextAsync(a.PhysicalFile, "BAD!!", TestContext.Current.CancellationToken);

        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        Assert.True(a.ErrorHashNotMatched);
        Assert.Equal(ProcessStatus.Error, a.Status);
        Assert.Contains("不一致", a.Message);
        Assert.Equal(ProcessStatus.Success,
            service.Files.Single(file => file.RelativePath == "b.txt").Status);
    }

    [Fact]
    public async Task Verify_MissingPhysicalFile_IsReportedAsLost()
    {
        string package = await CreatePackage("package", fileTime, ("a.txt", "alpha", fileTime),
            ("b.txt", "beta", fileTime));
        File.Delete(Path.Combine(package, Hash("alpha")));
        var service = new VerifyService(appConfig)
        {
            Config = new VerifyConfig { PackageDir = package },
        };

        await service.InitializeAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, service.Report.LostFiles.Count);
        Assert.Equal(1, service.Report.FoundPhysicalFiles.Count);
        WriteOnceFile lost = service.Files.Single(file => file.ErrorNoPhysicalFile);
        Assert.Equal(ProcessStatus.Error, lost.Status);
        Assert.Equal(ProcessStatus.Ready,
            service.Files.Single(file => !file.ErrorNoPhysicalFile).Status);

        await service.ExecuteAsync(TestContext.Current.CancellationToken);

        Assert.Equal(ProcessStatus.Error, lost.Status);
        Assert.Equal(ProcessStatus.Success,
            service.Files.Single(file => !file.ErrorNoPhysicalFile).Status);
    }

    [Fact]
    public async Task Verify_EncryptedPackage_RequiresPasswordAndHandlesCorruptFileThenSucceeds()
    {
        string package = await PackEncryptedSourceAsync("enc-verify-source", "secret", "pw");
        var config = new VerifyConfig { PackageDir = package };
        var service = new VerifyService(appConfig) { Config = config };
        await service.InitializeAsync(TestContext.Current.CancellationToken);
        WriteOnceFile encrypted = Assert.Single(service.Files);
        Assert.True(encrypted.IsEncrypted);

        var noPasswordException = await Assert.ThrowsAsync<Exception>(() =>
            service.ExecuteAsync(TestContext.Current.CancellationToken));
        Assert.Contains("部分文件被加密", noPasswordException.Message);

        byte[] original = await File.ReadAllBytesAsync(encrypted.PhysicalFile, TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(encrypted.PhysicalFile, new byte[17], TestContext.Current.CancellationToken);
        config.Password = "pw";
        await service.ExecuteAsync(TestContext.Current.CancellationToken);
        Assert.True(encrypted.ErrorFileReadFailed);
        Assert.Equal(ProcessStatus.Error, encrypted.Status);

        await File.WriteAllBytesAsync(encrypted.PhysicalFile, original, TestContext.Current.CancellationToken);
        await service.InitializeAsync(TestContext.Current.CancellationToken);
        await service.ExecuteAsync(TestContext.Current.CancellationToken);
        Assert.Equal(ProcessStatus.Success, Assert.Single(service.Files).Status);
    }

    #endregion

    private async Task<string> CreatePackage(string relativeDir, DateTime packageTime,
        params (string RelativePath, string Content, DateTime Time)[] files)
    {
        string packageDir = workspace.Dir(relativeDir);
        var allFiles = new List<WriteOnceFileInfo>();
        var hashes = new List<string>();
        foreach ((string relativePath, string content, DateTime time) in files)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(content);
            string hash = Hash(content);
            await File.WriteAllBytesAsync(Path.Combine(packageDir, hash), bytes, TestContext.Current.CancellationToken);
            allFiles.Add(new WriteOnceFileInfo(relativePath, hash, bytes.Length, time));
            if (!hashes.Contains(hash))
            {
                hashes.Add(hash);
            }
        }

        WritePackageInfo(packageDir, packageTime, allFiles, hashes);
        return packageDir;
    }

    private void WritePackageInfo(string packageDir, DateTime packageTime,
        List<WriteOnceFileInfo> allFiles, List<string> hashes)
    {
        var info = new WriteOncePackageInfo(allFiles, allFiles.Sum(file => file.Length), packageTime,
            hashes, new FileFilterRule());
        File.WriteAllText(Path.Combine(packageDir, WriteOnceArchiveParameters.PackageInfoFileName),
            JsonSerializer.Serialize(info));
    }

    private async Task<string> PackEncryptedSourceAsync(string sourceDirName, string content,
        string password)
    {
        string source = workspace.Dir(sourceDirName);
        workspace.WriteText($"{sourceDirName}/a.txt", content);
        string target = workspace.Dir(sourceDirName + "-package");
        var packing = new PackingService(appConfig)
        {
            Config = new PackingConfig
            {
                SourceDir = source,
                TargetDir = target,
                PackingType = PackingType.Copy,
                PackageSizeMB = 1,
                Password = password,
            },
        };
        await packing.InitializeAsync(TestContext.Current.CancellationToken);
        await packing.ExecuteAsync(TestContext.Current.CancellationToken);
        return Path.Combine(target, "1");
    }

    private static byte[] CreateBytes(int length, byte value)
    {
        byte[] bytes = new byte[length];
        Array.Fill(bytes, value);
        return bytes;
    }

    private static string Hash(string text)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
