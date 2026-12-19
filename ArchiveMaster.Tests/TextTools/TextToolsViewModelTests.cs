using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using ArchiveMaster.Configs;
using ArchiveMaster.Models;
using ArchiveMaster.Services;
using ArchiveMaster.Tests.Infrastructure;
using ArchiveMaster.ViewModels;
using Avalonia.Media;
using FzLib.Text;
using Microsoft.Extensions.DependencyInjection;

namespace ArchiveMaster.Tests.TextTools;

public class TextToolsViewModelTests : IDisposable
{
    private readonly GlobalStateScope globalState = new();
    private readonly TempWorkspace workspace = new();
    private readonly AppConfig appConfig;

    public TextToolsViewModelTests()
    {
        appConfig = TestAppConfig.Create(workspace);
    }

    public void Dispose()
    {
        workspace.Dispose();
        globalState.Dispose();
    }

    [Fact]
    public void EncodingConverterViewModel_ConstructsWithoutUiServices()
    {
        var viewModel = new EncodingConverterViewModel(null);

        Assert.NotEmpty(viewModel.EncodingNames);
        Assert.Contains("utf-8", viewModel.EncodingNames);
        Assert.Null(viewModel.Files);
        Assert.Null(viewModel.Groups);
    }

    [Fact]
    public void LineByLineProcessorViewModel_ExposesTablePropertiesAndVoteConverters()
    {
        var viewModel = new LineByLineProcessorViewModel(null);

        Assert.True(viewModel.EnableRepeatExecute);
        Assert.Equal(
            [
                nameof(LineByLineItem.Index),
                nameof(LineByLineItem.VoteResultNotInconsistent),
                nameof(LineByLineItem.Input),
                nameof(LineByLineItem.Output),
                nameof(LineByLineItem.Message),
            ],
            viewModel.TableProperties.Select(p => p.PropertyName));
        Assert.Equal(["序号", "投票", "输入", "输出", "说明"],
            viewModel.TableProperties.Select(p => p.FieldName));

        var vote = Assert.Single(viewModel.TableProperties,
            p => p.PropertyName == nameof(LineByLineItem.VoteResultNotInconsistent));
        Assert.Equal("不一致", vote.Converter(true));
        Assert.Equal("一致", vote.Converter(false));

        var brushConverter = LineByLineProcessorViewModel.VoteBrushConverter;
        var red = Assert.IsAssignableFrom<ISolidColorBrush>(
            brushConverter.Convert(true, typeof(IBrush), null, CultureInfo.InvariantCulture));
        var green = Assert.IsAssignableFrom<ISolidColorBrush>(
            brushConverter.Convert(false, typeof(IBrush), null, CultureInfo.InvariantCulture));
        Assert.Equal(Colors.Red, red.Color);
        Assert.Equal(Colors.Green, green.Color);
    }

    [Fact]
    public void TypoCheckerViewModel_ExposesOptionsAndImplementsReset()
    {
        var viewModel = new TypoCheckerViewModel(null);
        Assert.False(viewModel.EnableInitialize);
        Assert.True(viewModel.EnableRepeatExecute);
        Assert.Empty(viewModel.Typos);

        viewModel.Typos.Add(new TypoItem
        {
            Context = "上下文",
            Original = "原",
            Corrected = "正",
            Explanation = "说明",
        });
        MethodInfo reset = typeof(TypoCheckerViewModel).GetMethod("OnReset",
            BindingFlags.NonPublic | BindingFlags.Instance)!;
        reset.Invoke(viewModel, null);

        Assert.Empty(viewModel.Typos);
    }

    [Fact]
    public async Task TextEncryptionViewModel_Commands_EncryptAndDecrypt()
    {
        appConfig.RegisterConfig(new ConfigMetadata(typeof(TextEncryptionConfig)));
        var services = new ViewModelServices(null, null, null, null, appConfig);
        var viewModel = new TextEncryptionViewModel(services);
        try
        {
            viewModel.Config.AutoFlush = false;
            viewModel.Config.Password = new SecurePassword("password");
            viewModel.Plaintext = "hello";

            await viewModel.EncryptCommand.ExecuteAsync(null);

            Assert.False(viewModel.IsWorking);
            Assert.StartsWith("##", viewModel.Ciphertext);
            Assert.EndsWith("##", viewModel.Ciphertext);
            Assert.Equal("hello", await viewModel.Service.DecryptAsync(viewModel.Ciphertext));

            await viewModel.DecryptCommand.ExecuteAsync(null);

            Assert.Equal("hello", viewModel.Plaintext);
            Assert.False(viewModel.IsWorking);
        }
        finally
        {
            viewModel.Service.Dispose();
        }
    }

    [Fact]
    public async Task TextRewriterViewModel_OnEnter_InitializesAgentsAndSelection()
    {
        appConfig.RegisterConfig(new ConfigMetadata(typeof(TextRewriterConfig)));
        var services = new ViewModelServices(null, null, null, null, appConfig);
        var conversation = new AiConversation(services);
        var rewriterService = new TextRewriterService(appConfig) { Config = new TextRewriterConfig() };
        using var hostScope = new TestHostServicesScope(collection =>
        {
            collection.AddSingleton(conversation);
            collection.AddSingleton(rewriterService);
        });
        try
        {
            var viewModel = new TextRewriterViewModel(services);
            try
            {
                viewModel.OnEnter();

                Assert.Equal(
                    [
                        "Chat",
                        "ExpressionOptimization",
                        "StructuralAdjustment",
                        "ContentTransformation",
                        "TextEvaluation",
                        "TextCorrection",
                        "Custom",
                    ],
                    viewModel.AiAgentGroups.Select(g => g.Key));
                Assert.All(viewModel.AiAgentGroups, g => Assert.NotEmpty(g.Agents));
                Assert.Same(rewriterService, conversation.Service);

                var target = viewModel.AiAgentGroups
                    .Single(g => g.Key == "TextCorrection").Agents.First();
                viewModel.AiConversation.AddUserMessage("旧消息");

                viewModel.SelectedAiAgent = target;

                Assert.Same(target, rewriterService.AiAgent);
                Assert.Equal(target.GetType().FullName, viewModel.Config.SelectedAiAgentTypeName);
                Assert.Empty(viewModel.AiConversation.Messages);
            }
            finally
            {
                await viewModel.OnExitAsync(new CancelEventArgs());
            }
        }
        finally
        {
            rewriterService.Dispose();
        }
    }

    [Fact]
    public void TextRewriterViewModel_SelectedAiAgentNull_ShouldNotThrow()
    {
        appConfig.RegisterConfig(new ConfigMetadata(typeof(TextRewriterConfig)));
        var services = new ViewModelServices(null, null, null, null, appConfig);
        var conversation = new AiConversation(services);
        var rewriterService = new TextRewriterService(appConfig) { Config = new TextRewriterConfig() };
        using var hostScope = new TestHostServicesScope(collection =>
        {
            collection.AddSingleton(conversation);
            collection.AddSingleton(rewriterService);
        });
        try
        {
            var viewModel = new TextRewriterViewModel(services);
            viewModel.OnEnter();
            viewModel.SelectedAiAgent = viewModel.AiAgentGroups.First().Agents.First();

            Exception exception = null;
            try
            {
                viewModel.SelectedAiAgent = null;
            }
            catch (Exception ex)
            {
                exception = ex;
            }

            Assert.Null(exception);
        }
        finally
        {
            rewriterService.Dispose();
        }
    }

    [Fact]
    public async Task SmartDocSearchViewModel_ResetCommand_ClearsSearchResultsAndConversation()
    {
        var services = new ViewModelServices(null, null, null, null, appConfig);
        var conversation = new AiConversation(services);
        var searchService = new SmartDocSearchService(appConfig)
        {
            Config = new SmartDocSearchConfig
            {
                Source = new TextSource { FromFile = false, Text = "alpha beta" },
                Keywords = new ObservableStringList(["alpha"]),
            },
        };
        using var hostScope = new TestHostServicesScope(collection =>
        {
            collection.AddSingleton(conversation);
            collection.AddSingleton(searchService);
        });
        try
        {
            await searchService.SearchAsync(CancellationToken.None);
            Assert.NotEmpty(searchService.SearchResults);

            var viewModel = new SmartDocSearchViewModel(services);
            viewModel.SearchResults = searchService.SearchResults;
            viewModel.AiConversation.AddUserMessage("旧消息");

            viewModel.ResetCommand.Execute(null);

            Assert.Null(viewModel.SearchResults);
            Assert.Null(searchService.SearchResults);
            Assert.Empty(viewModel.AiConversation.Messages);
            Assert.False(viewModel.AiConversation.CanUserInput);
        }
        finally
        {
            searchService.Dispose();
        }
    }
}
