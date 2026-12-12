# EdgeMusicBar

A lightweight, edge-docked Windows media taskbar widget for controlling music **PWAs** (Spotify, YouTube Music, Apple Music) from any edge of your screen.

Tucks neatly against any screen bezel as a minimal pill handle and smoothly glides open on hover—giving you full per-PWA controls (including Shuffle, 3-state Repeat, Seek, and independent per-PWA Volume) without giant PiP windows blocking your screen.

## Preview

![EdgeMusicBar Demo](assets/demo.gif)

> **Note:** The top control console (`Mode`, `Dock`, `Pin`) shown above the screen in this preview is only part of the browser demo. In the real Windows app, all of those controls live cleanly inside the **System Tray icon menu** (alongside **Run on Windows Startup**).

### Try It Before Installing
Want to test how the bezel hover, edge snapping, and Dark / Glass modes feel before installing?  
Download and open **[`edge_music_bar_demo.html`](edge_music_bar_demo.html)** in any browser for an interactive preview.

## Features
- **Edge-Docked & Unlocked:** Drag and snap to **Top, Bottom, Left, or Right** edges across monitors; auto-hides into a compact bezel handle when idle.
- **Smooth Slide Animation:** 60 FPS GPU-composited slide-out from behind the screen edge.
- **3 Visual Modes** (toggle via droplet button or System Tray):
    1. **Dark** (Solid matte black)
    2. **Glass — 0% Haze** (Clear see-through tinted glass)
    3. **Glass — 100% Haze** (Frosted Windows Acrylic blur)
- **Full Per-PWA Control:**
    - Play / Pause, Previous, Next, Interactive Seek bar, Scrolling Song Title
    - **Shuffle** (including Spotify Smart Shuffle indicator)
    - **3-State Repeat** (Off / All / Repeat One)
    - **Independent Per-PWA Volume** (adjusts only that PWA tab without affecting other Chrome audio)
- **Quick PWA Switching & Launching:** Cycle open PWAs (`>`), click dimmed app icons to launch closed PWAs directly, or double-click a lit icon to focus its window.
- **Clean System Integration:** Hidden from `Alt+Tab` / `Win+Tab`, System Tray menu, and **Run on Windows Startup** support.

## Platform Support Status
| PWA | Status | Notes |
| :--- | :--- | :--- |
| **Spotify Web** (`open.spotify.com`) | ✅ Tested & Working | Full controls, volume, shuffle, repeat |
| **YouTube Music** (`music.youtube.com`) | ✅ Tested & Working | Full controls, volume, shuffle toggle, repeat |
| **Apple Music** (`music.apple.com`) | ⚠️ Untested (Experimental) | Written via MusicKit JS + Shadow DOM fallback; untested due to no active subscription (PRs welcome!) |

## Requirements
- **Windows 10 / 11** (x64)
- **Google Chrome** (or Chromium browser with PWA support)
- **[.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)** (to build from source) or **.NET 8 Desktop Runtime** (if running pre-built `.exe`)

> **Important Note on Windows 11 Smart App Control:**  
> Locally built or unsigned `.exe` files are blocked by Windows 11 **Smart App Control** if it is turned **On**. If Smart App Control blocks `EdgeMusicBar.exe`, you will only be able to run it if Smart App Control is set to **Off** (on Windows 11 24H2+ April 2026 updates, it can be toggled back on anytime; on older builds, turning it off may require a reset—check Windows' prompt before toggling).

## How to Build & Install

### 1. Load the Chrome Companion Extension
The extension runs locally inside Chrome and bridges your PWA tabs to the desktop widget over `ws://127.0.0.1:48234/`.
1. Open `chrome://extensions` in Chrome.
2. Enable **Developer mode** (top-right).
3. Click **Load unpacked** and select the **`Extension/`** folder.

*(All existing Chrome extensions continue to work normally—this extension only runs on `open.spotify.com`, `music.youtube.com`, and `music.apple.com`.)*

### 2. Build & Run the Windows Widget
1. Open the **`App/`** folder and double-click **`build.bat`**.
    - It automatically generates `app.ico`, builds a single-file `App/dist/EdgeMusicBar.exe`, and launches it.
2. Or build manually via terminal inside `App/`:
   ```bat
   dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o .\dist
   ```
3. Once launched, refresh any already-open Spotify / YT Music PWA windows (`Ctrl + R`) once so the bridge connects.

## Controls & Tips
- **Hover** over the edge bezel pill to slide the widget open; **Pin (`📌`)** to lock it open.
- **Drag** the handle bar or top header anywhere on screen to snap to any monitor edge.
- **Scroll Mouse Wheel** over the volume row to adjust volume in 5% steps; click the speaker icon to mute/unmute.
- **Click** a dimmed PWA icon at the bottom to launch that installed PWA; **Double-click** an active PWA icon to bring its window to the front.
- **Right-click the System Tray icon** to toggle **Run on Windows Startup**, change dock edge/theme, or quit.

## Project Architecture
- **`App/` (C# / WPF, .NET 8):** Frameless transparent edge widget, DWM Acrylic/clear backdrop + `SetWindowRgn` clipping, `HttpListener` local WebSocket server (`127.0.0.1:48234`), PWA `.lnk` launcher, and Windows Startup registry manager.
- **`Extension/` (Chrome Manifest V3):** `MAIN`-world DOM/player bridge (`page_bridge.js`), state reader (`content.js`), and persistent service worker (`background.js`).
- **`edge_music_bar_demo.html`:** Standalone interactive browser preview of the widget UI and behaviors.

## Contributing
Issues and pull requests are welcome—especially testing or selector fixes for **Apple Music Web**!