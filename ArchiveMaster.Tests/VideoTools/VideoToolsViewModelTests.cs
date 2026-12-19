using System.Collections.ObjectModel;
using System.Reflection;
using ArchiveMaster.ViewModels;
using ArchiveMaster.ViewModels.FileSystem;

namespace ArchiveMaster.Tests.VideoTools;

public class VideoToolsViewModelTests
{
    [Fact]
    public void VideoInfoViewModel_OnReset_ClearsFiles()
    {
        var viewModel = new VideoInfoViewModel(null)
        {
            Files = new ObservableCollection<VideoInfoFileInfo>(),
        };

        Assert.True(viewModel.EnableInitialize);
        Assert.False(viewModel.CanExecute);

        MethodInfo reset = typeof(VideoInfoViewModel).GetMethod("OnReset",
            BindingFlags.NonPublic | BindingFlags.Instance)!;
        reset.Invoke(viewModel, null);

        Assert.Null(viewModel.Files);
    }
}
