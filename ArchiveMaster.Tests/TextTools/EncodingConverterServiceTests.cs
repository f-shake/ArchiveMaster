using System.Reflection;
using System.Text;
using ArchiveMaster.Configs;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;

namespace ArchiveMaster.Tests.TextTools;

public class EncodingConverterServiceTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly AppConfig appConfig;
    private readonly List<EncodingConverterService> services = [];

    public EncodingConverterServiceTests()
    {
        appConfig = TestAppConfig.Create(workspace);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public void Dispose()
    {
        foreach (var service in services)
        {
            service.Dispose();
        }

        workspace.Dispose();
        globalState.Dispose();
    }

    private EncodingConverterService CreateService(EncodingConverterConfig config)
    {
        var service = new EncodingConverterService(appConfig) { Config = config };
        services.Add(service);
        return service;
    }

    [Fact]
    public async Task InitializeAsync_InvalidTargetEncoding_ThrowsWithFriendlyMessage()
    {
        var service = CreateService(new EncodingConverterConfig
        {
            Dir = workspace.Dir("source"),
            TargetEncoding = "no-such-encoding",
        });

        var exception = await Assert.ThrowsAsync<Exception>(() => service.InitializeAsync(CancellationToken.None));

        Assert.Contains("无法识别目标编码：no-such-encoding", exception.Message);
    }

    [Fact]
    public async Task InitializeAsync_Utf8Files_SelectionDependsOnWithBom()
    {
        string dir = workspace.Dir("source");
        string content = string.Concat(Enumerable.Repeat(
            "这是一段包含大量中文的测试文本，用于确认编码检测结果应当为UTF-8。\n", 5));
        workspace.WriteText("source/with-bom.txt", content, new UTF8Encoding(true));
        workspace.WriteText("source/without-bom.txt", content, new UTF8Encoding(false));

        var config = new EncodingConverterConfig
        {
            Dir = dir,
            TargetEncoding = "UTF-8",
            WithBom = null,
        };
        var service = CreateService(config);
        await service.InitializeAsync(CancellationToken.None);
        Assert.All(service.Files, p => Assert.False(p.IsChecked));

        config.WithBom = false;
        await service.InitializeAsync(CancellationToken.None);
        Assert.True(service.Files.Single(p => p.Name == "with-bom.txt").IsChecked);
        Assert.False(service.Files.Single(p => p.Name == "without-bom.txt").IsChecked);

        config.WithBom = true;
        await service.InitializeAsync(CancellationToken.None);
        Assert.False(service.Files.Single(p => p.Name == "with-bom.txt").IsChecked);
        Assert.True(service.Files.Single(p => p.Name == "without-bom.txt").IsChecked);
    }

    [Fact]
    public async Task ExecuteAsync_InSameDirectory_WritesConvertedFileAndKeepsBackup()
    {
        string dir = workspace.Dir("source");
        const string content = "中文内容";
        workspace.WriteText("source/chinese.txt", content, new UTF8Encoding(false));
        var service = CreateService(new EncodingConverterConfig
        {
            Dir = dir,
            TargetEncoding = "GB18030",
        });

        await service.InitializeAsync(CancellationToken.None);
        Assert.True(service.Files.Single().IsChecked);
        await service.ExecuteAsync(CancellationToken.None);

        string converted = File.ReadAllText(Path.Combine(dir, "chinese.txt"),
            Encoding.GetEncoding("GB18030"));
        Assert.Equal(content, converted);

        string backup = Assert.Single(Directory.GetFiles(dir, "chinese.txt.*.bak"));
        Assert.Equal(content, await File.ReadAllTextAsync(backup, new UTF8Encoding(false),
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ExecuteAsync_SaveToAnotherDirectory_PreservesRelativePath()
    {
        string source = workspace.Dir("source");
        string target = workspace.Dir("target");
        workspace.WriteText("source/sub/chinese.txt", "中文内容", new UTF8Encoding(false));
        var service = CreateService(new EncodingConverterConfig
        {
            Dir = source,
            TargetEncoding = "GB18030",
            SaveToAnotherDir = true,
            AnotherDir = target,
        });

        await service.InitializeAsync(CancellationToken.None);
        await service.ExecuteAsync(CancellationToken.None);

        string output = Path.Combine(target, "sub", "chinese.txt");
        Assert.True(File.Exists(output));
        Assert.Equal("中文内容",
            await File.ReadAllTextAsync(output, Encoding.GetEncoding("GB18030"),
                TestContext.Current.CancellationToken));
        Assert.False(File.Exists(Path.Combine(target, "chinese.txt")));
    }

    [Fact]
    public async Task ExecuteAsync_WithBom_WritesUtf8Bom()
    {
        string source = workspace.Dir("source");
        string target = workspace.Dir("target");
        workspace.WriteText("source/chinese.txt", "中文内容", new UTF8Encoding(false));
        var service = CreateService(new EncodingConverterConfig
        {
            Dir = source,
            TargetEncoding = "UTF-8",
            WithBom = true,
            SaveToAnotherDir = true,
            AnotherDir = target,
        });

        await service.InitializeAsync(CancellationToken.None);
        await service.ExecuteAsync(CancellationToken.None);

        byte[] bytes = await File.ReadAllBytesAsync(Path.Combine(target, "chinese.txt"),
            TestContext.Current.CancellationToken);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        Assert.Equal("中文内容", Encoding.UTF8.GetString(bytes[3..]));
    }

    [Fact]
    public async Task ExecuteAsync_SkipsUncheckedFiles()
    {
        string dir = workspace.Dir("source");
        workspace.WriteText("source/ascii.txt", "plain ascii", Encoding.ASCII);
        workspace.WriteText("source/chinese.txt", "中文内容", new UTF8Encoding(false));
        var service = CreateService(new EncodingConverterConfig
        {
            Dir = dir,
            TargetEncoding = "GB18030",
        });

        await service.InitializeAsync(CancellationToken.None);
        Assert.False(service.Files.Single(p => p.Name == "ascii.txt").IsChecked);
        Assert.True(service.Files.Single(p => p.Name == "chinese.txt").IsChecked);
        await service.ExecuteAsync(CancellationToken.None);

        Assert.Equal("plain ascii", await File.ReadAllTextAsync(Path.Combine(dir, "ascii.txt"),
            TestContext.Current.CancellationToken));
        Assert.Empty(Directory.GetFiles(dir, "ascii.txt.*.bak"));
        Assert.Single(Directory.GetFiles(dir, "chinese.txt.*.bak"));
    }

    [Theory]
    [InlineData("UTF-8", true, 3)]
    [InlineData("UTF-8", false, 0)]
    [InlineData("UTF-32", true, 4)]
    [InlineData("UTF-32", false, 0)]
    public void PrepareTargetEncoding_AppliesWithBomSetting(string encodingName, bool withBom, int preambleLength)
    {
        var service = CreateService(new EncodingConverterConfig
        {
            Dir = workspace.Dir("source"),
            TargetEncoding = encodingName,
            WithBom = withBom,
        });

        InvokePrepareTargetEncoding(service);

        Encoding targetEncoding = GetPrivateField<Encoding>(service, "targetEncoding");
        bool targetBom = GetPrivateField<bool>(service, "targetBom");
        Assert.Equal(withBom, targetBom);
        Assert.Equal(preambleLength, targetEncoding.GetPreamble().Length);
    }

    [Fact]
    public void PrepareTargetEncoding_Utf16_AppliesWithBomSetting()
    {
        var withoutBom = CreateService(new EncodingConverterConfig
        {
            Dir = workspace.Dir("source"),
            TargetEncoding = "UTF-16",
            WithBom = false,
        });
        InvokePrepareTargetEncoding(withoutBom);
        Assert.Empty(GetPrivateField<Encoding>(withoutBom, "targetEncoding").GetPreamble());
        Assert.False(GetPrivateField<bool>(withoutBom, "targetBom"));

        var withBom = CreateService(new EncodingConverterConfig
        {
            Dir = workspace.Dir("source"),
            TargetEncoding = "UTF-16",
            WithBom = true,
        });
        InvokePrepareTargetEncoding(withBom);
        Assert.Equal(2, GetPrivateField<Encoding>(withBom, "targetEncoding").GetPreamble().Length);
        Assert.True(GetPrivateField<bool>(withBom, "targetBom"));
    }

    [Fact]
    public void PrepareTargetEncoding_SwitchAwayFromUtf8_ResetsBomState()
    {
        var service = CreateService(new EncodingConverterConfig
        {
            Dir = workspace.Dir("source"),
            TargetEncoding = "UTF-8",
            WithBom = true,
        });
        InvokePrepareTargetEncoding(service);
        Assert.True(GetPrivateField<bool>(service, "targetBom"));

        service.Config.TargetEncoding = "GB18030";
        service.Config.WithBom = false;
        InvokePrepareTargetEncoding(service);

        Assert.False(GetPrivateField<bool>(service, "targetBom"));
    }

    private static void InvokePrepareTargetEncoding(EncodingConverterService service)
    {
        MethodInfo method = typeof(EncodingConverterService).GetMethod("PrepareTargetEncoding",
            BindingFlags.NonPublic | BindingFlags.Instance)!;
        method.Invoke(service, null);
    }

    private static T GetPrivateField<T>(EncodingConverterService service, string name)
    {
        FieldInfo field = typeof(EncodingConverterService).GetField(name,
            BindingFlags.NonPublic | BindingFlags.Instance)!;
        return (T)field.GetValue(service)!;
    }
}
