# RemoteToolFace v1.0.1 (beta)

[中文](RELEASE-1.0.1.zh-CN.md) · [日本語](RELEASE-1.0.1.ja.md)

> **beta** — the API and error codes may still change.

Exposing a machine's tool face to an authorized peer — with pairing, per-tool authorization, and execution kept where it belongs.

## Download

| Asset | Platform | SHA-256 |
|---|---|---|
| `remotetoolface-1.0.1-macos-arm64.tar.gz` | macOS (Apple Silicon) | `fc892cde38e1830dbf67ed83cdf91638183ca2a4e7847a176baab71752914d57` |
| `remotetoolface-1.0.1-winx64.tar.gz` | Windows x64 | `81cd7939160e0a6aea57933e75d42c6be041e3aa4e4a0f643f586c8b8a7e0de1` |

Verify before use:

```bash
shasum -a 256 -c remotetoolface-1.0.1-macos-arm64.tar.gz.sha256
```

## Requirements

**.NET 10 Runtime** (not the SDK): <https://dotnet.microsoft.com/download>

Plus a WhiteBox runtime with the remote tool face enabled — this component does not execute anything itself.

## Run

```bash
tar -xzf remotetoolface-1.0.1-macos-arm64.tar.gz -C rtf

# on the machine to be controlled
./rtf/rtf.sh pair --ttl 30            # prints a six-digit code
./rtf/rtf.sh open --tools read,list,exec
./rtf/rtf.sh serve --bind <your-lan-ip> --port 8787

# on the controlling machine
./rtf/rtf.sh call <peer-ip>:8787 pair <code>
./rtf/rtf.sh call <peer-ip>:8787 read path /etc/hosts
```

**Use the launcher script, not the raw binary** — same reason as above: the raw executable only finds .NET in the default location.

Check the version: `./rtf/rtf.sh --version` → `rtf 1.0.1`

## How it is split

Three gates, deliberately separate:

| Gate | Who judges | What it answers |
|---|---|---|
| Identity | this component | is this the paired peer? |
| Tool authorization | this component | may this peer use this tool name? |
| Execution scope | the local runtime | may this path / command be touched? |

**Why execution scope is not judged here:** the executor is the only one that knows its own boundaries. Two places judging the same rule will eventually disagree, and at that moment the rule is effectively gone.

## What changed since 1.0.0

First public release.

## Known limits

- **Requires a local WhiteBox runtime** — this is a messenger, not an executor.
- **No encryption on the transport** — pair, authorize, then decide how exposed you want to be.
- **The controlled machine's local model stops** while remote control is active; only a person at that keyboard can end it.