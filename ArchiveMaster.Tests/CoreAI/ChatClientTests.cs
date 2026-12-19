using System.Net;
using System.Text.Json.Nodes;
using ArchiveMaster.Configs;
using ArchiveMaster.Enums;
using ArchiveMaster.Models;
using ArchiveMaster.Services;
using ArchiveMaster.ViewModels;

namespace ArchiveMaster.Tests.CoreAI;

public class ChatClientTests
{
    private static AiProviderConfig CreateConfig(
        string url = "http://fake.test",
        string model = "test-model",
        string key = null,
        double? temperature = null,
        double? topP = null,
        int? maxTokens = null,
        string extraParamsJson = null,
        bool supportJsonOutput = true,
        AiProviderType type = AiProviderType.OpenAI)
    {
        return new AiProviderConfig
        {
            Name = "测试提供者",
            Type = type,
            Url = url,
            Model = model,
            Key = key == null ? new SecurePassword() : new SecurePassword(key),
            Temperature = temperature,
            TopP = topP,
            MaxTokens = maxTokens,
            ExtraParamsJson = extraParamsJson ?? "",
            SupportJsonOutput = supportJsonOutput
        };
    }

    private static async Task<List<string>> CollectAsync(IAsyncEnumerable<string> source)
    {
        var list = new List<string>();
        await foreach (string item in source)
        {
            list.Add(item);
        }

        return list;
    }

    private static AiAssistantChatMessage FrozenAssistant(string text)
    {
        var message = AiChatMessage.CreateAssistantMessage();
        message.Append(text);
        message.Complete();
        return message;
    }

    private sealed class TestableOpenAiClient(IOpenAIAiProvider config) : OpenAIChatClient(config)
    {
        public JsonObject BuildForTest(IEnumerable<AiChatMessage> messages, ChatOptions options, bool isStream)
        {
            return BuildPayload(messages, options, isStream);
        }
    }

    private sealed class TestableOllamaClient(IOllamaAiProvider config) : OllamaChatClient(config)
    {
        public JsonObject BuildForTest(IEnumerable<AiChatMessage> messages, ChatOptions options, bool isStream)
        {
            return BuildPayload(messages, options, isStream);
        }
    }

    [Fact]
    public void Constructor_NullConfig_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new OpenAIChatClient(null));
        Assert.Throws<ArgumentNullException>(() => new OllamaChatClient(null));
    }

    [Fact]
    public void Constructor_NullModel_ThrowsArgumentException()
    {
        var config = CreateConfig();
        config.Model = null;

        var ex = Assert.Throws<ArgumentException>(() => new OllamaChatClient(config));
        Assert.Equal("未指定模型", ex.Message);
    }

    [Fact]
    public void OpenAiClient_Constructor_BuildsBaseAddressAndAuthorizationFromConfig()
    {
        var config = CreateConfig(url: "http://fake.test/", key: "sk-secret");
        var client = new OpenAIChatClient(config);
        try
        {
            HttpClient httpClient = HttpTestHelper.GetHttpClient(client);

            Assert.Equal("test-model", client.Model);
            Assert.Equal("http://fake.test/v1/", httpClient.BaseAddress.ToString());
            Assert.Equal("Bearer", httpClient.DefaultRequestHeaders.Authorization.Scheme);
            Assert.Equal("sk-secret", httpClient.DefaultRequestHeaders.Authorization.Parameter);
        }
        finally
        {
            client.Dispose();
        }
    }

    [Fact]
    public void OpenAiClient_Constructor_KeepsProviderPathAndAddsVersionSuffix()
    {
        var config = CreateConfig(url: "http://fake.test/proxy");
        var client = new OpenAIChatClient(config);
        try
        {
            Assert.Equal("http://fake.test/proxy/v1/",
                HttpTestHelper.GetHttpClient(client).BaseAddress.ToString());
        }
        finally
        {
            client.Dispose();
        }
    }

    [Fact]
    public void OllamaClient_Constructor_TrimsTrailingSlashAndUsesRootSuffix()
    {
        var client = new OllamaChatClient(CreateConfig(url: "http://fake.test/", type: AiProviderType.Ollama));
        try
        {
            Assert.Equal("http://fake.test/", HttpTestHelper.GetHttpClient(client).BaseAddress.ToString());
        }
        finally
        {
            client.Dispose();
        }
    }

    [Fact]
    public void OpenAiClient_Constructor_EmptyKey_DoesNotSetAuthorization()
    {
        var client = new OpenAIChatClient(CreateConfig(key: ""));
        try
        {
            Assert.Null(HttpTestHelper.GetHttpClient(client).DefaultRequestHeaders.Authorization);
        }
        finally
        {
            client.Dispose();
        }
    }

    [Fact]
    public void BuildPayload_RolesAndContents_MatchMessages()
    {
        var client = new TestableOpenAiClient(CreateConfig());
        AiChatMessage[] messages =
        [
            AiChatMessage.CreateSystemMessage("系统提示"),
            AiChatMessage.CreateUserMessage("用户问题"),
            FrozenAssistant("模型回答")
        ];

        JsonObject payload = client.BuildForTest(messages, null, false);

        Assert.Equal("test-model", payload["model"]!.GetValue<string>());
        Assert.False(payload["stream"]!.GetValue<bool>());
        JsonArray array = payload["messages"]!.AsArray();
        Assert.Equal(3, array.Count);
        Assert.Equal("system", array[0]!["role"]!.GetValue<string>());
        Assert.Equal("系统提示", array[0]!["content"]!.GetValue<string>());
        Assert.Equal("user", array[1]!["role"]!.GetValue<string>());
        Assert.Equal("用户问题", array[1]!["content"]!.GetValue<string>());
        Assert.Equal("assistant", array[2]!["role"]!.GetValue<string>());
        // 助手消息按行聚合，FullText 末尾带行结束符
        Assert.Equal("模型回答" + Environment.NewLine, array[2]!["content"]!.GetValue<string>());
        Assert.Null(payload["temperature"]);
        Assert.Null(payload["top_p"]);
        Assert.Null(payload["max_tokens"]);
        Assert.Null(payload["response_format"]);
    }

    [Fact]
    public void BuildPayload_ConfigSamplingOptions_AreWritten()
    {
        var client = new TestableOpenAiClient(CreateConfig(temperature: 0.7, topP: 0.5, maxTokens: 100));

        JsonObject payload = client.BuildForTest([AiChatMessage.CreateUserMessage("x")], null, false);

        Assert.Equal(0.7, payload["temperature"]!.GetValue<double>());
        Assert.Equal(0.5, payload["top_p"]!.GetValue<double>());
        Assert.Equal(100, payload["max_tokens"]!.GetValue<int>());
    }

    [Fact]
    public void BuildPayload_OptionsOverrideConfig()
    {
        var client = new TestableOpenAiClient(CreateConfig(temperature: 0.7, topP: 0.5, maxTokens: 100));
        var options = new ChatOptions
        {
            Temperature = 0.1,
            TopP = 0.2,
            MaxOutputTokens = 5
        };

        JsonObject payload = client.BuildForTest([AiChatMessage.CreateUserMessage("x")], options, false);

        Assert.Equal(0.1, payload["temperature"]!.GetValue<double>());
        Assert.Equal(0.2, payload["top_p"]!.GetValue<double>());
        Assert.Equal(5, payload["max_tokens"]!.GetValue<int>());
    }

    [Fact]
    public void BuildPayload_OpenAiJsonOutput_DependsOnSupportFlagAndOption()
    {
        var supported = new TestableOpenAiClient(CreateConfig(supportJsonOutput: true));
        var unsupported = new TestableOpenAiClient(CreateConfig(supportJsonOutput: false));
        var jsonOptions = new ChatOptions { OutputJson = true };
        var plainOptions = new ChatOptions { OutputJson = false };

        JsonObject enabled = supported.BuildForTest([AiChatMessage.CreateUserMessage("x")], jsonOptions, false);
        JsonObject disabledByOption = supported.BuildForTest([AiChatMessage.CreateUserMessage("x")], plainOptions, false);
        JsonObject disabledByConfig = unsupported.BuildForTest([AiChatMessage.CreateUserMessage("x")], jsonOptions, false);

        Assert.Equal("json_object", enabled["response_format"]!["type"]!.GetValue<string>());
        Assert.Null(disabledByOption["response_format"]);
        Assert.Null(disabledByConfig["response_format"]);
    }

    [Fact]
    public void BuildPayload_StreamFlag_IsWritten()
    {
        var client = new TestableOpenAiClient(CreateConfig());

        JsonObject payload = client.BuildForTest([AiChatMessage.CreateUserMessage("x")], null, true);

        Assert.True(payload["stream"]!.GetValue<bool>());
    }

    [Fact]
    public void BuildPayload_ExtraParams_AreMergedIntoRoot()
    {
        var client = new TestableOpenAiClient(CreateConfig(
            extraParamsJson: "{\"seed\":42,\"metadata\":{\"source\":\"test\"}}"));

        JsonObject payload = client.BuildForTest([AiChatMessage.CreateUserMessage("x")], null, false);

        Assert.Equal(42, payload["seed"]!.GetValue<int>());
        Assert.Equal("test", payload["metadata"]!["source"]!.GetValue<string>());
    }

    [Fact]
    public void BuildPayload_InvalidExtraParams_ThrowsWithChineseMessage()
    {
        var client = new TestableOpenAiClient(CreateConfig(extraParamsJson: "{bad json"));

        var ex = Assert.Throws<Exception>(() =>
            client.BuildForTest([AiChatMessage.CreateUserMessage("x")], null, false));

        Assert.Contains("额外JSON参数解析失败", ex.Message);
    }

    [Fact]
    public void BuildPayload_NonObjectExtraParams_IsIgnored()
    {
        var client = new TestableOpenAiClient(CreateConfig(extraParamsJson: "[1,2,3]"));

        JsonObject payload = client.BuildForTest([AiChatMessage.CreateUserMessage("x")], null, false);

        Assert.Equal("test-model", payload["model"]!.GetValue<string>());
        Assert.Null(payload["1"]);
    }

    [Fact]
    public void BuildPayload_UserMessageWithImages_BuildsMultipartContent()
    {
        var client = new TestableOpenAiClient(CreateConfig());
        byte[] image = [1, 2, 3];
        var message = AiChatMessage.CreateUserMessage("看图", [image]);

        JsonObject payload = client.BuildForTest([message], null, false);

        JsonArray contents = payload["messages"]![0]!["content"]!.AsArray();
        Assert.Equal(2, contents.Count);
        Assert.Equal("text", contents[0]!["type"]!.GetValue<string>());
        Assert.Equal("看图", contents[0]!["text"]!.GetValue<string>());
        Assert.Equal("image_url", contents[1]!["type"]!.GetValue<string>());
        Assert.Equal("data:image/png;base64,AQID",
            contents[1]!["image_url"]!["url"]!.GetValue<string>());
    }

    [Fact]
    public void BuildPayload_UserMessageWithOnlyImage_OmitsTextPart()
    {
        var client = new TestableOpenAiClient(CreateConfig());
        var message = AiChatMessage.CreateUserMessage("", [[9]]);

        JsonObject payload = client.BuildForTest([message], null, false);

        JsonArray contents = payload["messages"]![0]!["content"]!.AsArray();
        Assert.Single(contents);
        Assert.Equal("image_url", contents[0]!["type"]!.GetValue<string>());
    }

    [Fact]
    public void BuildPayload_OllamaWithoutOptions_OmitsOptionsAndFormat()
    {
        var client = new TestableOllamaClient(CreateConfig(type: AiProviderType.Ollama));
        AiChatMessage[] messages = [AiChatMessage.CreateUserMessage("你好")];

        JsonObject payload = client.BuildForTest(messages, null, false);

        Assert.Equal("test-model", payload["model"]!.GetValue<string>());
        Assert.False(payload["stream"]!.GetValue<bool>());
        Assert.Equal("你好", payload["messages"]![0]!["content"]!.GetValue<string>());
        Assert.Null(payload["options"]);
        Assert.Null(payload["format"]);
    }

    [Fact]
    public void BuildPayload_OllamaWritesOptionsObjectWithRenamedKeys()
    {
        var client = new TestableOllamaClient(CreateConfig(type: AiProviderType.Ollama,
            temperature: 0.7, topP: 0.5, maxTokens: 100));
        var options = new ChatOptions
        {
            Temperature = 0.1,
            TopP = 0.2,
            MaxOutputTokens = 5,
            OutputJson = true
        };

        JsonObject payload = client.BuildForTest([AiChatMessage.CreateUserMessage("x")], options, false);

        Assert.Equal("json", payload["format"]!.GetValue<string>());
        JsonNode ollamaOptions = payload["options"]!;
        Assert.Equal(0.1, ollamaOptions["temperature"]!.GetValue<double>());
        Assert.Equal(0.2, ollamaOptions["top_p"]!.GetValue<double>());
        Assert.Equal(5, ollamaOptions["num_predict"]!.GetValue<int>());
    }

    [Fact]
    public void BuildPayload_OllamaExtraParams_AreMergedIntoOptions()
    {
        var client = new TestableOllamaClient(CreateConfig(type: AiProviderType.Ollama,
            temperature: 0.7, extraParamsJson: "{\"num_ctx\":2048}"));

        JsonObject payload = client.BuildForTest([AiChatMessage.CreateUserMessage("x")], null, false);

        Assert.Equal(0.7, payload["options"]!["temperature"]!.GetValue<double>());
        Assert.Equal(2048, payload["options"]!["num_ctx"]!.GetValue<int>());
        Assert.Null(payload["num_ctx"]);
    }

    [Fact]
    public async Task OpenAiGetResponseAsync_PostsPayloadAndParsesContent()
    {
        var handler = new FakeHttpMessageHandler((_, _, _) => Task.FromResult(
            HttpTestHelper.JsonResponse("{\"choices\":[{\"message\":{\"content\":\"你好\"}}]}")));
        var client = new OpenAIChatClient(CreateConfig());
        HttpTestHelper.UseHandler(client, handler);
        try
        {
            string result = await client.GetResponseAsync([AiChatMessage.CreateUserMessage("hi")]);

            Assert.Equal("你好", result);
            var request = Assert.Single(handler.Requests);
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal(new Uri("http://fake.test/v1/chat/completions"), request.Uri);
            Assert.Contains("application/json", request.ContentType);
            JsonNode body = JsonNode.Parse(request.Body)!;
            Assert.Equal("test-model", body["model"]!.GetValue<string>());
            Assert.False(body["stream"]!.GetValue<bool>());
            Assert.Equal("hi", body["messages"]![0]!["content"]!.GetValue<string>());
        }
        finally
        {
            client.Dispose();
        }
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"choices\":[]}")]
    [InlineData("{\"choices\":[{\"message\":{}}]}")]
    public async Task OpenAiGetResponseAsync_MissingContent_ReturnsEmpty(string responseJson)
    {
        var handler = new FakeHttpMessageHandler((_, _, _) =>
            Task.FromResult(HttpTestHelper.JsonResponse(responseJson)));
        var client = new OpenAIChatClient(CreateConfig());
        HttpTestHelper.UseHandler(client, handler);
        try
        {
            Assert.Equal("", await client.GetResponseAsync([AiChatMessage.CreateUserMessage("x")]));
        }
        finally
        {
            client.Dispose();
        }
    }

    [Fact]
    public async Task OpenAiGetResponseAsync_HttpError_Throws()
    {
        var handler = new FakeHttpMessageHandler((_, _, _) =>
            Task.FromResult(HttpTestHelper.JsonResponse("oops", HttpStatusCode.InternalServerError)));
        var client = new OpenAIChatClient(CreateConfig());
        HttpTestHelper.UseHandler(client, handler);
        try
        {
            await Assert.ThrowsAsync<HttpRequestException>(() =>
                client.GetResponseAsync([AiChatMessage.CreateUserMessage("x")]));
        }
        finally
        {
            client.Dispose();
        }
    }

    [Fact]
    public async Task OllamaGetResponseAsync_PostsToApiChatAndParsesContent()
    {
        var handler = new FakeHttpMessageHandler((_, _, _) => Task.FromResult(
            HttpTestHelper.JsonResponse("{\"message\":{\"content\":\"本地回答\"}}")));
        var client = new OllamaChatClient(CreateConfig(type: AiProviderType.Ollama));
        HttpTestHelper.UseHandler(client, handler);
        try
        {
            string result = await client.GetResponseAsync([AiChatMessage.CreateUserMessage("hi")]);

            Assert.Equal("本地回答", result);
            var request = Assert.Single(handler.Requests);
            Assert.Equal(new Uri("http://fake.test/api/chat"), request.Uri);
            JsonNode body = JsonNode.Parse(request.Body)!;
            Assert.False(body["stream"]!.GetValue<bool>());
        }
        finally
        {
            client.Dispose();
        }
    }

    [Fact]
    public async Task OllamaGetResponseAsync_MissingContent_ReturnsEmpty()
    {
        var handler = new FakeHttpMessageHandler((_, _, _) =>
            Task.FromResult(HttpTestHelper.JsonResponse("{}")));
        var client = new OllamaChatClient(CreateConfig(type: AiProviderType.Ollama));
        HttpTestHelper.UseHandler(client, handler);
        try
        {
            Assert.Equal("", await client.GetResponseAsync([AiChatMessage.CreateUserMessage("x")]));
        }
        finally
        {
            client.Dispose();
        }
    }

    [Fact]
    public async Task OllamaGetResponseAsync_HttpError_Throws()
    {
        var handler = new FakeHttpMessageHandler((_, _, _) =>
            Task.FromResult(HttpTestHelper.JsonResponse("oops", HttpStatusCode.BadGateway)));
        var client = new OllamaChatClient(CreateConfig(type: AiProviderType.Ollama));
        HttpTestHelper.UseHandler(client, handler);
        try
        {
            await Assert.ThrowsAsync<HttpRequestException>(() =>
                client.GetResponseAsync([AiChatMessage.CreateUserMessage("x")]));
        }
        finally
        {
            client.Dispose();
        }
    }

    [Fact]
    public async Task OpenAiGetStreamingResponseAsync_ParsesSseChunks()
    {
        var handler = new FakeHttpMessageHandler((_, _, _) => Task.FromResult(HttpTestHelper.SseResponse(
            "data: {\"choices\":[{\"delta\":{\"role\":\"assistant\"}}]}",
            "",
            "data: {\"choices\":[{\"delta\":{\"content\":\"Hello\"}}]}",
            "data: {\"choices\":[{\"delta\":{\"content\":\" world\"}}]}",
            ": keep-alive",
            "data: [DONE]")));
        var client = new OpenAIChatClient(CreateConfig());
        HttpTestHelper.UseHandler(client, handler);
        try
        {
            var parts = await CollectAsync(
                client.GetStreamingResponseAsync([AiChatMessage.CreateUserMessage("hi")]));

            Assert.Equal(["Hello", " world"], parts);
            var request = Assert.Single(handler.Requests);
            Assert.Equal(new Uri("http://fake.test/v1/chat/completions"), request.Uri);
            Assert.True(JsonNode.Parse(request.Body)!["stream"]!.GetValue<bool>());
        }
        finally
        {
            client.Dispose();
        }
    }

    [Fact]
    public async Task OpenAiGetStreamingResponseAsync_DoneOnly_YieldsNothing()
    {
        var handler = new FakeHttpMessageHandler((_, _, _) =>
            Task.FromResult(HttpTestHelper.SseResponse("data: [DONE]")));
        var client = new OpenAIChatClient(CreateConfig());
        HttpTestHelper.UseHandler(client, handler);
        try
        {
            Assert.Empty(await CollectAsync(
                client.GetStreamingResponseAsync([AiChatMessage.CreateUserMessage("x")])));
        }
        finally
        {
            client.Dispose();
        }
    }

    [Fact]
    public async Task OpenAiGetStreamingResponseAsync_HttpError_ThrowsOnEnumeration()
    {
        var handler = new FakeHttpMessageHandler((_, _, _) =>
            Task.FromResult(HttpTestHelper.JsonResponse("oops", HttpStatusCode.InternalServerError)));
        var client = new OpenAIChatClient(CreateConfig());
        HttpTestHelper.UseHandler(client, handler);
        try
        {
            await Assert.ThrowsAsync<HttpRequestException>(() => CollectAsync(
                client.GetStreamingResponseAsync([AiChatMessage.CreateUserMessage("x")])));
        }
        finally
        {
            client.Dispose();
        }
    }

    [Fact]
    public async Task OllamaGetStreamingResponseAsync_ParsesJsonLinesAndIgnoresInvalidOnes()
    {
        var body = string.Join("\n",
            "{\"message\":{\"content\":\"A\"},\"done\":false}",
            "not a json line",
            "{\"message\":{\"content\":\"B\"},\"done\":false}",
            "{\"done\":true}") + "\n";
        var handler = new FakeHttpMessageHandler((_, _, _) => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, System.Text.Encoding.UTF8, "application/x-ndjson")
            }));
        var client = new OllamaChatClient(CreateConfig(type: AiProviderType.Ollama));
        HttpTestHelper.UseHandler(client, handler);
        try
        {
            var parts = await CollectAsync(
                client.GetStreamingResponseAsync([AiChatMessage.CreateUserMessage("x")]));

            Assert.Equal(["A", "B"], parts);
        }
        finally
        {
            client.Dispose();
        }
    }

    [Fact]
    public async Task OllamaGetStreamingResponseAsync_DoneChunkWithEmptyContent_YieldsNoEmptyPart()
    {
        var body = "{\"message\":{\"content\":\"A\"},\"done\":false}\n" +
                   "{\"message\":{\"content\":\"\"},\"done\":true}\n";
        var handler = new FakeHttpMessageHandler((_, _, _) => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, System.Text.Encoding.UTF8, "application/x-ndjson")
            }));
        var client = new OllamaChatClient(CreateConfig(type: AiProviderType.Ollama));
        HttpTestHelper.UseHandler(client, handler);
        try
        {
            var parts = await CollectAsync(
                client.GetStreamingResponseAsync([AiChatMessage.CreateUserMessage("x")]));

            Assert.Equal(["A"], parts);
        }
        finally
        {
            client.Dispose();
        }
    }

    [Fact]
    public async Task OllamaGetStreamingResponseAsync_DoneChunkWithContent_StillYieldsContent()
    {
        var body = "{\"message\":{\"content\":\"A\"},\"done\":false}\n" +
                   "{\"message\":{\"content\":\"B\"},\"done\":true}\n";
        var handler = new FakeHttpMessageHandler((_, _, _) => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, System.Text.Encoding.UTF8, "application/x-ndjson")
            }));
        var client = new OllamaChatClient(CreateConfig(type: AiProviderType.Ollama));
        HttpTestHelper.UseHandler(client, handler);
        try
        {
            var parts = await CollectAsync(
                client.GetStreamingResponseAsync([AiChatMessage.CreateUserMessage("x")]));

            Assert.Equal(["A", "B"], parts);
        }
        finally
        {
            client.Dispose();
        }
    }

    [Fact]
    public void Dispose_DisposesOwnedHttpHandler()
    {
        var handler = new FakeHttpMessageHandler((_, _, _) =>
            Task.FromResult(HttpTestHelper.JsonResponse("{}")));
        var client = new OllamaChatClient(CreateConfig(type: AiProviderType.Ollama));
        HttpTestHelper.UseHandler(client, handler);
        Assert.False(handler.IsDisposed);

        client.Dispose();

        Assert.True(handler.IsDisposed);
    }

    [Fact]
    public void ChatClient_ShouldBeDisposable()
    {
        Assert.True(typeof(IDisposable).IsAssignableFrom(typeof(OpenAIChatClient)));
        Assert.True(typeof(IDisposable).IsAssignableFrom(typeof(IChatClient)));
    }
}
