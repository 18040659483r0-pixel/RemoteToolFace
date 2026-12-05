using System.Net;
using System.Net.Sockets;
using System.Text;

namespace RemoteToolFace;

/// <summary>
/// 服务端循环：监听端口，一条连接处理一条信封（最基础形态）。
///
/// 为什么每条连接只处理一条消息：最基础形态先跑通、先验证闸真的拦住；
/// 长连接与多路复用是后续优化，不影响身份与授权判断。
///
/// 为什么每条消息前 Dispatch 重读状态文件：本机随时可以用 rtf open / allow 改闸，
/// 服务端必须立刻看到；把「闸的权威」留在文件上，不留在进程内存里。
/// </summary>
public sealed class ServerLoop
{
    private const int MaxFrameBytes = 16 * 1024 * 1024;

    private readonly string _storePath;

    public ServerLoop(string storePath) { _storePath = storePath; }

    /// <summary>
    /// 起监听。bind 为空或 "any" 绑全部网卡；给具体 IP 则只绑那一张网卡。
    /// 为什么提供绑定地址：绑 0.0.0.0 等于对本机所有网络接口开放；
    /// 只绑局域网网卡（如 192.168.2.110）能把暴露面缩到内网，
    /// 这是主人要的「不被不知情操作」的一部分 —— 少开一个口就少一分风险。
    /// </summary>
    public async Task RunAsync(string bind, int port, CancellationToken ct)
    {
        IPAddress address;
        if (string.IsNullOrWhiteSpace(bind) || bind.Equals("any", StringComparison.OrdinalIgnoreCase))
        {
            address = IPAddress.Any;
        }
        else if (!IPAddress.TryParse(bind, out var parsed))
        {
            throw new ArgumentException($"绑定地址不合法: {bind}");
        }
        else
        {
            address = parsed;
        }

        var listener = new TcpListener(address, port);
        listener.Start();
        Console.WriteLine($"[serve] 正在监听 {address}:{port}（Ctrl+C 停止）");

        try
        {
            while (!ct.IsCancellationRequested)
            {
                var accepted = await listener.AcceptTcpClientAsync(ct);
                _ = Task.Run(() => HandleAsync(accepted, ct), ct);
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            listener.Stop();
            Console.WriteLine("[serve] 已停止");
        }
    }

    private async Task HandleAsync(TcpClient client, CancellationToken ct)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                var header = new byte[4];
                await ReadExactlyAsync(stream, header, ct);
                var len = BitConverter.ToInt32(header, 0);
                if (len <= 0 || len > MaxFrameBytes) return;

                var body = new byte[len];
                await ReadExactlyAsync(stream, body, ct);
                var xml = Encoding.UTF8.GetString(body);

                Envelope req;
                try { req = Envelope.Parse(xml); }
                catch { return; }

                Console.WriteLine($"[serve] 收到 {req.Kind} 来自 {req.From}");

                var peer = client.Client.RemoteEndPoint?.ToString();
                var resp = await Dispatch.HandleAsync(req, _storePath, null, peer, ct);

                var bytes = Encoding.UTF8.GetBytes(resp.Serialize());
                await stream.WriteAsync(BitConverter.GetBytes(bytes.Length), ct);
                await stream.WriteAsync(bytes, ct);
                await stream.FlushAsync(ct);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[serve] 处理失败: {ex.Message}");
            }
        }
    }

    private static async Task ReadExactlyAsync(Stream s, byte[] buf, CancellationToken ct)
    {
        var read = 0;
        while (read < buf.Length)
        {
            var n = await s.ReadAsync(buf.AsMemory(read), ct);
            if (n == 0) throw new InvalidOperationException("对端提前断开");
            read += n;
        }
    }
}
