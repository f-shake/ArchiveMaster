using ArchiveMaster.Helpers;
using ArchiveMaster.Tests.Infrastructure;
using ImageMagick;

namespace ArchiveMaster.Tests.PhotoTools;

public class ExifHelperExtraTests : IDisposable
{
    private readonly TempWorkspace workspace = new();

    public void Dispose()
    {
        workspace.Dispose();
    }

    [Fact]
    public void FindExifTime_DateTimeOriginalTakesPrecedence()
    {
        string path = CreateJpeg("all.jpg", exif =>
        {
            exif.SetValue(ImageMagick.ExifTag.DateTimeOriginal, "2020:01:01 01:00:00");
            exif.SetValue(ImageMagick.ExifTag.DateTimeDigitized, "2021:02:02 02:00:00");
            exif.SetValue(ImageMagick.ExifTag.DateTime, "2022:03:03 03:00:00");
        });

        DateTime? result = ExifHelper.FindExifTime(path);

        Assert.Equal(new DateTime(2020, 1, 1, 1, 0, 0), result);
    }

    [Fact]
    public void FindExifTime_FallsBackToDateTimeDigitized()
    {
        string path = CreateJpeg("digitized.jpg", exif =>
        {
            exif.SetValue(ImageMagick.ExifTag.DateTimeDigitized, "2021:02:02 02:00:00");
            exif.SetValue(ImageMagick.ExifTag.DateTime, "2022:03:03 03:00:00");
        });

        DateTime? result = ExifHelper.FindExifTime(path);

        Assert.Equal(new DateTime(2021, 2, 2, 2, 0, 0), result);
    }

    [Fact]
    public void FindExifTime_FallsBackToIfd0DateTime()
    {
        string path = CreateJpeg("ifd0.jpg", exif =>
        {
            exif.SetValue(ImageMagick.ExifTag.DateTime, "2022:03:03 03:00:00");
        });

        DateTime? result = ExifHelper.FindExifTime(path);

        Assert.Equal(new DateTime(2022, 3, 3, 3, 0, 0), result);
    }

    [Fact]
    public void FindExifTime_WithoutExif_ReturnsNull()
    {
        string path = ImageFactory.CreateJpeg(workspace.PathOf("plain.jpg"));

        Assert.Null(ExifHelper.FindExifTime(path));
    }

    [Fact]
    public void FindGps_WithoutGps_ReturnsNull()
    {
        string path = ImageFactory.CreateJpeg(workspace.PathOf("plain.jpg"));

        Assert.Null(ExifHelper.FindGps(path));
    }

    [Fact]
    public void FindGps_InvalidFile_ReturnsNull()
    {
        string path = workspace.WriteText("not-an-image.jpg", "not an image");

        Assert.Null(ExifHelper.FindGps(path));
    }

    [Fact]
    public void FindGps_ZeroCoordinates_ReturnsNull()
    {
        string path = ImageFactory.CreateJpeg(workspace.PathOf("zero.jpg"), latitude: 0, longitude: 0);

        Assert.Null(ExifHelper.FindGps(path));
    }

    [Fact]
    public void WriteGpsToImage_NegativeCoordinates_RoundTrip()
    {
        string path = ImageFactory.CreateJpeg(workspace.PathOf("south-west.jpg"));

        ExifHelper.WriteGpsToImage(path, -33.8688, -151.2093);

        var gps = ExifHelper.FindGps(path);
        Assert.NotNull(gps);
        Assert.Equal(-33.8688, gps.Value.lat, 3);
        Assert.Equal(-151.2093, gps.Value.lon, 3);
        Assert.False(File.Exists(workspace.PathOf("south-west.gps.tmp.jpg")));
    }

    [Fact]
    public void WriteGpsToImage_RemovesStaleTemporaryFileBeforeWriting()
    {
        string path = ImageFactory.CreateJpeg(workspace.PathOf("photo.jpg"));
        workspace.WriteText("photo.gps.tmp.jpg", "stale");

        ExifHelper.WriteGpsToImage(path, 31.2, 121.5);

        Assert.False(File.Exists(workspace.PathOf("photo.gps.tmp.jpg")));
        Assert.NotNull(ExifHelper.FindGps(path));
    }

    [Fact]
    public void WriteGpsToImage_InvalidImage_ThrowsAndCleansTemporaryFile()
    {
        string path = workspace.WriteText("bad.jpg", "not an image");

        Assert.ThrowsAny<Exception>(() => ExifHelper.WriteGpsToImage(path, 31.2, 121.5));

        Assert.Equal("not an image", File.ReadAllText(path));
        Assert.False(File.Exists(workspace.PathOf("bad.gps.tmp.jpg")));
    }

    private string CreateJpeg(string name, Action<ExifProfile> configureExif)
    {
        string path = workspace.PathOf(name);
        using var image = new MagickImage(MagickColors.White, 64, 48);
        var exif = new ExifProfile();
        configureExif(exif);
        image.SetProfile(exif);
        image.Format = MagickFormat.Jpeg;
        image.Write(path);
        return path;
    }
}
