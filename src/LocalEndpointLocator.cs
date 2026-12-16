namespace RemoteToolFace;

/// <summary>
/// 本机 WB 运行时的工具面端点位置解析（2026-12-16 起新版 WB 口径）。
///
/// 新版 WB（v1.3.3.00+）：
///   · 端点不再预建，也不再固定在 HOME；
///   · 进入受控模式时给实例名 <c>remote_control_mode{state:on,instance:<名字>}</c>，
///     当场建 <c><实例配置目录>/state/remote-tool/face-<名字>.sock</c>（同名 .token / .xml / .audit.log）；
///   · 实例配置目录 = config.xml 所在目录；state 根 = 它下面的 state/；
///   · 退出受控 ⇒ 端点当场停掉、文件删除；
///   · 启动参数 --instance / 环境变量 WB_INSTANCE 已撤。
/// 旧版 WB（≤ 1.3.2.x）端点固定 ~/.agentruntime/remote-tool/face.sock（每实例一个 HOME 才分得开）。
///
/// 这里集中做「按名字找端点」的候选枚举：CLI 的 rtf attach 与默认客户端都只问这一处，
/// 不在两处各写一份路径拼法（两处早晚分叉）。
/// </summary>
public static class LocalEndpointLocator
{
    public const string RemoteToolDirName = "remote-tool";
    public const string StateDirName = "state";
    public const string LegacyHomeDirName = ".agentruntime";

    /// <summary>实例名的安全形态：只留字母 / 数字 / <c>. _ -</c>，其余换成 <c>_</c>；整个名字是点也换掉。
    /// 与 WB 侧端点命名规则一致（<c>face-<SafeName(名字)>.sock</c>）。</summary>
    public static string SafeName(string? name)
    {
        var raw = (name ?? string.Empty).Trim();
        if (raw.Length == 0)
            throw new ArgumentException("实例名不能为空（端点文件按名字命名：face-<名字>.sock）。", nameof(name));

        if (raw is "." or "..")
            raw = raw.Replace('.', '_');

        var chars = raw.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            var c = chars[i];
            if (!(char.IsLetterOrDigit(c) || c is '.' or '_' or '-'))
                chars[i] = '_';
        }

        return new string(chars);
    }

    /// <summary>与某个端点同目录同名的令牌文件路径：face-<名字>.sock → face-<名字>.token。</summary>
    public static string TokenPathFor(string socketPath)
        => Path.Combine(Path.GetDirectoryName(socketPath) ?? ".",
            Path.GetFileNameWithoutExtension(socketPath) + ".token");

    /// <summary>默认端点目录（无实例名时用）：RTF_FACE_DIR → 当前目录 state/remote-tool → 当前目录 remote-tool → 旧版 HOME。</summary>
    public static IReadOnlyList<string> DefaultDirectories()
    {
        var dirs = new List<string>();

        var envDir = Environment.GetEnvironmentVariable("RTF_FACE_DIR");
        if (!string.IsNullOrWhiteSpace(envDir))
            dirs.Add(envDir!);

        var cwd = Environment.CurrentDirectory;
        dirs.Add(Path.Combine(cwd, StateDirName, RemoteToolDirName));
        dirs.Add(Path.Combine(cwd, RemoteToolDirName));

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(home))
            dirs.Add(Path.Combine(home, LegacyHomeDirName, RemoteToolDirName));

        return dirs;
    }

    /// <summary>
    /// 按实例名列出候选端点路径（按优先级）。
    /// directoryHint 可给：实例的配置目录（含 config.xml）、实例的 state 目录、或 remote-tool 目录本身。
    /// 不给时：RTF_FACE_DIR → 当前目录 state/remote-tool → 当前目录 remote-tool → 旧版 ~/.agentruntime/remote-tool。
    /// </summary>
    public static IReadOnlyList<string> CandidateSockets(string instanceName, string? directoryHint = null)
    {
        var safe = SafeName(instanceName);
        var dirs = CandidateDirectories(directoryHint);

        var candidates = new List<string>();
        foreach (var dir in dirs)
        {
            candidates.Add(Path.Combine(dir, "face-" + safe + ".sock")); // 新版：按实例名
            candidates.Add(Path.Combine(dir, safe, "face.sock"));        // 旧名册形态
            candidates.Add(Path.Combine(dir, safe + ".sock"));
        }

        // 旧版默认端点 face.sock：只在给了目录提示时兜底（那时提示本身就是这个实例的目录）。
        if (!string.IsNullOrWhiteSpace(directoryHint))
            foreach (var dir in dirs)
                candidates.Add(Path.Combine(dir, "face.sock"));

        return candidates.Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>候选目录（按优先级）。</summary>
    public static IReadOnlyList<string> CandidateDirectories(string? directoryHint)
    {
        if (string.IsNullOrWhiteSpace(directoryHint))
            return DefaultDirectories();

        var hint = Path.GetFullPath(directoryHint!.Trim().Trim('"'));

        return new List<string>
        {
            Path.Combine(hint, StateDirName, RemoteToolDirName),   // 配置目录（config.xml 所在目录）
            Path.Combine(hint, RemoteToolDirName),                 // state 目录
            Path.Combine(hint, LegacyHomeDirName, RemoteToolDirName), // 旧版 HOME
            hint,                                                  // remote-tool 目录本身
        };
    }

    /// <summary>
    /// 找「已存在」的端点：给了 filePath 直接用（允许尚不存在，由调用方决定是否容忍）；
    /// 否则按候选顺序找第一个存在的。
    /// </summary>
    public static string? FindExistingSocket(string instanceName, string? directoryHint, out IReadOnlyList<string> tried)
    {
        tried = CandidateSockets(instanceName, directoryHint);
        return tried.FirstOrDefault(File.Exists);
    }

    /// <summary>
    /// 给定提示路径按新布局推出「将要出现」的端点路径（尚未进入受控模式时也能预登记）：
    /// 提示是配置目录/state 目录/remote-tool 目录皆可，取候选里的第一条。
    /// </summary>
    public static string ExpectedSocket(string instanceName, string directoryHint)
        => CandidateSockets(instanceName, directoryHint)[0];
}
