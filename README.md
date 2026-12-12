# Gemini Pulse

**Your AI Quota. Always in Sight.**

A lightweight, native Windows 10/11 (x64) WPF desktop status bar that continuously monitors your live Google Gemini / Google Antigravity 5-hour and weekly usage limits.

## Features
- **Live Antigravity Integration**: Dynamically discovers the running Antigravity Language Server (`language_server.exe`) and retrieves real-time 5-hour and weekly quota buckets.
- **Floating Desktop Status Bar**: Minimalist dark/light glass pill inspired by Dynamic Island & macOS menu bar, with Compact Mode (`GEMINI | 5H XX% | WEEK XX% | LIVE`) and Expanded Mode.
- **Full Quota Details Panel**: Overview, 5-hour & weekly progress bars, reset countdowns, dynamic model breakdown, and SQLite usage history.
- **Windows Integration**: System tray icon & context menu, global hotkey (`Ctrl+Shift+G`), Windows startup toggle, and smart threshold notifications (30%, 15%, 5%, and resets).

## Build & Run
```powershell
dotnet test
dotnet publish src/GeminiPulse.App/GeminiPulse.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish
```
Run `publish/GeminiPulse.exe`.

## Troubleshooting
- **Antigravity not running**: Ensure Antigravity IDE is open and signed in.
- **Stale data**: If Antigravity closes or restarts, Gemini Pulse retains the last valid reading labeled `STALE` and automatically reconnects.
