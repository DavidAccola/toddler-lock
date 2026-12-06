using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

// Disambiguate types pulled in by UseWindowsForms=true
using Brush        = System.Windows.Media.Brush;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Key          = System.Windows.Input.Key;

namespace ToddlerLock;

/// <summary>
/// Preferences window — singleton, opened by left-clicking the tray icon.
/// Hotkey capture follows Spotlight's pattern:
///   • Click the trigger key box to enter recording mode
///   • Press modifier(s) + key → recorded immediately
///   • Press modifier(s) only → 600ms debounce then saved
///   • Escape → cancel recording
/// </summary>
public partial class PreferencesWindow : Window
{
    private static PreferencesWindow? _instance;

    private readonly AppSettings _settings;

    // Hotkey recording state
    private bool _isRecording;

    // ── Singleton ─────────────────────────────────────────────────────────────

    public static void ShowSingleton(AppSettings settings)
    {
        if (_instance is { IsLoaded: true })
        {
            _instance.Activate();
            return;
        }
        _instance = new PreferencesWindow(settings);
        _instance.Closed += (_, _) => _instance = null;
        _instance.Show();
    }

    /// <summary>
    /// Shows the singleton and returns it (null if already open — just activated).
    /// Caller can subscribe to Closed to know when it's dismissed.
    /// </summary>
    public static PreferencesWindow? ShowSingletonAndReturn(AppSettings settings)
    {
        if (_instance is { IsLoaded: true })
        {
            _instance.Activate();
            return null;
        }
        _instance = new PreferencesWindow(settings);
        _instance.Closed += (_, _) => _instance = null;
        _instance.Show();
        return _instance;
    }

    // ── Constructor ───────────────────────────────────────────────────────────

    public PreferencesWindow(AppSettings settings)
    {
        _settings = settings;
        InitializeComponent();
        LoadFromSettings();
    }

    private void LoadFromSettings()
    {
        // Modifiers
        ChkCtrl.IsChecked  = _settings.ChordCtrl;
        ChkShift.IsChecked = _settings.ChordShift;
        ChkAlt.IsChecked   = _settings.ChordAlt;

        // Hotkey display
        UpdateHotkeyDisplay();

        // Durations
        LockSlider.Value   = _settings.LockHoldSeconds;
        UnlockSlider.Value = _settings.UnlockHoldSeconds;
        UpdateDurationLabels();

        // Startup — read from registry (actual state), not JSON (may be stale)
        StartupToggle.IsChecked = StartupManager.IsEnabled();
    }

    // ── Drag to move ──────────────────────────────────────────────────────────

    private void Border_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    // ── Modifier checkboxes ───────────────────────────────────────────────────

    private void Modifier_Changed(object sender, RoutedEventArgs e)
    {
        _settings.ChordCtrl  = ChkCtrl.IsChecked  == true;
        _settings.ChordShift = ChkShift.IsChecked == true;
        _settings.ChordAlt   = ChkAlt.IsChecked   == true;
        _settings.Save();
        UpdateHotkeyDisplay();
    }

    // ── Hotkey recorder (Spotlight pattern) ───────────────────────────────────

    private void HotkeyRecorder_Click(object sender, MouseButtonEventArgs e)
    {
        if (_isRecording) return;
        _isRecording = true;

        HotkeyDisplay.Text = "Press a key…";
        HotkeyHint.Text    = "Press Escape to cancel";
        HotkeyHint.Foreground = (Brush)FindResource("TextSecondary");
        HotkeyRecorderBorder.BorderBrush = (Brush)FindResource("Accent");

        PreviewKeyDown += HotkeyRecorder_PreviewKeyDown;
        HotkeyRecorderBorder.Focusable = true;
        Keyboard.Focus(HotkeyRecorderBorder);
    }

    private void HotkeyRecorder_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        // Cancel on Escape
        if (key == Key.Escape)
        {
            StopRecording();
            UpdateHotkeyDisplay();
            return;
        }

        // If a pure modifier was pressed, just show partial display — don't commit.
        // ToddlerLock requires a non-modifier trigger key; modifier-only chords
        // would set vk=0 which never fires from the hook.
        bool isModifier = key is Key.LeftCtrl or Key.RightCtrl
            or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift;

        if (isModifier)
        {
            HotkeyDisplay.Text = "…press a non-modifier key";
            return;
        }

        // Non-modifier key pressed — record immediately
        int vk = KeyInterop.VirtualKeyFromKey(key);
        CommitHotkey(vk);
    }

    private void CommitHotkey(int vk)
    {
        // vk=0 means no trigger key — ignore rather than silently breaking unlock
        if (vk == 0) { StopRecording(); UpdateHotkeyDisplay(); return; }
        StopRecording();
        _settings.ChordKey = vk;
        _settings.Save();
        UpdateHotkeyDisplay();
    }

    private void StopRecording()
    {
        _isRecording = false;
        PreviewKeyDown -= HotkeyRecorder_PreviewKeyDown;
        HotkeyRecorderBorder.BorderBrush = (Brush)FindResource("CardBorder");
        HotkeyHint.Text = "";
    }

    private void UpdateHotkeyDisplay()
    {
        HotkeyDisplay.Text = _settings.ChordKey != 0
            ? AppSettings.VkToName(_settings.ChordKey)
            : "(none)";
        if (!_isRecording)
            HotkeyHint.Text = "Click to change trigger key";
    }

    // ── Duration sliders ──────────────────────────────────────────────────────

    private void LockSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (LockDurationLabel == null) return;
        _settings.LockHoldSeconds = LockSlider.Value;
        _settings.Save();
        UpdateDurationLabels();
    }

    private void UnlockSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (UnlockDurationLabel == null) return;
        _settings.UnlockHoldSeconds = UnlockSlider.Value;
        _settings.Save();
        UpdateDurationLabels();
    }

    private void UpdateDurationLabels()
    {
        LockDurationLabel.Text   = $"{_settings.LockHoldSeconds:0.#}s";
        UnlockDurationLabel.Text = $"{_settings.UnlockHoldSeconds:0.#}s";
    }

    // ── Startup toggle ────────────────────────────────────────────────────────

    private void StartupToggle_Changed(object sender, RoutedEventArgs e)
    {
        // Write directly to registry — that's the source of truth for startup state.
        // AppSettings.StartWithWindows is not used for this; the registry is always read back.
        StartupManager.SetEnabled(StartupToggle.IsChecked == true);
    }
}
