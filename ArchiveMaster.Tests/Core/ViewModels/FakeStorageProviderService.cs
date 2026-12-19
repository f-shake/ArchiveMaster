using Avalonia.Platform.Storage;
using FzLib.Avalonia.Services;

namespace ArchiveMaster.Tests.Core.ViewModels;

/// <summary>
/// 存储选择器替身：记录过滤器/建议文件名，并返回测试预设的路径。
/// </summary>
public sealed class FakeStorageProviderService : IStorageProviderService
{
    public bool CanOpen => true;

    public bool CanPickFolder => true;

    public bool CanSave => true;

    public string SavePath { get; set; }

    public string OpenPath { get; set; }

    public FakePickerBuilder LastBuilder { get; private set; }

    public IStorageProviderServicePickerBuilder CreatePickerBuilder()
    {
        LastBuilder = new FakePickerBuilder(this);
        return LastBuilder;
    }

    public Task<string> OpenFilePickerAndGetFirstAsync(FilePickerOpenOptions options)
    {
        return Task.FromResult(OpenPath);
    }

    public Task<IReadOnlyList<IStorageFile>> OpenFilePickerAsync(FilePickerOpenOptions options)
    {
        return Task.FromResult<IReadOnlyList<IStorageFile>>([]);
    }

    public Task<string> OpenFolderPickerAndGetFirstAsync(FolderPickerOpenOptions options)
    {
        return Task.FromResult<string>(null);
    }

    public Task<IReadOnlyList<IStorageFolder>> OpenFolderPickerAsync(FolderPickerOpenOptions options)
    {
        return Task.FromResult<IReadOnlyList<IStorageFolder>>([]);
    }

    public Task<string> SaveFilePickerAndGetPathAsync(FilePickerSaveOptions options)
    {
        return Task.FromResult(SavePath);
    }

    public Task<IStorageFile> SaveFilePickerAsync(FilePickerSaveOptions options)
    {
        return Task.FromResult<IStorageFile>(null);
    }

    public Task<IStorageFolder> TryGetWellKnownFolderAsync(WellKnownFolder wellKnownFolder)
    {
        return Task.FromResult<IStorageFolder>(null);
    }

    public sealed class FakePickerBuilder(FakeStorageProviderService service) : IStorageProviderServicePickerBuilder
    {
        public List<string> FilterNames { get; } = [];

        public List<string> FilterExtensions { get; } = [];

        public string LastSuggestedFileName { get; private set; }

        public string LastTitle { get; private set; }

        public bool AllowMultipleValue { get; private set; }

        public IStorageProviderServicePickerBuilder AddAllFilesFilter(string name = "全部文件")
        {
            FilterNames.Add(name);
            return this;
        }

        public IStorageProviderServicePickerBuilder AddFilter(string name, params string[] extensions)
        {
            FilterNames.Add(name);
            FilterExtensions.AddRange(extensions);
            return this;
        }

        public IStorageProviderServicePickerBuilder AddFilter(string name, IReadOnlyList<string> patterns,
            IReadOnlyList<string> appleUniformTypeIdentifiers = null, IReadOnlyList<string> mimeTypes = null)
        {
            FilterNames.Add(name);
            return this;
        }

        public IStorageProviderServicePickerBuilder AllowMultiple(bool allow = true)
        {
            AllowMultipleValue = allow;
            return this;
        }

        public IStorageProviderServicePickerBuilder ShowOverwritePrompt(bool show = true)
        {
            return this;
        }

        public IStorageProviderServicePickerBuilder SuggestedFileName(string name)
        {
            LastSuggestedFileName = name;
            return this;
        }

        public IStorageProviderServicePickerBuilder SuggestedStartLocation(IStorageFolder folder)
        {
            return this;
        }

        public IStorageProviderServicePickerBuilder Title(string title)
        {
            LastTitle = title;
            return this;
        }

        public Task<string> OpenFilePickerAndGetFirstAsync()
        {
            return Task.FromResult(service.OpenPath);
        }

        public Task<IReadOnlyList<IStorageFile>> OpenFilePickerAsync()
        {
            return Task.FromResult<IReadOnlyList<IStorageFile>>([]);
        }

        public Task<string> OpenFolderPickerAndGetFirstAsync()
        {
            return Task.FromResult<string>(null);
        }

        public Task<IReadOnlyList<IStorageFolder>> OpenFolderPickerAsync()
        {
            return Task.FromResult<IReadOnlyList<IStorageFolder>>([]);
        }

        public Task<string> SaveFilePickerAndGetPathAsync()
        {
            return Task.FromResult(service.SavePath);
        }

        public Task<IStorageFile> SaveFilePickerAsync()
        {
            return Task.FromResult<IStorageFile>(null);
        }
    }
}
