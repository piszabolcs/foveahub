using FoveaHub.Startup;

namespace FoveaHub;

public static class Program
{
    /// <summary>The crash watcher runs before any WPF type is touched, so it stays a few MB.</summary>
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length >= 2 && args[0] == Watchdog.Switch) return Watchdog.Run(args[1], args[2..]);

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}