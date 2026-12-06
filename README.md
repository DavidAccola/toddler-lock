# ToddlerLock

An invisible keyboard and mouse locker for Windows. Start your movie, press a key combo, and hand the laptop to your toddler. They can bash every key and click the mouse — nothing happens. Your movie keeps playing exactly as it was.

---

## How it works

ToddlerLock sits quietly in the system tray. When locked:

- All keyboard input is swallowed silently
- All mouse clicks and scroll wheel are swallowed
- The mouse cursor is hidden and frozen (cannot move)
- Win+L, Win+D, Win+Tab, and other system shortcuts are blocked
- Sticky Keys / Filter Keys / Toggle Keys accessibility prompts are suppressed
- The screen does **not** change — your movie keeps playing

---

## Usage

**Lock:** Hold `Ctrl + Shift + Alt + O` for **1 second**, or double-click the tray icon, or right-click → Lock now.

**Unlock:** Hold `Ctrl + Shift + Alt + O` for **2 seconds** (longer hold prevents accidental unlock). A gold arc fills in the bottom-right corner as you hold.

A toast notification confirms lock and unlock.

---

## Installation

1. Download `ToddlerLock Setup vX.Y.Z.exe` from [Releases](https://github.com/DavidAccola/toddler-lock/releases/latest)
2. Run the installer — installs to `%LocalAppData%\ToddlerLock`, no admin required
3. **For Win+L blocking:** right-click the installer → Run as administrator. This fixes a registry ACL issue present on some machines (Bitdefender and similar security software lock write access to `HKCU\Policies\System`). Without admin, all other features work but Win+L may still lock the screen.

**Optional during install:**
- Create a desktop shortcut
- Start ToddlerLock automatically when Windows starts

The startup option can also be toggled at any time from the tray icon → right-click → Start with Windows.

---

## System requirements

- Windows 10 or 11, 64-bit
- No .NET installation required (self-contained)

---

## Ctrl+Alt+Delete

This is the one shortcut that **cannot** be blocked at the application level — it's intercepted by the Windows kernel before any app can see it. If a toddler hits it, the security screen appears. ToddlerLock detects this and immediately restores all system settings (Win+L re-enabled, etc.) so the locked session is properly secured. When you return to the desktop, ToddlerLock automatically re-locks.

---

## Updates

ToddlerLock checks for updates on each launch (2-second timeout, silent on failure). If a new version is available, a dialog offers to open the download page.

---

## Tray icon

| Icon | State |
|------|-------|
| 🔒 Gold lock | Locked |
| 🔓 Gray lock | Unlocked |

**Left-click** the tray icon → opens Preferences.

**Right-click** for quick actions:
- Lock / Unlock
- Preferences…
- Exit

---

## Preferences

Left-click the tray icon to open Preferences:

- **Hotkey** — modifier keys (Ctrl/Shift/Alt) + trigger key. Click the trigger key box and press any key to record.
- **Lock hold** — how long to hold the chord to lock (default 1s)
- **Unlock hold** — how long to hold the chord to unlock (default 2s)
- **Start with Windows** — launch ToddlerLock automatically on login

Settings are saved to `%AppData%\ToddlerLock\settings.json`.

---

## Building from source

```powershell
# Build and compile installer (requires Inno Setup 6)
.\rebuild.ps1
```

Or just build the exe:
```powershell
dotnet publish ToddlerLock.csproj --configuration Release
```

---

## License

MIT
