using ArchiveMaster.Helpers;
using ArchiveMaster.Models;
using ArchiveMaster.Tests.Infrastructure;

namespace ArchiveMaster.Tests.PhotoTagging;

public class TagFileHelperTests : IDisposable
{
    private readonly TempWorkspace workspace = new();

    public void Dispose()
    {
        workspace.Dispose();
    }

    [Fact]
    public async Task WritePhotoTagCollectionAsync_WritesChineseIndentedJsonAndCleansTempFile()
    {
        string path = workspace.PathOf("tags.ampt");
        var collection = new TaggedPhotoCollection(
        [
            new TaggedPhoto("猫.jpg", new PhotoTags(["猫"], ["室内"], [], [], [], "文字", "描述")),
        ]);

        await TagFileHelper.WritePhotoTagCollectionAsync(path, collection, TestContext.Current.CancellationToken);

        string json = File.ReadAllText(path);
        Assert.Contains("猫.jpg", json);
        Assert.DoesNotContain("\\u732B", json);
        Assert.Contains("\n", json);
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public async Task WritePhotoTagCollectionAsync_MissingDirectory_ThrowsAndReleasesLock()
    {
        string invalidPath = workspace.PathOf("missing", "tags.ampt");
        string validPath = workspace.PathOf("tags.ampt");
        var collection = new TaggedPhotoCollection([]);

        await Assert.ThrowsAsync<DirectoryNotFoundException>(() =>
            TagFileHelper.WritePhotoTagCollectionAsync(invalidPath, collection, TestContext.Current.CancellationToken));
        await TagFileHelper.WritePhotoTagCollectionAsync(validPath, collection, TestContext.Current.CancellationToken);

        Assert.True(File.Exists(validPath));
        Assert.False(File.Exists(validPath + ".tmp"));
    }

    [Fact]
    public async Task WritePhotoTagCollectionAsync_CancelledToken_DoesNotWriteOrBlockLaterWrites()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        string cancelledPath = workspace.PathOf("cancelled.ampt");
        string validPath = workspace.PathOf("tags.ampt");
        var collection = new TaggedPhotoCollection([]);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            TagFileHelper.WritePhotoTagCollectionAsync(cancelledPath, collection, cts.Token));
        await TagFileHelper.WritePhotoTagCollectionAsync(validPath, collection, TestContext.Current.CancellationToken);

        Assert.False(File.Exists(cancelledPath));
        Assert.True(File.Exists(validPath));
    }

    [Fact]
    public async Task ReadPhotoTaggingFileInfosAsync_WithGenerateFileInfo_BuildsFileBackedItems()
    {
        string root = workspace.Dir("root");
        workspace.WriteText("root/sub/猫.jpg", "x");
        string relativePath = Path.Combine("sub", "猫.jpg");
        string tagFile = workspace.PathOf("tags.ampt");
        var tags = new PhotoTags(["猫"], ["室内"], [], [], [], "文字", "描述");
        await TagFileHelper.WritePhotoTagCollectionAsync(tagFile,
            new TaggedPhotoCollection([new TaggedPhoto(relativePath, tags)]),
            TestContext.Current.CancellationToken);

        var files = await TagFileHelper.ReadPhotoTaggingFileInfosAsync(tagFile, root, generateFileInfo: true,
            TestContext.Current.CancellationToken);

        var file = Assert.Single(files);
        Assert.True(file.HasGenerated);
        Assert.True(file.ExistsFile);
        Assert.Equal(relativePath, file.RelativePath);
        Assert.Equal(new[] { "猫" }, file.Tags.ObjectTags);
    }

    [Fact]
    public async Task ReadPhotoTaggingFileInfosAsync_WithoutGenerateFileInfo_BuildsPathFromRoot()
    {
        string root = workspace.Dir("root");
        string tagFile = workspace.PathOf("tags.ampt");
        await TagFileHelper.WritePhotoTagCollectionAsync(tagFile,
            new TaggedPhotoCollection([new TaggedPhoto(Path.Combine("sub", "a.jpg"),
                new PhotoTags([], [], [], [], [], null, null))]),
            TestContext.Current.CancellationToken);

        var files = await TagFileHelper.ReadPhotoTaggingFileInfosAsync(tagFile, root, generateFileInfo: false,
            TestContext.Current.CancellationToken);

        var file = Assert.Single(files);
        Assert.Equal(Path.Combine(root, "sub", "a.jpg"), file.Path);
        Assert.False(file.ExistsFile);
    }
}
