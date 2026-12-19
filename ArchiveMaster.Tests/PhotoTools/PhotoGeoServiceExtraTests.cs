using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels.FileSystem;

namespace ArchiveMaster.Tests.PhotoTools;

public class PhotoGeoServiceExtraTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly AppConfig appConfig;

    public PhotoGeoServiceExtraTests()
    {
        appConfig = TestAppConfig.Create(workspace);
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public void ParseGpx_SortsPointsByTime()
    {
        var time = new DateTime(2020, 1, 1, 10, 0, 0);
        string gpx = DataFactory.WriteGpx(workspace.PathOf("track.gpx"),
        [
            (31.3, 121.5, time.AddMinutes(5)),
            (31.2, 121.4, time),
            (31.4, 121.6, time.AddMinutes(3)),
        ]);

        var points = PhotoGeoTaggingService.ParseGpx(gpx);

        Assert.Equal([time, time.AddMinutes(3), time.AddMinutes(5)], points.Select(p => p.time));
        Assert.Equal(31.2, points[0].lat);
    }

    [Fact]
    public void ParseGpx_MultipleSegments_AreCombined()
    {
        string gpx = workspace.WriteText("multi.gpx", """
                                                  <?xml version="1.0" encoding="UTF-8"?>
                                                  <gpx xmlns="http://www.topografix.com/GPX/1/0">
                                                    <trk>
                                                      <trkseg>
                                                        <trkpt lat="31.2" lon="121.4"><time>2020-01-01T10:00:00</time></trkpt>
                                                      </trkseg>
                                                      <trkseg>
                                                        <trkpt lat="31.3" lon="121.5"><time>2020-01-01T10:05:00</time></trkpt>
                                                      </trkseg>
                                                    </trk>
                                                  </gpx>
                                                  """);

        var points = PhotoGeoTaggingService.ParseGpx(gpx);

        Assert.Equal(2, points.Count);
    }

    [Fact]
    public void ParseGpx_WithoutTrack_ReturnsEmpty()
    {
        string gpx = workspace.WriteText("empty.gpx",
            """<gpx xmlns="http://www.topografix.com/GPX/1/0"><wpt lat="31.2" lon="121.4" /></gpx>""");

        Assert.Empty(PhotoGeoTaggingService.ParseGpx(gpx));
    }

    [Fact]
    public void ParseGpx_Gpx11Namespace_IsSupported()
    {
        string gpx = workspace.WriteText("gpx11.gpx", """
                                                  <?xml version="1.0" encoding="UTF-8"?>
                                                  <gpx xmlns="http://www.topografix.com/GPX/1/1" version="1.1" creator="test">
                                                    <trk>
                                                      <trkseg>
                                                        <trkpt lat="31.2" lon="121.4"><time>2020-01-01T10:00:00Z</time></trkpt>
                                                        <trkpt lat="31.3" lon="121.5"><time>2020-01-01T10:05:00Z</time></trkpt>
                                                      </trkseg>
                                                    </trk>
                                                  </gpx>
                                                  """);

        var points = PhotoGeoTaggingService.ParseGpx(gpx);

        Assert.Equal(2, points.Count);
    }

    [Fact]
    public async Task GeoTagging_DefaultTimeOffset_SubtractsConfiguredOffset()
    {
        var time = new DateTime(2020, 1, 1, 12, 5, 0);
        string dir = workspace.Dir("photos");
        ImageFactory.CreateJpeg(Path.Combine(dir, "photo.jpg"), exifTime: time);
        string gpx = DataFactory.WriteGpx(workspace.PathOf("track.gpx"),
            [(31.2, 121.4, time.AddMinutes(-5))]);
        var service = new PhotoGeoTaggingService(appConfig)
        {
            Config = new PhotoGeoTaggingConfig
            {
                Dir = dir,
                GpxFile = gpx,
                MaxTolerance = TimeSpan.FromSeconds(1),
                TimeOffset = TimeSpan.FromMinutes(5),
                InverseTimeOffset = false,
            },
        };

        await service.InitializeAsync(CancellationToken.None);

        var file = Assert.Single(service.Files);
        Assert.True(file.IsChecked);
        Assert.Equal(31.2, file.Latitude.Value);
    }

    [Fact]
    public async Task GeoTagging_InverseTimeOffset_AddsConfiguredOffset()
    {
        var time = new DateTime(2020, 1, 1, 12, 5, 0);
        string dir = workspace.Dir("photos");
        ImageFactory.CreateJpeg(Path.Combine(dir, "photo.jpg"), exifTime: time);
        string gpx = DataFactory.WriteGpx(workspace.PathOf("track.gpx"),
            [(31.2, 121.4, time.AddMinutes(5))]);
        var service = new PhotoGeoTaggingService(appConfig)
        {
            Config = new PhotoGeoTaggingConfig
            {
                Dir = dir,
                GpxFile = gpx,
                MaxTolerance = TimeSpan.FromSeconds(1),
                TimeOffset = TimeSpan.FromMinutes(5),
                InverseTimeOffset = true,
            },
        };

        await service.InitializeAsync(CancellationToken.None);

        Assert.True(Assert.Single(service.Files).IsChecked);
    }

    [Fact]
    public async Task GeoTagging_ExistingGps_IsNotCheckedButCanBeChecked()
    {
        var time = new DateTime(2020, 1, 1, 12, 0, 0);
        string dir = workspace.Dir("photos");
        ImageFactory.CreateJpeg(Path.Combine(dir, "photo.jpg"), exifTime: time,
            latitude: 31.2, longitude: 121.4);
        string gpx = DataFactory.WriteGpx(workspace.PathOf("track.gpx"), [(30.0, 120.0, time)]);
        var service = new PhotoGeoTaggingService(appConfig)
        {
            Config = new PhotoGeoTaggingConfig
            {
                Dir = dir,
                GpxFile = gpx,
                MaxTolerance = TimeSpan.FromSeconds(1),
            },
        };

        await service.InitializeAsync(CancellationToken.None);

        var file = Assert.Single(service.Files);
        Assert.True(file.AlreadyHasGps);
        Assert.False(file.IsChecked);
        Assert.True(file.CanCheck);
        Assert.Equal(30.0, file.Latitude.Value);
        Assert.Equal(120.0, file.Longitude.Value);
    }

    [Fact]
    public async Task GeoTagging_NoExifTime_MarksWarningAndUnchecks()
    {
        string dir = workspace.Dir("photos");
        ImageFactory.CreateJpeg(Path.Combine(dir, "photo.jpg"));
        string gpx = DataFactory.WriteGpx(workspace.PathOf("track.gpx"),
            [(31.2, 121.4, new DateTime(2020, 1, 1))]);
        var service = new PhotoGeoTaggingService(appConfig)
        {
            Config = new PhotoGeoTaggingConfig { Dir = dir, GpxFile = gpx },
        };

        await service.InitializeAsync(CancellationToken.None);

        var file = Assert.Single(service.Files);
        Assert.Equal(ProcessStatus.Warn, file.Status);
        Assert.Equal("照片Exif时间为空", file.Message);
        Assert.False(file.IsChecked);
        Assert.False(file.CanCheck);
    }

    [Fact]
    public async Task GeoTagging_NoMatchingPointWithinTolerance_MarksWarningAndUnchecks()
    {
        var time = new DateTime(2020, 1, 1, 12, 0, 0);
        string dir = workspace.Dir("photos");
        ImageFactory.CreateJpeg(Path.Combine(dir, "photo.jpg"), exifTime: time);
        string gpx = DataFactory.WriteGpx(workspace.PathOf("track.gpx"),
            [(31.2, 121.4, time.AddMinutes(10))]);
        var service = new PhotoGeoTaggingService(appConfig)
        {
            Config = new PhotoGeoTaggingConfig
            {
                Dir = dir,
                GpxFile = gpx,
                MaxTolerance = TimeSpan.FromMinutes(1),
            },
        };

        await service.InitializeAsync(CancellationToken.None);

        var file = Assert.Single(service.Files);
        Assert.Equal(ProcessStatus.Warn, file.Status);
        Assert.Equal("没有找到匹配的GPX位置", file.Message);
        Assert.False(file.IsChecked);
        Assert.False(file.CanCheck);
    }

    [Fact]
    public async Task GeoSorter_InvalidExtension_Throws()
    {
        string dir = workspace.Dir("photos");
        var service = new PhotoGeoSorterService(appConfig)
        {
            Config = new PhotoGeoSorterConfig
            {
                Dir = dir,
                VectorFile = workspace.WriteText("areas.txt", ""),
                FieldName = "name",
            },
        };

        var ex = await Assert.ThrowsAsync<Exception>(() => service.InitializeAsync(CancellationToken.None));

        Assert.Contains("矢量地理文件应当为Shapefile", ex.Message);
    }

    [Fact]
    public async Task GeoSorter_EmptyFeatureCollection_Throws()
    {
        string dir = workspace.Dir("photos");
        string vector = workspace.WriteText("empty.geojson",
            """{"type":"FeatureCollection","features":[]}""");
        var service = new PhotoGeoSorterService(appConfig)
        {
            Config = new PhotoGeoSorterConfig
            {
                Dir = dir,
                VectorFile = vector,
                FieldName = "name",
            },
        };

        var ex = await Assert.ThrowsAsync<Exception>(() => service.InitializeAsync(CancellationToken.None));

        Assert.Contains("矢量文件中没有包含任何要素", ex.Message);
    }

    [Fact]
    public async Task GeoSorter_MissingField_Throws()
    {
        string dir = workspace.Dir("photos");
        string vector = DataFactory.WriteGeoJsonSquare(workspace.PathOf("areas.geojson"), "name", "上海", 31.2, 121.4);
        var service = new PhotoGeoSorterService(appConfig)
        {
            Config = new PhotoGeoSorterConfig
            {
                Dir = dir,
                VectorFile = vector,
                FieldName = "missing",
            },
        };

        var ex = await Assert.ThrowsAsync<Exception>(() => service.InitializeAsync(CancellationToken.None));

        Assert.Equal("没有名为missing的字段", ex.Message);
    }

    [Fact]
    public async Task GeoSorter_NonPolygonGeometry_Throws()
    {
        string dir = workspace.Dir("photos");
        string vector = workspace.WriteText("point.geojson", """
                                                          {
                                                            "type": "FeatureCollection",
                                                            "features": [{
                                                              "type": "Feature",
                                                              "properties": { "name": "上海" },
                                                              "geometry": { "type": "Point", "coordinates": [121.4, 31.2] }
                                                            }]
                                                          }
                                                          """);
        var service = new PhotoGeoSorterService(appConfig)
        {
            Config = new PhotoGeoSorterConfig
            {
                Dir = dir,
                VectorFile = vector,
                FieldName = "name",
            },
        };

        var ex = await Assert.ThrowsAsync<Exception>(() => service.InitializeAsync(CancellationToken.None));

        Assert.Contains("几何类型应当为面", ex.Message);
    }

    [Fact]
    public async Task GeoSorter_RerunOnAlreadySortedFile_SucceedsWithoutMoving()
    {
        string dir = workspace.Dir("photos");
        ImageFactory.CreateJpeg(Path.Combine(dir, "photo.jpg"), latitude: 31.2, longitude: 121.4);
        string geojson = DataFactory.WriteGeoJsonSquare(workspace.PathOf("areas.geojson"), "name", "上海", 31.2, 121.4);
        var config = new PhotoGeoSorterConfig
        {
            Dir = dir,
            VectorFile = geojson,
            FieldName = "name",
        };

        var first = new PhotoGeoSorterService(appConfig) { Config = config };
        await first.InitializeAsync(CancellationToken.None);
        await first.ExecuteAsync(CancellationToken.None);
        string moved = Path.Combine(dir, "上海", "photo.jpg");
        Assert.True(File.Exists(moved));

        var second = new PhotoGeoSorterService(appConfig) { Config = config };
        await second.InitializeAsync(CancellationToken.None);
        var file = Assert.Single(second.Files);
        Assert.Equal("上海", file.Region);

        await second.ExecuteAsync(CancellationToken.None);

        Assert.True(File.Exists(moved));
        Assert.Equal(ProcessStatus.Success, file.Status);
    }

    [Fact]
    public async Task GeoSorter_DuplicateNamesInSameRegion_DoNotOverwrite()
    {
        string dir = workspace.Dir("photos");
        workspace.Dir("photos/a");
        workspace.Dir("photos/b");
        ImageFactory.CreateJpeg(Path.Combine(dir, "a", "photo.jpg"), latitude: 31.2, longitude: 121.4);
        ImageFactory.CreateJpeg(Path.Combine(dir, "b", "photo.jpg"), latitude: 31.2, longitude: 121.4);
        string geojson = DataFactory.WriteGeoJsonSquare(workspace.PathOf("areas.geojson"), "name", "上海", 31.2, 121.4);
        var service = new PhotoGeoSorterService(appConfig)
        {
            Config = new PhotoGeoSorterConfig
            {
                Dir = dir,
                VectorFile = geojson,
                FieldName = "name",
            },
        };

        await service.InitializeAsync(CancellationToken.None);
        Assert.Equal(2, service.Files.Count);
        await service.ExecuteAsync(CancellationToken.None);

        Assert.True(File.Exists(Path.Combine(dir, "上海", "photo.jpg")));
        Assert.True(File.Exists(Path.Combine(dir, "上海", "photo (2).jpg")));
    }

    [Fact]
    public async Task GeoSorter_PhotoWithoutGps_IsNotMoved()
    {
        string dir = workspace.Dir("photos");
        string photo = ImageFactory.CreateJpeg(Path.Combine(dir, "photo.jpg"));
        string geojson = DataFactory.WriteGeoJsonSquare(workspace.PathOf("areas.geojson"), "name", "上海", 31.2, 121.4);
        var service = new PhotoGeoSorterService(appConfig)
        {
            Config = new PhotoGeoSorterConfig
            {
                Dir = dir,
                VectorFile = geojson,
                FieldName = "name",
            },
        };

        await service.InitializeAsync(CancellationToken.None);
        var file = Assert.Single(service.Files);
        Assert.Null(file.Region);
        await service.ExecuteAsync(CancellationToken.None);

        Assert.True(File.Exists(photo));
        Assert.False(Directory.Exists(Path.Combine(dir, "上海")));
    }
}
