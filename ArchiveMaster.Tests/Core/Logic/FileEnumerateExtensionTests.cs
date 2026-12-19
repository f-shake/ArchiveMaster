using ArchiveMaster.Helpers;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels.FileSystem;
using FzLib.IO;

namespace ArchiveMaster.Tests.Core.Logic;

public class FileEnumerateExtensionTests : IDisposable
{
    private readonly TempWorkspace workspace = new();

    public void Dispose()
    {
        workspace.Dispose();
    }

    [Fact]
    public void GetEnumerationOptions_DefaultsAndOverrides()
    {
        EnumerationOptions defaults = FileEnumerateExtension.GetEnumerationOptions();

        Assert.True(defaults.IgnoreInaccessible);
        Assert.Equal((FileAttributes)0, defaults.AttributesToSkip);
        Assert.True(defaults.RecurseSubdirectories);
        Assert.Equal(MatchCasing.PlatformDefault, defaults.MatchCasing);

        EnumerationOptions shallow = FileEnumerateExtension.GetEnumerationOptions(false, MatchCasing.CaseSensitive);
        Assert.False(shallow.RecurseSubdirectories);
        Assert.Equal(MatchCasing.CaseSensitive, shallow.MatchCasing);
    }

    [Fact]
    public void GetCheckedAndSetChecked_WorkForSimpleAndTreeItems()
    {
        var simple = new SimpleFileInfo { IsChecked = true };
        Assert.True(simple.GetChecked());
        simple.SetChecked(false);
        Assert.False(simple.GetChecked());
        Assert.False(simple.IsChecked);

        var tree = new TreeDirInfo();
        tree.SetChecked(true);
        Assert.True(tree.GetChecked());
        Assert.True(tree.IsTreeItemChecked);
        tree.SetChecked(false);
        Assert.False(tree.GetChecked());
        Assert.False(tree.IsTreeItemChecked);
    }

    [Fact]
    public void CheckedOnly_FiltersBothSimpleAndTreeFiles()
    {
        var items = new SimpleFileInfo[]
        {
            new() { Name = "a", IsChecked = true },
            new() { Name = "b", IsChecked = false },
            new TreeDirInfo { Name = "c", IsTreeItemChecked = true },
            new TreeDirInfo { Name = "d", IsTreeItemChecked = null },
        };

        Assert.Equal(["a", "c"], items.CheckedOnly().Select(p => p.Name));
    }

    [Fact]
    public void ApplyFilter_SkipRecycleBin_CanBeDisabled()
    {
        string[] items =
        [
            workspace.PathOf("a.txt"),
            workspace.PathOf("$RECYCLE.BIN", "b.txt"),
        ];

        Assert.Single(items.ApplyFilter(CancellationToken.None));
        Assert.Equal(2, items.ApplyFilter(CancellationToken.None, skipRecycleBin: false).Count());
    }

    [Fact]
    public void ApplyFilter_DisabledFilter_YieldsEverythingButStillSkipsRecycleBin()
    {
        var rule = new FileFilterRule { IsEnabled = false };
        string[] items =
        [
            workspace.PathOf("Thumbs.db"),
            workspace.PathOf("a.txt"),
            workspace.PathOf("$RECYCLE.BIN", "b.txt"),
        ];

        string[] result = items.ApplyFilter(CancellationToken.None, rule).ToArray();

        Assert.Equal([workspace.PathOf("Thumbs.db"), workspace.PathOf("a.txt")], result);
    }

    [Fact]
    public void ApplyFilter_EnabledFilter_MatchesStringsFileInfosAndSimpleFileInfos()
    {
        var rule = new FileFilterRule { IncludeFiles = "*.txt" };
        string txt = workspace.WriteText("a.txt", "x");
        string log = workspace.WriteText("b.log", "x");

        Assert.Equal([txt], new[] { txt, log }.ApplyFilter(CancellationToken.None, rule));
        Assert.Equal(["a.txt"],
            new[] { new FileInfo(txt), new FileInfo(log) }
                .ApplyFilter(CancellationToken.None, rule)
                .Select(p => p.Name));
        SimpleFileInfo simpleTxt = new() { Name = "a.txt", Path = txt };
        SimpleFileInfo simpleLog = new() { Name = "b.log", Path = log };
        Assert.Equal([simpleTxt],
            new[] { simpleTxt, simpleLog }.ApplyFilter(CancellationToken.None, rule));
    }

    [Fact]
    public void ApplyFilter_DefaultRule_ExcludesDefaultExcludedFiles()
    {
        string[] items =
        [
            workspace.PathOf("Thumbs.db"),
            workspace.PathOf("desktop.ini"),
            workspace.PathOf("a.txt"),
        ];

        Assert.Equal([workspace.PathOf("a.txt")],
            items.ApplyFilter(CancellationToken.None, new FileFilterRule()));
    }

    [Fact]
    public void ApplyFilter_UnsupportedItemType_ThrowsNotSupportedException()
    {
        int[] items = [1, 2];

        Assert.Throws<NotSupportedException>(() => items.ApplyFilter(CancellationToken.None).ToList());
    }

    [Fact]
    public void ApplyFilter_ChecksCancellationBetweenItems()
    {
        string[] items = [workspace.PathOf("a.txt"), workspace.PathOf("b.txt")];
        using var cts = new CancellationTokenSource();
        using IEnumerator<string> enumerator = items.ApplyFilter(cts.Token).GetEnumerator();

        Assert.True(enumerator.MoveNext());
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() => enumerator.MoveNext());
    }

    [Fact]
    public void EnumerateSimpleFileInfos_RecursesAndSkipsRecycleBin()
    {
        string root = workspace.Dir("root");
        workspace.WriteText(Path.Combine("root", "a.txt"), "x");
        workspace.WriteText(Path.Combine("root", "sub", "b.txt"), "yy");
        workspace.WriteText(Path.Combine("root", "$RECYCLE.BIN", "c.txt"), "x");
        var directory = new DirectoryInfo(root);

        var infos = directory.GetSimpleFileInfos();

        Assert.Equal(2, infos.Count);
        Assert.Equal(["a.txt", "b.txt"], infos.Select(p => p.Name).Order());
        var nested = Assert.Single(infos, p => p.Name == "b.txt");
        Assert.Equal(Path.Combine("sub", "b.txt"), nested.RelativePath);
        Assert.Equal(2, nested.Length);
        Assert.Equal(root, nested.TopDirectory);
    }

    [Fact]
    public void EnumerateSimpleFileInfos_HonorsCancellation()
    {
        string root = workspace.Dir("root");
        workspace.WriteText(Path.Combine("root", "a.txt"), "x");
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(
            () => new DirectoryInfo(root).EnumerateSimpleFileInfos(cts.Token).ToList());
    }
}
