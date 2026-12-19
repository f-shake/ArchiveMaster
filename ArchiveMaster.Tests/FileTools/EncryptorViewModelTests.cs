using System.Security.Cryptography;
using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Core.ViewModels;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;

namespace ArchiveMaster.Tests.FileTools;

public class EncryptorViewModelTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly TestViewModelServices services;

    public EncryptorViewModelTests()
    {
        services = new TestViewModelServices(workspace);
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public async Task Initialize_WhenEncrypting_SetsEncryptTypeAndLoadsFiles()
    {
        string raw = workspace.Dir("raw");
        workspace.WriteText("raw/a.txt", "x");
        var vm = CreateViewModel();
        vm.IsEncrypting = true;
        vm.Config = new EncryptorConfig
        {
            RawDir = raw,
            EncryptedDir = workspace.Dir("encrypted"),
            Password = new SecurePassword("pass"),
        };

        await vm.InitializeCommand.ExecuteAsync(null);

        Assert.Equal(EncryptorConfig.EncryptorTaskType.Encrypt, vm.Config.Type);
        var file = Assert.Single(vm.ProcessingFiles);
        Assert.Equal("a.txt", file.Name);
        Assert.EndsWith(EncryptorService.EncryptedFileExtension, file.TargetName);
    }

    [Fact]
    public async Task Initialize_WhenDecrypting_SetsDecryptTypeAndResolvesTargetName()
    {
        string encrypted = workspace.Dir("encrypted");
        workspace.WriteText("encrypted/a.txt.$ept$", "data");
        string raw = workspace.Dir("raw");
        var vm = CreateViewModel();
        vm.IsEncrypting = false;
        vm.Config = new EncryptorConfig
        {
            EncryptedDir = encrypted,
            RawDir = raw,
            Password = new SecurePassword("pass"),
        };

        await vm.InitializeCommand.ExecuteAsync(null);

        Assert.Equal(EncryptorConfig.EncryptorTaskType.Decrypt, vm.Config.Type);
        var file = Assert.Single(vm.ProcessingFiles);
        Assert.Equal("a.txt", file.TargetName);
        Assert.Equal(Path.Combine(raw, "a.txt"), file.TargetPath);
    }

    [Fact]
    public async Task Reset_ClearsProcessingFiles()
    {
        string raw = workspace.Dir("raw");
        workspace.WriteText("raw/a.txt", "x");
        var vm = CreateViewModel();
        vm.Config = new EncryptorConfig
        {
            RawDir = raw,
            EncryptedDir = workspace.Dir("encrypted"),
            Password = new SecurePassword("pass"),
        };
        await vm.InitializeCommand.ExecuteAsync(null);
        Assert.NotNull(vm.ProcessingFiles);

        vm.ResetCommand.Execute(null);

        Assert.Null(vm.ProcessingFiles);
        Assert.Equal(TwoStepViewModelStatus.Ready, vm.Status);
    }

    [Fact]
    public async Task CopyErrorCommand_CopiesExceptionTextToClipboard()
    {
        var vm = CreateViewModel();
        var exception = new InvalidOperationException("boom");

        await vm.CopyErrorCommand.ExecuteAsync(exception);

        Assert.Equal(exception.ToString(), services.Clipboard.Text);
        Assert.Equal(exception.ToString(), Assert.Single(services.Clipboard.SetTextHistory));
    }

    [Fact]
    public void CipherModesAndPaddingModes_ReturnAllEnumValues()
    {
        var vm = CreateViewModel();

        Assert.Equal(Enum.GetValues<CipherMode>(), vm.CipherModes);
        Assert.Equal(Enum.GetValues<PaddingMode>(), vm.PaddingModes);
    }

    private TestableViewModel CreateViewModel()
    {
        return new TestableViewModel(services.Services, services.AppConfig);
    }

    private sealed class TestableViewModel(ViewModelServices services, AppConfig appConfig)
        : EncryptorViewModel(services)
    {
        protected override EncryptorService CreateServiceImplement()
        {
            return new EncryptorService(appConfig) { Config = Config };
        }
    }
}
