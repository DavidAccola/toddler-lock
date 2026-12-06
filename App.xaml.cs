using System.Windows;
using System.Windows.Threading;

using Application = System.Windows.Application;

namespace ToddlerLock;

/// <summary>
/// ToddlerLock — invisible input blocker.
///
/// Crash/kill recovery path:
///   1. Disk backup written before each registry change.
///   2. CtrlAltDeleteDetected → restore synchronously from hook thread.
///   3. SessionLock → restore (screen is now secured).
///   4. SessionUnlock → re-apply if still locked.
///   5. Next launch → restore from disk backup if previous run was hard-killed.
///
/// Cursor hiding uses SetSystemCursor (not ShowCursor). ShowCursor is ineffective
/// when we have no window — the foreground app resets the cursor image on every
/// mouse move. SetSystemCursor replaces the bitmap system-wide; SPI_SETCURSORS
/// restores it and is always safe even after a hard kill.
/// </summary>
public partial class App : Application
{
    private TrayIconService?      _tray;
    private LowLevelKeyboardHook? _keyHook;
    private LowLevelMouseHook?    _mouseHook;
    private SystemGuard?          _sysGuard;
    private HotkeyBlocker?        _hotkeyBlocker;
    private UnlockGesture?        _gesture;
    private readonly CursorHider  _cursor = new();

    private bool _locked;
    private bool _shutdownCalled;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException             += (_, ex) => { EmergencyUnlock(); ex.Handled = false; };
        AppDomain.CurrentDomain.UnhandledException += (_, _) => EmergencyUnlock();
        TaskScheduler.UnobservedTaskException      += (_, ex) => ex.SetObserved();

        _tray          = new TrayIconService();
        _keyHook       = new LowLevelKeyboardHook();
        _mouseHook     = new LowLevelMouseHook();
        _sysGuard      = new SystemGuard();
        _hotkeyBlocker = new HotkeyBlocker();
        _gesture       = new UnlockGesture(() => _locked ? 3.0 : 1.0);

        _sysGuard.Initialize();

        _keyHook.UnlockChordChanged    += _gesture.OnChordChanged;
        _keyHook.CtrlAltDeleteDetected += OnCtrlAltDeleteDetected;

        _gesture.ProgressChanged  += progress =>
            Dispatcher.BeginInvoke(() => ChordProgressOverlay.Update(progress, _locked));
        _gesture.GestureCompleted += () => Dispatcher.BeginInvoke(Toggle);

        _tray.LockRequested   += (_, _) => Dispatcher.BeginInvoke(Lock);
        _tray.UnlockRequested += (_, _) => Dispatcher.BeginInvoke(Unlock);
        _tray.ExitRequested   += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            if (_locked) Unlock();
            Shutdown();
        });

        _keyHook.Install();

        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Dispatcher.InvokeAsync(RunStartupAsync);
    }

    private async System.Threading.Tasks.Task RunStartupAsync()
    {
        try
        {
            var newVersion = await UpdateChecker.CheckWithTimeoutAsync(TimeSpan.FromSeconds(2));
            if (newVersion != null)
            {
                var dlg = new UpdateDialog(newVersion);
                dlg.ShowDialog();
                if (dlg.ShouldUpdate)
                {
                    UpdateChecker.OpenReleasesPage();
                    Shutdown();
                    return;
                }
            }
        }
        catch { }

        // Start unlocked — parent locks manually when needed
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_locked) Unlock();
        _keyHook?.Uninstall();
        _tray?.Dispose();
        _hotkeyBlocker?.Dispose();
        _cursor.Dispose();
        _sysGuard?.Dispose();
        base.OnExit(e);
    }

    // ── Lock / Unlock / Toggle ────────────────────────────────────────────────

    private void Toggle()
    {
        if (_locked) Unlock();
        else         Lock();
    }

    private void Lock()
    {
        if (_locked) return;
        _locked = true;

        LowLevelKeyboardHook.IsLocked = true;

        _sysGuard!.Apply();
        _hotkeyBlocker!.Register();

        Win32Helpers.SetThreadExecutionState(
            Win32Helpers.ExecutionState.ES_CONTINUOUS |
            Win32Helpers.ExecutionState.ES_DISPLAY_REQUIRED |
            Win32Helpers.ExecutionState.ES_SYSTEM_REQUIRED);

        Win32Helpers.LockSetForegroundWindow(Win32Helpers.LSFW_LOCK);

        _cursor.Hide();
        ConfineCursor();
        _mouseHook!.Install();

        _tray!.SetLocked(true);
        ToastNotification.Show("🔒 Keyboard locked");
    }

    private void Unlock()
    {
        if (!_locked) return;
        _locked = false;

        LowLevelKeyboardHook.IsLocked = false;

        _mouseHook!.Uninstall();
        _cursor.Show();
        ReleaseCursor();

        _hotkeyBlocker!.Unregister();

        Win32Helpers.SetThreadExecutionState(Win32Helpers.ExecutionState.ES_CONTINUOUS);
        Win32Helpers.LockSetForegroundWindow(Win32Helpers.LSFW_UNLOCK);

        _sysGuard!.Restore();

        _tray!.SetLocked(false);
        ToastNotification.Show("🔓 Keyboard unlocked");
    }

    // ── Ctrl+Alt+Delete handling ──────────────────────────────────────────────

    /// <summary>
    /// Called synchronously from the hook thread — do NOT use Dispatcher.BeginInvoke
    /// for the restore path. The security screen may kill our message pump before it runs.
    /// CursorHider.Show() calls SystemParametersInfo(SPI_SETCURSORS) which is thread-safe.
    /// </summary>
    private void OnCtrlAltDeleteDetected()
    {
        LowLevelKeyboardHook.IsLocked = false;
        try { _mouseHook?.Uninstall();      } catch { }
        try { _cursor.Show();               } catch { }
        try { ReleaseCursor();              } catch { }
        try { _hotkeyBlocker?.Unregister(); } catch { }
        try { Win32Helpers.LockSetForegroundWindow(Win32Helpers.LSFW_UNLOCK); } catch { }
        try { Win32Helpers.SetThreadExecutionState(Win32Helpers.ExecutionState.ES_CONTINUOUS); } catch { }
        try { _sysGuard?.Restore();         } catch { }

        // Re-lock after user returns from secure desktop
        Dispatcher.BeginInvoke(() =>
        {
            if (!_locked) return;
            LowLevelKeyboardHook.IsLocked = true;
            _sysGuard?.Apply();
            _hotkeyBlocker?.Register();
            Win32Helpers.LockSetForegroundWindow(Win32Helpers.LSFW_LOCK);
            _cursor.Hide();
            ConfineCursor();
            _mouseHook?.Install();
        });
    }

    // ── Cursor confinement ────────────────────────────────────────────────────

    /// <summary>
    /// Move cursor off-screen and lock it to a 1×1 rect there.
    /// ClipCursor is automatically released by Windows when our process exits —
    /// no crash recovery needed. The cursor returns to free movement immediately
    /// if the app dies.
    /// </summary>
    private static void ConfineCursor()
    {
        // Park cursor off the top-left of the virtual screen (always off-screen)
        Win32Helpers.SetCursorPos(-32000, -32000);
        var r = new Win32Helpers.RECT { Left = -32000, Top = -32000, Right = -31999, Bottom = -31999 };
        Win32Helpers.ClipCursor(ref r);
    }

    private static void ReleaseCursor()
    {
        Win32Helpers.ClipCursor(nint.Zero);
    }

    // ── Emergency cleanup (crash path) ───────────────────────────────────────

    private void EmergencyUnlock()
    {
        if (_shutdownCalled) return;
        _shutdownCalled = true;

        try { LowLevelKeyboardHook.IsLocked = false; } catch { }
        try { _keyHook?.Uninstall();         } catch { }
        try { _mouseHook?.Uninstall();       } catch { }
        try { _hotkeyBlocker?.Unregister();  } catch { }
        try { _cursor.Show();                } catch { }
        try { ReleaseCursor();               } catch { }
        try { Win32Helpers.SetThreadExecutionState(Win32Helpers.ExecutionState.ES_CONTINUOUS); } catch { }
        try { Win32Helpers.LockSetForegroundWindow(Win32Helpers.LSFW_UNLOCK); } catch { }
        try { _sysGuard?.Restore();          } catch { }
    }
}
