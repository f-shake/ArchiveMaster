using System.Text;
using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ImageMagick;

namespace ArchiveMaster.Tests.PhotoTools;

public class PhotoSlimmingServiceTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly AppConfig appConfig;
    private readonly string source;
    private readonly string target;

    public PhotoSlimmingServiceTests()
    {
        appConfig = TestAppConfig.Create(workspace);
        source = workspace.Dir("source");
        target = workspace.Dir("target");
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    private PhotoSlimmingService CreateService(Action<PhotoSlimmingConfig> configure = null)
    {
        var config = new PhotoSlimmingConfig
        {
            SourceDir = source,
            DistDir = target,
            Thread = 1,
        };
        configure?.Invoke(config);
        return new PhotoSlimmingService(appConfig) { Config = config };
    }

    private static DateTime SetTime(string path, DateTime time)
    {
        File.SetLastWriteTime(path, time);
        return time;
    }

    [Fact]
    public async Task Initialize_CopySkipRequiresBothTimeAndSize()
    {
        var time = new DateTime(2021, 2, 3, 4, 5, 6);
        string changedSize = workspace.WriteText("source/a.pdf", "new");
        SetTime(changedSize, time);
        string sameSize = workspace.WriteText("source/b.pdf", "12345");
        SetTime(sameSize, time);

        string changedSizeTarget = workspace.WriteText("target/a.pdf", "old-and-longer");
        SetTime(changedSizeTarget, time);
        string sameSizeTarget = workspace.WriteText("target/b.pdf", "abcde");
        SetTime(sameSizeTarget, time);

        var service = CreateService(c => c.SkipIfExist = true);
        await service.InitializeAsync(CancellationToken.None);

        Assert.Equal(SlimmingTaskType.Copy, service.Files.Single(p => p.Name == "a.pdf").SlimmingTaskType);
        Assert.Equal(SlimmingTaskType.Skip, service.Files.Single(p => p.Name == "b.pdf").SlimmingTaskType);
    }

    [Fact]
    public async Task Initialize_CompressSkipIgnoresTargetSize()
    {
        string photo = workspace.WriteText("source/photo.jpg", "not important");
        SetTime(photo, new DateTime(2021, 2, 3, 4, 5, 6));
        string targetPath = workspace.WriteText("target/photo.jpg", "a totally different size");
        SetTime(targetPath, File.GetLastWriteTime(photo));

        var service = CreateService(c => c.SkipIfExist = true);
        await service.InitializeAsync(CancellationToken.None);

        Assert.Equal(SlimmingTaskType.Skip, Assert.Single(service.Files).SlimmingTaskType);
    }

    [Fact]
    public async Task GetInitializedFiles_ExcludesSkipRows()
    {
        var time = new DateTime(2021, 2, 3, 4, 5, 6);
        string doc = workspace.WriteText("source/a.pdf", "12345");
        SetTime(doc, time);
        string targetDoc = workspace.WriteText("target/a.pdf", "abcde");
        SetTime(targetDoc, time);

        var service = CreateService(c => c.SkipIfExist = true);
        await service.InitializeAsync(CancellationToken.None);

        Assert.Equal(SlimmingTaskType.Skip, Assert.Single(service.Files).SlimmingTaskType);
        Assert.Empty(service.GetInitializedFiles());
    }

    [Fact]
    public async Task Initialize_GpsTempFilesAreIgnored()
    {
        workspace.WriteText("source/photo.gps.tmp.jpg", "temp");
        workspace.WriteText("source/real.jpg", "photo");

        var service = CreateService();
        await service.InitializeAsync(CancellationToken.None);

        Assert.Equal("real.jpg", Assert.Single(service.Files).Name);
    }

    [Fact]
    public async Task Initialize_FlattensPathAndAppliesTemplates()
    {
        GlobalConfigs.Instance.FlattenPathSeparatorReplacement = '_';
        workspace.Dir("source/a/b");
        workspace.WriteText("source/a/b/photo.jpg", "photo");

        var service = CreateService(c =>
        {
            c.DeepestLevel = 1;
            c.FileNameTemplate = $"img_{PhotoSlimmingConfig.FileNamePlaceholder}";
            c.FolderNameTemplate = $"F_{PhotoSlimmingConfig.FolderNamePlaceholder}";
        });
        await service.InitializeAsync(CancellationToken.None);

        var file = Assert.Single(service.Files);
        Assert.Equal(Path.Combine(target, "F_a", "b_img_photo.jpg"), file.DistFile.Path);
    }

    [Fact]
    public async Task Execute_CopiesDocumentContentAndTime()
    {
        var time = new DateTime(2021, 2, 3, 4, 5, 6);
        string doc = workspace.WriteText("source/a.pdf", "document-content");
        SetTime(doc, time);

        var service = CreateService();
        await service.InitializeAsync(CancellationToken.None);
        Assert.Equal(SlimmingTaskType.Copy, Assert.Single(service.Files).SlimmingTaskType);

        await service.ExecuteAsync(CancellationToken.None);

        string result = Path.Combine(target, "a.pdf");
        Assert.True(File.Exists(result));
        Assert.Equal("document-content", File.ReadAllText(result));
        Assert.Equal(time, File.GetLastWriteTime(result), TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Execute_OverwritesExistingCopyWhenSkipDisabled()
    {
        workspace.WriteText("source/a.pdf", "new");
        workspace.WriteText("target/a.pdf", "old");

        var service = CreateService(c => c.SkipIfExist = false);
        await service.InitializeAsync(CancellationToken.None);
        await service.ExecuteAsync(CancellationToken.None);

        Assert.Equal("new", File.ReadAllText(Path.Combine(target, "a.pdf")));
    }

    [Fact]
    public async Task Execute_CompressesJpegResizesAndPreservesTime()
    {
        var time = new DateTime(2021, 2, 3, 4, 5, 6);
        string photo = ImageFactory.CreateJpeg(Path.Combine(source, "photo.jpg"), width: 200, height: 100);
        SetTime(photo, time);

        var service = CreateService(c =>
        {
            c.MaxLongSize = 100;
            c.MaxShortSize = 50;
            c.Quality = 60;
            c.SkipIfExist = false;
        });
        await service.InitializeAsync(CancellationToken.None);
        Assert.Equal(SlimmingTaskType.Compress, Assert.Single(service.Files).SlimmingTaskType);

        await service.ExecuteAsync(CancellationToken.None);

        string result = Path.Combine(target, "photo.jpg");
        Assert.True(File.Exists(result));
        using (var output = new MagickImage(result))
        {
            Assert.Equal(100u, output.Width);
            Assert.Equal(50u, output.Height);
        }

        Assert.Equal(time, File.GetLastWriteTime(result), TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Execute_CompressInvalidImage_MarksErrorAndRemovesTemporaryFile()
    {
        workspace.WriteText("source/bad.jpg", "this is not an image");

        var service = CreateService();
        await service.InitializeAsync(CancellationToken.None);
        await service.ExecuteAsync(CancellationToken.None);

        Assert.Equal(ProcessStatus.Error, Assert.Single(service.Files).Status);
        Assert.False(File.Exists(Path.Combine(target, "bad.jpg")));
        Assert.False(File.Exists(Path.Combine(target, "bad.jpg.tmp")));
    }

    [Fact]
    public async Task Execute_DeletesStaleTargetFiles()
    {
        workspace.WriteText("source/a.pdf", "document");
        workspace.WriteText("target/stale.txt", "stale");

        var service = CreateService();
        await service.InitializeAsync(CancellationToken.None);
        Assert.Contains(service.Files, p => p.Name == "stale.txt" && p.SlimmingTaskType == SlimmingTaskType.Delete);

        await service.ExecuteAsync(CancellationToken.None);

        Assert.False(File.Exists(Path.Combine(target, "stale.txt")));
        Assert.True(File.Exists(Path.Combine(target, "a.pdf")));
        Assert.DoesNotContain(service.Files, p => p.Status == ProcessStatus.Error);
    }

    [Fact]
    public async Task Execute_ClearAllBeforeRunning_AlreadyClearedDeleteRowsShouldNotBeErrors()
    {
        workspace.WriteText("source/a.pdf", "document");
        workspace.WriteText("target/stale.txt", "stale");

        var service = CreateService(c => c.ClearAllBeforeRunning = true);
        await service.InitializeAsync(CancellationToken.None);
        Assert.Contains(service.Files, p => p.Name == "stale.txt" && p.SlimmingTaskType == SlimmingTaskType.Delete);

        await service.ExecuteAsync(CancellationToken.None);

        Assert.False(File.Exists(Path.Combine(target, "stale.txt")));
        Assert.True(File.Exists(Path.Combine(target, "a.pdf")));
        Assert.DoesNotContain(service.Files, p => p.Status == ProcessStatus.Error);
    }

    [Fact]
    public async Task Execute_WithNoWork_DoesNotClearTargetDirectory()
    {
        var time = new DateTime(2021, 2, 3, 4, 5, 6);
        string doc = workspace.WriteText("source/keep.pdf", "keep");
        SetTime(doc, time);
        string targetDoc = workspace.WriteText("target/keep.pdf", "keep");
        SetTime(targetDoc, time);

        var service = CreateService(c => c.ClearAllBeforeRunning = true);
        await service.InitializeAsync(CancellationToken.None);
        Assert.Equal(SlimmingTaskType.Skip, Assert.Single(service.Files).SlimmingTaskType);

        await service.ExecuteAsync(CancellationToken.None);

        Assert.True(File.Exists(Path.Combine(target, "keep.pdf")));
    }

    [Fact]
    public async Task Execute_Compress_SyncsExifDimensionsAndXmpFormat()
    {
        string photoPath = Path.Combine(source, "panorama.jpg");
        string xmp = """
                     <x:xmpmeta xmlns:x="adobe:ns:meta/">
                       <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
                         <rdf:Description xmlns:GPano="http://ns.google.com/photos/1.0/panorama/"
                           xmlns:dc="http://purl.org/dc/elements/1.1/"
                           GPano:CroppedAreaImageWidthPixels="200"
                           GPano:CroppedAreaImageHeightPixels="100"
                           GPano:FullPanoWidthPixels="400"
                           GPano:FullPanoHeightPixels="200"
                           GPano:CroppedAreaLeftPixels="10"
                           GPano:CroppedAreaTopPixels="6"
                           dc:format="image/heic" />
                       </rdf:RDF>
                     </x:xmpmeta>
                     """;
        using (var image = new MagickImage(MagickColors.Red, 200, 100))
        {
            var exif = new ExifProfile();
            exif.SetValue(ImageMagick.ExifTag.ImageWidth, new Number(200));
            exif.SetValue(ImageMagick.ExifTag.ImageLength, new Number(100));
            exif.SetValue(ImageMagick.ExifTag.PixelXDimension, new Number(200));
            exif.SetValue(ImageMagick.ExifTag.PixelYDimension, new Number(100));
            exif.SetValue(ImageMagick.ExifTag.DateTimeOriginal, "2020:01:02 03:04:05");
            image.SetProfile(exif);
            image.SetProfile(new ImageProfile("xmp", Encoding.UTF8.GetBytes(xmp)));
            image.Format = MagickFormat.Jpeg;
            image.Write(photoPath);
        }

        var service = CreateService(c =>
        {
            c.MaxLongSize = 100;
            c.MaxShortSize = 50;
            c.SkipIfExist = false;
        });
        await service.InitializeAsync(CancellationToken.None);
        await service.ExecuteAsync(CancellationToken.None);

        string result = Path.Combine(target, "panorama.jpg");
        using var output = new MagickImage(result);
        var outputExif = output.GetExifProfile();
        Assert.NotNull(outputExif);
        Assert.Equal(100u, (uint)outputExif.GetValue(ImageMagick.ExifTag.PixelXDimension).Value);
        Assert.Equal(50u, (uint)outputExif.GetValue(ImageMagick.ExifTag.PixelYDimension).Value);
        Assert.Equal(100u, (uint)outputExif.GetValue(ImageMagick.ExifTag.ImageWidth).Value);
        Assert.Equal(50u, (uint)outputExif.GetValue(ImageMagick.ExifTag.ImageLength).Value);
        Assert.Equal("2020:01:02 03:04:05",
            outputExif.GetValue(ImageMagick.ExifTag.DateTimeOriginal).Value);

        var xmpProfile = output.GetProfile("xmp");
        Assert.NotNull(xmpProfile);
        string outputXmp = Encoding.UTF8.GetString(xmpProfile.ToByteArray());
        Assert.Contains("GPano:CroppedAreaImageWidthPixels=\"100\"", outputXmp);
        Assert.Contains("GPano:CroppedAreaImageHeightPixels=\"50\"", outputXmp);
        Assert.Contains("GPano:FullPanoWidthPixels=\"200\"", outputXmp);
        Assert.Contains("GPano:FullPanoHeightPixels=\"100\"", outputXmp);
        Assert.Contains("GPano:CroppedAreaLeftPixels=\"5\"", outputXmp);
        Assert.Contains("GPano:CroppedAreaTopPixels=\"3\"", outputXmp);
        Assert.Contains("dc:format=\"image/jpeg\"", outputXmp);
    }
}
