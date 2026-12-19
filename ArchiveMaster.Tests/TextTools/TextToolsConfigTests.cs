using System.Text;
using ArchiveMaster.Configs;
using ArchiveMaster.Tests.Infrastructure;

namespace ArchiveMaster.Tests.TextTools;

public class TextToolsConfigTests : IDisposable
{
    private readonly TempWorkspace workspace = new();

    public TextToolsConfigTests()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public void Dispose()
    {
        workspace.Dispose();
    }

    [Fact]
    public void EncodingConverterConfig_Check_PassesForValidConfiguration()
    {
        string dir = workspace.Dir("source");
        var config = new EncodingConverterConfig
        {
            Dir = dir,
            TargetEncoding = "UTF-8",
        };

        config.Check();

        config.TargetEncoding = "GB18030";
        config.Check();
    }

    [Fact]
    public void EncodingConverterConfig_Check_ValidatesDirectoriesAndEncoding()
    {
        string source = workspace.Dir("source");

        Assert.Contains("目录为空", Assert.Throws<Exception>(() =>
            new EncodingConverterConfig { TargetEncoding = "UTF-8" }.Check()).Message);

        Assert.Contains("目录不存在", Assert.Throws<Exception>(() =>
            new EncodingConverterConfig { Dir = workspace.PathOf("missing"), TargetEncoding = "UTF-8" }.Check()).Message);

        Assert.Contains("目标编码为空", Assert.Throws<Exception>(() =>
            new EncodingConverterConfig { Dir = source, TargetEncoding = " " }.Check()).Message);

        var invalid = Assert.Throws<ArgumentException>(() =>
            new EncodingConverterConfig { Dir = source, TargetEncoding = "no-such-encoding" }.Check());
        Assert.Contains("目标编码no-such-encoding无效", invalid.Message);
    }

    [Fact]
    public void EncodingConverterConfig_Check_ValidatesAnotherDirectory()
    {
        string source = workspace.Dir("source");
        var empty = new EncodingConverterConfig
        {
            Dir = source,
            TargetEncoding = "UTF-8",
            SaveToAnotherDir = true,
        };
        Assert.Contains("另存目录为空", Assert.Throws<Exception>(() => empty.Check()).Message);

        var missing = new EncodingConverterConfig
        {
            Dir = source,
            TargetEncoding = "UTF-8",
            SaveToAnotherDir = true,
            AnotherDir = workspace.PathOf("missing"),
        };
        Assert.Contains("另存目录不存在", Assert.Throws<Exception>(() => missing.Check()).Message);
    }

    [Fact]
    public void EncodingConverterConfig_Check_RejectsSameSourceAndTargetDirectory()
    {
        string source = workspace.Dir("source");
        var config = new EncodingConverterConfig
        {
            Dir = source,
            TargetEncoding = "UTF-8",
            SaveToAnotherDir = true,
            AnotherDir = source,
        };

        var exception = Assert.Throws<Exception>(() => config.Check());

        Assert.Contains("另存目录不能与源目录相同，也不能与源目录互相包含", exception.Message);
    }

    [Fact]
    public void EncodingConverterConfig_Check_RejectsNestedSourceAndTargetDirectories()
    {
        string root = workspace.Dir("root");
        string child = workspace.Dir("root", "child");

        var targetInsideSource = new EncodingConverterConfig
        {
            Dir = root,
            TargetEncoding = "UTF-8",
            SaveToAnotherDir = true,
            AnotherDir = child,
        };
        Assert.Contains("另存目录不能与源目录相同，也不能与源目录互相包含",
            Assert.Throws<Exception>(() => targetInsideSource.Check()).Message);

        var sourceInsideTarget = new EncodingConverterConfig
        {
            Dir = child,
            TargetEncoding = "UTF-8",
            SaveToAnotherDir = true,
            AnotherDir = root,
        };
        Assert.Contains("另存目录不能与源目录相同，也不能与源目录互相包含",
            Assert.Throws<Exception>(() => sourceInsideTarget.Check()).Message);
    }

    [Fact]
    public void EncodingConverterConfig_Check_AllowsSiblingDirectories()
    {
        string source = workspace.Dir("root", "source");
        string target = workspace.Dir("root", "target");
        var config = new EncodingConverterConfig
        {
            Dir = source,
            TargetEncoding = "UTF-8",
            SaveToAnotherDir = true,
            AnotherDir = target,
        };

        config.Check();
    }

    [Fact]
    public void EncodingConverterConfig_Check_DoesNotCheckAnotherDirectoryWhenNotSavingToAnotherDirectory()
    {
        string source = workspace.Dir("source");
        var config = new EncodingConverterConfig
        {
            Dir = source,
            TargetEncoding = "UTF-8",
            SaveToAnotherDir = false,
            AnotherDir = workspace.PathOf("missing"),
        };

        config.Check();
    }

    [Fact]
    public void TextEncryptionConfig_Check_ValidatesPasswordAndMarkers()
    {
        var noPassword = new TextEncryptionConfig();
        Assert.Contains("密码为空", Assert.Throws<Exception>(() => noPassword.Check()).Message);

        var valid = new TextEncryptionConfig
        {
            Password = new SecurePassword("password"),
        };
        valid.Check();

        valid.Prefix = "";
        Assert.Contains("密文前缀和后缀必须同时为空或同时非空",
            Assert.Throws<Exception>(() => valid.Check()).Message);

        valid.Prefix = "";
        valid.Suffix = "";
        valid.Check();

        valid.Prefix = "[[";
        valid.Suffix = "]]";
        valid.Check();
    }

    [Fact]
    public void TextRewriterConfig_Check_DoesNotThrowForEmptyConfiguration()
    {
        var config = new TextRewriterConfig();

        config.Check();
    }
}
