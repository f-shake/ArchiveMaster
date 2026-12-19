using System.ComponentModel;
using System.Text;
using ArchiveMaster.Enums;
using ArchiveMaster.Events;
using ArchiveMaster.Services;
using Avalonia.Collections;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FzLib.Avalonia.Dialogs;

namespace ArchiveMaster.ViewModels;

public partial class AiConversation(ViewModelServices services) : ObservableObject
{
    [ObservableProperty]
    private bool canUserInput;

    [ObservableProperty]
    private string inputText;

    private bool isRegenerating;
    public event EventHandler MessageAppended;

    public AvaloniaList<DocFile> Attachments { get; } = new AvaloniaList<DocFile>();
    public AiAssistantChatMessage LastAssistantMessage => Messages.OfType<AiAssistantChatMessage>().LastOrDefault();
    public AiSystemChatMessage LastSystemMessage => Messages.OfType<AiSystemChatMessage>().LastOrDefault();
    public AiUserChatMessage LastUserMessage => Messages.OfType<AiUserChatMessage>().LastOrDefault();
    public AvaloniaList<AiChatMessage> Messages { get; } = new AvaloniaList<AiChatMessage>();
    public IAiService Service { get; private set; }
    public ViewModelServices Services { get; } = services;

    public AiAssistantChatMessage AddAssistantMessage()
    {
        var message = AiChatMessage.CreateAssistantMessage();
        AddMessage(message);
        return message;
    }

    public AiSystemChatMessage AddSystemMessage(string systemPrompt)
    {
        var message = AiChatMessage.CreateSystemMessage(systemPrompt);
        AddMessage(message);
        return message;
    }

    public AiUserChatMessage AddUserMessage(string userPrompt)
    {
        var message = AiChatMessage.CreateUserMessage(userPrompt);
        AddMessage(message);
        return message;
    }

    public void BindService(IAiService service)
    {
        Service = service;
    }

    public void OnEndResponse()
    {
        CanUserInput = true;
    }

    [RelayCommand]
    public void Reset()
    {
        if (SendCommand.IsRunning)
        {
            throw new Exception("正在生成中");
        }

        Messages.Clear();
        if (Service?.ProvideFirstUserPrompt ?? true)
        {
            CanUserInput = false;
            InputText = "（自动生成）";
        }
        else
        {
            CanUserInput = true;
            InputText = "";
        }
    }


    private void AddMessage(AiChatMessage message)
    {
        Messages.Add(message);
        message.MessageAppended += (s, e) => MessageAppended?.Invoke(s, e);
        MessageAppended?.Invoke(this, EventArgs.Empty);
    }

    private void OnBeginResponse()
    {
        CanUserInput = false;
        if (!isRegenerating)
        {
            InputText = "";
            Attachments.Clear();
        }
    }

    [RelayCommand]
    private async Task RegenerateAsync(AiChatMessage message)
    {
        var index = Messages.IndexOf(message);
        if (index < 0)
        {
            throw new Exception("消息不存在");
        }

        Messages.RemoveRange(index, Messages.Count - index);
        try
        {
            isRegenerating = true;
            await SendCommand.ExecuteAsync(null);
        }
        finally
        {
            isRegenerating = false;
        }
    }

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task SendAsync(CancellationToken ct)
    {
        if (SendCommand.IsRunning)
        {
            throw new Exception("正在生成中");
        }

        var prompt = new StringBuilder();
        bool isFirst = LastSystemMessage == null;
        try
        {
            if (!isRegenerating) //重新生成时，不需要获取当前提示词
            {
                prompt.AppendLine(isRegenerating ? LastUserMessage.FullText : InputText);

                if (Attachments is { Count: > 0 })
                {
                    int index = 0;
                    await foreach (var part in Attachments.GetPlainTextAsync(TextSourceReadUnit.PerFile, ct))
                    {
                        index++;
                        prompt.AppendLine($"==========以下是第{index}个附件（{part.Source}）==========");
                        prompt.AppendLine(part.Text);
                        prompt.AppendLine($"==========第{index}个附件内容结束==========");
                    }
                }
            }

            OnBeginResponse();
            if (isFirst)
            {
                var systemPrompt = await Service.GetSystemPromptAsync(ct);
                AddSystemMessage(systemPrompt);

                var userPrompt = Service.ProvideFirstUserPrompt
                    ? await Service.GetFirstUserPromptAsync(ct)
                    : prompt.ToString().Trim();
                AddUserMessage(userPrompt);
            }
            else
            {
                if (!isRegenerating)
                {
                    AddUserMessage(prompt.ToString().Trim());
                }
            }

            var messages = Messages.ToList();
            var assistantMessage = AddAssistantMessage();

            assistantMessage.AiAssistantEndLine += (s, e) =>
            {
                var newLine = Service.PostProcessLine(e.LineText);
                e.ReplaceLine(newLine);
            };

            await Service.CallAiWithStreamAsync(messages, assistantMessage, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // 用户主动取消不是调用失败，不弹出错误对话框。
        }
        catch (Exception ex)
        {
            await Services.Dialog.ShowErrorDialogAsync("AI调用失败", ex);
        }
        finally
        {
            OnEndResponse();
        }
    }
}
