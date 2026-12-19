using System.Security.Cryptography;
using System.Text.Json;
using ArchiveMaster.Configs;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;

namespace ArchiveMaster.Tests.Core.Logic;

public class SecurePasswordTests : IDisposable
{
    private const string MasterPassword = "测试主密码";
    private readonly GlobalStateScope globalState = new();
    private readonly JsonSerializerOptions options = AppConfig.CreateJsonOptions();

    public SecurePasswordTests()
    {
        GlobalConfigs.Instance.MasterPassword = SecurePasswordStoreService.EncryptMasterPassword(MasterPassword);
    }

    public void Dispose()
    {
        globalState.Dispose();
    }

    [Fact]
    public void Write_ThenRead_RoundTripsEncryptedPassword()
    {
        var password = new SecurePassword("密码123") { Remember = true };

        string json = JsonSerializer.Serialize(password, options);
        string hex = JsonDocument.Parse(json).RootElement.GetString();

        Assert.Matches("^[0-9a-fA-F]{64,}$", hex);
        Assert.DoesNotContain("密码123", json);
        var restored = JsonSerializer.Deserialize<SecurePassword>(json, options);
        Assert.Equal("密码123", restored.Password);
        Assert.True(restored.Remember);
    }

    [Fact]
    public void Write_UsesFreshSaltAndNonce()
    {
        var password = new SecurePassword("password");

        string first = JsonSerializer.Serialize(password, options);
        string second = JsonSerializer.Serialize(password, options);

        Assert.NotEqual(first, second);
        Assert.Equal("password", JsonSerializer.Deserialize<SecurePassword>(first, options).Password);
        Assert.Equal("password", JsonSerializer.Deserialize<SecurePassword>(second, options).Password);
    }

    [Fact]
    public void Read_LegacyPlaintext_IsKeptWhenNotHexLike()
    {
        var restored = JsonSerializer.Deserialize<SecurePassword>("\"旧版明文\"", options);

        Assert.Equal("旧版明文", restored.Password);
        Assert.True(restored.Remember);

        string json = JsonSerializer.Serialize(restored, options);
        Assert.DoesNotContain("旧版明文", json);
        Assert.Matches("^\"[0-9a-fA-F]{64,}\"$", json);
    }

    [Theory]
    [InlineData("\"\"")]
    [InlineData("\"   \"")]
    public void Read_EmptyOrWhitespace_IsNotRemembered(string json)
    {
        var restored = JsonSerializer.Deserialize<SecurePassword>(json, options);

        Assert.Null(restored.Password);
        Assert.False(restored.Remember);
        Assert.Equal("\"\"", JsonSerializer.Serialize(restored, options));
    }

    [Fact]
    public void Read_NullRoot_ReturnsNullReference()
    {
        // System.Text.Json 对根节点 null 直接返回 null，不会进入转换器的 Null 分支
        Assert.Null(JsonSerializer.Deserialize<SecurePassword>("null", options));
    }

    [Fact]
    public void Write_NotRemembered_DoesNotStorePassword()
    {
        var password = new SecurePassword("不保存") { Remember = false };

        string json = JsonSerializer.Serialize(password, options);

        Assert.Equal("\"\"", json);
        var restored = JsonSerializer.Deserialize<SecurePassword>(json, options);
        Assert.Null(restored.Password);
        Assert.False(restored.Remember);
    }

    [Fact]
    public void Write_EmptyRememberedPassword_WritesEmptyString()
    {
        var password = new SecurePassword("") { Remember = true };

        Assert.Equal("\"\"", JsonSerializer.Serialize(password, options));
    }

    [Fact]
    public void Read_UnexpectedTokenType_ThrowsJsonException()
    {
        Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<SecurePassword>("123", options));
        Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<SecurePassword>("{}", options));
    }

    [Fact]
    public void Read_WithWrongMasterPassword_PreservesCiphertextOnWrite()
    {
        string encrypted = JsonSerializer.Serialize(new SecurePassword("秘密"), options);
        GlobalConfigs.Instance.MasterPassword = SecurePasswordStoreService.EncryptMasterPassword("另一个主密码");

        var restored = JsonSerializer.Deserialize<SecurePassword>(encrypted, options);

        Assert.Null(restored.Password);
        // 读取失败不能丢弃仍可能有效的密文：写回时应原样输出
        Assert.Equal(encrypted, JsonSerializer.Serialize(restored, options));
    }

    [Fact]
    public void Read_InvalidHexCiphertext_PreservesOriginalOnWrite()
    {
        string bogusCipherText = new string('a', 64);

        var restored = JsonSerializer.Deserialize<SecurePassword>($"\"{bogusCipherText}\"", options);

        Assert.Null(restored.Password);
        Assert.Equal($"\"{bogusCipherText}\"", JsonSerializer.Serialize(restored, options));
        // 明文旧格式（非十六进制）不受影响
        Assert.Equal("plain", JsonSerializer.Deserialize<SecurePassword>("\"plain\"", options).Password);
    }

    [Fact]
    public void Write_AfterFailedReadAndUserClear_WritesEmptyInsteadOfOldCiphertext()
    {
        string encrypted = JsonSerializer.Serialize(new SecurePassword("旧密码"), options);
        GlobalConfigs.Instance.MasterPassword = SecurePasswordStoreService.EncryptMasterPassword("另一个主密码");
        var restored = JsonSerializer.Deserialize<SecurePassword>(encrypted, options);
        Assert.Null(restored.Password);

        // 用户看到密码为空后主动清空；代码注释约定“用户主动清空密码仍应真正清空”
        restored.Password = "";

        Assert.Equal("\"\"", JsonSerializer.Serialize(restored, options));
    }

    [Fact]
    public void Write_WithBrokenMasterPassword_ThrowsInsteadOfSilentlyDroppingPassword()
    {
        GlobalConfigs.Instance.MasterPassword = "不是十六进制";
        var password = new SecurePassword("必须保存");

        var exception = Assert.Throws<InvalidOperationException>(
            () => JsonSerializer.Serialize(password, options));

        Assert.Contains("保存密码失败", exception.Message);
    }

    [Fact]
    public void AlwaysRememberProperty_WritesEvenWhenRememberIsFalse()
    {
        var config = new AlwaysRememberConfig
        {
            Key = new SecurePassword("始终保存") { Remember = false },
        };

        string json = JsonSerializer.Serialize(config, options);

        Assert.DoesNotContain("始终保存", json);
        Assert.Matches("\"Key\": \"[0-9a-fA-F]{64,}\"", json);
        var restored = JsonSerializer.Deserialize<AlwaysRememberConfig>(json, options);
        Assert.Equal("始终保存", restored.Key.Password);
        Assert.True(restored.Key.Remember);
    }

    [Fact]
    public void ImplicitConversions_RoundTripString()
    {
        SecurePassword password = "abc";
        string value = password;

        Assert.Equal("abc", value);
        Assert.Equal("abc", new SecurePassword("abc").Password);
    }

    [Fact]
    public void MasterPasswordEncryption_RoundTripsAndIsRandomized()
    {
        string first = SecurePasswordStoreService.EncryptMasterPassword(MasterPassword);
        string second = SecurePasswordStoreService.EncryptMasterPassword(MasterPassword);

        Assert.NotEqual(first, second);
        Assert.Equal(MasterPassword, SecurePasswordStoreService.DecryptMasterPassword(first));
        Assert.Equal(MasterPassword, SecurePasswordStoreService.DecryptMasterPassword(second));
        Assert.True(SecurePasswordStoreService.VerifyMasterPassword(MasterPassword, first));
        Assert.False(SecurePasswordStoreService.VerifyMasterPassword("错误", first));
    }

    [Fact]
    public void VerifyMasterPassword_InvalidInput_ReturnsFalse()
    {
        Assert.False(SecurePasswordStoreService.VerifyMasterPassword(MasterPassword, "不是十六进制"));
        Assert.False(SecurePasswordStoreService.VerifyMasterPassword(MasterPassword, "00"));
        Assert.ThrowsAny<Exception>(() => SecurePasswordStoreService.DecryptMasterPassword("不是十六进制"));
    }

    [Fact]
    public void StoredPassword_TamperedCiphertext_IsRejected()
    {
        string encrypted = SecurePasswordStoreService.SavePassword("内容", MasterPassword);
        char replaced = encrypted[^1] == '0' ? '1' : '0';
        string tampered = encrypted[..^1] + replaced;

        Assert.ThrowsAny<CryptographicException>(
            () => SecurePasswordStoreService.LoadPassword(tampered, MasterPassword));
        Assert.ThrowsAny<CryptographicException>(
            () => SecurePasswordStoreService.LoadPassword(encrypted, "错误主密码"));
    }

    [Fact]
    public void StoredPassword_CanStoreAndLoadEmptyAndUnicode()
    {
        foreach (string value in new[] { "", "中文密码🔒", " ", "a\nb" })
        {
            string encrypted = SecurePasswordStoreService.SavePassword(value, MasterPassword);
            Assert.Equal(value, SecurePasswordStoreService.LoadPassword(encrypted, MasterPassword));
        }
    }

    private sealed class AlwaysRememberConfig
    {
        [SecurePassword.SecurePasswordAlwaysRemember]
        public SecurePassword Key { get; set; } = new()
        {
            Remember = false,
        };
    }
}
