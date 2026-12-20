using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using System.Xml.Linq;

namespace RemoteToolFace;

/// <summary>One receipt from the runtime.</summary>
public sealed record FaceReply(
    bool Ok,
    string Tool,
    string Output,
    string? ErrorCode,
    string? ErrorMessage,
    bool Truncated);

/// <summary>
/// Deliver one tool-face call to the local runtime and bring the receipt back.
///
/// Shape follows the OC implementation (protocol v123):
///   endpoint ~/.agentruntime/remote-tool/face.sock (Unix domain socket)
///   token ~/.agentruntime/remote-tool/face.token (goes into the request's token attribute)
///   frame = 4-byte little-endian length + UTF-8 body; one connection, one request
///
/// Why this link is required: execution authority is in the runtime; the skill is only a messenger.
/// A skill reading files or starting processes itself opens a second execution entry beside the runtime --
/// permission checks would eventually diverge, and the owner would not see it in TUI2.
/// </summary>
public interface IFaceClient
{
    Task<FaceReply> CallAsync(string source, XElement call, CancellationToken ct = default);
}

public sealed class RemoteFaceClient : IFaceClient
{
    private readonly TimeSpan _timeout;

    public RemoteFaceClient(string? socketPath = null, string? tokenPath = null, TimeSpan? timeout = null)
    {
        // No endpoint given: look per the new WB layout (face-<instance name>.sock under instance config directory/state/remote-tool,
        // present only after controlled mode starts); only when nothing is found fall back to the old ~/.agentruntime/remote-tool/face.sock.
        SocketPath = socketPath ?? ResolveDefault("face.sock");
        TokenPath = tokenPath ?? LocalEndpointLocator.TokenPathFor(SocketPath);
        _timeout = timeout ?? TimeSpan.FromSeconds(120);
    }

    private static string ResolveDefault(string legacyFileName)
    {
        foreach (var dir in LocalEndpointLocator.DefaultDirectories())
        {
            var named = Directory.Exists(dir)
                ? Directory.GetFiles(dir, "face-*.sock").OrderBy(f => f, StringComparer.Ordinal).FirstOrDefault()
                : null;
            if (named is not null)
                return named;

            var plain = Path.Combine(dir, legacyFileName);
            if (File.Exists(plain))
                return plain;
        }

        return Path.Combine(Directory.GetCurrentDirectory(), "state", LocalEndpointLocator.RemoteToolDirName, legacyFileName);
    }

    public string SocketPath { get; }
    public string TokenPath { get; }

    public bool IsAvailable => File.Exists(SocketPath) && File.Exists(TokenPath);

    public async Task<FaceReply> CallAsync(string source, XElement call, CancellationToken ct = default)
    {
        if (!File.Exists(SocketPath))
            return Fail("FACE_UNAVAILABLE", FaceText.F("local runtime endpoint does not exist: {0}", SocketPath));

        string token;
        try { token = File.ReadAllText(TokenPath).Trim(); }
        catch (Exception ex) { return Fail("FACE_UNAVAILABLE", FaceText.F("failed to read token: {0}", ex.Message)); }

        var request = new XElement("request",
            new XAttribute("version", "1"),
            new XAttribute("id", Guid.NewGuid().ToString("N")),
            new XAttribute("source", source),
            new XAttribute("time", DateTimeOffset.Now.ToString("O")),
            new XAttribute("token", token),
            call);

        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(SocketPath), ct);

            var payload = Encoding.UTF8.GetBytes(request.ToString(SaveOptions.DisableFormatting));
            var frame = new byte[4 + payload.Length];
            BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(0, 4), payload.Length);
            payload.CopyTo(frame, 4);
            await socket.SendAsync(frame, SocketFlags.None, ct);

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(_timeout);

            var header = new byte[4];
            await ReadExactlyAsync(socket, header, cts.Token);
            var len = BinaryPrimitives.ReadInt32LittleEndian(header);
            if (len <= 0 || len > 8 * 1024 * 1024)
                return Fail("BAD_REQUEST", FaceText.F("receipt frame length is not valid: {0}", len));

            var body = new byte[len];
            await ReadExactlyAsync(socket, body, cts.Token);
            return Parse(Encoding.UTF8.GetString(body));
        }
        catch (OperationCanceledException)
        {
            return Fail("TIMEOUT", FaceText.F("no receipt within {0} seconds", _timeout.TotalSeconds.ToString("0")));
        }
        catch (Exception ex)
        {
            return Fail("FACE_UNAVAILABLE", $"{ex.GetType().Name}: {ex.Message}");
        }
    }

    private static FaceReply Parse(string xml)
    {
        XElement root;
        try { root = XElement.Parse(xml); }
        catch (Exception ex) { return Fail("BAD_REQUEST", FaceText.F("receipt is not valid XML: {0}", ex.Message)); }

        var ok = string.Equals((string?)root.Attribute("ok"), "true", StringComparison.OrdinalIgnoreCase);
        var tool = (string?)root.Element("tool") ?? "";
        var output = (string?)root.Element("output") ?? "";
        var truncated = string.Equals((string?)root.Element("truncated"), "true", StringComparison.OrdinalIgnoreCase);
        var error = root.Element("error");

        return new FaceReply(ok, tool, output, (string?)error?.Attribute("code"), error?.Value, truncated);
    }

    private static FaceReply Fail(string code, string message)
        => new(false, "", "", code, message, false);

    private static async Task ReadExactlyAsync(Socket socket, byte[] buffer, CancellationToken ct)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await socket.ReceiveAsync(buffer.AsMemory(read), SocketFlags.None, ct);
            if (n == 0) throw new IOException(FaceText.T("peer disconnected early"));
            read += n;
        }
    }
}

/// <summary>For tests: does not really connect; returns a preset receipt and records the calls received.</summary>
public sealed class FakeFaceClient : IFaceClient
{
    public List<(string Source, XElement Call)> Sent { get; } = new();
    public FaceReply NextReply { get; set; } = new(true, "read", "fake-output", null, null, false);

    public Task<FaceReply> CallAsync(string source, XElement call, CancellationToken ct = default)
    {
        Sent.Add((source, call));
        return Task.FromResult(NextReply);
    }
}