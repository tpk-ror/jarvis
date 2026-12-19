using System.Net;
using System.Net.Http.Json;
using System.Net.NetworkInformation;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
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

    private async Task<HttpResponseMessage> Post(object body, string? token = null, string? origin = null, string? host = null, string? url = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url ?? _info.Url) { Content = JsonContent.Create(body) };
        await request.Content.LoadIntoBufferAsync(TestContext.Current.CancellationToken); // Sends a length, as the add-on does.
        request.Headers.Add("Authorization", "Bearer " + (token ?? _info.Token));
        if (origin is not null) request.Headers.Add("Origin", origin);
        if (host is not null) request.Headers.Host = host;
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
    public async Task Refuses_a_page_that_points_its_own_name_at_this_PC()
    {
        using var response = await Post(new { type = "text", session = "a" }, host: "example.com");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_received);
    }

    [Fact]
    public void Listens_only_where_other_computers_cannot_reach()
    {
        int port = new Uri(_info.Url).Port;
        var listening = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Where(end => end.Port == port).ToList();
        Assert.NotEmpty(listening);
        Assert.All(listening, end => Assert.True(IPAddress.IsLoopback(end.Address), $"It listens on {end.Address}."));
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("[::1]")]
    public async Task Answers_under_either_form_of_its_address(string address)
    {
        Assert.SkipUnless(address == "127.0.0.1" || System.Net.Sockets.Socket.OSSupportsIPv6, "This PC has no IPv6.");
        using var response = await Post(new { type = "jobs", session = "a" }, url: $"http://{address}:{new Uri(_info.Url).Port}/");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public void Only_you_can_read_the_secret()
    {
        FileSecurity rights = new FileInfo(InfoPath).GetAccessControl();
        Assert.True(rights.AreAccessRulesProtected); // Whoever may read the folder gets nothing from that.
        var rule = Assert.Single(rights.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>());
        Assert.Equal(WindowsIdentity.GetCurrent().User, rule.IdentityReference);
    }

    [Fact]
    public async Task Refuses_a_request_that_does_not_say_how_long_it_is()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, _info.Url) { Content = JsonContent.Create(new { type = "jobs", session = "a" }) };
        request.Headers.Add("Authorization", "Bearer " + _info.Token);
        request.Headers.TransferEncodingChunked = true;
        using var response = await _http.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_received);
    }

    [Fact]
    public async Task Keeps_up_with_many_callers_that_do_not_hang_up()
    {
        // As the add-on's kind of caller does: it leaves each connection open after the answer.
        var callers = new List<System.Net.Sockets.TcpClient>();
        try
        {
            for (int i = 0; i < 100; i++)
            {
                var caller = new System.Net.Sockets.TcpClient();
                callers.Add(caller);
                await caller.ConnectAsync(IPAddress.Loopback, new Uri(_info.Url).Port, TestContext.Current.CancellationToken);
                byte[] body = JsonSerializer.SerializeToUtf8Bytes(new { type = "jobs", session = "a", jobs = i });
                string head = $"POST / HTTP/1.1\r\nHost: localhost:{new Uri(_info.Url).Port}\r\nAuthorization: Bearer {_info.Token}\r\nContent-Length: {body.Length}\r\n\r\n";
                await caller.GetStream().WriteAsync((byte[])[.. System.Text.Encoding.ASCII.GetBytes(head), .. body], TestContext.Current.CancellationToken);
                using var reader = new StreamReader(caller.GetStream(), leaveOpen: true);
                Assert.Equal("HTTP/1.1 200 OK", await reader.ReadLineAsync(TestContext.Current.CancellationToken));
            }
        }
        finally
        {
            foreach (var caller in callers) caller.Dispose();
        }
        Assert.Equal(100, _received.Count);
    }

    [Fact]
    public async Task Takes_a_long_piece_of_a_reply()
    {
        string text = new('a', 300_000);
        using var response = await Post(new { type = "text", session = "a", text });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(text, Assert.Single(_received).Text);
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
