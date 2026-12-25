using System.Windows;
using System.Windows.Threading;

namespace Spigot;

public sealed class App : Application
{
    [STAThread]
    static int Main()
    {
        using var single = new Mutex(true, @"Local\Spigot", out bool first);
        if (!first) return 0;
        Settings.FixStartup();
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        using var monitor = new SpeedMonitor();
        using var readout = new TaskbarReadout(monitor);
        var panel = new Panel(monitor);
        readout.Clicked += area => app.Dispatcher.BeginInvoke(() => panel.Toggle(area));
        monitor.Updated += () => app.Dispatcher.BeginInvoke(DispatcherPriority.Background, panel.Refresh);
        panel.UnitChanged += readout.Redraw;
        panel.QuitRequested += app.Shutdown;
        return app.Run();
    }
}
