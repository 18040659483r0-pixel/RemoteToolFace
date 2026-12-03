@echo off
rem rtf 启动脚本（Windows x64）
rem
rem 为什么需要它：直接跑 rtf.exe 时启动器会去默认位置找 .NET；
rem 装在非标准位置就会误报「You must install .NET」。
rem 本脚本先找 dotnet，再交给它跑 dll。

setlocal
set "DIR=%~dp0"

where dotnet >nul 2>nul
if %ERRORLEVEL%==0 (
    dotnet "%DIR%rtf.dll" %*
    exit /b %ERRORLEVEL%
)

if exist "%ProgramFiles%\dotnet\dotnet.exe" (
    "%ProgramFiles%\dotnet\dotnet.exe" "%DIR%rtf.dll" %*
    exit /b %ERRORLEVEL%
)

echo 找不到 dotnet。请先安装 .NET 10 运行时：https://dotnet.microsoft.com/download
exit /b 1