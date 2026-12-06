using System.Runtime.InteropServices;

namespace ToddlerLock;

/// <summary>
/// Hides the mouse cursor system-wide by replacing all standard cursor bitmaps
/// with a blank (fully transparent) cursor via SetSystemCursor.
///
/// Why not ShowCursor(false):
///   ShowCursor suppresses WM_SETCURSOR messages, but WM_SETCURSOR is only sent
///   to windows. The foreground app (movie player, etc.) keeps calling SetCursor
///   with its own cursor image on every mouse move, overriding our counter.
///   With no window of our own to intercept, ShowCursor is ineffective.
///
/// Why SetSystemCursor works:
///   SetSystemCursor replaces the actual cursor bitmap in Windows' cursor table.
///   Whatever app calls SetCursor, it gets the blank bitmap. No window needed.
///
/// Crash safety:
///   SetSystemCursor never touches the registry. The user's real cursors are
///   always in HKCU\Control Panel\Cursors. SPI_SETCURSORS reloads them from
///   there unconditionally ΓÇö safe to call even after a hard kill.
///
/// Gotcha: the cursor handle passed to SetSystemCursor is CONSUMED (destroyed)
///   by the call. Never call DestroyCursor on it, and create a fresh handle each time.
/// </summary>
internal sealed class CursorHider : IDisposable
{
    // All standard cursor IDs we replace ΓÇö covering these prevents the cursor
    // reappearing as a text beam, hand, etc. in different app contexts
    private static readonly uint[] CursorIds =
    [
        OCR_NORMAL,    // arrow
        OCR_IBEAM,     // text beam
        OCR_WAIT,      // hourglass/spinner
        OCR_CROSS,     // crosshair
        OCR_UP,        // up arrow
        OCR_SIZENWSE,  // resize NW-SE
        OCR_SIZENESW,  // resize NE-SW
        OCR_SIZEWE,    // resize W-E
        OCR_SIZENS,    // resize N-S
        OCR_SIZEALL,   // move
        OCR_NO,        // blocked
        OCR_HAND,      // hand/link
        OCR_APPSTARTING, // working in background
    ];

    private const uint OCR_NORMAL     = 32512;
    private const uint OCR_IBEAM      = 32513;
    private const uint OCR_WAIT       = 32514;
    private const uint OCR_CROSS      = 32515;
    private const uint OCR_UP         = 32516;
    private const uint OCR_SIZENWSE   = 32642;
    private const uint OCR_SIZENESW   = 32643;
    private const uint OCR_SIZEWE     = 32644;
    private const uint OCR_SIZENS     = 32645;
    private const uint OCR_SIZEALL    = 32646;
    private const uint OCR_NO         = 32648;
    private const uint OCR_HAND       = 32649;
    private const uint OCR_APPSTARTING = 32650;

    private const uint SPI_SETCURSORS = 0x0057;

    [DllImport("user32.dll")] private static extern nint CreateCursor(nint hInst, int xHotSpot, int yHotSpot, int nWidth, int nHeight, byte[] pvANDPlane, byte[] pvXORPlane);
    [DllImport("user32.dll")] private static extern bool SetSystemCursor(nint hcur, uint id);
    [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, nint pvParam, uint fWinIni);

    private bool _hidden;
    private bool _disposed;

    /// <summary>Replace all system cursors with a blank transparent one.</summary>
    public void Hide()
    {
        if (_hidden) return;
        _hidden = true;

        foreach (var id in CursorIds)
        {
            // Create a fresh blank cursor for each call ΓÇö SetSystemCursor
            // destroys the handle it receives, so we must not reuse one.
            var blank = CreateBlankCursor();
            if (blank != nint.Zero)
                SetSystemCursor(blank, id);
            // Do NOT call DestroyCursor(blank) ΓÇö SetSystemCursor already did it
        }
    }

    /// <summary>
    /// Restore all cursors by reloading the user's cursor scheme from the registry.
    /// Safe to call from any thread. Safe to call after a crash ΓÇö always works.
    /// </summary>
    public void Show()
    {
        if (!_hidden) return;
        _hidden = false;

        // SPI_SETCURSORS reloads HKCU\Control Panel\Cursors ΓÇö restores everything
        SystemParametersInfo(SPI_SETCURSORS, 0, nint.Zero, 0);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Show();
    }

    // ΓöÇΓöÇ Blank cursor ΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇΓöÇ

    /// <summary>
    /// Creates a 32├ù32 fully transparent cursor with hotspot at (0,0).
    /// AND mask all 1s (transparent), XOR mask all 0s (no inversion) = invisible.
    /// </summary>
    private static nint CreateBlankCursor()
    {
        const int w = 32, h = 32;
        // AND mask: 1 bit per pixel, all 1s = transparent
        // XOR mask: 1 bit per pixel, all 0s = no color
        int rowBytes  = (w + 7) / 8; // 4 bytes per row for 32-wide
        int maskBytes = rowBytes * h; // 128 bytes each
        var andMask   = new byte[maskBytes];
        var xorMask   = new byte[maskBytes];
        for (int i = 0; i < maskBytes; i++) andMask[i] = 0xFF; // all transparent
        // xorMask stays all zeros

        return CreateCursor(nint.Zero, 0, 0, w, h, andMask, xorMask);
    }
}
