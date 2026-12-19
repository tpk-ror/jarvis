using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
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
/// Where the Claude Code add-on reaches Jarvis. It listens on this PC's own address, which no
/// other computer can reach, and every request must carry a secret that is kept in a file only
/// you can read, so web pages and other users cannot make Jarvis talk.
/// </summary>
public sealed class LinkServer : IDisposable
{
    private const int MaxHead = 16 << 10, MaxBody = 1 << 20, MaxAtOnce = 256;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10), Farewell = TimeSpan.FromSeconds(1);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly string _infoPath;
    private readonly Func<LinkEvent, LinkReply> _handle;
    private readonly byte[] _secret;
    private readonly List<TcpListener> _listeners;
    private readonly string[] _names; // What a caller may call this address.
    private readonly CancellationTokenSource _closing = new();
    private int _open;

    /// <param name="infoPath">Where to leave the address and secret for the add-on.</param>
    /// <param name="handle">Called for each event, possibly from several threads.</param>
    public LinkServer(string infoPath, Func<LinkEvent, LinkReply> handle)
    {
        (_infoPath, _handle) = (infoPath, handle);
        string token = RandomNumberGenerator.GetHexString(64, lowercase: true);
        _secret = Encoding.ASCII.GetBytes("Bearer " + token);

        (_listeners, int port) = Listen();
        _names = [$"localhost:{port}", $"127.0.0.1:{port}", $"[::1]:{port}"];
        Directory.CreateDirectory(Path.GetDirectoryName(infoPath)!);
        WritePrivately(infoPath, JsonSerializer.Serialize(new { url = $"http://localhost:{port}/", token }, Json));
        foreach (TcpListener listener in _listeners) _ = AcceptAsync(listener);
    }

    /// <summary>
    /// Opens one port on this PC's own address, in both of its forms, because "localhost" can mean
    /// either. Nothing is opened on an address that the network can reach.
    /// </summary>
    private static (List<TcpListener>, int Port) Listen()
    {
        for (int attempt = 1; ; attempt++)
        {
            var listeners = new List<TcpListener>();
            try
            {
                listeners.Add(Open(IPAddress.Loopback, 0));
                int port = ((IPEndPoint)listeners[0].LocalEndpoint).Port;
                if (Socket.OSSupportsIPv6) listeners.Add(Open(IPAddress.IPv6Loopback, port));
                return (listeners, port);
            }
            catch (SocketException) when (attempt < 5)
            {
                foreach (TcpListener listener in listeners) listener.Dispose(); // Another program has that port in the other form; try a new one.
            }
        }
    }

    private static TcpListener Open(IPAddress address, int port)
    {
        // Exclusive, so that no other program can share the port and take requests meant for Jarvis.
        var listener = new TcpListener(address, port) { ExclusiveAddressUse = true };
        try
        {
            listener.Start();
            return listener;
        }
        catch
        {
            listener.Dispose();
            throw;
        }
    }

    /// <summary>Writes a file that only you can open, whoever else may read the folder it is in.</summary>
    private static void WritePrivately(string path, string text)
    {
        // Made beside it and moved into place, so that it is private from its first moment and never half written.
        string draft = $"{path}.{Guid.NewGuid():N}";
        try
        {
            using (FileStream file = CreatePrivately(draft)) file.Write(Encoding.UTF8.GetBytes(text));
            File.Move(draft, path, overwrite: true);
        }
        catch
        {
            File.Delete(draft);
            throw;
        }
    }

    private static FileStream CreatePrivately(string path)
    {
        if (!OperatingSystem.IsWindows())
            return new FileStream(path, new FileStreamOptions
            {
                Mode = FileMode.CreateNew, Access = FileAccess.Write, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
            });
        var rights = new FileSecurity();
        rights.SetAccessRuleProtection(isProtected: true, preserveInheritance: false); // Takes nothing over from the folder.
        rights.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.FullControl, AccessControlType.Allow));
        return new FileInfo(path).Create(FileMode.CreateNew, FileSystemRights.Write, FileShare.None, 4096, FileOptions.None, rights);
    }

    private async Task AcceptAsync(TcpListener listener)
    {
        while (!_closing.IsCancellationRequested)
        {
            TcpClient caller;
            try { caller = await listener.AcceptTcpClientAsync(_closing.Token); }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or InvalidOperationException) { return; }
            catch (SocketException) { continue; } // That caller gave up before it was let in.

            if (Interlocked.Increment(ref _open) > MaxAtOnce)
            {
                Interlocked.Decrement(ref _open);
                caller.Dispose();
                continue;
            }
            _ = Task.Run(() => ServeAsync(caller));
        }
    }

    private async Task ServeAsync(TcpClient caller)
    {
        bool isCounted = true;
        try
        {
            using (caller)
            {
                caller.NoDelay = true;
                NetworkStream stream = caller.GetStream();
                bool isRead;
                using (var patience = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token))
                {
                    patience.CancelAfter(Patience);
                    (HttpStatusCode status, byte[] body, isRead) = await AnswerAsync(stream, patience.Token);
                    string head = $"HTTP/1.1 {(int)status} {status}\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n";
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(head), patience.Token);
                    await stream.WriteAsync(body, patience.Token);
                }
                caller.Client.Shutdown(SocketShutdown.Send);
                Interlocked.Decrement(ref _open); // Answered; what follows holds nobody up.
                isCounted = false;
                if (isRead) return;

                // Closing while part of the request is unread would cut the refusal off, so let the caller finish sending first.
                using var farewell = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
                farewell.CancelAfter(Farewell);
                var rest = new byte[4096];
                for (int left = MaxHead + MaxBody; left > 0;)
                {
                    int read = await stream.ReadAsync(rest, farewell.Token);
                    if (read == 0) break;
                    left -= read;
                }
            }
        }
        catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            // The caller hung up or took too long, or Jarvis is closing.
        }
        finally
        {
            if (isCounted) Interlocked.Decrement(ref _open);
        }
    }

    /// <summary>Reads one request and returns what to answer, and whether all of the request was read.</summary>
    private async Task<(HttpStatusCode, byte[], bool IsRead)> AnswerAsync(NetworkStream stream, CancellationToken patience)
    {
        var buffer = new byte[MaxHead];
        int filled = 0, headEnd;
        while ((headEnd = buffer.AsSpan(0, filled).IndexOf("\r\n\r\n"u8)) < 0)
        {
            if (filled == buffer.Length) return Refuse(HttpStatusCode.RequestHeaderFieldsTooLarge);
            int read = await stream.ReadAsync(buffer.AsMemory(filled), patience);
            if (read == 0) throw new EndOfStreamException();
            filled += read;
        }

        string[] lines = Encoding.Latin1.GetString(buffer, 0, headEnd).Split("\r\n");
        string[] first = lines[0].Split(' ');
        if (first.Length != 3 || !first[2].StartsWith("HTTP/1.", StringComparison.Ordinal)) return Refuse(HttpStatusCode.BadRequest);
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in lines.Skip(1))
        {
            // One given twice has no single meaning, so it is not guessed at.
            int colon = line.IndexOf(':');
            if (colon <= 0 || !headers.TryAdd(line[..colon], line[(colon + 1)..].Trim())) return Refuse(HttpStatusCode.BadRequest);
        }

        // A browser sends the name of the site it believes it is talking to. A page elsewhere that
        // points its own name at this PC is found out here.
        if (!headers.TryGetValue("Host", out string? host) || !_names.Contains(host, StringComparer.OrdinalIgnoreCase))
            return Refuse(HttpStatusCode.BadRequest);
        byte[] given = Encoding.ASCII.GetBytes(headers.GetValueOrDefault("Authorization", ""));
        // Browsers always name the page a request came from; the add-on never does.
        if (headers.ContainsKey("Origin") || !CryptographicOperations.FixedTimeEquals(given, _secret))
            return Refuse(HttpStatusCode.Unauthorized);
        if (first[0] != "POST" || headers.ContainsKey("Transfer-Encoding") || !headers.TryGetValue("Content-Length", out string? length)
            || !int.TryParse(length, NumberStyles.None, CultureInfo.InvariantCulture, out int size) || size > MaxBody)
            return Refuse(HttpStatusCode.BadRequest);

        if (headers.TryGetValue("Expect", out string? expect) && expect.Equals("100-continue", StringComparison.OrdinalIgnoreCase))
            await stream.WriteAsync("HTTP/1.1 100 Continue\r\n\r\n"u8.ToArray(), patience);
        var body = new byte[size];
        int have = Math.Min(filled - (headEnd + 4), size);
        buffer.AsSpan(headEnd + 4, have).CopyTo(body);
        await stream.ReadExactlyAsync(body.AsMemory(have), patience);

        LinkEvent? linkEvent;
        try { linkEvent = JsonSerializer.Deserialize<LinkEvent>(body, Json); }
        catch (JsonException) { return Refuse(HttpStatusCode.BadRequest, isRead: true); }
        if (linkEvent is not { Type: not null, Session: not null }) return Refuse(HttpStatusCode.BadRequest, isRead: true);
        return (HttpStatusCode.OK, JsonSerializer.SerializeToUtf8Bytes(_handle(linkEvent), Json), true);
    }

    private static (HttpStatusCode, byte[], bool IsRead) Refuse(HttpStatusCode status, bool isRead = false) => (status, [], isRead);

    public void Dispose()
    {
        _closing.Cancel();
        try { File.Delete(_infoPath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        foreach (TcpListener listener in _listeners) listener.Dispose();
    }
}
