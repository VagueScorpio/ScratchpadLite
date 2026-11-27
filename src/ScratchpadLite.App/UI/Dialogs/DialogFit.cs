using System.Windows;

namespace ScratchpadLite.App.UI.Dialogs;

/// <summary>
/// Keeps a dialog that grows with its contents inside the screen it is shown
/// on (IA-088).
/// </summary>
/// <remarks>
/// <c>RecoveryDialog</c> and <c>UnsavedChanges</c> both size to their content
/// up to a fixed <c>MaxHeight</c> in device-independent pixels, and both set
/// <c>ResizeMode="NoResize"</c>. On a 1366x768 laptop at 150% scaling the work
/// area is about 1024x500 DIP, which is below both of their maxima - so with
/// enough recovered documents or enough modified tabs the button row, docked
/// to the bottom, could sit off the bottom of the screen. On the two dialogs
/// where the buttons matter most: restore my work, and do not lose my work.
/// <para>
/// <see cref="SystemParameters.WorkArea"/> is in DIPs already and excludes the
/// taskbar, which is what this needs. It is read per dialog rather than once,
/// because a laptop can be docked to a different screen between two of them.
/// </para>
/// <para>
/// Not fixed by allowing resizing: a dialog the user has to resize before
/// they can reach its buttons is the same problem with an extra step.
/// </para>
/// </remarks>
internal static class DialogFit
{
    /// <summary>
    /// Room left for the window's own chrome - title bar and borders - which
    /// <see cref="FrameworkElement.MaxHeight"/> does not cover.
    /// </summary>
    private const double Chrome = 48;

    /// <summary>
    /// Lowers <paramref name="window"/>'s <see cref="FrameworkElement.MaxHeight"/>
    /// to what the current work area allows, and leaves it alone when the
    /// screen is big enough.
    /// </summary>
    internal static void ToWorkArea(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);

        var available = SystemParameters.WorkArea.Height - Chrome;

        // A work area this program cannot believe - a zero from a display
        // being reconfigured, say - is not a reason to make the dialog
        // unusable in the other direction.
        if (available < 200)
        {
            return;
        }

        if (window.MaxHeight > available)
        {
            window.MaxHeight = available;
        }
    }
}
