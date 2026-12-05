using System.Xml.Serialization;

namespace RemoteToolFace;

/// <summary>
/// 状态文件的读写。默认落 ~/.remotetoolface/gate.xml；
/// 环境变量 RTF_GATE_FILE 可改（测试用）。
/// 写一律「先写临时文件再原子替换」，避免断电写出半个文件。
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
            // 状态文件坏了：按未配对处理，绝不因为坏文件放宽权限
            return new RemoteGate();
        }
    }

    public static void Save(string path, RemoteGate gate)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        // 临时文件名必须唯一：服务端与客户端可能同时写同一个状态文件，
        // 固定叫 ".tmp" 会让两个进程撞车。
        var tmp = path + "." + Environment.ProcessId + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
        var ser = new XmlSerializer(typeof(GateSnapshot));
        using (var w = File.Create(tmp))
            ser.Serialize(w, gate.Snapshot());
        File.Move(tmp, path, overwrite: true);
    }
}
