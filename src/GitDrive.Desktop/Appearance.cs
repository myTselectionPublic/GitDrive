using System;
using System.Windows;
using System.Windows.Media;
using GitDrive.Infrastructure;

namespace GitDrive.Desktop;

internal static class Appearance
{
    private static DashboardSettings current = new();
    private static bool listening;
    private static readonly (string Key, string Light, string Dark)[] Palette =
    [
        ("Ink", "#172B43", "#E6EDF8"), ("Muted", "#627489", "#B0C0D6"),
        ("Paper", "#FFFFFF", "#1D2D40"), ("CanvasBrush", "#F4F7FB", "#101B2A"),
        ("Input", "#FAFCFE", "#152337"), ("Tile", "#EDF2F8", "#30445C"),
        ("Tint", "#E5EFFF", "#213C5D"), ("Line", "#D6E2F2", "#3B516C"),
        ("Link", "#2059AD", "#94C5FF"), ("Subtle", "#355376", "#CAE1FF"),
        ("Warn", "#8C4B36", "#FFC8B0"), ("WarnFill", "#F7E5DF", "#542B26")
    ];

    internal static void Apply(DashboardSettings settings)
    {
        current = settings;
        if (!listening)
        {
            listening = true;
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, _) =>
            {
                if (current.Theme == "Windows")
                    System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => Apply(current));
            };
        }
        var dark = settings.Theme == "Dark";
        if (settings.Theme == "Windows")
        {
            try
            {
                dark = Microsoft.Win32.Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "AppsUseLightTheme", 1) is 0;
            }
            catch (Exception) { dark = false; }
        }
        var resources = System.Windows.Application.Current.Resources;
        foreach (var color in Palette)
            resources[color.Key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? color.Dark : color.Light));
        for (int i = 9; i <= 42; i++) resources["Text" + i] = i * settings.Scale / 100d;
    }
}
