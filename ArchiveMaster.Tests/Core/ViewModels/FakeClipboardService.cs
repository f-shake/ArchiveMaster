using Avalonia.Input;
using FzLib.Avalonia.Services;

namespace ArchiveMaster.Tests.Core.ViewModels;

public sealed class FakeClipboardService : IClipboardService
{
    public string Text { get; set; }

    public List<string> SetTextHistory { get; } = [];

    public Task ClearAsync()
    {
        Text = null;
        return Task.CompletedTask;
    }

    public Task<T> GetDataAsync<T>(DataFormat<T> dataFormat) where T : class
    {
        return Task.FromResult<T>(null);
    }

    public Task<IReadOnlyList<DataFormat>> GetFormatsAsync()
    {
        return Task.FromResult<IReadOnlyList<DataFormat>>([]);
    }

    public Task<string> GetTextAsync()
    {
        return Task.FromResult(Text);
    }

    public Task SetDataObjectAsync(IAsyncDataTransfer data)
    {
        return Task.CompletedTask;
    }

    public Task SetDataObjectAsync<T>(DataFormat<T> format, T value) where T : class
    {
        return Task.CompletedTask;
    }

    public Task SetTextAsync(string text)
    {
        Text = text;
        SetTextHistory.Add(text);
        return Task.CompletedTask;
    }
}
