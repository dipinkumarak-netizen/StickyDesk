# StickyDesk

A lightweight, native Windows Sticky Notes application built with C# WPF (.NET Framework 4.8) that lets you lock notes cleanly onto your desktop behind all other windows and keeps every note in its exact position across PC reboots.

## Features

- **Desktop Lock Mode (`🔒`):**
  - Pins notes onto the desktop layer (`HWND_BOTTOM` owned by `Progman`) so they stay strictly behind all normal applications without stealing focus (`WS_EX_NOACTIVATE`) or appearing in the Taskbar / `Alt+Tab` (`WS_EX_TOOLWINDOW`).
  - Once locked, notes cannot be accidentally dragged, resized, or edited, and no unlock button clutters the note itself.
  - Optional **Click-Through When Locked** (`WS_EX_TRANSPARENT`) lets mouse clicks pass straight through locked notes onto desktop icons.
  - Unlock anytime via the **System Tray icon** (`Unlock All Notes`), **Notes Manager**, or `Ctrl+Alt+L`.
- **Survives PC Reboot:**
  - Automatically registers for Windows startup (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`).
  - Atomically saves note text, exact coordinates, dimensions, color theme, opacity, font size, and lock state to `%AppData%\StickyDesk\notes.json` (with `.bak` backup) and uses Per-Monitor DPI awareness (`PerMonitorV2`).
- **Customization & Organization:**
  - 6 color themes (Yellow, Green, Blue, Lavender, Rose, Slate), adjustable opacity, font sizing, and clickable checklist items (`☐` / `☑`).
  - **Notes Manager** (`Ctrl+Alt+N` for New Note, `Ctrl+Alt+L` to Lock/Unlock All) accessible from the System Tray.
- **Native Windows Installer & Uninstaller:**
  - Self-contained `StickyDeskSetup.exe` wizard with Start Menu / Desktop shortcuts, auto-start option, Windows Installed Apps integration, and `Uninstall.exe`.

## Build from Source

Requires Windows 10/11 (uses the built-in .NET Framework 4.x `csc.exe` compiler; Python + Pillow only needed if regenerating `assets/StickyDesk.ico`).

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

This compiles `dist\StickyDesk.exe`, `dist\Uninstall.exe`, and `dist\StickyDeskSetup.exe`.
