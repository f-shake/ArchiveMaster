using System.Collections.ObjectModel;
using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Helpers;
using ArchiveMaster.ViewModels;
using ArchiveMaster.ViewModels.FileSystem;
using ImageMagick;

namespace ArchiveMaster.Tests.PhotoTools;

public class PhotoToolsViewModelTests
{
    [Fact]
    public void PhotoSlimmingViewModel_CountsAndLengthsReflectFiles()
    {
        var vm = new TestablePhotoSlimmingViewModel(null)
        {
            Files = new ObservableCollection<SlimmingFilesInfo>
            {
                CreateInfo("copy1", SlimmingTaskType.Copy, 10),
                CreateInfo("copy2", SlimmingTaskType.Copy, 20),
                CreateInfo("compress", SlimmingTaskType.Compress, 30),
                CreateInfo("skip", SlimmingTaskType.Skip, 40),
                CreateInfo("delete1", SlimmingTaskType.Delete, 50),
                CreateInfo("delete2", SlimmingTaskType.Delete, 60),
            },
        };

        Assert.Equal(2, vm.DeletingFilesCount);
        Assert.Equal(2, vm.CopyingFilesCount);
        Assert.Equal(1, vm.CompressingFilesCount);
        Assert.Equal(1, vm.SkippingFilesCount);
        Assert.Equal(30, vm.CopyingFilesLength);
        Assert.Equal(30, vm.CompressingFilesLength);
    }

    [Fact]
    public void PhotoSlimmingViewModel_NullFiles_ReturnsZeroCounts()
    {
        var vm = new TestablePhotoSlimmingViewModel(null);

        Assert.Equal(0, vm.DeletingFilesCount);
        Assert.Equal(0, vm.CopyingFilesCount);
        Assert.Equal(0, vm.CompressingFilesCount);
        Assert.Equal(0, vm.SkippingFilesCount);
        Assert.Equal(0, vm.CopyingFilesLength);
        Assert.Equal(0, vm.CompressingFilesLength);
    }

    [Fact]
    public void PhotoSlimmingViewModel_ResetClearsFiles()
    {
        var vm = new TestablePhotoSlimmingViewModel(null)
        {
            Files = new ObservableCollection<SlimmingFilesInfo>
            {
                CreateInfo("copy", SlimmingTaskType.Copy, 10),
            },
        };

        vm.InvokeReset();

        Assert.Null(vm.Files);
        Assert.Equal(0, vm.CopyingFilesCount);
    }

    [Fact]
    public void PhotoSlimmingViewModel_IsHeifFormatSelected_FollowsConfigChanges()
    {
        var oldConfig = new PhotoSlimmingConfig { CompressImageFormat = MagickFormat.Jpg };
        var newConfig = new PhotoSlimmingConfig { CompressImageFormat = MagickFormat.Heic };
        var vm = new TestablePhotoSlimmingViewModel(null) { Config = newConfig };
        var changedProperties = new List<string>();
        vm.PropertyChanged += (_, e) => changedProperties.Add(e.PropertyName);

        vm.ApplyConfigChange(oldConfig, newConfig);

        Assert.True(vm.IsHeifFormatSelected);
        Assert.Contains(nameof(PhotoSlimmingViewModel.IsHeifFormatSelected), changedProperties);

        changedProperties.Clear();
        oldConfig.CompressImageFormat = MagickFormat.Heic;
        Assert.DoesNotContain(nameof(PhotoSlimmingViewModel.IsHeifFormatSelected), changedProperties);

        newConfig.CompressImageFormat = MagickFormat.Jpg;
        Assert.Contains(nameof(PhotoSlimmingViewModel.IsHeifFormatSelected), changedProperties);
        Assert.False(vm.IsHeifFormatSelected);
    }

    [Fact]
    public void PhotoSlimmingViewModel_NullConfig_IsNotHeifFormat()
    {
        var vm = new TestablePhotoSlimmingViewModel(null);

        Assert.False(vm.IsHeifFormatSelected);
    }

    [Fact]
    public void PhotoSlimmingViewModel_SelectCompressFormatCommand_UpdatesConfig()
    {
        var config = new PhotoSlimmingConfig();
        var vm = new TestablePhotoSlimmingViewModel(null) { Config = config };

        vm.SelectCompressFormatCommand.Execute(MagickFormat.Heic);

        Assert.Equal(MagickFormat.Heic, config.CompressImageFormat);
    }

    [Fact]
    public void PhotoSlimmingViewModel_ExposesHeifOptions()
    {
        var vm = new TestablePhotoSlimmingViewModel(null);

        Assert.Equal(HeifEncoder.Presets, vm.HeifPresets);
        Assert.Equal(HeifEncoder.TileSizes, vm.HeifTileSizes);
        Assert.Equal(HeifEncoder.IsAvailable, vm.IsHeifEncoderAvailable);
    }

    private static SlimmingFilesInfo CreateInfo(string name, SlimmingTaskType type, long length)
    {
        var template = new SimpleFileInfo
        {
            Name = name,
            Path = Path.Combine(Path.GetTempPath(), name),
            TopDirectory = Path.GetTempPath(),
            Length = length,
        };
        return new SlimmingFilesInfo(template, type, null);
    }

    private sealed class TestablePhotoSlimmingViewModel : PhotoSlimmingViewModel
    {
        public TestablePhotoSlimmingViewModel(ViewModelServices services) : base(services)
        {
        }

        public void ApplyConfigChange(PhotoSlimmingConfig oldConfig, PhotoSlimmingConfig newConfig)
        {
            OnCurrentConfigChanged(oldConfig, newConfig);
        }

        public void InvokeReset()
        {
            OnReset();
        }
    }
}
