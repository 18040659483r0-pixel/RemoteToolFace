using System.Xml.Serialization;

namespace RemoteToolFace;

/// <summary>
/// 一个接入到本机技能的本机 WB 实例（同一台电脑上可同时有多个）。
/// 名字 → 它自己的运行时端点（face.sock / face.token）。
/// </summary>
public sealed class LocalInstance
{
    [XmlAttribute("name")] public string Name { get; set; } = "";
    [XmlAttribute("socket")] public string SocketPath { get; set; } = "";
    [XmlAttribute("token")] public string TokenPath { get; set; } = "";
    [XmlAttribute("attachedAt")] public string AttachedAt { get; set; } = "";
    [XmlAttribute("attachedBy")] public string AttachedBy { get; set; } = "";
}

/// <summary>名册落盘形状。集合成员用数组（序列化器不跑构造函数）。</summary>
[XmlRoot("Instances")]
public sealed class InstancesSnapshot
{
    [XmlAttribute("version")] public string Version { get; set; } = "1";
    [XmlElement("Instance")] public LocalInstance[] Instances { get; set; } = [];
}

/// <summary>
/// 本机 WB 实例名册：一份技能被同一台电脑上的多个 WB 实例共用时，
/// 请求靠「目标实例名」路由到它自己的运行时端点 —— 不然一个请求不知道要发给谁。
/// 落在与 gate.xml 同目录的 instances.xml。
/// </summary>
public static class InstanceRegistry
{
    public static string PathForState(string statePath)
        => Path.Combine(Path.GetDirectoryName(statePath) ?? ".", "instances.xml");

    public static InstancesSnapshot Load(string statePath)
    {
        var path = PathForState(statePath);
        if (!File.Exists(path)) return new InstancesSnapshot();
        try
        {
            var ser = new XmlSerializer(typeof(InstancesSnapshot));
            using var r = File.OpenRead(path);
            return (InstancesSnapshot?)ser.Deserialize(r) ?? new InstancesSnapshot();
        }
        catch { return new InstancesSnapshot(); }
    }

    public static void Save(string statePath, InstancesSnapshot snap)
    {
        var path = PathForState(statePath);
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = path + "." + Environment.ProcessId + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        var ser = new XmlSerializer(typeof(InstancesSnapshot));
        using (var w = File.Create(tmp)) ser.Serialize(w, snap);
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>接入（或更新）一个实例：同名覆盖。</summary>
    public static LocalInstance Attach(string statePath, string name, string socketPath, string? tokenPath, string attachedBy = "")
    {
        var snap = Load(statePath);
        var list = snap.Instances.Where(i => !string.Equals(i.Name, name, StringComparison.Ordinal)).ToList();
        var inst = new LocalInstance
        {
            Name = name,
            SocketPath = socketPath,
            TokenPath = tokenPath ?? System.IO.Path.Combine(System.IO.Path.GetDirectoryName(socketPath) ?? ".", System.IO.Path.GetFileNameWithoutExtension(socketPath) + ".token"),
            AttachedAt = DateTimeOffset.Now.ToString("O"),
            AttachedBy = attachedBy,
        };
        list.Add(inst);
        snap.Instances = list.ToArray();
        Save(statePath, snap);
        return inst;
    }

    public static bool Detach(string statePath, string name)
    {
        var snap = Load(statePath);
        var list = snap.Instances.Where(i => !string.Equals(i.Name, name, StringComparison.Ordinal)).ToList();
        if (list.Count == snap.Instances.Length) return false;
        snap.Instances = list.ToArray();
        Save(statePath, snap);
        return true;
    }

    public static LocalInstance? Find(string statePath, string name)
        => Load(statePath).Instances.FirstOrDefault(i => string.Equals(i.Name, name, StringComparison.Ordinal));
}