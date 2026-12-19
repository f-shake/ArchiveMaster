using ArchiveMaster.Models;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;
using ArchiveMaster.ViewModels.FileSystem;

namespace ArchiveMaster.Tests.PhotoTagging;

public class PhotoTaggingModelTests : IDisposable
{
    private readonly TempWorkspace workspace = new();

    public void Dispose()
    {
        workspace.Dispose();
    }

    [Fact]
    public void TaggingPhotoFileInfo_ConstructorsSetTagsAndGeneratedState()
    {
        string path = workspace.WriteText("photos/a.jpg", "x");
        string root = workspace.Root;
        var tags = new PhotoTags(["猫"], [], [], [], [], null, null);

        var notGenerated = new TaggingPhotoFileInfo(new FileInfo(path), root);
        var generated = new TaggingPhotoFileInfo(new FileInfo(path), tags, root);
        var fromSaved = new TaggingPhotoFileInfo(new TaggedPhoto("photos/a.jpg", tags), root);

        Assert.False(notGenerated.HasGenerated);
        Assert.Null(notGenerated.Tags);
        Assert.True(generated.HasGenerated);
        Assert.Same(tags, generated.Tags);
        Assert.True(fromSaved.HasGenerated);
        Assert.Equal(new[] { "猫" }, fromSaved.Tags.ObjectTags);
        Assert.Equal("photos/a.jpg", fromSaved.RelativePath);
    }

    [Fact]
    public void ImageFileInfo_MissingFile_ThumbnailIsNull()
    {
        var file = new ImageFileInfo(new FileInfo(workspace.PathOf("missing.jpg")), workspace.Root);
        var empty = new ImageFileInfo();

        Assert.False(file.ExistsFile);
        Assert.Null(file.ThumbnailImage);
        Assert.Null(file.ThumbnailImage);
        Assert.Null(empty.ThumbnailImage);
    }

    [Fact]
    public void EditableTaggingFileInfo_RaisesTagsChangedWhenTagsChange()
    {
        var tags = new PhotoTags(["猫"], [], [], [], [], null, null);
        var file = new EditableTaggingFileInfo(tags, "a.jpg", workspace.Root);
        int changes = 0;
        file.TagsChanged += (_, _) => changes++;

        file.Tags.ObjectTags.Add("狗");
        file.Tags.Description = "描述";

        Assert.Equal(2, changes);
        Assert.Equal(new[] { "猫", "狗" }, file.Tags.ObjectTags.Select(p => p.Value));
    }

    [Fact]
    public void EditableTaggingFileInfo_WithoutSavedTags_StartsEmpty()
    {
        var file = new EditableTaggingFileInfo("a.jpg", workspace.Root);

        Assert.Empty(file.Tags.ObjectTags);
        Assert.Null(file.Tags.Description);
        Assert.Equal(0, file.Tags.Count);
    }

    [Fact]
    public void PhotoTagSearcherViewModel_DisablingPartial_FallsBackToExactSearch()
    {
        var vm = new PhotoTagSearcherViewModel(null);
        Assert.True(vm.EnableTextTags);
        Assert.True(vm.EnableDescriptionTags);
        Assert.False(vm.EnableInitialize);

        vm.Partial = false;

        Assert.False(vm.EnableTextTags);
        Assert.False(vm.EnableDescriptionTags);

        vm.Partial = true;
        Assert.False(vm.EnableTextTags);
        Assert.False(vm.EnableDescriptionTags);
    }

    [Fact]
    public void PhotoTagSearcherViewModel_Reset_ClearsLoadedState()
    {
        var vm = new TestableSearcherViewModel
        {
            Files = [new TaggingPhotoFileInfo(new TaggedPhoto("a.jpg",
                new PhotoTags([], [], [], [], [], null, null)), workspace.Root)],
            SearchKeyword = "猫",
            HasLoaded = true,
        };

        vm.InvokeReset();

        Assert.Null(vm.Files);
        Assert.Equal("", vm.SearchKeyword);
        Assert.False(vm.HasLoaded);
    }

    [Fact]
    public void PhotoTagManagerViewModel_DisablesInitialize()
    {
        var vm = new PhotoTagManagerViewModel(null);

        Assert.False(vm.EnableInitialize);
        Assert.False(vm.HasChanged);
    }

    private sealed class TestableSearcherViewModel : PhotoTagSearcherViewModel
    {
        public TestableSearcherViewModel() : base(null)
        {
        }

        public void InvokeReset()
        {
            OnReset();
        }
    }
}
