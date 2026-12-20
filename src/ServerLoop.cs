using System.Net;
using System.Net.Sockets;
using System.Text;
using SecureLink;

namespace RemoteToolFace;

/// <summary>
/// Server loop: listen on a port, one connection handles one envelope (the most basic form).
///
/// Why one message per connection: get the most basic form working first and prove the gates really block;
/// persistent connections and multiplexing are later optimizations and do not affect identity or authorization.
///
/// Why Dispatch re-reads the state file before every message: the gate can change here at any time with rtf open / allow,
/// and the server must see it at once; "gate authority" stays in the file, not in process memory.
/// </summary>
public sealed class ServerLoop
{
    private const int MaxFrameBytes = 16 * 1024 * 1024;

    private readonly string _storePath;

    public ServerLoop(string storePath) { _storePath = storePath; }

    /// <summary>
    /// Start listening. bind empty or "any" binds all interfaces; a specific IP binds only that interface.
    /// Why a bind address exists: binding 0.0.0.0 opens every interface of the machine;
    /// binding only the LAN interface (e.g. 192.168.2.110) shrinks exposure to the LAN,
    /// which is part of the owner's "no action without knowing it" -- one less open port is one less risk.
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
            throw new ArgumentException(FaceText.F("bind address is not valid: {0}", bind));
        }
        else
        {
            address = parsed;
        }

        var listener = new TcpListener(address, port);
        listener.Start();
        Console.WriteLine(FaceText.F("[serve] listening on {0}:{1} (Ctrl+C to stop)", address, port));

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
            Console.WriteLine(FaceText.T("[serve] stopped"));
        }
    }

    private async Task HandleAsync(TcpClient client, CancellationToken ct)
    {
        using (client)
        {
            try
            {
                await using var link = await ServerLink.AcceptAsync(client, _storePath,
                    EnvelopeSigning.SigningKeyPathFor(_storePath), ct);
                if (link is null) return;

                var frame = await link.ReceiveAsync(TimeSpan.FromSeconds(120), ct);
                if (frame is null) return;

                Envelope req;
                try { req = Envelope.Parse(frame.Text); }
                catch { return; }

                Console.WriteLine(FaceText.F("[serve] received {0} from {1}", req.Kind, req.From));

                var peer = client.Client.RemoteEndPoint?.ToString();
                var resp = await Dispatch.HandleAsync(req, _storePath, null, peer, ct);
                await link.SendAsync(new MessageFrame(resp.Serialize()), ct);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(FaceText.F("[serve] handling failed: {0}", ex.Message));
            }
        }
    }

    private static async Task ReadExactlyAsync(Stream s, byte[] buf, CancellationToken ct)
    {
        var read = 0;
        while (read < buf.Length)
        {
            var n = await s.ReadAsync(buf.AsMemory(read), ct);
            if (n == 0) throw new InvalidOperationException(FaceText.T("peer disconnected early"));
            read += n;
        }
    }
}
