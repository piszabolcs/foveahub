using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Navigation;
using GameOverlay.Infrastructure;

namespace GameOverlay.UI;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        VersionText.Text = $"v{AppPaths.Version}";
        // Click outside (deactivation) closes it, like the other dismiss paths (Esc, button).
        Closing += (_, _) => _closing = true;
        Deactivated += (_, _) => { if (!_closing) Close(); };
    }

    private bool _closing;

    private void Close_Click(object sender, RoutedEventArgs e) { if (!_closing) Close(); }

    private void Link_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !_closing) Close();
        base.OnKeyDown(e);
    }
}
