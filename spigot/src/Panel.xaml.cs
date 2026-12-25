using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Spigot;

public partial class Panel : Window
{
    readonly SpeedMonitor monitor;
    long hiddenAt;

    public event Action? UnitChanged, QuitRequested;

    public Panel(SpeedMonitor monitor)
    {
        this.monitor = monitor;
        InitializeComponent();
        (Settings.Megabytes ? Bytes : Bits).IsChecked = true;
        Bits.Checked += (_, _) => SetUnit(false);
        Bytes.Checked += (_, _) => SetUnit(true);
        Internet.IsChecked = monitor.InternetOnly;
        // Checked and Unchecked rather than Click, so screen readers can flip these too.
        Internet.Checked += (_, _) => SetInternetOnly(true);
        Internet.Unchecked += (_, _) => SetInternetOnly(false);
        Startup.Checked += (_, _) => SetStartup(true);
        Startup.Unchecked += (_, _) => SetStartup(false);
        Quit.Click += (_, _) => QuitRequested?.Invoke();
        Deactivated += (_, _) => Dismiss();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Dismiss(); };
        Closing += (_, e) => { e.Cancel = true; Dismiss(); };
    }

    void SetUnit(bool megabytes)
    {
        Settings.Megabytes = megabytes;
        Refresh();
        UnitChanged?.Invoke();
    }

    void SetInternetOnly(bool on) => Settings.InternetOnly = monitor.InternetOnly = on;

    static void SetStartup(bool on)
    {
        if (Settings.StartWithWindows != on) Settings.StartWithWindows = on;
    }

    void Dismiss()
    {
        if (!IsVisible) return;
        hiddenAt = Stopwatch.GetTimestamp();
        Hide();
    }

    /// <summary>Opens above the readout, or closes when already open.</summary>
    public void Toggle(Int32Rect readout)
    {
        // Pressing the readout already closed the panel by taking focus away; do not reopen it.
        if (IsVisible || hiddenAt != 0 && Stopwatch.GetTimestamp() - hiddenAt < Stopwatch.Frequency * 3 / 10) { Dismiss(); return; }
        Startup.IsChecked = Settings.StartWithWindows;
        Internet.IsEnabled = InternetMeter.Available;
        Root.Opacity = 0;
        Show();
        Refresh();
        UpdateLayout();
        var handle = new WindowInteropHelper(this).Handle;
        Place(handle, readout);
        SetForegroundWindow(handle);
        Activate();
        if (SystemParameters.ClientAreaAnimation)
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            Slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
            Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)));
        }
        else
        {
            Root.BeginAnimation(OpacityProperty, null);
            Root.Opacity = 1;
        }
    }

    void Place(nint handle, Int32Rect readout)
    {
        GetWindowRect(handle, out var r);
        int w = r.Right - r.Left, h = r.Bottom - r.Top;
        var info = new MONITOR { Size = Marshal.SizeOf<MONITOR>() };
        GetMonitorInfoW(MonitorFromRect(new RECT { Left = readout.X, Top = readout.Y, Right = readout.X + readout.Width, Bottom = readout.Y + readout.Height }, 2), ref info);
        // The window has a see-through margin for its shadow, which may hang over the edge of the free area.
        int margin = (int)(16 * VisualTreeHelper.GetDpi(this).DpiScaleX);
        bool top = readout.Y < (info.Whole.Top + info.Whole.Bottom) / 2 && readout.Width > readout.Height;
        int x = readout.X + readout.Width / 2 - w / 2, y = top ? readout.Y + readout.Height - margin / 2 : readout.Y - h + margin / 2;
        x = Math.Max(info.Free.Left - margin, Math.Min(x, info.Free.Right + margin - w));
        y = Math.Max(info.Free.Top - margin, y);
        SetWindowPos(handle, 0, x, y, 0, 0, 0x1 | 0x4 | 0x10);
    }

    public void Refresh()
    {
        if (!IsVisible) return;
        InternetHint.Text = !Internet.IsEnabled ? "Needs the free Npcap driver from npcap.com"
            : monitor.CountingAll ? "Not possible here, so everything is counted"
            : "Leaves out traffic inside your home network";
        var s = monitor.Current;
        DownNumber.Text = monitor.Connected ? Settings.Number(s.Down) : "\u2013";
        UpNumber.Text = monitor.Connected ? Settings.Number(s.Up) : "\u2013";
        DownUnit.Text = UpUnit.Text = " " + Settings.Unit;
        Graph.Update(monitor.History());
    }

    struct RECT { public int Left, Top, Right, Bottom; }
    struct MONITOR { public int Size; public RECT Whole, Free; public int Flags; }
    [DllImport("user32")] static extern nint MonitorFromRect(in RECT r, int flags);
    [DllImport("user32")] static extern bool GetMonitorInfoW(nint monitor, ref MONITOR info);
    [DllImport("user32")] static extern bool GetWindowRect(nint w, out RECT r);
    [DllImport("user32")] static extern bool SetWindowPos(nint w, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32")] static extern bool SetForegroundWindow(nint w);
}
