using ArchiveMaster.Cli;
using ArchiveMaster.Tests.Infrastructure;

namespace ArchiveMaster.Tests.Cli;

public class ProfileLockTests
{
    [Fact]
    public void Acquire_CreatesDirectoryAndLockFile()
    {
        using var workspace = new TempWorkspace();
        string profile = workspace.PathOf("nested", "profile");

        using (ProfileLock.Acquire(profile))
        {
            Assert.True(Directory.Exists(profile));
            Assert.True(File.Exists(Path.Combine(profile, ".am.lock")));
        }
    }

    [Fact]
    public void Acquire_WhileHeld_ThrowsCliExceptionWithExitCode2()
    {
        using var workspace = new TempWorkspace();
        string profile = workspace.Dir("profile");
        using ProfileLock held = ProfileLock.Acquire(profile);

        CliException ex = Assert.Throws<CliException>(() => ProfileLock.Acquire(profile));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("另一个 am 进程正在使用", ex.Message);
        Assert.Contains(profile, ex.Message);
    }

    [Fact]
    public void Dispose_KeepsLockFileAndAllowsReacquire()
    {
        using var workspace = new TempWorkspace();
        string profile = workspace.Dir("profile");
        string lockPath = Path.Combine(profile, ".am.lock");

        ProfileLock first = ProfileLock.Acquire(profile);
        first.Dispose();
        first.Dispose();

        // 锁文件故意保留，避免 Unix 上 unlink 后竞态
        Assert.True(File.Exists(lockPath));
        using ProfileLock second = ProfileLock.Acquire(profile);
        Assert.True(File.Exists(lockPath));
    }

    [Fact]
    public void Acquire_NullProfile_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => ProfileLock.Acquire(null));
    }

    [Fact]
    public void Acquire_WhitespaceProfile_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => ProfileLock.Acquire("   "));
    }

    [Fact]
    public void Acquire_ProfilePathIsFile_ReportsCreationFailureInsteadOfLockContention()
    {
        using var workspace = new TempWorkspace();
        string profile = workspace.WriteText("profile-is-file", "x");

        CliException ex = Assert.Throws<CliException>(() => ProfileLock.Acquire(profile));

        Assert.Equal(2, ex.ExitCode);
        Assert.DoesNotContain("另一个 am 进程正在使用", ex.Message);
    }
}
