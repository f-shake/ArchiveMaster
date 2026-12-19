using ArchiveMaster.Cli;
using ArchiveMaster.Configs;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels.FileSystem;

namespace ArchiveMaster.Tests.Cli;

public class PathGuardTests
{
    [Fact]
    public void Create_WithoutRoots_IsEmptyAndAllowsAnyPath()
    {
        using var workspace = new TempWorkspace();
        string outside = Path.Combine(workspace.Root, "outside");

        PathGuard guard = PathGuard.Create(null);

        Assert.True(guard.IsEmpty);
        guard.EnsureAllowed(outside);
        guard.ValidateConfig(new PathConfig { Dir = outside });
        guard.ValidateItems([new SimpleFileInfo { Path = outside }]);
    }

    [Fact]
    public void EnsureAllowed_AllowsRootItselfAndDescendants()
    {
        using var workspace = new TempWorkspace();
        string file = workspace.WriteText("sub/file.txt", "x");

        PathGuard guard = PathGuard.Create([workspace.Root]);

        guard.EnsureAllowed(workspace.Root);
        guard.EnsureAllowed(workspace.Root + Path.DirectorySeparatorChar);
        guard.EnsureAllowed(file);
    }

    [Fact]
    public void EnsureAllowed_WithTrailingSeparatorInRoot_AllowsDescendants()
    {
        using var workspace = new TempWorkspace();
        string file = workspace.WriteText("file.txt", "x");

        PathGuard guard = PathGuard.Create([workspace.Root + Path.DirectorySeparatorChar]);

        guard.EnsureAllowed(file);
    }

    [Fact]
    public void EnsureAllowed_SiblingSharingRootPrefix_IsRejected()
    {
        using var workspace = new TempWorkspace();
        PathGuard guard = PathGuard.Create([workspace.Root]);
        string sibling = workspace.Root + "-sibling";

        CliException ex = Assert.Throws<CliException>(() => guard.EnsureAllowed(sibling));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("路径不在允许范围内", ex.Message);
        Assert.Contains(workspace.Root, ex.Message);
    }

    [Fact]
    public void EnsureAllowed_PathOutsideRoot_IsRejected()
    {
        using var workspace = new TempWorkspace();
        string outside = Path.Combine(Path.GetDirectoryName(workspace.Root)!, "other-workspace");
        PathGuard guard = PathGuard.Create([workspace.Root]);

        CliException ex = Assert.Throws<CliException>(() => guard.EnsureAllowed(outside));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("路径不在允许范围内", ex.Message);
    }

    [Fact]
    public void ValidateConfig_RecursesIntoNestedObjectsAndCollections()
    {
        using var workspace = new TempWorkspace();
        string inside = workspace.Dir("inside");
        string outside = Path.Combine(Path.GetDirectoryName(workspace.Root)!, "outside");
        PathGuard guard = PathGuard.Create([workspace.Root]);

        CliException nested = Assert.Throws<CliException>(() =>
            guard.ValidateConfig(new PathConfig
            {
                Dir = inside,
                Inner = new PathInner { SubDir = outside },
            }));
        CliException collection = Assert.Throws<CliException>(() =>
            guard.ValidateConfig(new PathConfig
            {
                Dir = inside,
                MoreDirs = [inside, outside],
            }));

        Assert.Contains("路径不在允许范围内", nested.Message);
        Assert.Contains("路径不在允许范围内", collection.Message);
    }

    [Fact]
    public void ValidateConfig_AllowsNestedAndCollectionPathsInsideRoot()
    {
        using var workspace = new TempWorkspace();
        string inside = workspace.Dir("inside");
        string inside2 = workspace.Dir("inside2");
        PathGuard guard = PathGuard.Create([workspace.Root]);

        guard.ValidateConfig(new PathConfig
        {
            Dir = inside,
            Inner = new PathInner { SubDir = inside2 },
            MoreDirs = [inside, inside2],
        });
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("|")]
    [InlineData(";")]
    public void ValidateConfig_SplitsMultiValuePathsAndRejectsAnyOutsidePart(string separator)
    {
        using var workspace = new TempWorkspace();
        string inside = workspace.Dir("inside");
        string outside = Path.Combine(Path.GetDirectoryName(workspace.Root)!, "outside");
        PathGuard guard = PathGuard.Create([workspace.Root]);

        guard.ValidateConfig(new PathConfig { Dir = string.Join(separator, inside, inside) });
        CliException ex = Assert.Throws<CliException>(() =>
            guard.ValidateConfig(new PathConfig { Dir = string.Join(separator, inside, outside) }));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("路径不在允许范围内", ex.Message);
    }

    [Fact]
    public void ValidateConfig_TrimsWhitespaceAndQuotesAroundPath()
    {
        using var workspace = new TempWorkspace();
        string inside = workspace.Dir("inside");
        PathGuard guard = PathGuard.Create([workspace.Root]);

        guard.ValidateConfig(new PathConfig { Dir = $"  \"{inside}\"  " });
    }

    [Fact]
    public void ValidateConfig_IgnoresNonPathValuesAndSecurePassword()
    {
        using var workspace = new TempWorkspace();
        PathGuard guard = PathGuard.Create([workspace.Root]);

        guard.ValidateConfig(new PathConfig
        {
            Dir = null,
            Number = 7,
            Flag = true,
            Moment = new DateTime(2026, 1, 2, 3, 4, 5),
            Password = new SecurePassword { Password = "abc/123\\def" },
            Pattern = "*.jpg",
        });
    }

    [Fact]
    public void ValidateConfig_RelativeExistingDirectory_IsResolvedAgainstCurrentDirectory()
    {
        using var workspace = new TempWorkspace();
        string input = workspace.Dir("input");
        using var cwd = new CurrentDirectoryScope(workspace.Root);
        PathGuard guard = PathGuard.Create([workspace.Root]);

        guard.ValidateConfig(new PathConfig { Dir = "input" });
        CliException ex = Assert.Throws<CliException>(() =>
            guard.ValidateConfig(new PathConfig { Dir = ".." + Path.DirectorySeparatorChar + "outside" }));

        Assert.True(Directory.Exists(input));
        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("路径不在允许范围内", ex.Message);
    }

    [Fact]
    public void ValidateItems_AllowsAbsoluteAndRelativePathsInsideRoot()
    {
        using var workspace = new TempWorkspace();
        string file = workspace.WriteText("inside.txt", "x");
        using var cwd = new CurrentDirectoryScope(workspace.Root);
        PathGuard guard = PathGuard.Create([workspace.Root]);

        guard.ValidateItems([
            new SimpleFileInfo { Path = file },
            new SimpleFileInfo { Path = "inside.txt" },
        ]);
    }

    [Fact]
    public void ValidateItems_RejectsRelativePathLeadingOutsideRoot()
    {
        using var workspace = new TempWorkspace();
        using var cwd = new CurrentDirectoryScope(workspace.Root);
        PathGuard guard = PathGuard.Create([workspace.Root]);

        CliException ex = Assert.Throws<CliException>(() =>
            guard.ValidateItems([new SimpleFileInfo { Path = "../outside.txt" }]));

        Assert.Equal(2, ex.ExitCode);
        Assert.Contains("路径不在允许范围内", ex.Message);
    }

    [Fact]
    public void ValidateItems_NullCollectionAndBlankPaths_AreIgnored()
    {
        using var workspace = new TempWorkspace();
        PathGuard guard = PathGuard.Create([workspace.Root]);

        guard.ValidateItems(null);
        guard.ValidateItems([null, new SimpleFileInfo { Path = null }, new SimpleFileInfo { Path = "  " }]);
    }

    [Fact]
    public void Create_WithFilesystemRoot_AllowsWorkspacePath()
    {
        using var workspace = new TempWorkspace();
        string fsRoot = Path.GetPathRoot(workspace.Root)!;
        PathGuard guard = PathGuard.Create([fsRoot]);

        guard.EnsureAllowed(workspace.Root);
    }

    private sealed class PathConfig : ConfigBase
    {
        public string Dir { get; set; }

        public PathInner Inner { get; set; }

        public List<string> MoreDirs { get; set; } = [];

        public SecurePassword Password { get; set; }

        public string Pattern { get; set; }

        public int Number { get; set; }

        public bool Flag { get; set; }

        public DateTime Moment { get; set; }

        public override void Check()
        {
        }
    }

    private sealed class PathInner
    {
        public string SubDir { get; set; }
    }
}
