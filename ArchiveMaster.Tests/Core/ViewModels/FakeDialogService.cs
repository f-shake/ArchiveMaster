using System.Numerics;
using Avalonia.Controls;
using FzLib.Avalonia.Dialogs;

namespace ArchiveMaster.Tests.Core.ViewModels;

public sealed record DialogMessage(string Title, string Message, string Detail, Exception Exception = null);

public sealed record InputDialogRequest(string Title, string Message, string DefaultText, string Watermark);

/// <summary>
/// 只记录调用并返回预设结果的对话框替身，避免测试触碰真实窗口/Avalonia。
/// </summary>
public sealed class FakeDialogService : IDialogService
{
    public TopLevel DefaultOwner { get; set; }

    public DialogContainerType ContainerType { get; set; }

    public List<DialogMessage> OkDialogs { get; } = [];

    public List<DialogMessage> WarningDialogs { get; } = [];

    public List<DialogMessage> ErrorDialogs { get; } = [];

    public List<DialogMessage> YesNoDialogs { get; } = [];

    public List<InputDialogRequest> InputDialogs { get; } = [];

    public string InputTextResult { get; set; }

    public bool? YesNoResult { get; set; }

    public Func<string, ValidationResult> LastInputValidation { get; private set; }

    public Task ShowOkDialogAsync(string title, string message = null, string detail = null)
    {
        OkDialogs.Add(new DialogMessage(title, message, detail));
        return Task.CompletedTask;
    }

    public Task ShowWarningDialogAsync(string title, string message = null, string detail = null)
    {
        WarningDialogs.Add(new DialogMessage(title, message, detail));
        return Task.CompletedTask;
    }

    public Task<bool> ShowErrorDialogAsync(string title, string message = null, string detail = null,
        bool retryButton = false)
    {
        ErrorDialogs.Add(new DialogMessage(title, message, detail));
        return Task.FromResult(false);
    }

    public Task<bool> ShowErrorDialogAsync(string title, Exception ex, bool retryButton = false)
    {
        ErrorDialogs.Add(new DialogMessage(title, ex?.Message, ex?.ToString(), ex));
        return Task.FromResult(false);
    }

    public Task<bool?> ShowYesNoDialogAsync(string title, string message = null, string detail = null,
        bool cancelButon = false)
    {
        YesNoDialogs.Add(new DialogMessage(title, message, detail));
        return Task.FromResult(YesNoResult);
    }

    public Task<string> ShowInputTextDialogAsync(string title, string message, string defaultText = null,
        string watermark = null, Func<string, ValidationResult> validation = null)
    {
        InputDialogs.Add(new InputDialogRequest(title, message, defaultText, watermark));
        LastInputValidation = validation;
        return Task.FromResult(InputTextResult);
    }

    public Task<string> ShowInputMultiLinesTextDialogAsync(string title, string message, int minLines = 3,
        int maxLines = 10, string defaultText = null, string watermark = null,
        Func<string, ValidationResult> validation = null)
    {
        throw new NotSupportedException("本测试用的替身不支持多行输入对话框");
    }

    public Task<string> ShowInputPasswordDialogAsync(string title, string message, string watermark = null,
        Func<string, ValidationResult> validation = null)
    {
        throw new NotSupportedException("本测试用的替身不支持密码输入对话框");
    }

    public Task<T?> ShowInputNumberDialogAsync<T>(string title, string message, string watermark = null)
        where T : struct, INumber<T>
    {
        throw new NotSupportedException("本测试用的替身不支持数字输入对话框");
    }

    public Task<T?> ShowInputNumberDialogAsync<T>(string title, string message, T defaultValue,
        string watermark = null) where T : struct, INumber<T>
    {
        throw new NotSupportedException("本测试用的替身不支持数字输入对话框");
    }

    public Task<int?> ShowSelectItemDialog(string title, IList<SelectDialogItem> items, string message = null,
        object buttonContent = null, Action buttonCommand = null)
    {
        throw new NotSupportedException("本测试用的替身不支持选择对话框");
    }

    public Task<bool> ShowCheckItemDialog(string title, IList<CheckDialogItem> items, string message = null,
        int minCheckCount = 0, int maxCheckCount = int.MaxValue)
    {
        throw new NotSupportedException("本测试用的替身不支持勾选对话框");
    }

    public Task ShowCustomDialogAsync(DialogHost dialog)
    {
        throw new NotSupportedException("本测试用的替身不支持自定义对话框");
    }

    public Task<T> ShowCustomDialogAsync<T>(DialogHost dialog)
    {
        throw new NotSupportedException("本测试用的替身不支持自定义对话框");
    }
}
