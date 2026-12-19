using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Jarvis.Core;

/// <summary>Something the Claude Code add-on reports.</summary>
/// <param name="Type">prompt, start, turn, jobs, status, text, done, end or keep; look only asks for an answer.</param>
/// <param name="Session">The Claude Code session.</param>
/// <param name="Process">The Claude Code process, to match it with its microphone use.</param>
/// <param name="Status">For status: busy or waiting.</param>
/// <param name="Text">For text: the next piece of the reply.</param>
/// <param name="IsAborted">For done: you interrupted the reply.</param>
/// <param name="Jobs">For start, turn and jobs: how many things Claude is working on. For done: how many still run in the background.</param>
/// <param name="Folder">For turn: where Claude Code is working.</param>
/// <param name="IsKept">For turn: the rings were to stay up for this process, in case Jarvis was restarted since.</param>
public sealed record LinkEvent(
    string Type, string Session, uint Process = 0, string? Status = null, string? Text = null, bool IsAborted = false,
    int Jobs = 0, string? Folder = null, bool IsKept = false);

/// <param name="IsSpoken">For prompt: it was dictated. For turn: the rings follow it. Either way, report how it goes.</param>
/// <param name="IsReadAloud">For prompt: the reply will be read aloud, so send its text too.</param>
/// <param name="State">What the rings show, as an OverlayState.</param>
/// <param name="IsKept">For turn: the rings stay up for this process until a call ends or it closes.</param>
public sealed record LinkReply(bool IsSpoken = false, bool IsReadAloud = false, string? State = null, bool IsKept = false);

/// <summary>
/// Where the Claude Code add-on reaches Jarvis. It listens on this PC only, and every request
/// must carry a secret that is kept in a file only you can read, so web pages and other
/// users cannot make Jarvis talk.
/// </summary>
public sealed class LinkServer : IDisposable
{
    private const int MaxBody = 1 << 20;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly string _infoPath;
    private readonly Func<LinkEvent, LinkReply> _handle;
    private readonly byte[] _secret;
    private readonly HttpListener _listener;

    /// <param name="infoPath">Where to leave the address and secret for the add-on.</param>
    /// <param name="handle">Called for each event, possibly from several threads.</param>
    public LinkServer(string infoPath, Func<LinkEvent, LinkReply> handle)
    {
        (_infoPath, _handle) = (infoPath, handle);
        string token = RandomNumberGenerator.GetHexString(64, lowercase: true);
        _secret = Encoding.ASCII.GetBytes("Bearer " + token);

        (_listener, string url) = Listen();
        Directory.CreateDirectory(Path.GetDirectoryName(infoPath)!);
        File.WriteAllText(infoPath, JsonSerializer.Serialize(new { url, token }, Json));
        _ = AcceptAsync();
    }

    private static (HttpListener, string) Listen()
    {
        for (int attempt = 1; ; attempt++)
        {
            int port;
            using (var probe = new TcpListener(IPAddress.Loopback, 0))
            {
                probe.Start();
                port = ((IPEndPoint)probe.LocalEndpoint).Port;
            }
            string url = $"http://localhost:{port}/";
            var listener = new HttpListener { Prefixes = { url } };
            try
            {
                listener.Start();
                return (listener, url);
            }
            catch (HttpListenerException) when (attempt < 5)
            {
                listener.Close(); // Another program took the port first; try a new one.
            }
        }
    }

    private async Task AcceptAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try { context = await _listener.GetContextAsync(); }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { return; }
            _ = Task.Run(() => AnswerAsync(context));
        }
    }

    private async Task AnswerAsync(HttpListenerContext context)
    {
        using HttpListenerResponse response = context.Response;
        try
        {
            HttpListenerRequest request = context.Request;
            byte[] given = Encoding.ASCII.GetBytes(request.Headers["Authorization"] ?? "");
            // Browsers always name the page a request came from; the add-on never does.
            if (request.Headers["Origin"] is not null || !CryptographicOperations.FixedTimeEquals(given, _secret))
            {
                response.StatusCode = (int)HttpStatusCode.Unauthorized;
                return;
            }
            if (request.HttpMethod != "POST" || request.ContentLength64 is < 0 or > MaxBody)
            {
                response.StatusCode = (int)HttpStatusCode.BadRequest;
                return;
            }

            var linkEvent = await JsonSerializer.DeserializeAsync<LinkEvent>(request.InputStream, Json);
            if (linkEvent is not { Type: not null, Session: not null })
            {
                response.StatusCode = (int)HttpStatusCode.BadRequest;
                return;
            }
            byte[] body = JsonSerializer.SerializeToUtf8Bytes(_handle(linkEvent), Json);
            response.ContentType = "application/json";
            await response.OutputStream.WriteAsync(body);
        }
        catch (JsonException)
        {
            response.StatusCode = (int)HttpStatusCode.BadRequest;
        }
        catch (Exception e) when (e is HttpListenerException or IOException or ObjectDisposedException)
        {
            // The caller hung up, or Jarvis is closing.
        }
    }

    public void Dispose()
    {
        try { File.Delete(_infoPath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        _listener.Close();
    }
}
