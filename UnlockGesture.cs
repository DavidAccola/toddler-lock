using System.Windows.Threading;

namespace ToddlerLock;

/// <summary>
/// Tracks the Ctrl+Shift+Alt+O chord. Hold duration is determined by a
/// caller-supplied func so locking (1s) and unlocking (3s) can differ.
/// </summary>
internal sealed class UnlockGesture
{
    /// <summary>
    /// Returns the required hold duration in seconds for the current state.
    /// Called when the chord first becomes active.
    /// </summary>
    private readonly Func<double> _getHoldSeconds;

    private double _holdSeconds;  // captured at chord-start
    private readonly DispatcherTimer _timer;
    private DateTime _chordStarted;
    private bool _chordActive;

    /// <summary>Fires on the UI thread when the hold completes.</summary>
    public event Action? GestureCompleted;

    /// <summary>Progress 0.0–1.0 while chord held; 0.0 on release or completion.</summary>
    public event Action<double>? ProgressChanged;

    public UnlockGesture(Func<double> getHoldSeconds)
    {
        _getHoldSeconds = getHoldSeconds;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _timer.Tick += OnTick;
    }

    public void OnChordChanged(bool isHeld)
    {
        if (isHeld && !_chordActive)
        {
            _holdSeconds  = _getHoldSeconds();  // snapshot duration at chord start
            _chordActive  = true;
            _chordStarted = DateTime.UtcNow;
            _timer.Start();
            ProgressChanged?.Invoke(0.0);
        }
        else if (!isHeld && _chordActive)
        {
            _chordActive = false;
            _timer.Stop();
            ProgressChanged?.Invoke(0.0);
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (!_chordActive) return;

        double elapsed  = (DateTime.UtcNow - _chordStarted).TotalSeconds;
        double progress = Math.Min(elapsed / _holdSeconds, 1.0);
        ProgressChanged?.Invoke(progress);

        if (elapsed >= _holdSeconds)
        {
            _chordActive = false;
            _timer.Stop();
            ProgressChanged?.Invoke(0.0);
            GestureCompleted?.Invoke();
        }
    }
}
