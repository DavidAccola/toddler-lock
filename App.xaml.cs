using System.Windows;
using System.Windows.Threading;

using Application = System.Windows.Application;

namespace ToddlerLock;

/// <summary>
/// ToddlerLock ΓÇö invisible input blocker.
///
/// Mouse movement is suppressed in WH_MOUSE_LL by eating WM_MOUSEMOVE.
/// This is the only reliable approach ΓÇö ClipCursor can be overridden by
/// other processes (shell, WPF, accessibility tools). The low-level hook
/// intercepts before Windows processes the event, so the cursor cannot move.
///
/// Crash/kill recovery path:
///   1. Disk backup written before each registry change.
///   2. CtrlAltDeleteDetected ΓåÆ restore synchronously from hook thread.
///   3. SessionLock ΓåÆ restore (screen is now secured).
///   4. SessionUnlock ΓåÆ re-apply if still locked.
///   5. Next launch ΓåÆ restore from disk backup if previous run was hard-killed.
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

        // Start unlocked ΓÇö parent locks manually when needed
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

    // ΓöÇΓöÇ Lock / Unlock / Toggle ΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇ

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

        // Mouse hook swallows WM_MOUSEMOVE + all buttons ΓÇö cursor cannot move or click
        _mouseHook!.Install();

        _tray!.SetLocked(true);
        ToastNotification.Show("≡ƒöÆ Keyboard locked");
    }

    private void Unlock()
    {
        if (!_locked) return;
        _locked = false;

        LowLevelKeyboardHook.IsLocked = false;

        _mouseHook!.Uninstall();

        _hotkeyBlocker!.Unregister();

        Win32Helpers.SetThreadExecutionState(Win32Helpers.ExecutionState.ES_CONTINUOUS);
        Win32Helpers.LockSetForegroundWindow(Win32Helpers.LSFW_UNLOCK);

        _sysGuard!.Restore();

        _tray!.SetLocked(false);
        ToastNotification.Show("≡ƒöô Keyboard unlocked");
    }

    // ΓöÇΓöÇ Ctrl+Alt+Delete handling ΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇ

    /// <summary>
    /// Called synchronously from the hook thread ΓÇö do NOT use Dispatcher.BeginInvoke
    /// for the restore path. The security screen may kill our message pump before it runs.
    /// </summary>
    private void OnCtrlAltDeleteDetected()
    {
        LowLevelKeyboardHook.IsLocked = false;
        try { _mouseHook?.Uninstall();      } catch { }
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
            _mouseHook?.Install();
        });
    }

    // ΓöÇΓöÇ Emergency cleanup (crash path) ΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇ

    private void EmergencyUnlock()
    {
        if (_shutdownCalled) return;
        _shutdownCalled = true;

        try { LowLevelKeyboardHook.IsLocked = false; } catch { }
        try { _keyHook?.Uninstall();         } catch { }
        try { _mouseHook?.Uninstall();       } catch { }
        try { _hotkeyBlocker?.Unregister();  } catch { }
        try { Win32Helpers.SetThreadExecutionState(Win32Helpers.ExecutionState.ES_CONTINUOUS); } catch { }
        try { Win32Helpers.LockSetForegroundWindow(Win32Helpers.LSFW_UNLOCK); } catch { }
        try { _sysGuard?.Restore();          } catch { }
    }
}
