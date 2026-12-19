using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels.FileSystem;

namespace ArchiveMaster.Tests.PhotoTagging;

public class ThumbnailSchedulerTests : IDisposable
{
    private readonly TempWorkspace workspace = new();

    public void Dispose()
    {
        workspace.Dispose();
    }

    [Fact]
    public void Enqueue_ExecutesAllQueuedActions()
    {
        var items = Enumerable.Range(0, 3)
            .Select(i => new ImageFileInfo(new FileInfo(workspace.PathOf($"missing{i}.jpg")), workspace.Root))
            .ToList();
        using var done = new CountdownEvent(items.Count);
        int executed = 0;
        foreach (var item in items)
        {
            ThumbnailScheduler.Enqueue(item, () =>
            {
                Interlocked.Increment(ref executed);
                done.Signal();
            });
        }

        Assert.True(done.Wait(TimeSpan.FromSeconds(10)));
        Assert.Equal(items.Count, executed);
        items.ForEach(p => p.Dispose());
    }

    [Fact]
    public void Enqueue_ActionException_DoesNotStopFollowingActions()
    {
        var throwingItem = new ImageFileInfo(new FileInfo(workspace.PathOf("throwing.jpg")), workspace.Root);
        var nextItem = new ImageFileInfo(new FileInfo(workspace.PathOf("next.jpg")), workspace.Root);
        using var throwingStarted = new ManualResetEventSlim();
        using var allowThrow = new ManualResetEventSlim();
        using var nextDone = new ManualResetEventSlim();

        ThumbnailScheduler.Enqueue(throwingItem, () =>
        {
            throwingStarted.Set();
            allowThrow.Wait(TimeSpan.FromSeconds(10));
            throw new InvalidOperationException("测试异常");
        });
        Assert.True(throwingStarted.Wait(TimeSpan.FromSeconds(10)));

        ThumbnailScheduler.Enqueue(nextItem, () => nextDone.Set());
        allowThrow.Set();

        Assert.True(nextDone.Wait(TimeSpan.FromSeconds(10)));
        throwingItem.Dispose();
        nextItem.Dispose();
    }

    [Fact]
    public void MaxThreading_IsFour()
    {
        Assert.Equal(4, ThumbnailScheduler.MaxThreading);
    }
}
