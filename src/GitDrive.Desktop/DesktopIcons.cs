using System;
using System.Drawing;
using Forms = System.Windows.Forms;

namespace GitDrive.Desktop;

internal static class DesktopIcons
{
    public static Icon LoadTrayIcon()
    {
        var uri = new Uri("pack://application:,,,/Assets/GitDrive.ico", UriKind.Absolute);
        using var stream = System.Windows.Application.GetResourceStream(uri)?.Stream
            ?? throw new InvalidOperationException("The GitDrive icon resource is missing.");
        using var loaded = new Icon(stream, Forms.SystemInformation.SmallIconSize);
        return (Icon)loaded.Clone(); // Own the native icon after closing the embedded-resource stream.
    }
}
