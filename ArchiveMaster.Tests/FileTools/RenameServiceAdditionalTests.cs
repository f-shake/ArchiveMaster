using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;

namespace ArchiveMaster.Tests.FileTools;

public class RenameServiceAdditionalTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly AppConfig appConfig;

    public RenameServiceAdditionalTests()
    {
        appConfig = TestAppConfig.Create(workspace);
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Theory]
    [InlineData(SearchMode.Equal, "a.txt")]
    [InlineData(SearchMode.EqualWithName, "a")]
    public async Task Initialize_ExactSearchModes_MatchFile(SearchMode mode, string pattern)
    {
        string dir = workspace.Dir("source");
        workspace.WriteText("source/a.txt", "x");
        var service = CreateService(new RenameConfig
        {
            Dir = dir,
            SearchPattern = pattern,
            SearchMode = mode,
            RenameMode = RenameMode.ReplaceExtension,
            ReplacePattern = "dat",
            IncludeSubDirs = false,
        });

        await service.InitializeAsync(CancellationToken.None);

        var file = Assert.Single(service.Files);
        Assert.True(file.IsMatched);
    }

    [Fact]
    public async Task Initialize_EqualWithExtension_MatchesExtensionWithoutDot()
    {
        string dir = workspace.Dir("source");
        workspace.WriteText("source/a.txt", "x");
        var service = CreateService(new RenameConfig
        {
            Dir = dir,
            SearchPattern = "txt",
            SearchMode = SearchMode.EqualWithExtension,
            RenameMode = RenameMode.ReplaceExtension,
            ReplacePattern = "dat",
            IncludeSubDirs = false,
        });

        await service.InitializeAsync(CancellationToken.None);

        Assert.True(Assert.Single(service.Files).IsMatched);
    }

    [Theory]
    [InlineData(RenameMode.RetainMatched, "001")]
    [InlineData(RenameMode.RetainMatchedExtension, "001.jpg")]
    public async Task RetainMatchedModes_KeepMatchedText(RenameMode mode, string expectedName)
    {
        string dir = workspace.Dir("source");
        workspace.WriteText("source/photo-001.jpg", "x");
        var service = CreateService(new RenameConfig
        {
            Dir = dir,
            SearchPattern = @"\d+",
            SearchMode = SearchMode.Regex,
            RenameMode = mode,
            IncludeSubDirs = false,
        });

        await service.InitializeAsync(CancellationToken.None);
        await service.ExecuteAsync(CancellationToken.None);

        Assert.True(File.Exists(Path.Combine(dir, expectedName)));
        Assert.False(File.Exists(Path.Combine(dir, "photo-001.jpg")));
    }

    [Fact]
    public async Task Initialize_TwoFilesWithSameTarget_GetsUniqueName()
    {
        string dir = workspace.Dir("source");
        workspace.WriteText("source/a1.txt", "1");
        workspace.WriteText("source/a2.txt", "2");
        var service = CreateService(new RenameConfig
        {
            Dir = dir,
            SearchPattern = "a",
            SearchMode = SearchMode.Contain,
            RenameMode = RenameMode.ReplaceName,
            ReplacePattern = "same",
            IncludeSubDirs = false,
        });

        await service.InitializeAsync(CancellationToken.None);
        var files = service.Files.Where(p => p.IsMatched).ToList();

        Assert.Equal(2, files.Count);
        Assert.Equal(2, files.Select(p => p.NewName).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Contains(files, p => p.HasUniqueNameProcessed);
        Assert.All(files, p => Assert.StartsWith("same", p.NewName));

        await service.ExecuteAsync(CancellationToken.None);

        Assert.All(files, p => Assert.True(File.Exists(Path.Combine(dir, p.NewName))));
        Assert.False(File.Exists(Path.Combine(dir, "a1.txt")));
        Assert.False(File.Exists(Path.Combine(dir, "a2.txt")));
    }

    [Fact]
    public async Task CsharpMode_ReturnsScriptResult()
    {
        string dir = workspace.Dir("source");
        workspace.WriteText("source/abc.txt", "x");
        var service = CreateService(new RenameConfig
        {
            Dir = dir,
            SearchPattern = "abc",
            SearchMode = SearchMode.Contain,
            RenameMode = RenameMode.Csharp,
            ReplacePattern = "return \"NEW_\" + file.Name;",
            IncludeSubDirs = false,
        });

        await service.InitializeAsync(CancellationToken.None);
        await service.ExecuteAsync(CancellationToken.None);

        Assert.True(File.Exists(Path.Combine(dir, "NEW_abc.txt")));
    }

    [Fact]
    public async Task CsharpMode_ProvidesMatchedVariable()
    {
        string dir = workspace.Dir("source");
        workspace.WriteText("source/photo-001.jpg", "x");
        var service = CreateService(new RenameConfig
        {
            Dir = dir,
            SearchPattern = @"\d+",
            SearchMode = SearchMode.Regex,
            RenameMode = RenameMode.Csharp,
            ReplacePattern = "return \"[\" + (matched ?? \"null\") + \"_\" + file.Name;",
            IncludeSubDirs = false,
        });

        await service.InitializeAsync(CancellationToken.None);
        await service.ExecuteAsync(CancellationToken.None);

        Assert.True(File.Exists(Path.Combine(dir, "[001_photo-001.jpg")));
    }

    [Fact]
    public async Task CsharpMode_NonRegexMatchedVariable_UsesActualMatchedText()
    {
        string dir = workspace.Dir("source");
        workspace.WriteText("source/ABC.txt", "x");
        var service = CreateService(new RenameConfig
        {
            Dir = dir,
            SearchPattern = "abc",
            SearchMode = SearchMode.Contain,
            RenameMode = RenameMode.Csharp,
            IgnoreCase = true,
            ReplacePattern = "return (matched ?? \"null\") + \"_\" + file.Name;",
            IncludeSubDirs = false,
        });

        await service.InitializeAsync(CancellationToken.None);
        await service.ExecuteAsync(CancellationToken.None);

        Assert.True(File.Exists(Path.Combine(dir, "ABC_ABC.txt")));
    }

    [Fact]
    public async Task ManualMapping_NoSeparator_ThrowsFormatException()
    {
        var service = CreateManualService("C:\\some\\path");

        var exception = await Assert.ThrowsAsync<FormatException>(() =>
            service.InitializeAsync(CancellationToken.None));

        Assert.Contains("不包含分隔符", exception.Message);
        Assert.Contains("第1行", exception.Message);
    }

    [Fact]
    public async Task ManualMapping_TooManySeparators_ThrowsFormatException()
    {
        var service = CreateManualService("a\tb\tc");

        var exception = await Assert.ThrowsAsync<FormatException>(() =>
            service.InitializeAsync(CancellationToken.None));

        Assert.Contains("分隔符数量过多", exception.Message);
        Assert.Contains("第1行", exception.Message);
    }

    [Fact]
    public async Task ManualMapping_NonexistentPath_ThrowsFileNotFoundException()
    {
        string missing = workspace.PathOf("missing.txt");
        var service = CreateManualService($"{missing}\tnew.txt");

        var exception = await Assert.ThrowsAsync<FileNotFoundException>(() =>
            service.InitializeAsync(CancellationToken.None));

        Assert.Contains("不存在", exception.Message);
        Assert.Contains(missing, exception.Message);
    }

    [Fact]
    public async Task ManualMapping_Whitespace_ReturnsEmptyList()
    {
        var service = CreateManualService("   ");

        await service.InitializeAsync(CancellationToken.None);

        Assert.Empty(service.Files);
        Assert.Empty(service.GetInitializedFiles());
    }

    [Fact]
    public async Task ManualMapping_TwoLinesWithCrLf_AreParsed()
    {
        string first = workspace.WriteText("source/first-old.txt", "1");
        string second = workspace.WriteText("source/second-old.txt", "2");
        var service = CreateManualService(
            $"{first}\tfirst-new.txt{Environment.NewLine}{second}\tsecond-new.txt".Replace("\r\n", Environment.NewLine));

        await service.InitializeAsync(CancellationToken.None);
        await service.ExecuteAsync(CancellationToken.None);

        Assert.True(File.Exists(Path.Combine(workspace.PathOf("source"), "first-new.txt")));
        Assert.True(File.Exists(Path.Combine(workspace.PathOf("source"), "second-new.txt")));
    }

    private RenameService CreateManualService(string manualMaps)
    {
        return CreateService(new RenameConfig
        {
            Dir = workspace.Dir("source"),
            Manual = true,
            ManualMaps = manualMaps,
            SearchPattern = "unused",
            IncludeSubDirs = false,
        });
    }

    private RenameService CreateService(RenameConfig config)
    {
        return new RenameService(appConfig) { Config = config };
    }
}
