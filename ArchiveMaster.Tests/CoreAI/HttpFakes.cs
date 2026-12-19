using System.Net;
using System.Reflection;
using System.Text;
using ArchiveMaster.Configs;

namespace ArchiveMaster.Tests.CoreAI;

internal sealed record CapturedRequest(
    HttpMethod Method,
    Uri Uri,
    string Body,
    string Authorization,
    string ContentType);

/// <summary>
/// 把 HTTP 请求转交给委托的假处理器，不产生任何真实网络访问。
/// </summary>
internal sealed class FakeHttpMessageHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, string, CancellationToken, Task<HttpResponseMessage>> responder;

    public FakeHttpMessageHandler(
        Func<HttpRequestMessage, string, CancellationToken, Task<HttpResponseMessage>> responder)
    {
        this.responder = responder;
    }

    public List<CapturedRequest> Requests { get; } = [];

    public bool IsDisposed { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        string body = request.Content == null
            ? null
            : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add(new CapturedRequest(
            request.Method,
            request.RequestUri,
            body,
            request.Headers.Authorization?.ToString(),
            request.Content?.Headers.ContentType?.ToString()));
        HttpResponseMessage response = await responder(request, body, cancellationToken);
        response.RequestMessage ??= request;
        return response;
    }

    protected override void Dispose(bool disposing)
    {
        IsDisposed = true;
        base.Dispose(disposing);
    }
}

internal static class HttpTestHelper
{
    public static HttpResponseMessage JsonResponse(string json, HttpStatusCode status = HttpStatusCode.OK)
    {
        return new HttpResponseMessage(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
    }

    public static HttpResponseMessage SseResponse(params string[] lines)
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(string.Join("\n", lines) + "\n", Encoding.UTF8, "text/event-stream")
        };
    }

    public static string JsonBody(object value)
    {
        return System.Text.Json.JsonSerializer.Serialize(value);
    }

    /// <summary>
    /// 取得 BaseChatClient 内部创建的 HttpClient（仅用于断言构造参数）。
    /// </summary>
    public static HttpClient GetHttpClient<TConfig>(BaseChatClient<TConfig> client)
        where TConfig : IAiProvider
    {
        return (HttpClient)HttpClientField<TConfig>().GetValue(client)!;
    }

    /// <summary>
    /// 把 BaseChatClient 内部的 HttpClient 换成挂载假处理器的实例；直接测试真实 HTTP 请求/响应解析逻辑。
    /// 通过反射访问受保护只读字段，生产代码无需为测试开洞。
    /// </summary>
    public static void UseHandler<TConfig>(BaseChatClient<TConfig> client, HttpMessageHandler handler)
        where TConfig : IAiProvider
    {
        FieldInfo field = HttpClientField<TConfig>();
        var original = (HttpClient)field.GetValue(client)!;
        var replacement = new HttpClient(handler)
        {
            Timeout = original.Timeout,
            BaseAddress = original.BaseAddress
        };
        if (original.DefaultRequestHeaders.Authorization != null)
        {
            replacement.DefaultRequestHeaders.Authorization = original.DefaultRequestHeaders.Authorization;
        }

        field.SetValue(client, replacement);
        original.Dispose();
    }

    private static FieldInfo HttpClientField<TConfig>()
        where TConfig : IAiProvider
    {
        Type type = typeof(BaseChatClient<TConfig>);
        return type.GetField("HttpClient", BindingFlags.Instance | BindingFlags.NonPublic)
               ?? type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
                   .Single(f => f.FieldType == typeof(HttpClient));
    }
}
