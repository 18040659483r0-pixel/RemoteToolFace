using System.Xml.Serialization;

namespace RemoteToolFace;

/// <summary>
/// State file read/write. Defaults to ~/.remotetoolface/gate.xml;
/// environment variable RTF_GATE_FILE overrides it (for tests).
/// Always "write a temp file first, then atomic replace" so a power cut never leaves half a file.
/// </summary>
public static class GateStore
{
    public static string DefaultPath()
    {
        var env = Environment.GetEnvironmentVariable("RTF_GATE_FILE");
        if (!string.IsNullOrEmpty(env)) return env;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(home, ".remotetoolface", "gate.xml");
    }

    public static RemoteGate Load(string path)
    {
        if (!File.Exists(path)) return new RemoteGate();
        try
        {
            var ser = new XmlSerializer(typeof(GateSnapshot));
            using var r = File.OpenRead(path);
            var snap = (GateSnapshot?)ser.Deserialize(r);
            return snap is null ? new RemoteGate() : RemoteGate.FromSnapshot(snap);
        }
        catch
        {
            // Corrupt state file: treated as unpaired; a broken file never loosens permissions
            return new RemoteGate();
        }
    }

    public static void Save(string path, RemoteGate gate)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        // Temp file names must be unique: server and client may write the same state file at once,
        // a fixed ".tmp" makes two processes collide.
        var tmp = path + "." + Environment.ProcessId + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
        var ser = new XmlSerializer(typeof(GateSnapshot));
        using (var w = File.Create(tmp))
            ser.Serialize(w, gate.Snapshot());
        File.Move(tmp, path, overwrite: true);
    }
}
