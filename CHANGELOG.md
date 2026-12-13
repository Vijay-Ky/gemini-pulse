# Changelog

All notable changes to **Gemini Pulse** are documented in this file.

## [1.1.1] - 2026-12-13
### Added
- Self-contained Windows installer (`GeminiPulse-Setup-1.1.1.exe`) built with Inno Setup 6 — no .NET runtime or administrator privileges required.
- Automated GitHub Actions release workflow for building and publishing the Windows installer on version tags.

## [1.1.0] - 2026-12-13
### Added
- Logged-in Google Antigravity account profile picture (Compact & Expanded modes) and email (Expanded mode) via `GetUserStatus`.
- Base64 `data:image/png;base64,...` avatar decoding for WPF `BitmapImage`.
- Custom `Assets/app.ico` application and system tray icon.
- Live 1-second reset countdown timer in `FloatingBarWindow`.
- Smooth `DoubleAnimation` transitions for 5-hour and weekly progress bars.
- macOS SwiftBar/xbar dropdown details (`Account`, `Plan`, `5-Hour Remaining`, `Weekly Remaining`) in `macos/gemini_pulse.py`.

## [1.0.0] - 2026-12-13
### Added
- Initial release of Gemini Pulse for Windows 10/11 (x64, .NET 10 WPF) and macOS (`macos/gemini_pulse.py`).
- Live Antigravity Language Server discovery and `RetrieveUserQuotaSummary` integration.
- Compact and Expanded floating bar modes, Full Quota Details panel, Settings window, system tray, `Ctrl+Shift+G` global hotkey, and threshold notifications.
