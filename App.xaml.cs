using System.Windows;
using System.Windows.Threading;

using Application = System.Windows.Application;

namespace ToddlerLock;

/// <summary>
/// ToddlerLock — invisible input blocker.
///
/// Crash/kill recovery path:
///   1. Disk backup written before each registry change.
///   2. CtrlAltDeleteDetected → restore synchronously from hook thread
///      (before security screen can kill our message pump).
///   3. SessionLock → restore (screen is now secured).
///   4. SessionUnlock → re-apply if still locked.
///   5. Next launch → restore from disk backup if previous run was hard-killed.
/// </summary>
public partial class App : Application
{
    private TrayIconService?      _tray;
    private LowLevelKeyboardHook? _keyHook;
    private LowLevelMouseHook?    _mouseHook;
    private SystemGuard?          _sysGuard;
    private HotkeyBlocker?        _hotkeyBlocker;
    private UnlockGesture?        _gesture;

    private bool _locked;
    private volatile bool _cursorHidden;  // volatile: read/written from both UI thread and hook thread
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

        _keyHook.UnlockChordChanged += _gesture.OnChordChanged;

        _gesture.ProgressChanged  += progress =>
            Dispatcher.BeginInvoke(() => ChordProgressOverlay.Update(progress, _locked));
        _gesture.GestureCompleted += () => Dispatcher.BeginInvoke(Toggle);

        _keyHook.CtrlAltDeleteDetected += OnCtrlAltDeleteDetected;

        _tray.LockRequested   += (_, _) => Dispatcher.BeginInvoke(Lock);
        _tray.UnlockRequested += (_, _) => Dispatcher.BeginInvoke(Unlock);
        _tray.ExitRequested   += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            if (_locked) Unlock();
            Shutdown();
        });

        _keyHook.Install();

        // Run update check then lock — matches ToddlerType's startup pattern.
        // ShutdownMode = OnExplicitShutdown prevents auto-shutdown during the
        // async gap before the first window (or lock) appears.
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
        catch { /* update check must never crash the app */ }

        // Start unlocked — the parent locks manually when needed
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_locked) Unlock();
        _keyHook?.Uninstall();
        _tray?.Dispose();
        _hotkeyBlocker?.Dispose();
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

        SetCursorVisible(false);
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
        SetCursorVisible(true);

        _hotkeyBlocker!.Unregister();

        Win32Helpers.SetThreadExecutionState(Win32Helpers.ExecutionState.ES_CONTINUOUS);
        Win32Helpers.LockSetForegroundWindow(Win32Helpers.LSFW_UNLOCK);

        _sysGuard!.Restore();

        _tray!.SetLocked(false);
        ToastNotification.Show("🔓 Keyboard unlocked");
    }

    // ── Ctrl+Alt+Delete handling ──────────────────────────────────────────────

    /// <summary>
    /// Called synchronously from the hook thread when Ctrl+Alt+Delete is detected.
    /// Restores registry/hooks immediately — before the security screen can kill
    /// our dispatcher. After the user dismisses the security screen and returns,
    /// SystemGuard.OnSessionSwitch(SessionUnlock) will re-apply protections.
    ///
    /// ShowCursor is called directly (not via SetCursorVisible) because this runs
    /// on the hook thread while SetCursorVisible/_cursorHidden may be accessed
    /// concurrently on the UI thread. Calling ShowCursor(true) unconditionally here
    /// guarantees the cursor is restored — a redundant call is harmless.
    /// </summary>
    private void OnCtrlAltDeleteDetected()
    {
        // Synchronous restore — no Dispatcher.BeginInvoke
        LowLevelKeyboardHook.IsLocked = false;
        try { _mouseHook?.Uninstall(); } catch { }
        try { int c; do { c = Win32Helpers.ShowCursor(true); } while (c < 0); _cursorHidden = false; } catch { }
        try { _hotkeyBlocker?.Unregister(); } catch { }
        try { Win32Helpers.LockSetForegroundWindow(Win32Helpers.LSFW_UNLOCK); } catch { }
        try { Win32Helpers.SetThreadExecutionState(Win32Helpers.ExecutionState.ES_CONTINUOUS); } catch { }
        try { _sysGuard?.Restore(); } catch { }

        // When user returns (SessionUnlock), SystemGuard re-applies and Lock() is called
        // via the dispatcher (which will be running again after the secure desktop exits)
        Dispatcher.BeginInvoke(() =>
        {
            if (!_locked) return;
            // Re-lock — user came back from security screen without shutting us down
            LowLevelKeyboardHook.IsLocked = true;
            _sysGuard?.Apply();
            _hotkeyBlocker?.Register();
            Win32Helpers.LockSetForegroundWindow(Win32Helpers.LSFW_LOCK);
            SetCursorVisible(false);
            _mouseHook?.Install();
        });
    }

    // ── Cursor ────────────────────────────────────────────────────────────────

    /// <summary>
    /// Hides or shows the cursor by driving Win32's internal display counter
    /// past the threshold. The counter starts at 1 on systems with a mouse
    /// (not 0), so a single ShowCursor(false) only reaches 0 — still visible.
    /// We loop until the counter goes negative (hide) or non-negative (show).
    /// </summary>
    private void SetCursorVisible(bool visible)
    {
        if (visible && _cursorHidden)
        {
            int count;
            do { count = Win32Helpers.ShowCursor(true); } while (count < 0);
            _cursorHidden = false;
        }
        else if (!visible && !_cursorHidden)
        {
            int count;
            do { count = Win32Helpers.ShowCursor(false); } while (count >= 0);
            _cursorHidden = true;
        }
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
        try { int c; do { c = Win32Helpers.ShowCursor(true); } while (c < 0); } catch { }
        try { Win32Helpers.SetThreadExecutionState(Win32Helpers.ExecutionState.ES_CONTINUOUS); } catch { }
        try { Win32Helpers.LockSetForegroundWindow(Win32Helpers.LSFW_UNLOCK); } catch { }
        try { _sysGuard?.Restore(); } catch { }
    }
}
