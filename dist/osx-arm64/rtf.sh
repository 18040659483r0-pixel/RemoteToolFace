#!/bin/sh
# rtf 启动脚本（macOS arm64）
#
# 为什么需要它：直接运行 ./rtf 时，启动器会去系统默认位置找 .NET。
# 若 .NET 装在非标准位置（例如用官方脚本装在 ~/.dotnet），就会误报
# 「You must install .NET」，而其实已经装了。
# 本脚本先探明 dotnet 在哪，再交给它跑 dll，绕开启动器的路径假设。

set -e

DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)

DOTNET=""
if command -v dotnet >/dev/null 2>&1; then
    DOTNET=$(command -v dotnet)
else
    for c in "$HOME/.dotnet/dotnet" /usr/local/share/dotnet/dotnet /usr/local/bin/dotnet /opt/homebrew/bin/dotnet; do
        if [ -x "$c" ]; then DOTNET="$c"; break; fi
    done
fi

if [ -z "$DOTNET" ]; then
    echo "找不到 dotnet。请先安装 .NET 10 运行时：https://dotnet.microsoft.com/download" >&2
    exit 1
fi

exec "$DOTNET" "$DIR/rtf.dll" "$@"