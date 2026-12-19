using System.Globalization;
using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Core.ViewModels;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;
using Avalonia.Media;

namespace ArchiveMaster.Tests.FileTools;

public class FileToolsSimpleViewModelTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly TestViewModelServices services;

    public FileToolsSimpleViewModelTests()
    {
        services = new TestViewModelServices(workspace);
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public async Task DuplicateFileCleanupViewModel_LoadsGroupsAndResets()
    {
        string reference = workspace.Dir("reference");
        string cleaning = workspace.Dir("cleaning");
        var time = new DateTime(2020, 1, 1, 10, 0, 0);
        File.SetLastWriteTime(workspace.WriteText("reference/a.txt", "same"), time);
        File.SetLastWriteTime(workspace.WriteText("cleaning/a.txt", "same"), time);
        var vm = new TestableDuplicateViewModel(services.Services, services.AppConfig);
        vm.Config = new DuplicateFileCleanupConfig
        {
            ReferenceDir = reference,
            CleaningDir = cleaning,
            CompareName = true,
            CompareLength = true,
            CompareTime = true,
        };

        await vm.InitializeCommand.ExecuteAsync(null);

        Assert.Single(vm.Groups);
        Assert.Equal(TwoStepViewModelStatus.Initialized, vm.Status);

        vm.ResetCommand.Execute(null);

        Assert.Null(vm.Groups);
    }

    [Fact]
    public async Task LinkDeduplicationViewModel_LoadsGroupsAndResets()
    {
        string dir = workspace.Dir("source");
        workspace.WriteText("source/a.txt", "same");
        workspace.WriteText("source/b.txt", "same");
        var vm = new TestableLinkViewModel(services.Services, services.AppConfig);
        vm.Config = new LinkDeduplicationConfig { Dir = dir };

        await vm.InitializeCommand.ExecuteAsync(null);

        Assert.Single(vm.Groups);
        Assert.Equal(TwoStepViewModelStatus.Initialized, vm.Status);

        vm.ResetCommand.Execute(null);

        Assert.Null(vm.Groups);
    }

    [Fact]
    public async Task TimeClassifyViewModel_LoadsTargetDirsAndResets()
    {
        string dir = workspace.Dir("source");
        var time = new DateTime(2020, 1, 1, 10, 0, 0);
        File.SetLastWriteTime(workspace.WriteText("source/a.txt", "a"), time);
        var vm = new TestableTimeViewModel(services.Services, services.AppConfig);
        vm.Config = new TimeClassifyConfig { Dir = dir };

        await vm.InitializeCommand.ExecuteAsync(null);

        Assert.Single(vm.SameTimePhotosDirs);
        Assert.Equal(TwoStepViewModelStatus.Initialized, vm.Status);

        vm.ResetCommand.Execute(null);

        Assert.Null(vm.SameTimePhotosDirs);
    }

    [Fact]
    public async Task TwinFileCleanerViewModel_LoadsDeletingFilesAndResets()
    {
        string dir = workspace.Dir("source");
        workspace.WriteBytes("source/photo.DNG", [1, 2, 3]);
        workspace.WriteText("source/photo.JPG", "jpeg");
        var vm = new TestableTwinViewModel(services.Services, services.AppConfig);
        vm.Config = new TwinFileCleanerConfig
        {
            Dir = dir,
            MasterExtensions = new FzLib.Text.ObservableStringList(["DNG"]),
            DeletingPatterns = new FzLib.Text.ObservableStringList(["{Name}.JPG"]),
        };

        await vm.InitializeCommand.ExecuteAsync(null);

        Assert.Equal("photo.JPG", Assert.Single(vm.DeletingFiles).Name);
        Assert.Equal(TwoStepViewModelStatus.Initialized, vm.Status);

        vm.ResetCommand.Execute(null);

        Assert.Null(vm.DeletingFiles);
    }

    [Fact]
    public async Task FileReadabilityScannerViewModel_LoadsFilesAndResets()
    {
        string dir = workspace.Dir("source");
        workspace.WriteText("source/a.txt", "content");
        var vm = new TestableReadabilityViewModel(services.Services, services.AppConfig);
        vm.Config = new FileReadabilityScannerConfig { Dir = dir };

        await vm.InitializeCommand.ExecuteAsync(null);

        Assert.Equal("a.txt", Assert.Single(vm.Files).Name);
        Assert.Equal(TwoStepViewModelStatus.Initialized, vm.Status);

        vm.ResetCommand.Execute(null);

        Assert.Null(vm.Files);
    }

    [Fact]
    public void FileReadableBrushConverter_MapsReadableStateToBrush()
    {
        var converter = FileReadabilityScannerViewModel.FileReadableBrushConverter;

        Assert.Same(Brushes.Green,
            converter.Convert(true, typeof(IBrush), null, CultureInfo.InvariantCulture));
        Assert.Same(Brushes.Red,
            converter.Convert(false, typeof(IBrush), null, CultureInfo.InvariantCulture));
        Assert.Same(Brushes.Transparent,
            converter.Convert(null, typeof(IBrush), null, CultureInfo.InvariantCulture));
    }

    private sealed class TestableDuplicateViewModel(ViewModelServices services, AppConfig appConfig)
        : DuplicateFileCleanupViewModel(services)
    {
        protected override DuplicateFileCleanupService CreateServiceImplement()
        {
            return new DuplicateFileCleanupService(appConfig) { Config = Config };
        }
    }

    private sealed class TestableLinkViewModel(ViewModelServices services, AppConfig appConfig)
        : LinkDeduplicationViewModel(services)
    {
        protected override LinkDeduplicationService CreateServiceImplement()
        {
            return new LinkDeduplicationService(appConfig) { Config = Config };
        }
    }

    private sealed class TestableTimeViewModel(ViewModelServices services, AppConfig appConfig)
        : TimeClassifyViewModel(services)
    {
        protected override TimeClassifyService CreateServiceImplement()
        {
            return new TimeClassifyService(appConfig) { Config = Config };
        }
    }

    private sealed class TestableTwinViewModel(ViewModelServices services, AppConfig appConfig)
        : TwinFileCleanerViewModel(services)
    {
        protected override TwinFileCleanerService CreateServiceImplement()
        {
            return new TwinFileCleanerService(appConfig) { Config = Config };
        }
    }

    private sealed class TestableReadabilityViewModel(ViewModelServices services, AppConfig appConfig)
        : FileReadabilityScannerViewModel(services)
    {
        protected override FileReadabilityScannerService CreateServiceImplement()
        {
            return new FileReadabilityScannerService(appConfig) { Config = Config };
        }
    }
}
