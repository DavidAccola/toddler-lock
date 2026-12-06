using System.Windows;
using System.Windows.Threading;

using Application = System.Windows.Application;

namespace ToddlerLock;

public partial class App : Application
{
    private TrayIconService?      _tray;
    private LowLevelKeyboardHook? _keyHook;
    private LowLevelMouseHook?    _mouseHook;
    private SystemGuard?          _sysGuard;
    private HotkeyBlocker?        _hotkeyBlocker;
    private UnlockGesture?        _gesture;
    private readonly CursorHider  _cursor = new();
    private AppSettings           _settings = AppSettings.Load();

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
        // Gesture durations come from settings
        _gesture       = new UnlockGesture(() => _locked ? _settings.UnlockHoldSeconds
                                                         : _settings.LockHoldSeconds);

        _sysGuard.Initialize();

        // Restore cursor in case previous run crashed while locked
        _cursor.Show();

        // Apply settings to hook
        ApplySettingsToHook();

        _keyHook.UnlockChordChanged    += _gesture.OnChordChanged;
        _keyHook.CtrlAltDeleteDetected += OnCtrlAltDeleteDetected;

        _gesture.ProgressChanged  += progress =>
            Dispatcher.BeginInvoke(() => ChordProgressOverlay.Update(progress, _locked));
        _gesture.GestureCompleted += () => Dispatcher.BeginInvoke(Toggle);

        _tray.LockRequested        += (_, _) => Dispatcher.BeginInvoke(Lock);
        _tray.UnlockRequested      += (_, _) => Dispatcher.BeginInvoke(Unlock);
        _tray.PreferencesRequested += (_, _) => Dispatcher.BeginInvoke(OpenPreferences);
        _tray.ExitRequested        += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            if (_locked) Unlock();
            Shutdown();
        });

        _keyHook.Install();

        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Dispatcher.InvokeAsync(RunStartupAsync);
    }

    private void ApplySettingsToHook()
    {
        LowLevelKeyboardHook.ChordRequiresCtrl  = _settings.ChordCtrl;
        LowLevelKeyboardHook.ChordRequiresShift = _settings.ChordShift;
        LowLevelKeyboardHook.ChordRequiresAlt   = _settings.ChordAlt;
        LowLevelKeyboardHook.ChordTriggerVk     = _settings.ChordKey;
    }

    private void OpenPreferences()
    {
        // Re-load settings in case they changed on disk, then show window
        _settings = AppSettings.Load();
        ApplySettingsToHook();
        PreferencesWindow.ShowSingleton(_settings);

        // When the window closes, re-apply any changes made
        // (settings are saved immediately on each change, so just re-read hook config)
        // We use a timer to poll — the window fires no close event we can hook easily from here
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        timer.Tick += (_, _) =>
        {
            // Re-apply settings to hook continuously while prefs is open
            ApplySettingsToHook();
            if (_gesture != null)
                _gesture = new UnlockGesture(() => _locked ? _settings.UnlockHoldSeconds
                                                           : _settings.LockHoldSeconds);
        };
        timer.Start();
        // Stop polling 2 seconds after preferences closes (simple cleanup)
        Dispatcher.BeginInvoke(DispatcherPriority.Background, async () =>
        {
            await System.Threading.Tasks.Task.Delay(30_000); // max 30s
            timer.Stop();
        });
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

        ToastNotification.Show("🔓 ToddlerLock ready — hold Ctrl+Shift+Alt+O to lock", holdMs: 4000);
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

        _mouseHook!.Install();
        _cursor.Hide();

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

        _hotkeyBlocker!.Unregister();

        Win32Helpers.SetThreadExecutionState(Win32Helpers.ExecutionState.ES_CONTINUOUS);
        Win32Helpers.LockSetForegroundWindow(Win32Helpers.LSFW_UNLOCK);

        _sysGuard!.Restore();

        _tray!.SetLocked(false);
        ToastNotification.Show("🔓 Keyboard unlocked");
    }

    // ── Ctrl+Alt+Delete handling ──────────────────────────────────────────────

    private void OnCtrlAltDeleteDetected()
    {
        LowLevelKeyboardHook.IsLocked = false;
        try { _mouseHook?.Uninstall();      } catch { }
        try { _cursor.Show();               } catch { }
        try { _hotkeyBlocker?.Unregister(); } catch { }
        try { Win32Helpers.LockSetForegroundWindow(Win32Helpers.LSFW_UNLOCK); } catch { }
        try { Win32Helpers.SetThreadExecutionState(Win32Helpers.ExecutionState.ES_CONTINUOUS); } catch { }
        try { _sysGuard?.Restore();         } catch { }

        Dispatcher.BeginInvoke(() =>
        {
            if (!_locked) return;
            LowLevelKeyboardHook.IsLocked = true;
            _sysGuard?.Apply();
            _hotkeyBlocker?.Register();
            Win32Helpers.SetThreadExecutionState(
                Win32Helpers.ExecutionState.ES_CONTINUOUS |
                Win32Helpers.ExecutionState.ES_DISPLAY_REQUIRED |
                Win32Helpers.ExecutionState.ES_SYSTEM_REQUIRED);
            Win32Helpers.LockSetForegroundWindow(Win32Helpers.LSFW_LOCK);
            _mouseHook?.Install();
            _cursor.Hide();
        });
    }

    // ── Emergency cleanup ─────────────────────────────────────────────────────

    private void EmergencyUnlock()
    {
        if (_shutdownCalled) return;
        _shutdownCalled = true;

        try { LowLevelKeyboardHook.IsLocked = false; } catch { }
        try { _keyHook?.Uninstall();         } catch { }
        try { _mouseHook?.Uninstall();       } catch { }
        try { _hotkeyBlocker?.Unregister();  } catch { }
        try { _cursor.Show();                } catch { }
        try { Win32Helpers.SetThreadExecutionState(Win32Helpers.ExecutionState.ES_CONTINUOUS); } catch { }
        try { Win32Helpers.LockSetForegroundWindow(Win32Helpers.LSFW_UNLOCK); } catch { }
        try { _sysGuard?.Restore();          } catch { }
    }
}
