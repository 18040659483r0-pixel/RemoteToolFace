using System.Xml.Serialization;

namespace RemoteToolFace;

/// <summary>
/// 一个对端（控制端视角：我连过谁）。
///
/// 这里存的只是「关系描述与工作历史」，不是可直接使用的访问能力 ——
/// 没有任何令牌、密钥、会话凭据。谁拿到这台机器，也不能凭这份文件连上对端；
/// 真要连，仍得过对方那道配对 + 授权闸。
/// 这条边界来自 2026-12-05 的 GPT 分析与 OC 交接：
/// 「持久化的是信任关系的描述，不是可以直接使用的访问能力」。
/// </summary>
public sealed class PeerRecord
{
    [XmlAttribute("id")] public string Id { get; set; } = "";
    [XmlAttribute("name")] public string Name { get; set; } = "";
    [XmlAttribute("endpoint")] public string Endpoint { get; set; } = "";
    [XmlAttribute("pairedAt")] public string PairedAt { get; set; } = "";
    /// <summary>对方授权的工具（本端探询到才写；不知道就留空，不猜）。</summary>
    [XmlAttribute("granted")] public string Granted { get; set; } = "";
    [XmlAttribute("protocol")] public string Protocol { get; set; } = "1";
    [XmlAttribute("lastSeen")] public string LastSeen { get; set; } = "";
    [XmlAttribute("lastOk")] public string LastOk { get; set; } = "";
    [XmlAttribute("lastError")] public string LastError { get; set; } = "";
    /// <summary>2026-12-06 · 版本握手：对端平台（windows/macos/linux），探询后写入。</summary>
    [XmlAttribute("platform")] public string Platform { get; set; } = "";
    /// <summary>版本握手：对端工具版本（如 1.0.4）—— 调用前就能看出「对面还是旧版」。</summary>
    [XmlAttribute("version")] public string Version { get; set; } = "";
    /// <summary>对端实例名（WB-AGENT）；探询 Pong 里带回来。</summary>
    [XmlAttribute("agent")] public string Agent { get; set; } = "";
}

/// <summary>
/// 对端登记表的落盘形状。
/// 集合成员用数组：XmlSerializer 不走构造函数，数组才能可靠往返。
/// </summary>
[XmlRoot("Peers")]
public sealed class PeersSnapshot
{
    [XmlAttribute("version")] public string Version { get; set; } = "1";
    [XmlElement("Peer")] public PeerRecord[] Peers { get; set; } = Array.Empty<PeerRecord>();
}

/// <summary>
/// 对端登记表的读写。默认落 ~/.remotetoolface/peers.xml（与 gate.xml 同目录）；
/// 环境变量 RTF_PEERS_FILE 可改，否则跟随 RTF_GATE_FILE 的目录 ——
/// 这样测试用临时 gate 文件时，peers 自动隔离到同一处，不会串到真账。
///
/// 为什么与 gate.xml 分两份：
///   gate.xml = 我作为**被控端**时的身份授权（谁能进来）；
///   peers.xml = 我作为**控制端**时的信任工作状态（我连过谁、成没成）。
/// 两者回答不同的问题，混在一处会互相覆盖。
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
            // 坏文件按「无记录」处理，绝不崩：登记表只是便利信息，不是权限来源。
            return new PeersSnapshot();
        }
    }

    /// <summary>记一笔：新增或更新某个对端。原子写，坏文件先忽略后重建。</summary>
    public static void Upsert(string path, PeerRecord rec)
    {
        var snap = Load(path);
        var list = snap.Peers.ToList();
        var idx = list.FindIndex(p => string.Equals(p.Endpoint, rec.Endpoint, StringComparison.Ordinal));
        if (idx >= 0)
        {
            var old = list[idx];
            // 保留旧记录里已知、这一笔没带的信息（不因一次调用把配对时刻抹掉）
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

        // 与 GateStore 同样的原子写：临时文件名唯一，避免并发撞车。
        var tmp = path + "." + Environment.ProcessId + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
        var ser = new XmlSerializer(typeof(PeersSnapshot));
        using (var w = File.Create(tmp))
            ser.Serialize(w, snap);
        File.Move(tmp, path, overwrite: true);
    }
}