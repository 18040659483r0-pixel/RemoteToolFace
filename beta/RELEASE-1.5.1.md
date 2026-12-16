# RemoteToolFace v1.5.1 (beta)

[English](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.5.1/beta/RELEASE-1.5.1.md) | [中文](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.5.1/beta/RELEASE-1.5.1.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.5.1/beta/RELEASE-1.5.1.ja.md)

Released: 2026-12-16 · Previous: [v1.5.0](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.5.0/beta/RELEASE-1.5.0.md)

Adapts to the new WhiteBox (v1.3.3.00+) endpoint layout: endpoints are no longer pre-created and no longer live under HOME. They appear only when controlled mode is entered, named per instance, inside the instance's own state directory.

## What changed

- **New endpoint location.** WhiteBox v1.3.3.00+ creates `<instance config dir>/state/remote-tool/face-<instance>.sock` (same-name `.token` / `.xml` / `.audit.log`) at the moment `remote_control_mode{state:on,instance:<name>}` is entered. Leaving controlled mode stops it and deletes the files. The `--instance` start flag and the `WB_INSTANCE` environment variable are withdrawn.
- **`rtf attach <instance> [config dir]`** now locates the endpoint by the new rule (new `LocalEndpointLocator`). The default client no longer hard-codes the HOME path. The old `~/.agentruntime/remote-tool` is kept only as a fallback.
- **Docs updated.** SKILL.md and TESTING.md no longer advise "one HOME per instance" (it never worked on Windows).
- **Self-test 64 checks** (was 58): new group 14 — lookup by instance name, name sanitisation, token path derivation.
- **Two-environment four-role isolated test**: A and B in one controller environment, C and D in one controlled environment. A→C and B→D pass all five tools (read / list / write / edit / exec); cross-door requests are refused with NOT_PAIRED; wrong pairing code gives BAD_CODE; wrong instance name gives AGENT_MISMATCH; no `--as` gives NOT_PAIRED.

## Assets

| File | SHA-256 |
|---|---|
| remotetoolface-1.5.1-macos-arm64.tar.gz | aff4ca3f15cbc919f4b4812029d2416ef5dd82527abb6365f06010f9778c16e5 |
| remotetoolface-1.5.1-winx64.tar.gz | d9646e1b0b96fc4d37c13a45550e0cc8509cea5a6edb21820c85d407c64261ad |

Both packages are framework-dependent (install the .NET 10 runtime first). Unpack into a directory, start the window with `rtf ui`, then `rtf serve` to receive.
