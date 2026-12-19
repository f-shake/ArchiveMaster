using ArchiveMaster.Configs;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Core.ViewModels;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;

namespace ArchiveMaster.Tests.UI;

public class MasterPasswordViewModelTests : IDisposable
{
    private readonly TempWorkspace workspace = new();
    private readonly GlobalStateScope globalState = new();
    private readonly TestViewModelServices host;

    public MasterPasswordViewModelTests()
    {
        host = new TestViewModelServices(workspace);
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public void Initialize_DefaultPassword_MarksVerified()
    {
        SetStoredPassword(GlobalConfigs.DefaultPassword);
        var vm = CreateViewModel();

        vm.InitializeCommand.Execute(null);

        Assert.True(vm.HasPasswordVarified);
        Assert.Equal("保存", vm.PrimaryButtonContent);
        Assert.Empty(host.Dialog.ErrorDialogs);
    }

    [Fact]
    public void Initialize_CustomPassword_LeavesUnverified()
    {
        SetStoredPassword("Custom1");
        var vm = CreateViewModel();

        vm.InitializeCommand.Execute(null);

        Assert.False(vm.HasPasswordVarified);
        Assert.Equal("验证", vm.PrimaryButtonContent);
        Assert.Empty(host.Dialog.ErrorDialogs);
    }

    [Fact]
    public void Initialize_CorruptStoredPassword_ShowsErrorClearsPasswordsAndVerifies()
    {
        GlobalConfigs.Instance.MasterPassword = "不是十六进制密文";
        host.AppConfig.RegisterConfig(new ConfigMetadata(typeof(PasswordConfig)));
        var config = host.AppConfig.GetOrCreateConfigWithDefaultKey<PasswordConfig>();
        config.Password = new SecurePassword("旧密码");
        var vm = CreateViewModel();

        vm.InitializeCommand.Execute(null);

        var error = Assert.Single(host.Dialog.ErrorDialogs);
        Assert.Equal("密码解析失败", error.Title);
        Assert.Equal("已存储的密码解析失败，请重新设置密码", error.Message);
        Assert.Null(config.Password.Password);
        Assert.True(vm.HasPasswordVarified);
        Assert.Equal("保存", vm.PrimaryButtonContent);
    }

    [Fact]
    public void OnPrimaryButtonClick_WrongOldPassword_ShowsErrorAndStaysUnverified()
    {
        SetStoredPassword("Correct1");
        var vm = CreateViewModel();
        vm.InitializeCommand.Execute(null);
        vm.OldPassword = "Wrong1";

        vm.PrimaryButtonClickCommand.Execute(null);

        var error = Assert.Single(host.Dialog.ErrorDialogs);
        Assert.Equal("密码错误", error.Title);
        Assert.Equal("输入的密码与当前密码不一致", error.Message);
        Assert.False(vm.HasPasswordVarified);
        Assert.Equal("验证", vm.PrimaryButtonContent);
    }

    [Fact]
    public void OnPrimaryButtonClick_CorrectOldPassword_MarksVerified()
    {
        SetStoredPassword("Correct1");
        var vm = CreateViewModel();
        vm.InitializeCommand.Execute(null);
        vm.OldPassword = "Correct1";

        vm.PrimaryButtonClickCommand.Execute(null);

        Assert.True(vm.HasPasswordVarified);
        Assert.Equal("保存", vm.PrimaryButtonContent);
        Assert.Empty(host.Dialog.ErrorDialogs);
    }

    [Fact]
    public void OnPrimaryButtonClick_VerifiedAndMismatched_ShowsErrorWithoutSaving()
    {
        SetStoredPassword(GlobalConfigs.DefaultPassword);
        var vm = CreateViewModel();
        vm.InitializeCommand.Execute(null);
        string before = GlobalConfigs.Instance.MasterPassword;
        vm.NewPassword1 = "Abcdefg1";
        vm.NewPassword2 = "Abcdefg2";
        bool closed = false;
        vm.Close += (_, _) => closed = true;

        vm.PrimaryButtonClickCommand.Execute(null);

        var error = Assert.Single(host.Dialog.ErrorDialogs);
        Assert.Equal("密码不一致", error.Title);
        Assert.Equal("两次输入的密码不一致", error.Message);
        Assert.False(closed);
        Assert.Equal(before, GlobalConfigs.Instance.MasterPassword);
        Assert.False(File.Exists(host.AppConfig.ConfigPath));
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("        ")]
    [InlineData("Abcdef1")]
    [InlineData("abcdefg1")]
    [InlineData("ABCDEFG1")]
    [InlineData("Abcdefgh")]
    public void OnPrimaryButtonClick_WeakPassword_ShowsStrengthError(string password)
    {
        SetStoredPassword(GlobalConfigs.DefaultPassword);
        var vm = CreateViewModel();
        vm.InitializeCommand.Execute(null);
        string before = GlobalConfigs.Instance.MasterPassword;
        vm.NewPassword1 = password;
        vm.NewPassword2 = password;
        bool closed = false;
        vm.Close += (_, _) => closed = true;

        vm.PrimaryButtonClickCommand.Execute(null);

        var error = Assert.Single(host.Dialog.ErrorDialogs);
        Assert.Equal("密码强度不足", error.Title);
        Assert.Equal("密码长度至少为8位，且包含大小写字母、数字", error.Message);
        Assert.False(closed);
        Assert.Equal(before, GlobalConfigs.Instance.MasterPassword);
        Assert.False(File.Exists(host.AppConfig.ConfigPath));
    }

    [Fact]
    public void OnPrimaryButtonClick_StrongPassword_SavesEncryptedPasswordAndCloses()
    {
        SetStoredPassword(GlobalConfigs.DefaultPassword);
        var vm = CreateViewModel();
        vm.InitializeCommand.Execute(null);
        string before = GlobalConfigs.Instance.MasterPassword;
        vm.NewPassword1 = "Abcdefg1";
        vm.NewPassword2 = "Abcdefg1";
        bool closed = false;
        vm.Close += (_, _) => closed = true;

        vm.PrimaryButtonClickCommand.Execute(null);

        Assert.True(closed);
        Assert.NotEqual(before, GlobalConfigs.Instance.MasterPassword);
        Assert.Equal("Abcdefg1", SecurePasswordStoreService.DecryptMasterPassword(GlobalConfigs.Instance.MasterPassword));
        Assert.True(SecurePasswordStoreService.VerifyMasterPassword("Abcdefg1", GlobalConfigs.Instance.MasterPassword));
        Assert.True(File.Exists(host.AppConfig.ConfigPath));
        Assert.Empty(host.Dialog.ErrorDialogs);
    }

    [Fact]
    public void OnPrimaryButtonClick_SaveFails_RollsBackMasterPassword()
    {
        SetStoredPassword(GlobalConfigs.DefaultPassword);
        var brokenAppConfig = new AppConfig(workspace.Dir("无法保存的配置目录"));
        var vm = new MasterPasswordViewModel(host.Dialog, brokenAppConfig);
        vm.InitializeCommand.Execute(null);
        string before = GlobalConfigs.Instance.MasterPassword;
        vm.NewPassword1 = "Abcdefg1";
        vm.NewPassword2 = "Abcdefg1";
        bool closed = false;
        vm.Close += (_, _) => closed = true;

        vm.PrimaryButtonClickCommand.Execute(null);

        var error = Assert.Single(host.Dialog.ErrorDialogs);
        Assert.Equal("保存密码失败", error.Title);
        Assert.Equal("新密码未能写入配置文件，已恢复原来的主密码", error.Message);
        Assert.False(closed);
        Assert.Equal(before, GlobalConfigs.Instance.MasterPassword);
    }

    [Fact]
    public void ClearPasswords_ClearsModulePasswordsAndMarksVerified()
    {
        host.AppConfig.RegisterConfig(new ConfigMetadata(typeof(PasswordConfig)));
        var config = host.AppConfig.GetOrCreateConfigWithDefaultKey<PasswordConfig>();
        var originalPassword = new SecurePassword("旧密码");
        config.Password = originalPassword;
        var vm = CreateViewModel();

        vm.ClearPasswordsCommand.Execute(null);

        var current = host.AppConfig.GetOrCreateConfigWithDefaultKey<PasswordConfig>().Password;
        Assert.NotSame(originalPassword, current);
        Assert.Null(current.Password);
        Assert.True(current.Remember);
        Assert.True(vm.HasPasswordVarified);
        Assert.Equal("保存", vm.PrimaryButtonContent);
    }

    private MasterPasswordViewModel CreateViewModel()
    {
        return new MasterPasswordViewModel(host.Dialog, host.AppConfig);
    }

    private static void SetStoredPassword(string password)
    {
        GlobalConfigs.Instance.MasterPassword = SecurePasswordStoreService.EncryptMasterPassword(password);
    }

    public sealed class PasswordConfig : ConfigBase
    {
        public SecurePassword Password { get; set; } = new();

        public override void Check()
        {
        }
    }
}

