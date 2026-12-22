using System.Windows;
using System.Windows.Input;

namespace GitDrive.Desktop;

// One popup per portable catalog. Each worker keeps its own form and unsaved draft.
internal sealed class OptionsWindow : Window
{
    private bool releasing;
    internal bool Working => Content is ProfileOptions page && page.Profiles.Working;

    internal OptionsWindow()
    {
        Width = 1140;
        Height = 790;
        MinWidth = 860;
        MinHeight = 580;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
        SetResourceReference(FontSizeProperty, "Text14");
        SetResourceReference(ForegroundProperty, "Ink");
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && !Working && !e.Handled) Hide();
        };
        Closing += (_, args) =>
        {
            if (releasing) return;
            args.Cancel = true;
            if (!Working) Hide();
        };
    }

    internal void Release()
    {
        releasing = true;
        Close();
    }
}
