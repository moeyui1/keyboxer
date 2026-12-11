<div align="center">

# KeyBoxer

**A sleek, privacy-first Windows desktop APM overlay with 3-hour peak sparklines & animated mood emojis.**

[![Release](https://img.shields.io/github/v/release/moeyui1/keyboxer?style=flat-square&color=14B8A6)](https://github.com/moeyui1/keyboxer/releases/latest)
[![CI](https://img.shields.io/github/actions/workflow/status/moeyui1/keyboxer/ci.yml?style=flat-square&label=CI)](https://github.com/moeyui1/keyboxer/actions/workflows/ci.yml)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-0078D6?style=flat-square)](https://github.com/moeyui1/keyboxer/releases)
[![.NET 9](https://img.shields.io/badge/.NET-9.0%20WPF-512BD4?style=flat-square)](https://dotnet.microsoft.com/)
[![License](https://img.shields.io/badge/license-MIT-22C55E?style=flat-square)](LICENSE)

**English** | [简体中文](README.zh-CN.md)

<br />

<img src="docs/assets/hero-showcase.png" alt="KeyBoxer Showcase" width="760" />

</div>

---

## Highlights

- **Zero-Keylogging Raw Input Capture** — Listens passively via Win32 Raw Input (`RIDEV_INPUTSINK`). Only counts physical key-press timestamps; typed characters are never stored, logged, or displayed.
- **Anti-Repeat & Anti-Spam Filtering** — Automatically ignores OS key-hold auto-repeat (with `1.5s` stuck-key self-recovery) and, by default, ignores consecutive taps of the exact same key (such as spamming Space). Toggleable in Settings.
- **Responsive Smoothed APM** — Configurable sliding window (`5s / 10s / 30s / 60s`, default `10s`) rendered at `30Hz` with exponential damping and crisp tabular numerals (`APM` unit included).
- **Minimal & Standard Dual Modes** — Keep it ultra-compact in **Minimal Mode**, or toggle **Standard Mode** to reveal a live **3-hour rolling peak sparkline** (5-minute buckets, 36 points) persisted across restarts.
- **Toggleable 30fps Animated Mood Emojis** — Powered by embedded [Google Noto Animated Emojis](https://googlefonts.github.io/noto-emoji-animation/) (`CC BY 4.0`). Works independently on top of **any** theme or display mode, escalating from sleepy idle to furious typing with pop transitions and anger tremble.
- **Adaptive Speed Coloring** — Automatically shifts color across speed tiers (`80 / 160 / 240+ APM`) with surface-luminance-aware palettes so both dark and light themes stay razor-sharp.
- **Native Windows Desktop UX** — True always-on-top (`WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`) that never steals focus or clutters `Alt+Tab`, magnetic screen-edge snapping, multi-monitor clamping, click-through lock, system tray controls, and optional Windows auto-start.

---

## Download & Quick Start

Grab the latest pre-built package from **[GitHub Releases](https://github.com/moeyui1/keyboxer/releases/latest)**:

| Package | Best For | Runtime Needed |
| --- | --- | --- |
| `KeyBoxer-v*-win-x64-standalone.zip` *(Recommended)* | Extract and run immediately on any Windows 10/11 PC | None (self-contained) |
| `KeyBoxer-v*-win-x64-portable.zip` | Smallest footprint if .NET 9 Desktop Runtime is already installed | .NET 9 Desktop Runtime |

### Basic Controls
- **Drag freely**: Hold left-click anywhere on the pill to reposition; move near any screen edge for automatic magnetic snapping.
- **Quick menu**: Right-click the overlay or the system tray icon to toggle **Standard Mode (3h Sparkline)**, **Animated Mood Emoji**, **Lock & Click-Through**, **Reset Position**, or **Auto-Start**.
- **Unlock click-through**: When click-through lock is enabled, clicks pass directly to windows underneath — uncheck it anytime from the system tray menu.

---

## Mood Progression & Speed Tiers

| APM Range | Mood Emoji | Animation Feel | Dynamic Color Tier |
| --- | :---: | --- | --- |
| `0` | 😴 | Peaceful sleeping with floating `Zzz` | Theme default |
| `1 – 59` | 😌 | Calm relaxed breathing | Theme default |
| `60 – 79` | 🤨 | Focused raised eyebrow | Theme default |
| `80 – 119` | 🤨 | Focused raised eyebrow | Sky / Deep Blue (`80+`) |
| `120 – 159` | 😤 | Steaming white puffs + subtle tremble | Sky / Deep Blue (`80+`) |
| `160 – 179` | 😤 | Steaming white puffs + subtle tremble | Amber (`160+`) |
| `180 – 239` | 😡 | Fiery red rage + pronounced shake | Amber (`160+`) |
| `240+` | 🤬 | Full crimson rage `#$!@` + rapid tremble | Coral Red (`240+`) |

---

## Live Settings Panel

All theme, color, opacity (`0%–100%`, default `60%`), size (`Small / Medium / Large`), display mode, and rule adjustments take effect immediately and persist atomically to `%APPDATA%\KeyBoxer\settings.json` (with 3h peak history stored in `%APPDATA%\KeyBoxer\peak-history.json`).

<div align="center">
  <img src="docs/assets/settings-preview.png" alt="KeyBoxer Settings Window" width="420" />
</div>

---

## Build from Source

Requires Windows 10/11 and the [.NET 9 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/9.0):

```powershell
# Run the full xUnit test suite
dotnet test KeyBoxer.sln -c Release

# Build Release binary
dotnet build KeyBoxer.sln -c Release

# Launch the overlay
.\src\KeyBoxer\bin\Release\net9.0-windows\KeyBoxer.exe
```

### Creating Automated Releases
Pushing a semantic version tag (`v*`, e.g. `v1.0.0`) automatically triggers [`.github/workflows/release.yml`](.github/workflows/release.yml), which runs all unit tests, publishes both `standalone` and `portable` single-file x64 zips with `SHA256SUMS.txt`, and publishes a GitHub Release.

---

## System Boundaries & Privacy

- **Privacy**: KeyBoxer never hooks or stores typed text. Physical scan codes exist solely in memory to deduplicate key-repeat events and are cleared on session lock/unlock.
- **Elevated (Admin) Windows**: Under standard Windows UIPI security isolation, non-elevated Raw Input cannot receive keystrokes while an Administrator window has focus. Run KeyBoxer as Administrator only if you need APM counting inside elevated apps.
- **Fullscreen Games**: Works natively over desktop apps and **Borderless Windowed** games. KeyBoxer intentionally does not inject into DirectX/Vulkan pipelines, avoiding anti-cheat interference (so it does not draw over Exclusive Fullscreen surfaces).

---

## Credits & License

- Licensed under the [MIT License](LICENSE).
- Animated emoji assets are derived from [Google Noto Animated Emoji](https://googlefonts.github.io/noto-emoji-animation/), licensed under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).
