<div align="center">

# KeyBoxer

**A sleek, privacy-first Windows desktop APM overlay with modular stickers (animated mood emojis & growing flames), live APM digits, and 3-hour peak sparklines.**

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

- **3-Part Modular Layout** — Independently configure **1. Sticker** (`Off / Animated Mood Emoji / Dynamic Flame / Milk Frog`), **2. APM Meter** (`Off / Crisp Digits / Dynamic 0–400 Progress Bar / Number + Bar` with `400+` overdrive micro-vibration, `"APM"` unit, speed colors, sliding window, repeat filtering), and **3. Chart** (`Off / 3h Peak Sparkline`). Mix and match freely — even run a standalone burning flame, Milk Frog, or overdrive turbo bar.
- **Dynamic 0–400 Progress Bar & Overdrive Overflow** — Replaces or accompanies APM digits with an animated color-shifting progress bar (5 speed tiers + scrolling energy shimmer); pushing past **`400 APM`** pins the gauge at full with a pulsing pressure bulge, outer energy halo, micro-tremble, and bursting sparks overflowing off the right end.
- **Real Windows 11 Frosted Glass (Acrylic + RDP Fallback)** — Ships out of the box with **Frosted Light + Animated Mood Emoji + APM**; renders pixel-exact native Win11 DWM Acrylic blur-behind with a single specular glass rim locally, and automatically falls back to a clean translucent frosted-sheen surface in Windows Remote Desktop (RDP), Windows 10, or when Windows transparency effects are disabled.
- **Dynamic Flame Sticker** — Smolders as a glowing ember with a delicate rising wisp of smoke when idle (`0 APM`), then ignites the moment you type and grows upward continuously into a blazing, spark-throwing white-hot inferno (`0.75x → 2.05x` phase-smooth playback).
- **30fps Animated Mood Emojis** — Embedded [Google Noto Animated Emojis](https://googlefonts.github.io/noto-emoji-animation/) (`CC BY 4.0`) that escalate from sleepy idle (`😴`) to raging fury (`🤬`) with stage pop transitions and anger tremble.
- **Zero-Keylogging Raw Input Capture** — Listens passively via Win32 Raw Input (`RIDEV_INPUTSINK`). Only counts physical key-press timestamps; typed characters are never stored, logged, or displayed.
- **Anti-Repeat & Anti-Spam Filtering** — Automatically ignores OS key-hold auto-repeat (with `1.5s` stuck-key self-recovery) and, by default, ignores consecutive taps of the exact same key (such as spamming Space). Toggleable in Settings.
- **Responsive Smoothed APM** — Configurable sliding window (`5s / 10s / 30s / 60s`, default `10s`) rendered at `30Hz` with exponential damping and crisp tabular numerals (`APM` unit toggleable).
- **3-Hour Rolling Peak Sparkline** — Tracks 5-minute peak buckets across a rolling 3-hour window (36 points) and persists history across restarts.
- **Adaptive Speed Coloring** — Automatically shifts color across speed tiers (`80 / 160 / 240+ APM`) with surface-luminance-aware palettes so both dark and light themes stay razor-sharp.
- **Embedded Designer Typography & Bilingual UI** — Ships with embedded `Outfit`, `JetBrains Mono`, and `Chakra Petch` HUD fonts (SIL OFL) and instant live **English / 简体中文** UI switching (`System / 简体中文 / English`).
- **Ultra-Lean Performance** — Uses WPF software layered rendering (`RenderMode.SoftwareOnly`) to skip 100+ MB GPU driver overhead, adaptive frame pacing (`0%` idle CPU when stickers are off, `20fps` idle / `30fps` active with stickers), and low-memory Workstation GC.
- **Auto-Check & Verified One-Click Updates** — Quietly checks GitHub Releases in the background (with zero idle socket overhead and API rate-limit fallback), matches your `Standalone` or `Portable` package automatically, verifies `SHA256SUMS.txt` integrity before extraction, and applies updates in place with automatic backup & restart.
- **Native Windows Desktop UX** — True always-on-top (`WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`) that never steals focus or clutters `Alt+Tab`, **smooth edge auto-hide** (when docked to any screen edge with no input, slides smoothly into the edge leaving a sleek clickable expand tab that pops back out on input or click with `0%` collapsed idle CPU), automatic hiding during fullscreen games, magnetic screen-edge snapping, multi-monitor clamping, click-through lock, system tray controls, and optional Windows auto-start.

---

## Download & Quick Start

### Install in One Sentence with an AI Agent

Paste this single sentence into **Codex**, **Claude Code**, **Cursor**, **Windsurf**, or any terminal-capable AI agent on Windows 10/11:

```text
Install and launch the latest Windows release of https://github.com/moeyui1/keyboxer, verifying SHA-256 checksums before running.
```

<details>
<summary><strong>Agent Install Playbook</strong> (deterministic steps for AI agents)</summary>

1. **Detect OS & Architecture**:
   - **Windows (`x64`)**: Supported natively. Continue below.
   - **Non-Windows**: KeyBoxer is a native Windows 10/11 (`net9.0-windows`) app. Stop and inform the user instead of downloading a Windows `.exe` or running `dotnet build`.
2. **Resolve Latest Release**:
   - Query `https://api.github.com/repos/moeyui1/keyboxer/releases/latest` (if rate-limited with `403`/`429`, resolve the redirect of `https://github.com/moeyui1/keyboxer/releases/latest` to obtain `<tag>`).
3. **Select the Optimal Package**:
   - Check `dotnet --list-runtimes` for `Microsoft.WindowsDesktop.App 9.` — if present, download `KeyBoxer-<tag>-win-x64-portable.zip` (smaller ~5 MB download); otherwise download `KeyBoxer-<tag>-win-x64-standalone.zip` (zero runtime dependencies).
4. **Verify SHA-256 Before Extracting**:
   - Download `SHA256SUMS.txt` from the same release and verify the downloaded `.zip` hash matches strictly. Abort if verification fails.
5. **Install & Launch**:
   - Extract to `%LOCALAPPDATA%\Programs\KeyBoxer` (user-writable so KeyBoxer's built-in auto-updater works without UAC elevation).
   - Launch `%LOCALAPPDATA%\Programs\KeyBoxer\KeyBoxer.exe` directly (optionally create a Start Menu shortcut if requested). Future updates can be applied with one click inside KeyBoxer (`v1.3.0+`).

</details>

### Manual Download

Grab the latest pre-built package from **[GitHub Releases](https://github.com/moeyui1/keyboxer/releases/latest)**:

| Package | Best For | Runtime Needed |
| --- | --- | --- |
| `KeyBoxer-v*-win-x64-standalone.zip` *(Recommended)* | Extract and run immediately on any Windows 10/11 PC | None (self-contained) |
| `KeyBoxer-v*-win-x64-portable.zip` | Smallest footprint if .NET 9 Desktop Runtime is already installed | .NET 9 Desktop Runtime |

### Basic Controls
- **Clear launch feedback**: Manually launching `KeyBoxer.exe` shows a clickable tray notification (while Windows auto-start launches silently with `--startup`); double-clicking `KeyBoxer.exe` while already running brings the Settings window and live overlay preview straight to the foreground.
- **Drag freely**: Hold left-click anywhere on the pill to reposition; move near any screen edge for automatic magnetic snapping.
- **Input Companion Mode *(Default)***: KeyBoxer floats cleanly above your active typing cursor across apps (switching from Codex to Notepad follows seamlessly with 60fps spring glides for nearby moves and silky directional fade-glide for large cross-screen spans, avoiding IME candidate boxes below, with automatic click-through). When no text focus remains or after **5 seconds** without typing, it gently fades out right in place (`0%` idle CPU).
- **Edge auto-hide mode**: Disable **Input Companion Mode** in Settings or the tray menu to keep KeyBoxer pinned anywhere on screen (or docked to any screen edge, auto-collapsing into a clickable chevron tab after 20 seconds of idle).
- **Quick menu**: Right-click the overlay or the system tray icon to switch **Sticker** (`Off / Mood Emoji / Dynamic Flame`), toggle **Show APM Number** or **3h Peak Sparkline**, **Lock & Click-Through**, **Reset Position**, **Auto-Start**, or **Check for Updates**.
- **Unlock click-through**: When click-through lock is enabled, clicks pass directly to windows underneath — uncheck it anytime from the system tray menu.

---

## Dynamic Stickers & Speed Tiers

| APM Range | Mood Emoji | Dynamic Flame | Milk Frog | Dynamic Color Tier |
| --- | :---: | --- | --- | --- |
| `0` | 😴 Sleeping `Zzz` | Smoldering glowing embers + rising smoke wisp | Shush (Idle) | Theme default |
| `1 – 79` | 😌 → 🤨 Relaxed / Focused | Ignited warm growing flame (`0.50x → 0.78x`) | Calm side-eye | Theme default |
| `80 – 159` | 🤨 → 😤 Steaming puffs | Blazing flame + rising sparks (`0.78x → 0.98x`) | Thinking | Sky / Deep Blue (`80+`) |
| `160 – 199` | 😤 → 😡 Heating up | Roaring flame + sparks + heat sway | Shocked | Amber (`160+`) |
| `200 – 239` | 😡 Fiery red rage | White-hot inferno + dense embers (`1.04x → 1.14x`) | Shocked | Amber (`160+`) |
| `240+` | 🤬 Crimson fury `#$!@` | Towering max inferno (`1.18x`, `2.0x` speed) | 64-frame laughing GIF | Coral Red (`240+`) |

---

## Live Settings Panel

Ships with `Frosted Light` *(default)*, `Obsidian`, `Transparent`, and `Cyber Neon` presets (`60%` frosted glass + Mood Emoji + APM out of the box). All theme, color, opacity (`0%–100%`), size (`Small / Medium / Large`), display mode, and rule adjustments take effect immediately and persist atomically to `%APPDATA%\KeyBoxer\settings.json` (with 3h peak history stored in `%APPDATA%\KeyBoxer\peak-history.json`).

<div align="center">
  <img src="docs/assets/settings-preview-en.png" alt="KeyBoxer Settings Window" width="420" />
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
- **Fullscreen Games & Exclusive Fullscreen**: Automatically hides when an exclusive Direct3D/Vulkan fullscreen game, borderless fullscreen game, or presentation mode covers KeyBoxer's monitor (pausing overlay animation for `0%` render cost while continuing to record 3-hour peak APM in the background), without falsely hiding on normal maximized desktop apps even when Windows taskbar auto-hide is enabled. You can toggle this behavior anytime in Settings; KeyBoxer never injects into DirectX/Vulkan pipelines.

---

## FAQ

### Does KeyBoxer affect keyboard input or add input latency (especially in games)?

**No — zero added input latency and zero interception.**

- **No synchronous global keyboard hook**: KeyBoxer does **not** use `SetWindowsHookEx(WH_KEYBOARD_LL)`, which sits inline in the Windows input chain and can stall keystrokes if a hook callback slows down.
- **Passive asynchronous Raw Input copy**: KeyBoxer registers only `RIDEV_INPUTSINK` via Win32 Raw Input (never exclusive/blocking flags such as `RIDEV_NOLEGACY`). Windows delivers an asynchronous `WM_INPUT` copy directly to KeyBoxer's own message queue — your foreground app or game receives raw input completely independently without ever waiting on KeyBoxer.
- **No kernel driver, no DLL injection, no focus stealing**: KeyBoxer installs no filter driver, never injects into DirectX/Vulkan rendering pipelines (anti-cheat friendly), uses `WS_EX_NOACTIVATE` so it never steals focus, and unregisters cleanly with `RIDEV_REMOVE` on exit.
- **Zero gaming GPU/render contention**: Overlay rendering uses `RenderMode.SoftwareOnly` (no D3D9 GPU device), reuses a pre-allocated 128-byte buffer per Raw Input packet, and automatically hides & stops its render timer during fullscreen games.

### Why might Windows SmartScreen or Defender warn on a freshly downloaded Release?

KeyBoxer is a free, open-source project without a commercial Authenticode code-signing certificate yet. Because it passively listens to keyboard cadence via Win32 Raw Input, newly published unsigned hashes can trigger Windows SmartScreen or conservative Defender ML heuristics.

- **Built-in false-positive hardening**: Starting in `v1.7.4`, KeyBoxer embeds complete PE `VS_VERSION_INFO` metadata, multi-size icons, and an explicit `asInvoker` Win10/11 `app.manifest`, uses a standard Windows Startup-folder `.lnk` shortcut instead of `HKCU\...\Run` registry writes, and disables aggressive debug-symbol stripping and single-file compression.
- **Verify before running**: Every Release is built transparently by GitHub Actions with `SHA256SUMS.txt`, and you can always inspect the source or build locally with `dotnet build`.

---

## Credits & License

- Licensed under the [MIT License](LICENSE).
- Animated emoji assets are derived from [Google Noto Animated Emoji](https://googlefonts.github.io/noto-emoji-animation/), licensed under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).
- Embedded HUD fonts (`Outfit`, `JetBrains Mono`, `Chakra Petch`) are licensed under the [SIL Open Font License 1.1](https://openfontlicense.org/).
