using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using GitDrive.Application;
using Forms = System.Windows.Forms;

namespace GitDrive.Desktop;

internal enum SyncIndicator { Ready, Syncing, Current, Paused, Review, Error, Locked }

internal sealed class DesktopIcons : IDisposable
{
    private readonly Dictionary<SyncIndicator, (Icon Tray, BitmapSource Window)> cache = new();

    public static SyncIndicator ForStatus(SyncStatus status, bool running, bool connected) =>
        status.Review is not null ? SyncIndicator.Review :
        status.IsError ? SyncIndicator.Error :
        !running ? (connected ? SyncIndicator.Paused : SyncIndicator.Ready) :
        status.Category == "Waiting" ? SyncIndicator.Ready :
        status.Result is null ? SyncIndicator.Syncing : SyncIndicator.Current;

    public static (string Text, Color Color) Describe(SyncIndicator state) => state switch
    {
        SyncIndicator.Syncing => ("Synchronizing", Color.FromArgb(0, 89, 190)),
        SyncIndicator.Current => ("Up to date", Color.FromArgb(0, 135, 90)),
        SyncIndicator.Locked => ("Encrypted profile locked", Color.FromArgb(78, 64, 160)),
        SyncIndicator.Paused => ("Sync paused", Color.FromArgb(69, 84, 108)),
        SyncIndicator.Review => ("Paused for review", Color.FromArgb(255, 184, 38)),
        SyncIndicator.Error => ("Sync needs attention", Color.FromArgb(205, 43, 61)),
        _ => ("Ready to connect", Color.FromArgb(139, 154, 175))
    };

    public (Icon Tray, BitmapSource Window) Get(SyncIndicator state)
    {
        if (cache.TryGetValue(state, out var pair)) return pair;
        using var large = Draw(state, 48);
        var source = Imaging.CreateBitmapSourceFromHIcon(large.Handle, System.Windows.Int32Rect.Empty,
            BitmapSizeOptions.FromEmptyOptions());
        source.Freeze();
        return cache[state] = (Draw(state, Forms.SystemInformation.SmallIconSize.Width), source);
    }

    private static Icon Draw(SyncIndicator state, int size)
    {
        var uri = new Uri("pack://application:,,,/Assets/GitDrive.ico", UriKind.Absolute);
        using var stream = System.Windows.Application.GetResourceStream(uri)?.Stream
            ?? throw new InvalidOperationException("The GitDrive icon resource is missing.");
        using var loaded = new Icon(stream, size, size);
        if (state == SyncIndicator.Ready) return (Icon)loaded.Clone();
        using var bitmap = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.DrawIcon(loaded, new Rectangle(0, 0, size, size));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(size / 32f, size / 32f);
            // Keep the Git branch legible at window size and use a larger mark in the tray.
            if (size >= 32)
            {
                g.TranslateTransform(8, 8);
                g.ScaleTransform(0.75f, 0.75f);
            }
            g.FillEllipse(Brushes.White, 10, 10, 22, 22);
            using var fill = new SolidBrush(Describe(state).Color);
            g.FillEllipse(fill, 12, 12, 20, 20);
            using var pen = new Pen(Color.White, 3) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            switch (state)
            {
                case SyncIndicator.Locked:
                    g.DrawArc(pen, 18, 15, 8, 11, 180, 180);
                    g.FillRectangle(Brushes.White, 16, 20, 12, 8);
                    break;
                case SyncIndicator.Current:
                    g.DrawLines(pen, new Point[] { new(16, 22), new(20, 26), new(28, 18) });
                    break;
                case SyncIndicator.Syncing:
                    g.DrawArc(pen, 16, 16, 12, 12, 25, 300);
                    g.FillPolygon(Brushes.White, new Point[] { new(21, 21), new(29, 21), new(29, 14) });
                    break;
                case SyncIndicator.Paused:
                    g.FillRectangle(Brushes.White, 17, 16, 4, 12);
                    g.FillRectangle(Brushes.White, 23, 16, 4, 12);
                    break;
                case SyncIndicator.Review:
                    g.FillRectangle(Brushes.Black, 20, 15, 4, 8);
                    g.FillEllipse(Brushes.Black, 20, 25, 4, 4);
                    break;
                case SyncIndicator.Error:
                    g.DrawLine(pen, 18, 18, 26, 26);
                    g.DrawLine(pen, 18, 26, 26, 18);
                    break;
            }
        }
        var handle = bitmap.GetHicon();
        try { return (Icon)Icon.FromHandle(handle).Clone(); }
        finally { DestroyIcon(handle); }
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);

    public void Dispose()
    {
        foreach (var pair in cache.Values) pair.Tray.Dispose();
        cache.Clear();
    }
}
