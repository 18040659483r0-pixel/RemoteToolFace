# RemoteToolFace v1.7.0 (beta)

[English](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.7.0/beta/RELEASE-1.7.0.md) | [中文](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.7.0/beta/RELEASE-1.7.0.zh-CN.md) | [日本語](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.7.0/beta/RELEASE-1.7.0.ja.md)

Released: 2026-12-17 · Previous: [v1.5.1](https://github.com/18040659483r0-pixel/RemoteToolFace/blob/v1.5.1/beta/RELEASE-1.5.1.md)

A peer's identity is now a long-term key instead of a machine name (v1.6.0), and the session channel is encrypted (v1.7.0).

## What changed

- **Identity by key (v1.6.0).** A peer used to be identified by the machine name it reported. Switching networks made macOS rename the host (`…-2`) and the peer became a stranger (`NOT_PAIRED`). Now every endpoint owns a long-term RSA key (`signing.key`, mode 600, next to the state file; `RTF_SIGNING_KEY` overrides). The identity is `keyid` = first 16 hex chars of SHA-256(public key PEM). Pairing hands over the public key; every request carries a signature plus timestamp (window ±120 s) and nonce (replay refused); the receiver resolves the peer by `keyid`. Machine name and IP are labels only.
- **Encrypted session (v1.7.0).** The handshake (`ENC1HELLO` / `ENC1WELCOME`) carries an ephemeral ECDH P-256 key signed by the long-term key (MITM-proof); the derived session key encrypts every frame with AES-256-GCM and a monotonic sequence number (replay refused). Temporary keys are discarded after the handshake. The server still accepts old plaintext clients (compatibility); a client always tries encryption and reports `E2E_PROTOCOL` if the peer cannot.
- **New error codes**: `BAD_SIGNATURE`, `STALE`, `REPLAY`, `BAD_KEY`, `E2E_PROTOCOL`, `E2E_BAD_SIGNATURE`, `E2E_KEY_MISMATCH`, `E2E_REPLAY`. `NOT_PAIRED` now means "this key was never paired".
- **Upgrade note.** Existing pairing records carry no key, so pair once more: run `rtf pair` on the controlled side and `rtf call <host:port> pair <code> --agent <name> --code <code> --instance <name>` from the controller. Afterwards, changing network or machine name needs no re-pairing.
- **Shared crypto component.** Both tools now use `CryptoAuth.RsaSha256`, bundled under `SecureLink/CryptoAuth.RsaSha256`.
- **Self-test 70 checks** (was 64): new group 15 — key pairing, renamed peer still accepted, tampered payload refused, replay refused, unknown key refused, unsigned unknown name refused.

## Assets

| File | SHA-256 |
|---|---|
| remotetoolface-1.7.0-macos-arm64.tar.gz | 98aeea13d5e4f3d9d034d439bf37327ce6730b3d95e5f9825c937ec2f663cd42 |
| remotetoolface-1.7.0-winx64.tar.gz | 201ca3c70a6fe6a96094df91875223d6825e457e102fd1dba1e43b3be054dd31 |
