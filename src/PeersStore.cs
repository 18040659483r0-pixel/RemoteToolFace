using System.Xml.Serialization;

namespace RemoteToolFace;

/// <summary>
/// One peer (controller view: whom I connected to).
///
/// What is stored is only "a description of the relationship and work history", not usable access --
/// no token, key or session credential. Whoever gets this machine cannot connect to a peer with this file;
/// to really connect, the peer's pairing + authorization gates still apply.
/// This boundary comes from the 2026-12-05 GPT analysis and the OC handover:
/// "what is persisted is a description of the trust relationship, not directly usable access".
/// </summary>
public sealed class PeerRecord
{
    [XmlAttribute("id")] public string Id { get; set; } = "";
    [XmlAttribute("name")] public string Name { get; set; } = "";
    [XmlAttribute("endpoint")] public string Endpoint { get; set; } = "";
    [XmlAttribute("pairedAt")] public string PairedAt { get; set; } = "";
    /// <summary>Tools the peer authorized (written only once probed; left empty when unknown, never guessed).</summary>
    [XmlAttribute("granted")] public string Granted { get; set; } = "";
    [XmlAttribute("protocol")] public string Protocol { get; set; } = "1";
    [XmlAttribute("lastSeen")] public string LastSeen { get; set; } = "";
    [XmlAttribute("lastOk")] public string LastOk { get; set; } = "";
    [XmlAttribute("lastError")] public string LastError { get; set; } = "";
    /// <summary>2026-12-06 · Version handshake: peer platform (windows/macos/linux), written after a probe.</summary>
    [XmlAttribute("platform")] public string Platform { get; set; } = "";
    /// <summary>Version handshake: peer tool version (e.g. 1.0.4) -- before calling you see "the other side is still old".</summary>
    [XmlAttribute("version")] public string Version { get; set; } = "";
    /// <summary>The peer's instance name (WB-AGENT); brought back in the probe Pong.</summary>
    [XmlAttribute("agent")] public string Agent { get; set; } = "";
}

/// <summary>
/// On-disk shape of the peer registry.
/// Collection members are arrays: XmlSerializer does not run constructors, so arrays round-trip reliably.
/// </summary>
[XmlRoot("Peers")]
public sealed class PeersSnapshot
{
    [XmlAttribute("version")] public string Version { get; set; } = "1";
    [XmlElement("Peer")] public PeerRecord[] Peers { get; set; } = Array.Empty<PeerRecord>();
}

/// <summary>
/// Peer registry read/write. Defaults to ~/.remotetoolface/peers.xml (same directory as gate.xml);
/// RTF_PEERS_FILE overrides it, otherwise it follows RTF_GATE_FILE's directory --
/// so a test using a temp gate file isolates peers to the same place and never touches the real data.
///
/// Why two separate files from gate.xml:
///   gate.xml = my identity and authorization as the **controlled** side (who may come in);
///   peers.xml = my trust and work state as the **controller** (whom I connected to, whether it worked).
/// They answer different questions; mixed together they overwrite each other.
/// </summary>
public static class PeersStore
{
    public static string DefaultPath()
    {
        var env = Environment.GetEnvironmentVariable("RTF_PEERS_FILE");
        if (!string.IsNullOrEmpty(env)) return env;
        var gate = GateStore.DefaultPath();
        var dir = Path.GetDirectoryName(gate) ?? ".";
        return Path.Combine(dir, "peers.xml");
    }

    public static PeersSnapshot Load(string path)
    {
        if (!File.Exists(path)) return new PeersSnapshot();
        try
        {
            var ser = new XmlSerializer(typeof(PeersSnapshot));
            using var r = File.OpenRead(path);
            var snap = (PeersSnapshot?)ser.Deserialize(r);
            return snap ?? new PeersSnapshot();
        }
        catch
        {
            // A bad file is treated as "no record" and never crashes: the registry is a convenience, not a source of permission.
            return new PeersSnapshot();
        }
    }

    /// <summary>Record one entry: add or update a peer. Atomic write; a bad file is ignored first, then rebuilt.</summary>
    public static void Upsert(string path, PeerRecord rec)
    {
        var snap = Load(path);
        var list = snap.Peers.ToList();
        var idx = list.FindIndex(p => string.Equals(p.Endpoint, rec.Endpoint, StringComparison.Ordinal));
        if (idx >= 0)
        {
            var old = list[idx];
            // Keep information known from the old record that this entry does not carry (so one call never erases the pairing time)
            if (string.IsNullOrEmpty(rec.Id)) rec.Id = old.Id;
            if (string.IsNullOrEmpty(rec.Name)) rec.Name = old.Name;
            if (string.IsNullOrEmpty(rec.PairedAt)) rec.PairedAt = old.PairedAt;
            if (string.IsNullOrEmpty(rec.Granted)) rec.Granted = old.Granted;
            list[idx] = rec;
        }
        else
        {
            list.Add(rec);
        }
        snap.Peers = list.ToArray();
        Save(path, snap);
    }

    public static void Save(string path, PeersSnapshot snap)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        // Same atomic write as GateStore: a unique temp file name, avoiding concurrent collisions.
        var tmp = path + "." + Environment.ProcessId + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
        var ser = new XmlSerializer(typeof(PeersSnapshot));
        using (var w = File.Create(tmp))
            ser.Serialize(w, snap);
        File.Move(tmp, path, overwrite: true);
    }
}