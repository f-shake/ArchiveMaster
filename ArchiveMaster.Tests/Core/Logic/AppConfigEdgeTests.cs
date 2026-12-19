using System.Text.Json;
using ArchiveMaster.Configs;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;

namespace ArchiveMaster.Tests.Core.Logic;

public class AppConfigEdgeTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public void SetCurrentPreset_PersistsAndFallsBackWhenPresetIsRemoved()
    {
        var appConfig = TestAppConfig.Create(workspace);
        appConfig.RegisterConfig(new ConfigMetadata(typeof(SampleConfig)));
        appConfig.GetOrCreateConfig<SampleConfig>("SampleConfig", "第一");
        appConfig.GetOrCreateConfig<SampleConfig>("SampleConfig", "第二");

        appConfig.SetCurrentPreset("SampleConfig", "第二");
        appConfig.Save();

        var reloaded = TestAppConfig.Create(workspace);
        reloaded.RegisterConfig(new ConfigMetadata(typeof(SampleConfig)));
        reloaded.Initialize();
        Assert.Equal("第二", reloaded.GetCurrentPreset("SampleConfig"));

        var second = appConfig.GetOrCreateConfig<SampleConfig>("SampleConfig", "第二");
        second.Value = "内容";
        appConfig.RemovePreset<SampleConfig>("SampleConfig", "第二");

        // 当前预设被删除后必须回落到仍然存在的预设，不能返回已不存在的名字
        Assert.Equal("第一", appConfig.GetCurrentPreset("SampleConfig"));
        Assert.Equal(["第一"], appConfig.GetPresets("SampleConfig"));
        Assert.Same(appConfig.GetOrCreateConfig<SampleConfig>("SampleConfig", "第一"),
            appConfig.GetOrCreateConfig<SampleConfig>("SampleConfig", "第一"));
    }

    [Fact]
    public void GetCurrentPreset_UnknownCurrentValueFallsBackToFirstPreset()
    {
        var appConfig = TestAppConfig.Create(workspace);
        appConfig.RegisterConfig(new ConfigMetadata(typeof(SampleConfig)));
        appConfig.GetOrCreateConfig<SampleConfig>("SampleConfig", "甲");
        appConfig.GetOrCreateConfig<SampleConfig>("SampleConfig", "乙");
        appConfig.SetCurrentPreset("SampleConfig", "已经被删除");

        Assert.Equal("甲", appConfig.GetCurrentPreset("SampleConfig"));
    }

    [Fact]
    public void GetPresets_EmptyGroupReturnsDefaultAndUnknownGroupThrows()
    {
        var appConfig = TestAppConfig.Create(workspace);
        appConfig.RegisterConfig(new ConfigMetadata(typeof(SampleConfig), "空组"));

        Assert.Equal([AppConfig.DefaultPresetName], appConfig.GetPresets("空组"));
        Assert.Equal(AppConfig.DefaultPresetName, appConfig.GetCurrentPreset("空组"));

        var exception = Assert.Throws<Exception>(() => appConfig.GetPresets("不存在的组"));
        Assert.Contains("没有组名为不存在的组", exception.Message);
    }

    [Fact]
    public void GetOrCreateConfigWithDefaultKey_UsesTypeName()
    {
        var appConfig = TestAppConfig.Create(workspace);
        appConfig.RegisterConfig(new ConfigMetadata(typeof(SampleConfig)));

        var config = appConfig.GetOrCreateConfigWithDefaultKey<SampleConfig>("预设");
        config.Value = "按默认键";

        Assert.Same(config, appConfig.GetOrCreateConfig<SampleConfig>(nameof(SampleConfig), "预设"));
        Assert.True(appConfig.HasPreset(typeof(SampleConfig), "预设"));
    }

    [Fact]
    public void ClearAllPassword_ResetsTopLevelSecurePasswords()
    {
        var appConfig = TestAppConfig.Create(workspace);
        appConfig.RegisterConfig(new ConfigMetadata(typeof(PasswordConfig)));
        var config = appConfig.GetOrCreateConfig<PasswordConfig>("PasswordConfig");
        config.Password = new SecurePassword("secret");
        config.PlainText = "保持不变";

        appConfig.ClearAllPassword();

        Assert.Null(config.Password.Password);
        Assert.Equal("保持不变", config.PlainText);
    }

    [Fact]
    public void GetOrCreateConfig_TypeMismatchThrowsInvalidCastException()
    {
        var appConfig = TestAppConfig.Create(workspace);
        appConfig.RegisterConfig(new ConfigMetadata
        {
            Key = "SameKey",
            Type = typeof(SampleConfig),
            Group = "SameKey",
        });

        var other = appConfig.GetOrCreateConfig<OtherConfig>("SameKey");
        Assert.IsType<OtherConfig>(other);

        var generic = Assert.Throws<InvalidCastException>(
            () => appConfig.GetOrCreateConfig<SampleConfig>("SameKey"));
        Assert.Contains("类型", generic.Message);

        var byType = Assert.Throws<InvalidCastException>(() => appConfig.GetOrCreateConfig(typeof(SampleConfig)));
        Assert.Contains(nameof(SampleConfig), byType.Message);
    }

    [Fact]
    public void GetOrCreateConfig_ByType_CreatesAndResolvesInstance()
    {
        var appConfig = TestAppConfig.Create(workspace);
        appConfig.RegisterConfig(new ConfigMetadata(typeof(SampleConfig)));

        var created = appConfig.GetOrCreateConfig(typeof(SampleConfig), "新预设");
        Assert.IsType<SampleConfig>(created);
        Assert.Same(created, appConfig.GetOrCreateConfig<SampleConfig>("SampleConfig", "新预设"));

        var unknown = Assert.Throws<Exception>(() => appConfig.GetOrCreateConfig(typeof(OtherConfig)));
        Assert.Contains($"没有注册类型为{nameof(OtherConfig)}的配置", unknown.Message);
        Assert.False(appConfig.HasPreset(typeof(OtherConfig), AppConfig.DefaultPresetName));
    }

    [Fact]
    public void ArgumentValidation_RejectsEmptyOrNullArguments()
    {
        var appConfig = TestAppConfig.Create(workspace);

        Assert.Throws<ArgumentNullException>(() => appConfig.RegisterConfig(null));
        Assert.ThrowsAny<ArgumentException>(() => appConfig.GetOrCreateConfig<SampleConfig>(""));
        Assert.Throws<ArgumentNullException>(() => appConfig.GetOrCreateConfig(null));
        Assert.ThrowsAny<ArgumentException>(() => appConfig.GetPresets(""));
        Assert.ThrowsAny<ArgumentException>(() => appConfig.GetCurrentPreset(""));
        Assert.ThrowsAny<ArgumentException>(() => appConfig.SetCurrentPreset("组", ""));
        Assert.ThrowsAny<ArgumentException>(() => appConfig.SetCurrentPreset("", "预设"));
        Assert.ThrowsAny<ArgumentException>(() => appConfig.RenamePreset("", "a", "b"));
        Assert.ThrowsAny<ArgumentException>(() => appConfig.RenamePreset("组", "", "b"));
        Assert.ThrowsAny<ArgumentException>(() => appConfig.RenamePreset("组", "a", ""));
        Assert.ThrowsAny<ArgumentException>(() => appConfig.RemovePreset<SampleConfig>("", "a"));
        Assert.ThrowsAny<ArgumentException>(() => appConfig.RemovePreset<SampleConfig>("SampleConfig", ""));
    }

    [Fact]
    public void RegisterConfig_DuplicateKeyThrows()
    {
        var appConfig = TestAppConfig.Create(workspace);
        appConfig.RegisterConfig(new ConfigMetadata(typeof(SampleConfig)));

        Assert.Throws<ArgumentException>(() => appConfig.RegisterConfig(new ConfigMetadata(typeof(SampleConfig))));
    }

    [Theory]
    [InlineData("""{"Groups": {}}""", "配置文件内不包含Modules")]
    [InlineData("""{"Modules": []}""", "配置文件内不包含Groups")]
    [InlineData("""{"Modules": [], "Groups": []}""", "配置文件内的Groups不是Json Object")]
    [InlineData("""{"Modules": {}, "Groups": {}}""", "配置文件内的Modules不是Json Array")]
    [InlineData("""[]""", "配置文件内不是Json Object")]
    public void Initialize_MalformedStructure_SetsLoadErrorWithCause(string json, string expectedMessage)
    {
        string path = workspace.WriteText("configs.json", json);
        var appConfig = new AppConfig(path);
        appConfig.RegisterConfig(new ConfigMetadata(typeof(SampleConfig)));

        appConfig.Initialize();

        Assert.NotNull(appConfig.LoadError);
        Assert.NotNull(appConfig.LoadError.InnerException);
        Assert.Contains(expectedMessage, appConfig.LoadError.InnerException.Message);
    }

    [Fact]
    public void Initialize_FailedParseDoesNotExposePartiallyLoadedConfig()
    {
        // 文档约定加载失败时回退默认配置并记录 LoadError。此用例在存在字段不兼容时验证该约定：
        // 目前 ParseModules 已先把模块塞进 configs，随后 ParseGroups 失败，导致“默认配置”实际是半截配置。
        workspace.WriteText("configs.json", """
                                          {
                                            "Modules": [
                                              { "Key": "SampleConfig", "Preset": "默认", "Config": { "Value": "半截数据" } }
                                            ],
                                            "Groups": []
                                          }
                                          """);
        var appConfig = new AppConfig(workspace.PathOf("configs.json"));
        appConfig.RegisterConfig(new ConfigMetadata(typeof(SampleConfig)));

        appConfig.Initialize();

        Assert.NotNull(appConfig.LoadError);
        Assert.Equal("", appConfig.GetOrCreateConfig<SampleConfig>("SampleConfig").Value);
    }

    [Fact]
    public void Initialize_OldFlatFormat_MigratesSpecialCollections()
    {
        var appConfig = TestAppConfig.Create(workspace);
        RegisterMigrationConfigs(appConfig);
        workspace.WriteText("configs.json", """
                                          {
                                            "SampleConfig": { "Value": "旧格式" },
                                            "PhotoSlimmingCollectionConfig": {
                                              "List": [
                                                { "Name": "压缩预设", "Value": "照片" }
                                              ]
                                            },
                                            "OfflineSyncConfig": {
                                              "ConfigCollection": {
                                                "同步预设": {
                                                  "Step1": { "Value": "步骤1" },
                                                  "Step2": { "Value": "步骤2" },
                                                  "Step3": { "Value": "步骤3" }
                                                }
                                              }
                                            }
                                          }
                                          """);

        appConfig.Initialize();

        Assert.Null(appConfig.LoadError);
        Assert.Equal("旧格式", appConfig.GetOrCreateConfig<SampleConfig>("SampleConfig").Value);
        Assert.Equal("照片",
            appConfig.GetOrCreateConfig<SampleConfig>("PhotoSlimmingConfig", "压缩预设").Value);
        Assert.Equal("步骤1",
            appConfig.GetOrCreateConfig<SampleConfig>("OfflineSyncStep1Config", "同步预设").Value);
        Assert.Equal("步骤2",
            appConfig.GetOrCreateConfig<SampleConfig>("OfflineSyncStep2Config", "同步预设").Value);
        Assert.Equal("步骤3",
            appConfig.GetOrCreateConfig<SampleConfig>("OfflineSyncStep3Config", "同步预设").Value);
        Assert.Equal(["压缩预设"], appConfig.GetPresets("PhotoSlimmingConfig"));
        Assert.Equal(["同步预设"], appConfig.GetPresets("OfflineSyncStep1Config"));

        // 迁移结果应当能以新格式落盘并被再次加载
        appConfig.Save();
        var reloaded = TestAppConfig.Create(workspace);
        RegisterMigrationConfigs(reloaded);
        reloaded.Initialize();
        Assert.Null(reloaded.LoadError);
        Assert.Equal("步骤3",
            reloaded.GetOrCreateConfig<SampleConfig>("OfflineSyncStep3Config", "同步预设").Value);
    }

    [Fact]
    public void Initialize_FillsMissingNonSystemObjectsButKeepsSystemNulls()
    {
        workspace.WriteText("configs.json", """
                                          {
                                            "Modules": [
                                              {
                                                "Key": "NestedConfig",
                                                "Preset": "默认",
                                                "Config": { "Nested": null, "Text": null, "List": null, "Uncreatable": null }
                                              }
                                            ],
                                            "Groups": {}
                                          }
                                          """);
        var appConfig = new AppConfig(workspace.PathOf("configs.json"));
        appConfig.RegisterConfig(new ConfigMetadata(typeof(NestedConfig)));

        appConfig.Initialize();

        Assert.Null(appConfig.LoadError);
        var config = appConfig.GetOrCreateConfig<NestedConfig>("NestedConfig");
        Assert.NotNull(config.Nested);
        Assert.Null(config.Nested.Value);
        Assert.Null(config.Text);
        Assert.Null(config.List);
        Assert.Null(config.Uncreatable);
    }

    [Theory]
    [InlineData("""{"Modules": [], "Groups": {}, "Globals": {"DebugMode": false}}""")]
    [InlineData("""{"Modules": [], "Groups": {}, "Globals": null}""")]
    public void Initialize_GlobalsWithoutSpecialDeleteFolderName_UsesPlatformDefault(string json)
    {
        string path = workspace.WriteText("configs.json", json);
        var appConfig = new AppConfig(path);
        appConfig.RegisterConfig(new ConfigMetadata(typeof(SampleConfig)));

        appConfig.Initialize();

        Assert.Null(appConfig.LoadError);
        Assert.False(string.IsNullOrWhiteSpace(GlobalConfigs.Instance.SpecialDeleteFolderName));
        Assert.Equal(GlobalConfigs.GetEmptyInstance().SpecialDeleteFolderName,
            GlobalConfigs.Instance.SpecialDeleteFolderName);
    }

    [Theory]
    [InlineData("""{"Key": "SampleConfig", "Preset": "默认", "Config": null}""")]
    [InlineData("""{"Key": "SampleConfig", "Preset": "默认"}""")]
    public void Initialize_NullModuleConfig_FallsBackToDefaultInstance(string moduleJson)
    {
        workspace.WriteText("configs.json", $$"""
                                          {
                                            "Modules": [{{moduleJson}}],
                                            "Groups": {}
                                          }
                                          """);
        var appConfig = new AppConfig(workspace.PathOf("configs.json"));
        appConfig.RegisterConfig(new ConfigMetadata(typeof(SampleConfig)));

        appConfig.Initialize();

        Assert.Null(appConfig.LoadError);
        // 缺少配置对象时应恢复默认实例，而不是在 GetOrCreateConfig 抛出类型不匹配
        Assert.Equal("", appConfig.GetOrCreateConfig<SampleConfig>("SampleConfig").Value);
    }

    [Fact]
    public void Save_SecurePasswordFailureWrapsIOExceptionAndCleansTempFile()
    {
        var appConfig = TestAppConfig.Create(workspace);
        appConfig.RegisterConfig(new ConfigMetadata(typeof(PasswordConfig)));
        appConfig.GetOrCreateConfig<PasswordConfig>("PasswordConfig").Password = new SecurePassword("secret");
        GlobalConfigs.Instance.MasterPassword = "这不是十六进制";

        var exception = Assert.Throws<IOException>(() => appConfig.Save());

        Assert.Contains("保存配置到", exception.Message);
        Assert.False(File.Exists(appConfig.ConfigPath));
        Assert.False(File.Exists(appConfig.ConfigPath + ".tmp"));
    }

    [Fact]
    public void LoadNextStart_RestoresCurrentGlobalsAndAppliesOnNextStart()
    {
        var appConfig = TestAppConfig.Create(workspace);
        appConfig.RegisterConfig(new ConfigMetadata(typeof(SampleConfig)));
        GlobalConfigs previous = GlobalConfigs.Instance;
        Assert.False(previous.DebugMode);
        string imported = workspace.WriteText("import.json", """
                                                         {
                                                           "Modules": [
                                                             { "Key": "SampleConfig", "Preset": "默认", "Config": { "Value": "导入值" } }
                                                           ],
                                                           "Groups": {},
                                                           "Globals": { "DebugMode": true }
                                                         }
                                                         """);

        appConfig.LoadNextStart(imported);

        Assert.True(File.Exists(imported));
        Assert.True(File.Exists(appConfig.ConfigPath + AppConfig.NextStartLoadConfigExtension));
        Assert.Same(previous, GlobalConfigs.Instance);
        Assert.False(GlobalConfigs.Instance.DebugMode);

        var next = TestAppConfig.Create(workspace);
        next.RegisterConfig(new ConfigMetadata(typeof(SampleConfig)));
        next.Initialize();
        Assert.Null(next.LoadError);
        Assert.Equal("导入值", next.GetOrCreateConfig<SampleConfig>("SampleConfig").Value);
        Assert.True(GlobalConfigs.Instance.DebugMode);
    }

    [Fact]
    public void LoadNextStart_MissingFileThrowsAndDoesNotCreatePendingFile()
    {
        var appConfig = TestAppConfig.Create(workspace);
        appConfig.RegisterConfig(new ConfigMetadata(typeof(SampleConfig)));

        Assert.Throws<FileNotFoundException>(() =>
            appConfig.LoadNextStart(workspace.PathOf("missing.json")));
        Assert.False(File.Exists(appConfig.ConfigPath + AppConfig.NextStartLoadConfigExtension));
    }

    [Fact]
    public void CreateJsonOptions_ExposesStandardConvertersAndUnicodeEncoder()
    {
        JsonSerializerOptions options = AppConfig.CreateJsonOptions();

        Assert.True(options.WriteIndented);
        Assert.Contains(options.Converters, c => c is SecurePassword.JsonConverter);
        Assert.Contains("中文", JsonSerializer.Serialize(new { Value = "中文" }, options));
        Assert.DoesNotContain("\\u4e2d", JsonSerializer.Serialize(new { Value = "中文" }, options));
    }

    [Fact]
    public void ConfigMetadataAndItem_Defaults()
    {
        var metadata = new ConfigMetadata(typeof(SampleConfig));
        Assert.Equal(nameof(SampleConfig), metadata.Key);
        Assert.Equal(nameof(SampleConfig), metadata.Group);

        var grouped = new ConfigMetadata(typeof(OtherConfig), "共享组");
        Assert.Equal(nameof(OtherConfig), grouped.Key);
        Assert.Equal("共享组", grouped.Group);

        var sample = new SampleConfig { Value = "v" };
        var item = new ConfigItem("键", sample, "预设", "组");
        Assert.Equal("键", item.Key);
        Assert.Same(sample, item.Config);
        Assert.Equal("预设", item.Preset);
        Assert.Equal("组", item.Group);
    }

    [Fact]
    public void Initialize_GlobalsWithAlwaysRememberPassword_DecryptsOnSecondPass()
    {
        GlobalConfigs originalInstance = GlobalConfigs.Instance;
        originalInstance.MasterPassword = SecurePasswordStoreService.EncryptMasterPassword("主密码");
        var originalProviders = originalInstance.AiProviders;
        try
        {
            originalInstance.AiProviders = new AiProvidersConfig
            {
                Providers =
                [
                    new AiProviderConfig
                    {
                        Name = "供应商",
                        Model = "m",
                        Url = "http://localhost",
                        Key = new SecurePassword("key-secret"),
                    },
                ],
            };
            var saved = TestAppConfig.Create(workspace);
            saved.RegisterConfig(new ConfigMetadata(typeof(SampleConfig)));
            saved.Save();

            // 换一个当前主密码，验证读取时使用的是文件内的 MasterPassword
            GlobalConfigs.Instance.MasterPassword = SecurePasswordStoreService.EncryptMasterPassword("另一个主密码");
            var loaded = TestAppConfig.Create(workspace);
            loaded.RegisterConfig(new ConfigMetadata(typeof(SampleConfig)));
            loaded.Initialize();

            Assert.Null(loaded.LoadError);
            Assert.Equal("主密码", SecurePasswordStoreService.DecryptMasterPassword(GlobalConfigs.Instance.MasterPassword));
            Assert.Equal("key-secret", GlobalConfigs.Instance.AiProviders.CurrentProvider.Key.Password);
        }
        finally
        {
            originalInstance.AiProviders = originalProviders;
        }
    }

    private static void RegisterMigrationConfigs(AppConfig appConfig)
    {
        appConfig.RegisterConfig(new ConfigMetadata
        {
            Key = nameof(SampleConfig),
            Type = typeof(SampleConfig),
            Group = nameof(SampleConfig),
        });
        appConfig.RegisterConfig(new ConfigMetadata
        {
            Key = "PhotoSlimmingConfig",
            Type = typeof(SampleConfig),
            Group = "PhotoSlimmingConfig",
        });
        for (int i = 1; i <= 3; i++)
        {
            appConfig.RegisterConfig(new ConfigMetadata
            {
                Key = $"OfflineSyncStep{i}Config",
                Type = typeof(SampleConfig),
                Group = $"OfflineSyncStep{i}Config",
            });
        }
    }

    private sealed class SampleConfig : ConfigBase
    {
        public string Value { get; set; } = "";

        public override void Check()
        {
        }
    }

    private sealed class OtherConfig : ConfigBase
    {
        public override void Check()
        {
        }
    }

    private sealed class PasswordConfig : ConfigBase
    {
        public SecurePassword Password { get; set; } = new SecurePassword();
        public string PlainText { get; set; } = "";

        public override void Check()
        {
        }
    }

    private sealed class NestedConfig : ConfigBase
    {
        public NestedValue Nested { get; set; }
        public string Text { get; set; }
        public List<string> List { get; set; }
        public UncreatableNested Uncreatable { get; set; }

        public override void Check()
        {
        }
    }

    private sealed class NestedValue
    {
        public NestedValue()
        {
        }

        public string Value { get; set; }
    }

    private sealed class UncreatableNested
    {
        public UncreatableNested(string value)
        {
            Value = value;
        }

        public string Value { get; }
    }

}
