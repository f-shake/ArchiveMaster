using System.Security.Cryptography;
using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Tests.Infrastructure;
using FzLib.Text;

namespace ArchiveMaster.Tests.FileTools;

public class FileToolsConfigValidationTests : IDisposable
{
    private readonly TempWorkspace workspace = new();

    public void Dispose()
    {
        workspace.Dispose();
    }

    #region DirStructureCloneConfig

    [Fact]
    public void DirStructureCloneConfig_EmptySource_Throws()
    {
        var config = new DirStructureCloneConfig { ExportStructureFile = true, TargetDirOrFile = "out.json" };

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("源目录为空", exception.Message);
    }

    [Fact]
    public void DirStructureCloneConfig_MissingSource_Throws()
    {
        var config = new DirStructureCloneConfig
        {
            SourceDirOrFile = workspace.PathOf("missing"),
            ExportStructureFile = true,
            TargetDirOrFile = "out.json",
        };

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("源目录或文件不存在", exception.Message);
    }

    [Fact]
    public void DirStructureCloneConfig_ExportWithoutTarget_Throws()
    {
        var config = new DirStructureCloneConfig
        {
            SourceDirOrFile = workspace.Dir("source"),
            ExportStructureFile = true,
        };

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("输出结构文件为空", exception.Message);
    }

    [Fact]
    public void DirStructureCloneConfig_ImportWithoutTarget_Throws()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var config = new DirStructureCloneConfig
        {
            SourceDirOrFile = workspace.Dir("source"),
            ExportStructureFile = false,
        };

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("输出目录为空", exception.Message);
    }

    [Fact]
    public void DirStructureCloneConfig_ValidExport_DoesNotThrow()
    {
        var config = new DirStructureCloneConfig
        {
            SourceDirOrFile = workspace.Dir("source"),
            ExportStructureFile = true,
            TargetDirOrFile = workspace.PathOf("out.json"),
        };

        config.Check();
    }

    [Fact]
    public void DirStructureCloneConfig_ValidImport_DoesNotThrowOnWindows()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var config = new DirStructureCloneConfig
        {
            SourceDirOrFile = workspace.Dir("source"),
            ExportStructureFile = false,
            TargetDirOrFile = workspace.Dir("target"),
        };

        config.Check();
    }

    #endregion

    #region DirStructureSyncConfig

    [Fact]
    public void DirStructureSyncConfig_MissingSourceDir_Throws()
    {
        var config = new DirStructureSyncConfig
        {
            SourceDir = workspace.PathOf("missing"),
            TemplateDir = workspace.Dir("template"),
            TargetDir = workspace.Dir("target"),
            CompareName = true,
        };

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("源目录不存在", exception.Message);
    }

    [Fact]
    public void DirStructureSyncConfig_EmptyTarget_Throws()
    {
        var config = new DirStructureSyncConfig
        {
            SourceDir = workspace.Dir("source"),
            TemplateDir = workspace.Dir("template"),
            CompareName = true,
        };
        // SourceDir 变化时会自动把空的 TargetDir 同步为源目录，这里显式清空以测试目标目录校验
        config.TargetDir = null;

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("目标目录为空", exception.Message);
    }

    [Fact]
    public void DirStructureSyncConfig_NoCompareType_Throws()
    {
        var config = new DirStructureSyncConfig
        {
            SourceDir = workspace.Dir("source"),
            TemplateDir = workspace.Dir("template"),
            TargetDir = workspace.Dir("target"),
        };

        var exception = Assert.Throws<ArgumentException>(() => config.Check());

        Assert.Contains("至少选择一个比较类型", exception.Message);
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public void DirStructureSyncConfig_AnySingleCompareType_IsValid(bool compareName, bool compareLength,
        bool compareTime)
    {
        var config = new DirStructureSyncConfig
        {
            SourceDir = workspace.Dir("source"),
            TemplateDir = workspace.Dir("template"),
            TargetDir = workspace.Dir("target"),
            CompareName = compareName,
            CompareLength = compareLength,
            CompareTime = compareTime,
        };

        config.Check();
    }

    [Fact]
    public void DirStructureSyncConfig_SourceChange_FollowsWhenTargetEmpty()
    {
        var config = new DirStructureSyncConfig();

        config.SourceDir = "A";

        Assert.Equal("A", config.TargetDir);

        config.SourceDir = "B";

        Assert.Equal("B", config.TargetDir);
    }

    [Fact]
    public void DirStructureSyncConfig_SourceChange_DoesNotOverrideUserTarget()
    {
        var config = new DirStructureSyncConfig { TargetDir = "T" };

        config.SourceDir = "A";

        Assert.Equal("T", config.TargetDir);
    }

    [Fact]
    public void DirStructureSyncConfig_SourceChange_FollowsWhenTargetWasOldSource()
    {
        var config = new DirStructureSyncConfig { SourceDir = "A" };
        Assert.Equal("A", config.TargetDir);

        config.TargetDir = "A";
        config.SourceDir = "B";

        Assert.Equal("B", config.TargetDir);
    }

    #endregion

    #region EncryptorConfig

    [Fact]
    public void EncryptorConfig_EncryptValid_DoesNotThrow()
    {
        var config = CreateEncryptorConfig();

        config.Check();
    }

    [Fact]
    public void EncryptorConfig_EncryptMissingRawDir_Throws()
    {
        var config = CreateEncryptorConfig();
        config.RawDir = null;

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("未加密目录为空", exception.Message);
    }

    [Fact]
    public void EncryptorConfig_DecryptValid_DoesNotThrow()
    {
        var config = CreateEncryptorConfig();
        config.Type = EncryptorConfig.EncryptorTaskType.Decrypt;

        config.Check();
    }

    [Fact]
    public void EncryptorConfig_DecryptMissingEncryptedDir_Throws()
    {
        var config = CreateEncryptorConfig();
        config.Type = EncryptorConfig.EncryptorTaskType.Decrypt;
        config.EncryptedDir = null;

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("加密后目录为空", exception.Message);
    }

    [Fact]
    public void EncryptorConfig_EmptyPassword_Throws()
    {
        var config = CreateEncryptorConfig();
        config.Password = new SecurePassword();

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("密码为空", exception.Message);
    }

    [Theory]
    [InlineData(128)]
    [InlineData(192)]
    [InlineData(256)]
    public void EncryptorConfig_ValidKeySize_DoesNotThrow(int keySize)
    {
        var config = CreateEncryptorConfig();
        config.KeySize = keySize;

        config.Check();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(64)]
    [InlineData(512)]
    public void EncryptorConfig_InvalidKeySize_Throws(int keySize)
    {
        var config = CreateEncryptorConfig();
        config.KeySize = keySize;

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("密钥长度应当为128、192或256", exception.Message);
    }

    [Fact]
    public void EncryptorConfig_InvalidTaskType_ThrowsArgumentOutOfRange()
    {
        var config = CreateEncryptorConfig();
        config.Type = (EncryptorConfig.EncryptorTaskType)99;

        Assert.Throws<ArgumentOutOfRangeException>(() => config.Check());
    }

    [Fact]
    public void EncryptorConfig_EncryptMissingOutputDir_ShouldThrow()
    {
        var config = CreateEncryptorConfig();
        config.EncryptedDir = null;

        Assert.ThrowsAny<Exception>(() => config.Check());
    }

    [Fact]
    public void EncryptorConfig_DecryptMissingOutputDir_ShouldThrow()
    {
        var config = CreateEncryptorConfig();
        config.Type = EncryptorConfig.EncryptorTaskType.Decrypt;
        config.RawDir = null;

        Assert.ThrowsAny<Exception>(() => config.Check());
    }

    #endregion

    #region FileFilterOperationConfig

    [Fact]
    public void FileFilterOperationConfig_CopyWithoutTarget_Throws()
    {
        var config = new FileFilterOperationConfig
        {
            SourceDirs = workspace.Dir("source"),
            Type = FileFilterOperationType.Copy,
        };

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("目标目录为空", exception.Message);
    }

    [Fact]
    public void FileFilterOperationConfig_DeleteAndHashWithoutTarget_DoNotThrow()
    {
        var source = workspace.Dir("source");
        new FileFilterOperationConfig
        {
            SourceDirs = source,
            Type = FileFilterOperationType.Delete,
        }.Check();
        new FileFilterOperationConfig
        {
            SourceDirs = source,
            Type = FileFilterOperationType.Hash,
        }.Check();
    }

    [Fact]
    public void FileFilterOperationConfig_EmptySource_ThrowsWithSourceDirectoryMessage()
    {
        var config = new FileFilterOperationConfig { Type = FileFilterOperationType.Delete };

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("源目录为空", exception.Message);
    }

    [Theory]
    [InlineData(FileFilterOperationType.HardLink)]
    [InlineData(FileFilterOperationType.SymbolLink)]
    public void FileFilterOperationConfig_LinkWithoutTarget_ShouldThrow(FileFilterOperationType type)
    {
        var config = new FileFilterOperationConfig
        {
            SourceDirs = workspace.Dir("source"),
            Type = type,
        };

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("目标目录为空", exception.Message);
    }

    #endregion

    #region RenameConfig

    [Fact]
    public void RenameConfig_MissingDirectory_Throws()
    {
        var config = new RenameConfig
        {
            Dir = workspace.PathOf("missing"),
            SearchPattern = "abc",
        };

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("操作目录不存在", exception.Message);
    }

    [Fact]
    public void RenameConfig_EmptySearchPattern_Throws()
    {
        var config = new RenameConfig { Dir = workspace.Dir("source") };

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("搜索关键词为空", exception.Message);
    }

    [Theory]
    [InlineData(RenameMode.ReplaceExtension)]
    [InlineData(RenameMode.ReplaceName)]
    public void RenameConfig_FolderWithUnsupportedMode_Throws(RenameMode mode)
    {
        var config = new RenameConfig
        {
            Dir = workspace.Dir("source"),
            SearchPattern = "abc",
            RenameTarget = RenameTargetType.Folder,
            RenameMode = mode,
        };

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("文件夹", exception.Message);
    }

    [Fact]
    public void RenameConfig_FolderWithSupportedMode_DoesNotThrow()
    {
        var config = new RenameConfig
        {
            Dir = workspace.Dir("source"),
            SearchPattern = "abc",
            RenameTarget = RenameTargetType.Folder,
            RenameMode = RenameMode.ReplaceMatched,
        };

        config.Check();
    }

    [Fact]
    public void RenameConfig_ManualModeWithoutRuleFields_ShouldNotThrow()
    {
        string file = workspace.WriteText("source/old.txt", "x");
        var config = new RenameConfig
        {
            Manual = true,
            ManualMaps = $"{file}\tnew.txt",
        };

        config.Check();
    }

    #endregion

    #region TwinFileCleanerConfig

    [Fact]
    public void TwinFileCleanerConfig_EmptyMasterExtensions_Throws()
    {
        var config = CreateTwinConfig();
        config.MasterExtensions = new ObservableStringList();

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("主文件后缀名为空", exception.Message);
    }

    [Fact]
    public void TwinFileCleanerConfig_EmptyDeletingPatterns_Throws()
    {
        var config = CreateTwinConfig();
        config.DeletingPatterns = new ObservableStringList();

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("待删除的附属文件模式列表为空", exception.Message);
    }

    [Fact]
    public void TwinFileCleanerConfig_PatternWithoutNamePlaceholder_Throws()
    {
        var config = CreateTwinConfig();
        config.DeletingPatterns = new ObservableStringList(["{Name}.JPG", "*.PNG"]);

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("{Name}", exception.Message);
        Assert.Contains("*.PNG", exception.Message);
    }

    [Fact]
    public void TwinFileCleanerConfig_Valid_DoesNotThrow()
    {
        CreateTwinConfig().Check();
    }

    #endregion

    #region Other configs

    [Fact]
    public void FileReadabilityScannerConfig_MissingDir_Throws()
    {
        var config = new FileReadabilityScannerConfig { Dir = workspace.PathOf("missing") };

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("目录不存在", exception.Message);
    }

    [Fact]
    public void FileReadabilityScannerConfig_ValidDir_DoesNotThrow()
    {
        new FileReadabilityScannerConfig { Dir = workspace.Dir("source") }.Check();
    }

    [Fact]
    public void TimeClassifyConfig_MissingDir_Throws()
    {
        var config = new TimeClassifyConfig { Dir = workspace.PathOf("missing") };

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("目录不存在", exception.Message);
    }

    [Fact]
    public void LinkDeduplicationConfig_MissingDir_Throws()
    {
        var config = new LinkDeduplicationConfig { Dir = workspace.PathOf("missing") };

        var exception = Assert.ThrowsAny<Exception>(() => config.Check());

        Assert.Contains("目录不存在", exception.Message);
    }

    #endregion

    private EncryptorConfig CreateEncryptorConfig()
    {
        return new EncryptorConfig
        {
            Type = EncryptorConfig.EncryptorTaskType.Encrypt,
            RawDir = workspace.Dir("raw"),
            EncryptedDir = workspace.Dir("encrypted"),
            Password = new SecurePassword("password"),
            KeySize = 256,
        };
    }

    private TwinFileCleanerConfig CreateTwinConfig()
    {
        return new TwinFileCleanerConfig
        {
            Dir = workspace.Dir("source"),
            MasterExtensions = new ObservableStringList(["DNG"]),
            DeletingPatterns = new ObservableStringList(["{Name}.JPG"]),
        };
    }
}
