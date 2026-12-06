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
    private DispatcherTimer? _debounceTimer;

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

        // Startup
        StartupToggle.IsChecked = _settings.StartWithWindows;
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

        // If a pure modifier was pressed, start the debounce timer
        bool isModifier = key is Key.LeftCtrl or Key.RightCtrl
            or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift;

        if (isModifier)
        {
            HotkeyDisplay.Text = "…";
            StartDebounceTimer(0); // modifier-only: vk=0 means just modifiers, no key
            return;
        }

        // Non-modifier key pressed — record immediately
        _debounceTimer?.Stop();
        _debounceTimer = null;

        int vk = KeyInterop.VirtualKeyFromKey(key);
        CommitHotkey(vk);
    }

    private void StartDebounceTimer(int vk)
    {
        _debounceTimer?.Stop();
        _debounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _debounceTimer.Tick += (_, _) =>
        {
            _debounceTimer?.Stop();
            _debounceTimer = null;
            if (!_isRecording) return;
            CommitHotkey(vk);
        };
        _debounceTimer.Start();
    }

    private void CommitHotkey(int vk)
    {
        StopRecording();
        _settings.ChordKey = vk;
        _settings.Save();
        UpdateHotkeyDisplay();
    }

    private void StopRecording()
    {
        _isRecording = false;
        _debounceTimer?.Stop();
        _debounceTimer = null;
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
        bool enabled = StartupToggle.IsChecked == true;
        _settings.StartWithWindows = enabled;
        _settings.Save();
        StartupManager.SetEnabled(enabled);
    }
}
