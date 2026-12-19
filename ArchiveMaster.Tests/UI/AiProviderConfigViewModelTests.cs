using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.ViewModels;

namespace ArchiveMaster.Tests.UI;

public class AiProviderConfigViewModelTests
{
    [Fact]
    public void Defaults_AreStable()
    {
        var vm = new AiProviderConfigViewModel();

        Assert.False(vm.IsDefault);
        Assert.NotNull(vm.Key);
        Assert.Equal("", vm.Model);
        Assert.Equal("", vm.Name);
        Assert.Equal(AiProviderType.OpenAI, vm.Type);
        Assert.Equal("", vm.Url);
        Assert.False(vm.SpecialTemperature);
        Assert.Equal(0.7, vm.Temperature);
        Assert.False(vm.SpecialTopP);
        Assert.Equal(0.9, vm.TopP);
        Assert.False(vm.SpecialMaxTokens);
        Assert.Equal(16384, vm.MaxTokens);
        Assert.Equal("", vm.ExtraParamsJson);
        Assert.False(vm.SupportJsonOutput);
    }

    [Fact]
    public void FromConfig_CopiesValuesAndEnablesSpecialFlagsOnlyForExplicitValues()
    {
        var config = new AiProviderConfig
        {
            Name = "供应商",
            Model = "model-x",
            Url = "http://example.invalid",
            Type = AiProviderType.Ollama,
            ExtraParamsJson = "{\"think\":false}",
            SupportJsonOutput = true,
            Temperature = 0.2,
            TopP = 0.8,
            MaxTokens = 4096,
            Key = new SecurePassword("secret"),
        };

        var vm = AiProviderConfigViewModel.FromConfig(config);

        Assert.Equal("供应商", vm.Name);
        Assert.Equal("model-x", vm.Model);
        Assert.Equal("http://example.invalid", vm.Url);
        Assert.Equal(AiProviderType.Ollama, vm.Type);
        Assert.Equal("{\"think\":false}", vm.ExtraParamsJson);
        Assert.True(vm.SupportJsonOutput);
        Assert.Same(config.Key, vm.Key);
        Assert.False(vm.IsDefault);
        Assert.True(vm.SpecialTemperature);
        Assert.Equal(0.2, vm.Temperature);
        Assert.True(vm.SpecialTopP);
        Assert.Equal(0.8, vm.TopP);
        Assert.True(vm.SpecialMaxTokens);
        Assert.Equal(4096, vm.MaxTokens);
    }

    [Fact]
    public void FromConfig_NullOptionalValues_KeepSpecialFlagsOffAndDefaults()
    {
        var config = new AiProviderConfig
        {
            Temperature = null,
            TopP = null,
            MaxTokens = null,
        };

        var vm = AiProviderConfigViewModel.FromConfig(config);

        Assert.False(vm.SpecialTemperature);
        Assert.Equal(0.7, vm.Temperature);
        Assert.False(vm.SpecialTopP);
        Assert.Equal(0.9, vm.TopP);
        Assert.False(vm.SpecialMaxTokens);
        Assert.Equal(16384, vm.MaxTokens);
    }

    [Fact]
    public void ToConfig_WritesSelectedValuesAndNullsForDisabledSpecialFlags()
    {
        var vm = new AiProviderConfigViewModel
        {
            Name = "供应商",
            Model = "model-y",
            Url = "http://example.invalid",
            Type = AiProviderType.OpenAI,
            ExtraParamsJson = "{}",
            SupportJsonOutput = true,
            Temperature = 0.1,
            TopP = 0.2,
            MaxTokens = 2048,
        };

        var config = vm.ToConfig();

        Assert.Equal("供应商", config.Name);
        Assert.Equal("model-y", config.Model);
        Assert.Equal("http://example.invalid", config.Url);
        Assert.Equal(AiProviderType.OpenAI, config.Type);
        Assert.Equal("{}", config.ExtraParamsJson);
        Assert.True(config.SupportJsonOutput);
        Assert.Same(vm.Key, config.Key);
        Assert.Null(config.Temperature);
        Assert.Null(config.TopP);
        Assert.Null(config.MaxTokens);

        vm.SpecialTemperature = true;
        vm.SpecialTopP = true;
        vm.SpecialMaxTokens = true;
        config = vm.ToConfig();

        Assert.Equal(0.1, config.Temperature);
        Assert.Equal(0.2, config.TopP);
        Assert.Equal(2048, config.MaxTokens);
    }

    [Fact]
    public void FromConfigThenToConfig_RoundTripsAllPersistedValues()
    {
        var original = new AiProviderConfig
        {
            Name = "往返",
            Model = "m",
            Url = "u",
            Type = AiProviderType.Ollama,
            ExtraParamsJson = "{\"a\":1}",
            SupportJsonOutput = false,
            Temperature = 1.5,
            TopP = 0.6,
            MaxTokens = 8192,
            Key = new SecurePassword("k"),
        };

        var roundTripped = AiProviderConfigViewModel.FromConfig(original).ToConfig();

        Assert.Equal(original.Name, roundTripped.Name);
        Assert.Equal(original.Model, roundTripped.Model);
        Assert.Equal(original.Url, roundTripped.Url);
        Assert.Equal(original.Type, roundTripped.Type);
        Assert.Equal(original.ExtraParamsJson, roundTripped.ExtraParamsJson);
        Assert.Equal(original.SupportJsonOutput, roundTripped.SupportJsonOutput);
        Assert.Equal(original.Temperature, roundTripped.Temperature);
        Assert.Equal(original.TopP, roundTripped.TopP);
        Assert.Equal(original.MaxTokens, roundTripped.MaxTokens);
        Assert.Same(original.Key, roundTripped.Key);
    }

    [Fact]
    public void IsDefault_IsNotPartOfPersistedConfig()
    {
        var vm = new AiProviderConfigViewModel
        {
            IsDefault = true,
        };

        var config = vm.ToConfig();

        Assert.True(vm.IsDefault);
        Assert.DoesNotContain("IsDefault", typeof(AiProviderConfig).GetProperties().Select(p => p.Name));
        Assert.NotNull(config);
    }
}
