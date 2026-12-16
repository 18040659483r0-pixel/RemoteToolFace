using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using System.Xml.Linq;

namespace RemoteToolFace;

/// <summary>一条来自 runtime 的回执。</summary>
public sealed record FaceReply(
    bool Ok,
    string Tool,
    string Output,
    string? ErrorCode,
    string? ErrorMessage,
    bool Truncated);

/// <summary>
/// 把一条工具面 call 投给本机 runtime、把回执拿回来。
///
/// 形状按 OC 的实现（协议 v123）：
///   端点 ~/.agentruntime/remote-tool/face.sock （Unix domain socket）
///   令牌 ~/.agentruntime/remote-tool/face.token （放进请求的 token 属性）
///   帧 = 4 字节小端长度 + UTF-8 正文；一条连接一条请求
///
/// 为什么必须有这条链路：执行权在 runtime，技能只是信使。
/// 技能自己读文件、自己起进程，等于在 runtime 之外多开一个执行入口 ——
/// 权限判断迟早分叉，主人在 TUI2 上也看不见。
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
        // 未指定端点：按新版 WB 口径找（实例配置目录/state/remote-tool 下的 face-<实例名>.sock，
        // 只在进入受控模式后出现）；都没有才退回旧版 ~/.agentruntime/remote-tool/face.sock。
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
            return Fail("FACE_UNAVAILABLE", $"本机 runtime 端点不存在: {SocketPath}");

        string token;
        try { token = File.ReadAllText(TokenPath).Trim(); }
        catch (Exception ex) { return Fail("FACE_UNAVAILABLE", $"读令牌失败: {ex.Message}"); }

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
                return Fail("BAD_REQUEST", $"回执帧长不合法: {len}");

            var body = new byte[len];
            await ReadExactlyAsync(socket, body, cts.Token);
            return Parse(Encoding.UTF8.GetString(body));
        }
        catch (OperationCanceledException)
        {
            return Fail("TIMEOUT", $"{_timeout.TotalSeconds:0} 秒内没有回执");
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
        catch (Exception ex) { return Fail("BAD_REQUEST", $"回执不是合法 XML: {ex.Message}"); }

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
            if (n == 0) throw new IOException("对端提前断开");
            read += n;
        }
    }
}

/// <summary>测试用：不真的连端点，返回预设回执，并记录收到的 call。</summary>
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