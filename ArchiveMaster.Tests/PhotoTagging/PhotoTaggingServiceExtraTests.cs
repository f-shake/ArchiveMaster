using System.Reflection;
using System.Text.Json;
using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Helpers;
using ArchiveMaster.Models;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels.FileSystem;
using ImageMagick;

namespace ArchiveMaster.Tests.PhotoTagging;

public class PhotoTaggingServiceExtraTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly AppConfig appConfig;

    public PhotoTaggingServiceExtraTests()
    {
        appConfig = TestAppConfig.Create(workspace);
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public async Task TagSearcher_Execute_MissingTagFile_ThrowsFileNotFound()
    {
        var service = new PhotoTagSearcherService(appConfig)
        {
            Config = new PhotoTagSearcherConfig
            {
                RootDir = workspace.Dir("root"),
                TagFile = workspace.PathOf("missing.ampt"),
            },
        };

        await Assert.ThrowsAsync<FileNotFoundException>(() => service.ExecuteAsync(CancellationToken.None));
    }

    [Fact]
    public async Task TagSearcher_Execute_EmptyTagFile_Throws()
    {
        var service = new PhotoTagSearcherService(appConfig)
        {
            Config = new PhotoTagSearcherConfig
            {
                RootDir = workspace.Dir("root"),
                TagFile = "",
            },
        };

        var ex = await Assert.ThrowsAsync<Exception>(() => service.ExecuteAsync(CancellationToken.None));

        Assert.Equal("标签文件未指定", ex.Message);
    }

    [Fact]
    public async Task TagSearcher_Execute_CountsEachDimensionAndSupportsMultiKeywordSearch()
    {
        string root = workspace.Dir("root");
        string tagFile = DataFactory.WriteTagJson(workspace.PathOf("tags.ampt"),
            new TaggedPhoto("p1.jpg",
                new PhotoTags(["猫", "狗"], ["室内"], ["暖色"], ["红色"], ["特写"], "猫猫", "可爱的猫")),
            new TaggedPhoto("p2.jpg",
                new PhotoTags(["猫"], ["室外"], [], [], [], null, null)),
            new TaggedPhoto("p3.jpg",
                new PhotoTags(["小猫"], ["室内"], [], [], [], null, null)));
        var service = new PhotoTagSearcherService(appConfig)
        {
            Config = new PhotoTagSearcherConfig { RootDir = root, TagFile = tagFile },
        };

        await service.ExecuteAsync(CancellationToken.None);

        Assert.Equal(3, service.AllFiles.Count);
        Assert.Equal(2, service.AllTags.Single(p => p.Tag == "猫").Count);
        Assert.Equal(2, service.ObjectTags.Single(p => p.Tag == "猫").Count);
        Assert.Equal("猫", service.ObjectTags[0].Tag);
        Assert.Equal(2, service.SceneTags.Single(p => p.Tag == "室内").Count);
        Assert.Equal("暖色", Assert.Single(service.MoodTags).Tag);
        Assert.Equal("红色", Assert.Single(service.ColorTags).Tag);
        Assert.Equal("特写", Assert.Single(service.TechniqueTags).Tag);

        var multi = await service.SearchAsync(TagType.Object | TagType.Scene,
            "猫 室内", false);
        Assert.Equal("p1.jpg", Assert.Single(multi).RelativePath);

        Assert.Equal(2, (await service.SearchAsync(TagType.Object, "猫", false)).Count);
        Assert.Equal(3, (await service.SearchAsync(TagType.Object, "猫", true)).Count);
        Assert.Single(await service.SearchAsync(TagType.Text, "猫猫", false));
        Assert.Single(await service.SearchAsync(TagType.Description, "可爱", true));
        Assert.Empty(await service.SearchAsync(TagType.Object, "  ", false));
    }

    [Fact]
    public async Task TagManager_Execute_MatchesSavedTagsAndUsesEmptyTagsForOthers()
    {
        string root = workspace.Dir("root");
        workspace.WriteText("root/a.jpg", "a");
        workspace.WriteText("root/sub/b.jpg", "b");
        string tagFile = DataFactory.WriteTagJson(workspace.PathOf("tags.ampt"),
            new TaggedPhoto("a.jpg", new PhotoTags(["猫"], [], [], [], [], null, null)));
        var service = new PhotoTagManagerService(appConfig)
        {
            Config = new PhotoTagManagerConfig { RootDir = root, TagFile = tagFile },
        };

        await service.ExecuteAsync(CancellationToken.None);

        var files = service.Tree.Flatten().ToList();
        Assert.Equal(2, files.Count);
        var a = files.Single(p => p.RelativePath == "a.jpg");
        var b = files.Single(p => p.RelativePath == Path.Combine("sub", "b.jpg"));
        var aTag = Assert.IsType<EditableTaggingFileInfo>(a.Tag);
        var bTag = Assert.IsType<EditableTaggingFileInfo>(b.Tag);
        Assert.Equal(new[] { "猫" }, aTag.Tags.ObjectTags.Select(p => p.Value));
        Assert.Empty(bTag.Tags.ObjectTags);
    }

    [Fact]
    public async Task TagManager_SaveTags_PersistsDescriptionOnlyEntry()
    {
        string root = workspace.Dir("root");
        workspace.WriteText("root/a.jpg", "a");
        string tagFile = DataFactory.WriteTagJson(workspace.PathOf("tags.ampt"),
            new TaggedPhoto("a.jpg", new PhotoTags([], [], [], [], [], null, "只有描述")));
        string savedFile = workspace.PathOf("saved.ampt");
        var service = new PhotoTagManagerService(appConfig)
        {
            Config = new PhotoTagManagerConfig { RootDir = root, TagFile = tagFile },
        };

        await service.ExecuteAsync(CancellationToken.None);
        await service.SaveTagsAsync(savedFile, TestContext.Current.CancellationToken);

        var saved = await TagFileHelper.ReadPhotoTagCollectionAsync(savedFile,
            TestContext.Current.CancellationToken);
        var photo = Assert.Single(saved.Photos);
        Assert.Equal("只有描述", photo.Tags.Description);
    }

    [Fact]
    public async Task TagManager_SaveTags_PersistsOcrOnlyEntry()
    {
        string root = workspace.Dir("root");
        workspace.WriteText("root/a.jpg", "a");
        string tagFile = DataFactory.WriteTagJson(workspace.PathOf("tags.ampt"),
            new TaggedPhoto("a.jpg", new PhotoTags([], [], [], [], [], "只有OCR文字", null)));
        string savedFile = workspace.PathOf("saved.ampt");
        var service = new PhotoTagManagerService(appConfig)
        {
            Config = new PhotoTagManagerConfig { RootDir = root, TagFile = tagFile },
        };

        await service.ExecuteAsync(CancellationToken.None);
        await service.SaveTagsAsync(savedFile, TestContext.Current.CancellationToken);

        var saved = await TagFileHelper.ReadPhotoTagCollectionAsync(savedFile,
            TestContext.Current.CancellationToken);
        var photo = Assert.Single(saved.Photos);
        Assert.Equal("只有OCR文字", photo.Tags.OcrText);
    }

    [Fact]
    public async Task TagManager_Initialize_IsNotSupported()
    {
        var service = new PhotoTagManagerService(appConfig)
        {
            Config = new PhotoTagManagerConfig(),
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.InitializeAsync(CancellationToken.None));
    }

    [Fact]
    public async Task TagGenerator_Initialize_LoadsExistingTagsAndFindsUnusedEntries()
    {
        string root = workspace.Dir("root");
        workspace.WriteText("root/a.jpg", "a");
        workspace.WriteText("root/sub/b.jpg", "b");
        workspace.WriteText("root/new.jpg", "new");
        workspace.WriteText("root/photo.gps.tmp.jpg", "temp");
        string relativeB = Path.Combine("sub", "b.jpg");
        string tagFile = DataFactory.WriteTagJson(workspace.PathOf("tags.ampt"),
            new TaggedPhoto("a.jpg", new PhotoTags(["甲"], [], [], [], [], null, null)),
            new TaggedPhoto(relativeB, new PhotoTags(["乙"], [], [], [], [], null, null)),
            new TaggedPhoto("missing.jpg", new PhotoTags(["丙"], [], [], [], [], null, null)));
        var service = new PhotoTagGeneratorService(appConfig)
        {
            Config = new PhotoTagGeneratorConfig { Dir = root, TagFile = tagFile },
        };

        await service.InitializeAsync(CancellationToken.None);

        Assert.Equal(3, service.Files.Count);
        Assert.DoesNotContain(service.Files, p => p.Name.Contains(FileHelper.GpsTempFileMarker));
        var a = service.Files.Single(p => p.RelativePath == "a.jpg");
        var b = service.Files.Single(p => p.RelativePath == relativeB);
        var newFile = service.Files.Single(p => p.RelativePath == "new.jpg");
        Assert.True(a.HasGenerated);
        Assert.False(a.IsChecked);
        Assert.Equal(new[] { "甲" }, a.Tags.ObjectTags);
        Assert.True(b.HasGenerated);
        Assert.Equal(new[] { "乙" }, b.Tags.ObjectTags);
        Assert.False(newFile.HasGenerated);
        Assert.True(newFile.IsChecked);
        Assert.Null(newFile.Tags);
        var unused = Assert.Single(service.UnusedExistingTaggedPhotos);
        Assert.Equal("missing.jpg", unused.RelativePath);
        Assert.Equal(3, service.GetInitializedFiles().Count());
    }

    [Fact]
    public async Task TagGenerator_Initialize_WithoutTagFile_LeavesAllFilesReady()
    {
        string root = workspace.Dir("root");
        workspace.WriteText("root/a.jpg", "a");
        var service = new PhotoTagGeneratorService(appConfig)
        {
            Config = new PhotoTagGeneratorConfig { Dir = root, TagFile = workspace.PathOf("missing.ampt") },
        };

        await service.InitializeAsync(CancellationToken.None);

        var file = Assert.Single(service.Files);
        Assert.False(file.HasGenerated);
        Assert.True(file.IsChecked);
        Assert.Empty(service.UnusedExistingTaggedPhotos);
    }

    [Fact]
    public void TagGenerator_ParseTags_ValidJson_ReturnsAllDimensions()
    {
        var tags = InvokeParseTags(
            """
            {
              "objects": ["猫", "狗"],
              "scene": ["室内"],
              "mood": ["暖色"],
              "colors": ["红色"],
              "technique": ["特写"],
              "ocr": "文字",
              "desc": "描述",
              "extra": "ignored"
            }
            """);

        Assert.Equal(new[] { "猫", "狗" }, tags.ObjectTags);
        Assert.Equal(new[] { "室内" }, tags.SceneTags);
        Assert.Equal(new[] { "暖色" }, tags.MoodTags);
        Assert.Equal(new[] { "红色" }, tags.ColorTags);
        Assert.Equal(new[] { "特写" }, tags.TechniqueTags);
        Assert.Equal("文字", tags.OcrText);
        Assert.Equal("描述", tags.Description);
    }

    [Fact]
    public void TagGenerator_ParseTags_EmptyArraysAndStrings_AreValid()
    {
        var tags = InvokeParseTags(
            """
            {"objects":[],"scene":[],"mood":[],"colors":[],"technique":[],"ocr":"","desc":""}
            """);

        Assert.Equal(0, tags.Count);
        Assert.Equal("", tags.OcrText);
        Assert.Equal("", tags.Description);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"objects":[],"scene":[],"mood":[],"colors":[],"technique":[],"ocr":"","desc":""} {}""")]
    [InlineData("not json")]
    public void TagGenerator_ParseTags_InvalidJson_ThrowsJsonException(string json)
    {
        var ex = Assert.Throws<TargetInvocationException>(() => InvokeParseTags(json));

        Assert.IsAssignableFrom<JsonException>(ex.InnerException);
    }

    [Fact]
    public void TagGenerator_ParseTags_WrongFieldTypes_ThrowJsonException()
    {
        var ex = Assert.Throws<TargetInvocationException>(() => InvokeParseTags(
            """
            {"objects":"not an array","scene":[],"mood":[],"colors":[],"technique":[],"ocr":"","desc":""}
            """));
        Assert.IsAssignableFrom<JsonException>(ex.InnerException);

        ex = Assert.Throws<TargetInvocationException>(() => InvokeParseTags(
            """
            {"objects":[],"scene":[],"mood":[],"colors":[],"technique":[],"ocr":123,"desc":""}
            """));
        Assert.IsAssignableFrom<JsonException>(ex.InnerException);
    }

    [Fact]
    public void TagGenerator_GetPhotoBytes_DownsizesToConfiguredPixels()
    {
        string path = ImageFactory.CreateJpeg(workspace.PathOf("big.jpg"), width: 200, height: 200);
        var service = new PhotoTagGeneratorService(appConfig)
        {
            Config = new PhotoTagGeneratorConfig { ResizingTargetResolutionIn10k = 1 },
        };

        byte[] bytes = InvokeGetPhotoBytes(service, path);

        using var image = new MagickImage(bytes);
        Assert.Equal(100u, image.Width);
        Assert.Equal(100u, image.Height);
    }

    [Fact]
    public void TagGenerator_GetPhotoBytes_SmallImageKeepsSize()
    {
        string path = ImageFactory.CreateJpeg(workspace.PathOf("small.jpg"), width: 64, height: 48);
        var service = new PhotoTagGeneratorService(appConfig)
        {
            Config = new PhotoTagGeneratorConfig { ResizingTargetResolutionIn10k = 800 },
        };

        byte[] bytes = InvokeGetPhotoBytes(service, path);

        using var image = new MagickImage(bytes);
        Assert.Equal(64u, image.Width);
        Assert.Equal(48u, image.Height);
    }

    private PhotoTags InvokeParseTags(string json)
    {
        var service = new PhotoTagGeneratorService(appConfig);
        MethodInfo method = typeof(PhotoTagGeneratorService).GetMethod("ParseTags",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        return (PhotoTags)method.Invoke(service, [json]);
    }

    private static byte[] InvokeGetPhotoBytes(PhotoTagGeneratorService service, string path)
    {
        MethodInfo method = typeof(PhotoTagGeneratorService).GetMethod("GetPhotoBytes",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        return (byte[])method.Invoke(service, [path]);
    }
}
