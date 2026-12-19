using ArchiveMaster.Configs;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;

namespace ArchiveMaster.Tests.Core.ViewModels;

/// <summary>
/// 把 ViewModelServices 需要的一整套替身打包，供 Core/UI 的 ViewModel 测试复用。
/// </summary>
public sealed class TestViewModelServices
{
    public TestViewModelServices(TempWorkspace workspace, AppConfig appConfig = null)
    {
        Dialog = new FakeDialogService();
        StorageProvider = new FakeStorageProviderService();
        ProgressOverlay = new FakeProgressOverlayService();
        Clipboard = new FakeClipboardService();
        AppConfig = appConfig ?? TestAppConfig.Create(workspace);
        Services = new ViewModelServices(Dialog, StorageProvider, ProgressOverlay, Clipboard, AppConfig);
    }

    public FakeDialogService Dialog { get; }
    public FakeStorageProviderService StorageProvider { get; }
    public FakeProgressOverlayService ProgressOverlay { get; }
    public FakeClipboardService Clipboard { get; }
    public AppConfig AppConfig { get; }
    public ViewModelServices Services { get; }
}
