using System.Text.Json;
using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;

namespace ArchiveMaster.Tests.Core.Logic;

public class GlobalConfigsTests
{
    [Fact]
    public void GetEmptyInstance_HasStableDefaults()
    {
        var config = GlobalConfigs.GetEmptyInstance();

        Assert.Equal("ArchiveMaster", GlobalConfigs.DefaultPassword);
        Assert.Equal(FilenameCasePolicy.Auto, config.FileNameCase);
        Assert.False(config.DebugMode);
        Assert.Equal(30, config.DebugModeLoopDelay);
        Assert.Equal(DeleteMode.RecycleBinPrefer, config.DeleteMode);
        Assert.Equal('-', config.FlattenPathSeparatorReplacement);
        Assert.True(config.IsMainViewPaneOpen);
        Assert.True(config.IsSmoothScrollingEnabled);
        Assert.Equal(50, config.CliMaxItems);
        Assert.Equal("", config.FFmpegDir);
        Assert.NotNull(config.AiProviders);
        Assert.True(SecurePasswordStoreService.VerifyMasterPassword(
            GlobalConfigs.DefaultPassword, config.MasterPassword));

        if (OperatingSystem.IsWindows())
        {
            Assert.Equal("ArchiveMaster回收站", config.SpecialDeleteFolderName);
        }
        else
        {
            Assert.EndsWith(".ArchiveMaster回收站", config.SpecialDeleteFolderName);
        }
    }

    [Fact]
    public void SpecialDeleteFolderName_IsIndependentPerInstance()
    {
        var first = GlobalConfigs.GetEmptyInstance();
        var second = GlobalConfigs.GetEmptyInstance();

        first.SpecialDeleteFolderName = "修改";

        Assert.Equal("修改", first.SpecialDeleteFolderName);
        Assert.NotEqual("修改", second.SpecialDeleteFolderName);
    }

    [Fact]
    public void AiProvidersConfig_DefaultProvider()
    {
        var config = new AiProvidersConfig();

        Assert.Single(config.Providers);
        var provider = config.CurrentProvider;
        Assert.Same(config.Providers[0], provider);
        Assert.Equal("请配置AI模型", provider.Name);
        Assert.Equal(AiProviderType.Ollama, provider.Type);
        Assert.Equal("qwen3:4b", provider.Model);
        Assert.Equal("http://localhost:11434", provider.Url);
        Assert.NotNull(provider.Key);
        Assert.True(provider.SupportJsonOutput);
        Assert.Null(provider.Temperature);
        Assert.Null(provider.TopP);
        Assert.Null(provider.MaxTokens);
        Assert.Equal("", provider.ExtraParamsJson);
        config.Check();
    }

    [Fact]
    public void AiProvidersConfig_EmptyProviders_CreatesDefaultOnAccess()
    {
        var config = new AiProvidersConfig { Providers = [] };

        var provider = config.CurrentProvider;

        Assert.NotNull(provider);
        Assert.Single(config.Providers);
        Assert.Same(provider, config.Providers[0]);
        Assert.Equal(0, config.CurrentProviderIndex);
        Assert.Equal("请配置AI模型", provider.Name);
    }

    [Fact]
    public void AiProvidersConfig_CurrentProviderIndex_IsClamped()
    {
        var first = new AiProviderConfig { Name = "A" };
        var second = new AiProviderConfig { Name = "B" };
        var config = new AiProvidersConfig { Providers = [first, second] };

        config.CurrentProviderIndex = -10;
        Assert.Same(first, config.CurrentProvider);
        Assert.Equal(0, config.CurrentProviderIndex);

        config.CurrentProviderIndex = 10;
        Assert.Same(second, config.CurrentProvider);
        Assert.Equal(1, config.CurrentProviderIndex);
    }

    [Fact]
    public void AiProvidersConfig_ChangingIndexNotifiesCurrentProvider()
    {
        var config = new AiProvidersConfig
        {
            Providers = [new AiProviderConfig { Name = "A" }, new AiProviderConfig { Name = "B" }],
        };
        var changed = new List<string>();
        config.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        config.CurrentProviderIndex = 1;

        Assert.Contains(nameof(AiProvidersConfig.CurrentProvider), changed);
        Assert.Contains(nameof(AiProvidersConfig.CurrentProviderIndex), changed);
    }

    [Fact]
    public void AiProvidersConfig_CurrentProviderIsNotSerialized()
    {
        var config = new AiProvidersConfig();

        string json = JsonSerializer.Serialize(config);

        Assert.Contains("\"Providers\"", json);
        Assert.Contains("\"CurrentProviderIndex\"", json);
        Assert.DoesNotContain("\"CurrentProvider\"", json);
    }

    [Fact]
    public void AiProviderConfig_DefaultsToOpenAiAndCanHoldAllOptions()
    {
        var provider = new AiProviderConfig();

        Assert.Equal(AiProviderType.OpenAI, provider.Type);
        Assert.Equal("", provider.Name);
        Assert.Equal("", provider.Model);
        Assert.Equal("", provider.Url);
        Assert.Equal("", provider.ExtraParamsJson);
        Assert.True(provider.SupportJsonOutput);
        Assert.Null(provider.Temperature);
        Assert.Null(provider.TopP);
        Assert.Null(provider.MaxTokens);
        Assert.NotNull(provider.Key);
    }
}
