# RemoteToolFace v1.5.0 (beta)

[English](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.5.0/beta/RELEASE-1.5.0.md) | [中文](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.5.0/beta/RELEASE-1.5.0.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.5.0/beta/RELEASE-1.5.0.ja.md)

Released: 2026-12-16 · Previous: [v1.4.0](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.4.0/beta/RELEASE-1.4.0.md)

This release adds controller self-identity (`--as`) so two controllers on the same machine are told apart, and a four-role isolated test (A controls C, B controls D).

## What changed

- **Controller self-identity `--as`.** Two controllers on one host share the same machine name, so the controlled side saw them as the same peer — whoever had paired could be used by the other. `rtf call` / `rtf batch` now accept `--as <name>`, and the controlled side records and checks that name. The other controller on the same host is refused with NOT_PAIRED, even with the right instance name and pairing code. Omitting `--as` keeps the old behaviour (machine name).
- **Four-role isolated test.** TESTING.md section 5: A controls C, B controls D — A and B in one room, C and D in another. A to C and B to D pass all five basic tools (read / list / write / edit / exec); cross-door requests are refused with NOT_PAIRED; wrong pairing code BAD_CODE; wrong instance name AGENT_MISMATCH.
- **Self-test 58 checks** (was 55): new group 13 covers two controllers on one host told apart by `--as`.
- **Since v1.4.0**: one copy of the skill shared by several WB instances (instance registry, `rtf attach`, `--instance` routing); the window app hosts its own server (`rtfui`); runtime endpoints are named per WB-AGENT instance, so each instance gets its own `face-<name>.sock`.

## Assets

| File | SHA-256 |
|---|---|
| remotetoolface-1.5.0-macos-arm64.tar.gz | a920b50463683d1cde37e6695976f541948253fb08489ac47a72ed9d4bc2678b |
| remotetoolface-1.5.0-winx64.tar.gz | 0709568e84c644dd96de8fe4edfa488cf04c77b571d800cccadffdf8ffadd1fa |

Both packages are framework-dependent (install the .NET 10 runtime first). Unpack into a directory, start the window with `rtf ui`, then `rtf serve` to receive.
