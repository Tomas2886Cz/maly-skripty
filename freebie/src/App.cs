using System.Windows;

namespace Freebie;

public sealed class App : Application
{
    [STAThread]
    static int Main()
    {
        using var single = new Mutex(true, @"Local\Freebie", out bool first);
        if (!first) return 0;
        Settings.FixStartup();
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var checker = new Checker();
        using var button = new TaskbarButton();
        var panel = new Panel(checker);
        var menu = new Menu(panel, checker);
        checker.Changed += () =>
        {
            button.Set(checker.Unclaimed.Count(), checker.Unclaimed.Any(g => !Settings.Seen.Contains(g.Key)));
            panel.Refresh();
        };
        button.Clicked += area => app.Dispatcher.BeginInvoke(() => panel.Toggle(area));
        button.MenuRequested += area => app.Dispatcher.BeginInvoke(() => menu.Open(area));
        panel.QuitRequested += app.Shutdown;
        checker.Start();
        return app.Run();
    }
}
