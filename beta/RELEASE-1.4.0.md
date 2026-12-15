# RemoteToolFace v1.4.0 (beta)

[English](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.4.0/beta/RELEASE-1.4.0.md) | [中文](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.4.0/beta/RELEASE-1.4.0.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.4.0/beta/RELEASE-1.4.0.ja.md)

Released: 2026-12-16 · Previous: [v1.1.1](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.1.1/beta/RELEASE-1.1.1.md)

This release adds multi-instance identity (WB-AGENT name + pairing code), one-to-many paired peers, per-peer call statistics, and TESTING.md.

## What changed

- **Multi-instance identity.** The envelope gains `Agent` and `Code`. `rtf serve --agent <name> --code <6 digits>` sets them; `rtf call` / `rtf batch` pass `--agent` and `--code`. A wrong name is refused with AGENT_MISMATCH (exit 19), a wrong code with BAD_CODE (exit 20); ping replies carry the agent name.
- **One-to-many.** The gate keeps a roster of paired peers — several peers may be paired at once, each with its own tool grant and open/closed switch. `rtf open / close / revoke` accept `--peer <name>` (omit = all); a request is authorised against that peer's own grant list. `rtf status` lists all paired peers.
- **Per-peer statistics.** Each paired peer records its own success count, last tool and last outcome; shown in `rtf status` and the desktop window.
- **TESTING.md.** How to test: the unit self-test (55 checks) and an isolated four-instance test (A controlling B/C/D; five basic tools read/list/write/edit/exec against stub runtime endpoints).

## Assets

| File | SHA-256 |
|---|---|
| remotetoolface-1.4.0-macos-arm64.tar.gz | 545390d9a88e60277277258aa1fc39aa7bee7d2fb5fdb2f3379492bbda85e065 |
| remotetoolface-1.4.0-winx64.tar.gz | 71eba3d9c5e3471c1fef8ea885f75a014839a2d7b0590923e188c6ab91ac8b1b |

Both packages are framework-dependent (install the .NET 10 runtime first). Unpack into a directory, start the window with `rtf ui`, then `rtf serve`.
