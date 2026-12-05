using System.Xml.Serialization;

namespace RemoteToolFace;

/// <summary>
/// 一条调用记录。2026-12-06 · OC 复盘 P2「可观测与便利」：
/// 每次调用记 peer/tool/耗时/成败 —— 排查时不必翻整条事件流。
/// 与 peers.xml 分工：peers 是「每个对端最后怎样」（快照），这里是「每一次都怎样」（流水）。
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

/// <summary>调用日志落盘形状。集合成员用数组（序列化器不跑构造函数）。</summary>
[XmlRoot("Calls")]
public sealed class CallLogSnapshot
{
    [XmlAttribute("version")] public string Version { get; set; } = "1";
    [XmlElement("Call")] public CallRecord[] Calls { get; set; } = Array.Empty<CallRecord>();
}

/// <summary>
/// 调用日志读写。默认落 ~/.remotetoolface/calls.xml（与 gate.xml 同目录）；
/// 跟随 RTF_GATE_FILE 的目录推导，测试自然隔离。
/// 上限 200 条：只留最近一段；这不是审计账本，是给人和 agent 快速定位用的。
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
            // 日志写不进去绝不挡调用本身 —— 它是排查辅助，不是功能。
        }
    }

    /// <summary>最近 N 条（旧→新）。</summary>
    public static IReadOnlyList<CallRecord> Recent(string path, int count)
    {
        var snap = Load(path);
        return snap.Calls.Skip(Math.Max(0, snap.Calls.Length - count)).ToArray();
    }
}
