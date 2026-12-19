using ArchiveMaster.Configs;
using ArchiveMaster.Tests.Infrastructure;

namespace ArchiveMaster.Tests.PhotoTools;

public class PhotoGeoConfigTests : IDisposable
{
    private readonly TempWorkspace workspace = new();
    private readonly string dir;

    public PhotoGeoConfigTests()
    {
        dir = workspace.Dir("photos");
    }

    public void Dispose()
    {
        workspace.Dispose();
    }

    [Fact]
    public void GeoTaggingCheck_ValidConfig_DoesNotThrow()
    {
        string gpx = workspace.WriteText("track.gpx", "<gpx />");
        var config = new PhotoGeoTaggingConfig { Dir = dir, GpxFile = gpx };

        config.Check();
    }

    [Fact]
    public void GeoTaggingCheck_MissingDir_Throws()
    {
        string gpx = workspace.WriteText("track.gpx", "<gpx />");
        var config = new PhotoGeoTaggingConfig { Dir = workspace.PathOf("missing"), GpxFile = gpx };

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Equal("目录不存在", ex.Message);
    }

    [Fact]
    public void GeoTaggingCheck_EmptyGpx_Throws()
    {
        var config = new PhotoGeoTaggingConfig { Dir = dir, GpxFile = "" };

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Equal("GPX文件为空", ex.Message);
    }

    [Fact]
    public void GeoTaggingCheck_NonExistentGpx_Throws()
    {
        var config = new PhotoGeoTaggingConfig { Dir = dir, GpxFile = workspace.PathOf("missing.gpx") };

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Equal("GPX文件不存在", ex.Message);
    }

    [Fact]
    public void MaxTolerance_BelowOneSecond_ClampsToOneSecond()
    {
        var config = new PhotoGeoTaggingConfig();

        config.MaxTolerance = TimeSpan.FromMilliseconds(500);

        Assert.Equal(TimeSpan.FromSeconds(1), config.MaxTolerance);
    }

    [Fact]
    public void MaxTolerance_AboveTenHours_ClampsToTenHours()
    {
        var config = new PhotoGeoTaggingConfig();

        config.MaxTolerance = TimeSpan.FromHours(11);

        Assert.Equal(TimeSpan.FromHours(10), config.MaxTolerance);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(36000)]
    public void MaxTolerance_ValidBoundaries_AreKept(int seconds)
    {
        var config = new PhotoGeoTaggingConfig();

        config.MaxTolerance = TimeSpan.FromSeconds(seconds);

        Assert.Equal(TimeSpan.FromSeconds(seconds), config.MaxTolerance);
    }

    [Fact]
    public void GeoSorterCheck_ValidGeoJson_DoesNotThrow()
    {
        string vector = workspace.WriteText("areas.geojson", "{}");
        var config = new PhotoGeoSorterConfig
        {
            Dir = dir,
            VectorFile = vector,
            FieldName = "name",
        };

        config.Check();
    }

    [Fact]
    public void GeoSorterCheck_ValidShapefile_DoesNotThrow()
    {
        string vector = workspace.WriteText("areas.shp", "");
        var config = new PhotoGeoSorterConfig
        {
            Dir = dir,
            VectorFile = vector,
            FieldName = "name",
        };

        config.Check();
    }

    [Fact]
    public void GeoSorterCheck_UnsupportedExtension_Throws()
    {
        string vector = workspace.WriteText("areas.txt", "");
        var config = new PhotoGeoSorterConfig
        {
            Dir = dir,
            VectorFile = vector,
            FieldName = "name",
        };

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Contains("矢量地理文件应当为Shapefile", ex.Message);
    }

    [Fact]
    public void GeoSorterCheck_EmptyFieldName_Throws()
    {
        string vector = workspace.WriteText("areas.geojson", "{}");
        var config = new PhotoGeoSorterConfig
        {
            Dir = dir,
            VectorFile = vector,
            FieldName = " ",
        };

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Equal("字段名为空", ex.Message);
    }

    [Fact]
    public void GeoSorterCheck_MissingVectorFile_Throws()
    {
        var config = new PhotoGeoSorterConfig
        {
            Dir = dir,
            VectorFile = workspace.PathOf("missing.geojson"),
            FieldName = "name",
        };

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Equal("矢量地理文件不存在", ex.Message);
    }

    [Fact]
    public void RepairModifiedTimeCheck_MissingDir_Throws()
    {
        var config = new RepairModifiedTimeConfig { Dir = workspace.PathOf("missing") };

        var ex = Assert.Throws<Exception>(() => config.Check());

        Assert.Equal("目录不存在", ex.Message);
    }

    [Fact]
    public void RepairModifiedTimeCheck_ExistingDir_DoesNotThrow()
    {
        var config = new RepairModifiedTimeConfig { Dir = dir };

        config.Check();
    }
}
