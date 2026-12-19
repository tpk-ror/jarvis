using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Jarvis.Core;
using Xunit;

namespace Jarvis.Core.Tests;

public sealed class LinkServerTests : IDisposable
{
    private sealed record Info(string Url, string Token);

    private readonly string _folder = Directory.CreateTempSubdirectory("jarvis-link-").FullName;
    private readonly List<LinkEvent> _received = [];
    private readonly LinkServer _server;
    private readonly Info _info;
    private readonly HttpClient _http = new();

    public LinkServerTests()
    {
        _server = new LinkServer(InfoPath, e =>
        {
            lock (_received) _received.Add(e);
            return new LinkReply(IsSpoken: e.Type == "prompt");
        });
        _info = JsonSerializer.Deserialize<Info>(File.ReadAllText(InfoPath), JsonSerializerOptions.Web)!;
    }

    private string InfoPath => Path.Combine(_folder, "link.json");

    private async Task<HttpResponseMessage> Post(object body, string? token = null, string? origin = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, _info.Url) { Content = JsonContent.Create(body) };
        await request.Content.LoadIntoBufferAsync(TestContext.Current.CancellationToken); // Sends a length, as the add-on does.
        request.Headers.Add("Authorization", "Bearer " + (token ?? _info.Token));
        if (origin is not null) request.Headers.Add("Origin", origin);
        return await _http.SendAsync(request, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Delivers_an_event_and_returns_the_answer()
    {
        using var response = await Post(new { type = "prompt", session = "a", process = 42 });
        var reply = await response.Content.ReadFromJsonAsync<LinkReply>(TestContext.Current.CancellationToken);
        Assert.True(reply!.IsSpoken);
        Assert.Equal(new LinkEvent("prompt", "a", 42), Assert.Single(_received));
    }

    [Fact]
    public async Task Refuses_a_wrong_secret_and_any_web_page()
    {
        using var wrong = await Post(new { type = "text", session = "a" }, token: new string('0', 64));
        using var page = await Post(new { type = "text", session = "a" }, origin: "https://example.com");
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, page.StatusCode);
        Assert.Empty(_received);
    }

    [Fact]
    public async Task Refuses_an_event_without_its_parts()
    {
        using var response = await Post(new { status = "busy" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_received);
    }

    [Fact]
    public void Closing_removes_the_secret()
    {
        _server.Dispose();
        Assert.False(File.Exists(InfoPath));
    }

    public void Dispose()
    {
        _http.Dispose();
        _server.Dispose();
        Directory.Delete(_folder, recursive: true);
    }
}
