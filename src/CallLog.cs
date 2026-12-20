using System.Xml.Serialization;

namespace RemoteToolFace;

/// <summary>
/// One call record. 2026-12-06 · OC review P2 "observability and convenience":
/// every call records peer/tool/duration/result -- no need to dig through the whole event stream when troubleshooting.
/// Split with peers.xml: peers is "how each peer last was" (snapshot); this is "how every call was" (log).
/// </summary>
public sealed class CallRecord
{
    [XmlAttribute("at")] public string At { get; set; } = "";
    [XmlAttribute("peer")] public string Peer { get; set; } = "";
    [XmlAttribute("tool")] public string Tool { get; set; } = "";
    [XmlAttribute("ms")] public long ElapsedMs { get; set; }
    [XmlAttribute("ok")] public string Ok { get; set; } = "";
    [XmlAttribute("code")] public string Code { get; set; } = "";
}

/// <summary>On-disk shape of the call log. Collection members are arrays (the serializer does not run constructors).</summary>
[XmlRoot("Calls")]
public sealed class CallLogSnapshot
{
    [XmlAttribute("version")] public string Version { get; set; } = "1";
    [XmlElement("Call")] public CallRecord[] Calls { get; set; } = Array.Empty<CallRecord>();
}

/// <summary>
/// Call log read/write. Defaults to ~/.remotetoolface/calls.xml (same directory as gate.xml);
/// derived from RTF_GATE_FILE's directory, so tests isolate naturally.
/// Capped at 200 entries: only the recent stretch is kept; this is not an audit ledger but a quick locator for people and agents.
/// </summary>
public static class CallLog
{
    private const int MaxEntries = 200;

    public static string DefaultPath()
    {
        var dir = Path.GetDirectoryName(GateStore.DefaultPath()) ?? ".";
        return Path.Combine(dir, "calls.xml");
    }

    public static CallLogSnapshot Load(string path)
    {
        if (!File.Exists(path)) return new CallLogSnapshot();
        try
        {
            var ser = new XmlSerializer(typeof(CallLogSnapshot));
            using var r = File.OpenRead(path);
            return (CallLogSnapshot?)ser.Deserialize(r) ?? new CallLogSnapshot();
        }
        catch { return new CallLogSnapshot(); }
    }

    public static void Append(string path, CallRecord rec)
    {
        try
        {
            var snap = Load(path);
            var list = snap.Calls.ToList();
            list.Add(rec);
            if (list.Count > MaxEntries) list = list.Skip(list.Count - MaxEntries).ToList();
            snap.Calls = list.ToArray();

            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = path + "." + Environment.ProcessId + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            var ser = new XmlSerializer(typeof(CallLogSnapshot));
            using (var w = File.Create(tmp)) ser.Serialize(w, snap);
            File.Move(tmp, path, overwrite: true);
        }
        catch
        {
            // Failing to write the log never blocks the call itself -- it is a troubleshooting aid, not a feature.
        }
    }

    /// <summary>The latest N entries (old → new).</summary>
    public static IReadOnlyList<CallRecord> Recent(string path, int count)
    {
        var snap = Load(path);
        return snap.Calls.Skip(Math.Max(0, snap.Calls.Length - count)).ToArray();
    }
}
