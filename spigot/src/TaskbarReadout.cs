using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Spigot;

/// <summary>
/// The two speeds, drawn inside the taskbar just left of the systray.
/// It is a child window of the taskbar, so it hides with it behind full-screen games.
/// Windows ties the taskbar's input to this window's thread, so the thread does nothing slow.
/// </summary>
public sealed class TaskbarReadout : IDisposable
{
    const int WidthUnits = 102, HeightUnits = 44, Gap = 4;

    readonly SpeedMonitor monitor;
    readonly Thread thread;
    readonly ManualResetEventSlim started = new();
    readonly WndProc proc; // kept alive for Windows
    Dispatcher dispatcher = null!;
    DispatcherTimer place = null!;
    nint window, taskbar;
    RECT area; // on screen
    bool hover, pressed, light;
    double scale = 1;
    int checks;

    /// <summary>Raised on the readout's thread with its place on screen, in pixels.</summary>
    public event Action<Int32Rect>? Clicked;
    public Int32Rect Area => new(area.Left, area.Top, area.Right - area.Left, area.Bottom - area.Top);

    public TaskbarReadout(SpeedMonitor monitor)
    {
        this.monitor = monitor;
        proc = Handle;
        thread = new Thread(Run) { IsBackground = true, Name = "Taskbar readout" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        started.Wait();
        monitor.Updated += Redraw;
    }

    public void Redraw() => dispatcher.BeginInvoke(DispatcherPriority.Normal, Draw);

    void Run()
    {
        dispatcher = Dispatcher.CurrentDispatcher;
        var c = new WNDCLASS { Proc = Marshal.GetFunctionPointerForDelegate(proc), Class = "SpigotReadout", Cursor = LoadCursorW(0, 32512) };
        RegisterClassW(ref c);
        light = LightTaskbar();
        place = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Normal, (_, _) => Place(), dispatcher);
        Place();
        started.Set();
        Dispatcher.Run();
    }

    /// <summary>Follows the systray as icons come and go, and comes back after Explorer restarts.</summary>
    void Place()
    {
        nint bar = FindWindowW("Shell_TrayWnd", null);
        nint tray = bar == 0 ? 0 : FindWindowExW(bar, 0, "TrayNotifyWnd", null);
        if (tray == 0) return;
        if (window == 0 || !IsWindow(window) || bar != taskbar)
        {
            if (window != 0 && IsWindow(window)) DestroyWindow(window);
            const int layered = 0x80000, noActivate = 0x8000000, tool = 0x80, child = 0x40000000, clip = 0x4000000;
            window = CreateWindowExW(layered | noActivate | tool, "SpigotReadout", "Network speed", unchecked((int)0x80000000), 0, 0, 1, 1, 0, 0, 0, 0);
            SetWindowLongPtrW(window, -16, child | clip);
            SetParent(window, bar);
            taskbar = bar;
            area = default;
        }
        GetWindowRect(bar, out var b);
        GetWindowRect(tray, out var t);
        scale = GetDpiForWindow(bar) / 96.0;
        int width = (int)Math.Round(WidthUnits * scale), gap = (int)Math.Round(Gap * scale);
        bool upright = b.Bottom - b.Top > b.Right - b.Left; // Windows 10 allows the taskbar at the side
        var next = upright
            ? new RECT { Left = b.Left, Top = t.Top - gap - (int)Math.Round(HeightUnits * scale), Right = b.Right, Bottom = t.Top - gap }
            : new RECT { Left = t.Left - gap - width, Top = b.Top, Right = t.Left - gap, Bottom = b.Bottom };
        // Other meters put their windows in the taskbar the same way. Stay clear of them.
        var others = Others(bar);
        for (int i = 0; i < others.Count; i++)
        {
            int hit = others.FindIndex(o => o.Left < next.Right && next.Left < o.Right && o.Top < next.Bottom && next.Top < o.Bottom);
            if (hit < 0) break;
            var o = others[hit];
            if (upright) { int h = next.Bottom - next.Top; next.Bottom = o.Top - gap; next.Top = next.Bottom - h; }
            else { next.Right = o.Left - gap; next.Left = next.Right - width; }
        }
        bool themeChanged = false;
        if (++checks % 8 == 0 && LightTaskbar() != light) { light = !light; themeChanged = true; }
        if (next.Equals(area) && !themeChanged) return;
        area = next;
        SetWindowPos(window, 0, next.Left - b.Left, next.Top - b.Top, next.Right - next.Left, next.Bottom - next.Top, 0x10 | 0x40); // no activate, show
        Draw();
    }

    List<RECT> Others(nint bar)
    {
        GetWindowThreadProcessId(bar, out int explorer);
        var found = new List<RECT>();
        for (nint w = 0; (w = FindWindowExW(bar, w, null, null)) != 0;)
        {
            GetWindowThreadProcessId(w, out int process);
            if (w == window || process == explorer || !IsWindowVisible(w) || !GetWindowRect(w, out var r) || r.Right <= r.Left || r.Bottom <= r.Top) continue;
            var name = new StringBuilder(50);
            GetClassNameW(w, name, name.Capacity);
            // Freebie already makes room for this window. If both did, they would keep swapping places.
            if (name.ToString() != "FreebieButton") found.Add(r);
        }
        return found;
    }

    static bool LightTaskbar() => Registry.GetValue(
        @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0) is 1;

    void Draw()
    {
        int w = area.Right - area.Left, h = area.Bottom - area.Top;
        if (window == 0 || w <= 0 || h <= 0) return;
        Show(Paint(w, h, scale, light, monitor.Current, monitor.Connected, hover, pressed), w, h);
    }

    public static BitmapSource Paint(int w, int h, double scale, bool light, Speed speed, bool connected, bool hover, bool pressed)
    {
        double wide = w / scale;
        var visual = new DrawingVisual();
        TextOptions.SetTextFormattingMode(visual, TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(visual, TextRenderingMode.Grayscale);
        using (var d = visual.RenderOpen())
        {
            d.PushTransform(new ScaleTransform(scale, scale));
            double height = h / scale;
            var ink = light ? Colors.Black : Colors.White;
            // Barely visible, but it makes the whole block clickable instead of only the letters.
            d.DrawRectangle(Brush(ink, 0.005), null, new Rect(0, 0, wide, height));
            if (hover) d.DrawRoundedRectangle(Brush(ink, pressed ? 0.05 : 0.08), null, new Rect(0, 4, wide, height - 8), 4, 4);
            Row(d, Math.Floor(height / 2) - 8, wide, speed.Up, false, connected, ink, scale);
            Row(d, Math.Floor(height / 2) + 9, wide, speed.Down, true, connected, ink, scale);
        }
        var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        return bitmap;
    }

    static void Row(DrawingContext d, double middle, double wide, double speed, bool down, bool connected, Color ink, double scale)
    {
        bool light = ink == Colors.Black;
        // A taskbar at the side is too narrow for the unit.
        bool narrow = wide < WidthUnits - 1;
        double left = narrow ? wide / 2 - 16 : 16;
        Theme.Arrow(d, new Point(left, middle), down, light ? down ? Theme.Down : Theme.Up : down ? Theme.DownOnBar : Theme.UpOnBar, 1.7);
        var number = Text(connected ? Settings.Number(speed) : "\u2013", 12.5, FontWeights.SemiBold, Brush(ink, light ? 0.9 : 1), scale);
        d.DrawText(number, new Point(Math.Round(left + (narrow ? 34 : 42) - number.Width), middle + 4 - number.Baseline));
        if (narrow) return;
        var unit = Text(Settings.Unit, 11, FontWeights.Normal, Brush(ink, light ? 0.62 : 0.68), scale);
        d.DrawText(unit, new Point(62, middle + 4 - unit.Baseline));
    }

    static FormattedText Text(string s, double size, FontWeight weight, Brush brush, double scale)
    {
        var t = new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(Theme.Font, FontStyles.Normal, weight, FontStretches.Normal), size, brush, null, TextFormattingMode.Display, scale);
        return t;
    }

    static SolidColorBrush Brush(Color c, double opacity)
    {
        var b = new SolidColorBrush(c) { Opacity = opacity };
        b.Freeze();
        return b;
    }

    void Show(BitmapSource bitmap, int w, int h)
    {
        nint screen = GetDC(0), memory = CreateCompatibleDC(screen);
        var info = new BITMAPINFO { Size = 40, Width = w, Height = -h, Planes = 1, Bits = 32 };
        nint dib = CreateDIBSection(memory, ref info, 0, out nint pixels, 0, 0);
        nint before = SelectObject(memory, dib);
        try
        {
            bitmap.CopyPixels(Int32Rect.Empty, pixels, w * h * 4, w * 4);
            var size = new POINT { X = w, Y = h };
            var origin = default(POINT);
            var blend = new BLEND { Alpha = 255, Format = 1 };
            UpdateLayeredWindow(window, screen, 0, ref size, memory, ref origin, 0, ref blend, 2);
        }
        finally
        {
            SelectObject(memory, before);
            DeleteObject(dib);
            DeleteDC(memory);
            ReleaseDC(0, screen);
        }
    }

    nint Handle(nint w, uint message, nint wParam, nint lParam)
    {
        switch (message)
        {
            case 0x21: return 3; // mouse activate: keep focus where it is
            case 0x200: // move
                if (!hover)
                {
                    hover = true;
                    var track = new TRACK { Size = Marshal.SizeOf<TRACK>(), Flags = 2, Window = w };
                    TrackMouseEvent(ref track);
                    Draw();
                }
                return 0;
            case 0x2A3: hover = pressed = false; Draw(); return 0; // leave
            case 0x201 or 0x204: pressed = true; Draw(); return 0;
            case 0x202 or 0x205:
                if (pressed) Clicked?.Invoke(Area);
                pressed = false;
                Draw();
                return 0;
            case 0x82: if (w == window) window = 0; break; // destroyed with the taskbar
        }
        return DefWindowProcW(w, message, wParam, lParam);
    }

    public void Dispose()
    {
        monitor.Updated -= Redraw;
        dispatcher.Invoke(() => { place.Stop(); if (window != 0) DestroyWindow(window); });
        dispatcher.InvokeShutdown();
        thread.Join(1000);
    }

    delegate nint WndProc(nint window, uint message, nint wParam, nint lParam);
    record struct RECT { public int Left, Top, Right, Bottom; }
    struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
    struct TRACK { public int Size, Flags; public nint Window; public int Time; }
    struct BITMAPINFO { public int Size, Width, Height; public short Planes, Bits; public int Compression, ImageSize, X, Y, Used, Important, Color; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WNDCLASS { public uint Style; public nint Proc; public int ClassExtra, WindowExtra; public nint Instance, Icon, Cursor, Background; public string? Menu; public string Class; }

    [DllImport("user32", CharSet = CharSet.Unicode)] static extern ushort RegisterClassW(ref WNDCLASS c);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint CreateWindowExW(int ex, string cls, string name, int style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint FindWindowW(string cls, string? name);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint FindWindowExW(nint parent, nint after, string? cls, string? name);
    [DllImport("user32")] static extern nint DefWindowProcW(nint w, uint m, nint wp, nint lp);
    [DllImport("user32")] static extern nint LoadCursorW(nint instance, nint name);
    [DllImport("user32")] static extern nint SetWindowLongPtrW(nint w, int index, nint value);
    [DllImport("user32")] static extern nint SetParent(nint w, nint parent);
    [DllImport("user32")] static extern bool SetWindowPos(nint w, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32")] static extern bool GetWindowRect(nint w, out RECT r);
    [DllImport("user32")] static extern bool IsWindow(nint w);
    [DllImport("user32")] static extern bool IsWindowVisible(nint w);
    [DllImport("user32")] static extern int GetWindowThreadProcessId(nint w, out int process);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassNameW(nint w, StringBuilder name, int size);
    [DllImport("user32")] static extern bool DestroyWindow(nint w);
    [DllImport("user32")] static extern uint GetDpiForWindow(nint w);
    [DllImport("user32")] static extern bool TrackMouseEvent(ref TRACK t);
    [DllImport("user32")] static extern nint GetDC(nint w);
    [DllImport("user32")] static extern int ReleaseDC(nint w, nint dc);
    [DllImport("user32")] static extern bool UpdateLayeredWindow(nint w, nint screen, nint position, ref POINT size, nint source, ref POINT origin, int key, ref BLEND blend, int flags);
    [DllImport("gdi32")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] static extern bool DeleteDC(nint dc);
    [DllImport("gdi32")] static extern nint SelectObject(nint dc, nint o);
    [DllImport("gdi32")] static extern bool DeleteObject(nint o);
    [DllImport("gdi32")] static extern nint CreateDIBSection(nint dc, ref BITMAPINFO info, uint usage, out nint bits, nint section, uint offset);
}
