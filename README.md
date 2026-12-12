# Gemini Pulse

**Your AI Quota. Always in Sight.**

A lightweight, native desktop status bar that continuously monitors your live Google Gemini / Google Antigravity **5-hour** and **weekly** usage limits.

---

## Windows (Native WPF App)

### Quick Start (Download & Run)
1. Go to the **[Releases](https://github.com/Vijay-Ky/gemini-pulse/releases/tag/v1.0.0)** page and download `GeminiPulse.exe`.
2. Ensure **Google Antigravity IDE** is running and signed in.
3. Double-click `GeminiPulse.exe` — no installation or terminal required.

### How to Use on Windows
- **Floating Status Bar**: Appears at the top-center of your screen showing `5-HOUR LIMIT` and `WEEKLY LIMIT` with remaining/consumed percentages and reset countdowns.
- **Drag Anywhere**: Click and drag the bar to reposition it anywhere on any monitor.
- **Compact / Expanded Mode**: Click `▾` / `▴` to toggle between the full cards view and the ultra-thin `GEMINI | 5H XX% | WEEK XX% | LIVE` pill.
- **Full Quota Details**: Click either quota card (or `◫`) to open the **Quota Overview**, **Model Breakdown**, and **Usage History**.
- **System Tray & Hotkey**:
  - Press **`Ctrl + Shift + G`** anytime to show or hide the bar.
  - Right-click the **Gemini Pulse** tray icon for *Show*, *Refresh Usage*, *Settings*, and *Exit*.
- **Settings (`⚙`)**: Configure Windows startup launch, theme (Dark/Light/System), opacity, refresh interval, notification thresholds (30%, 15%, 5%, resets), and Demo Mode.

---

## macOS (Menu Bar / CLI)

A lightweight Python 3 script is included in [`macos/gemini_pulse.py`](macos/gemini_pulse.py) with zero external dependencies.

### Run in Terminal
```bash
python3 macos/gemini_pulse.py
```
Output:
```text
✦ GEMINI | 5H 82% | WEEK 64% | LIVE
```

### Use in macOS Menu Bar (SwiftBar / xbar)
1. Install [SwiftBar](https://swiftbar.app/) (`brew install --cask swiftbar`).
2. Copy `macos/gemini_pulse.py` into your SwiftBar plugins folder as `gemini_pulse.60s.py` and make it executable:
   ```bash
   chmod +x ~/SwiftBarPlugins/gemini_pulse.60s.py
   ```
3. Your macOS menu bar will automatically update every 60 seconds with your live Gemini quota.

---

## Build from Source (Windows)
Requires [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet publish src/GeminiPulse.App/GeminiPulse.App.csproj -c Release -o publish
```
Run `publish\GeminiPulse.exe`.

## Troubleshooting
- **Antigravity not running**: Open Antigravity IDE and ensure you are signed in.
- **Stale data**: If Antigravity closes or restarts, Gemini Pulse retains the last valid reading labeled `STALE` and automatically reconnects when Antigravity launches again.
