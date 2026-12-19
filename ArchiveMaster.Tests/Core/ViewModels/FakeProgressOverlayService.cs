using FzLib.Avalonia.Controls;

namespace ArchiveMaster.Tests.Core.ViewModels;

/// <summary>
/// 进度遮罩替身。ViewModel 只会调用 SetVisible，但接口的其它成员也必须实现。
/// </summary>
public sealed class FakeProgressOverlayService : IProgressOverlayService
{
    public List<bool> VisibleHistory { get; } = [];

    public bool IsVisible => VisibleHistory.Count > 0 && VisibleHistory[^1];

    public void Attach(ProgressRingBoxOverlay overlay)
    {
    }

    public void Attach(ProgressRingOverlay overlay)
    {
    }

    public void Register(Action<bool> setVisible, Action<TimeSpan> setDelay, Action<string> setTitle,
        Action<string> setMessage, Action<bool> setCancelable, Action<System.Windows.Input.ICommand> setCancelCommand)
    {
    }

    public void SetCancelable(bool cancelable)
    {
    }

    public void SetCancelCommand(System.Windows.Input.ICommand command)
    {
    }

    public void SetDelay(TimeSpan delay)
    {
    }

    public void SetMessage(string message)
    {
    }

    public void SetTitle(string title)
    {
    }

    public void SetVisible(bool visible)
    {
        VisibleHistory.Add(visible);
    }

    public void Unregister()
    {
    }

    public Task WithOverlayAsync(Func<Task> task, Func<Exception, Task> onError = null,
        string initialMessage = null, TimeSpan? delay = null)
    {
        return task();
    }

    public Task WithOverlayAsync(Func<CancellationToken, Task> task, Func<Task> onCancel = null,
        Func<Exception, Task> onError = null, string initialMessage = null, TimeSpan? delay = null)
    {
        return task(CancellationToken.None);
    }

    public Task WithOverlayAsync(Func<Task> task, Func<Task> onCancel, Func<Exception, Task> onError = null,
        string initialMessage = null, TimeSpan? delay = null)
    {
        return task();
    }
}
