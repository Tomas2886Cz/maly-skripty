using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Spigot;

/// <summary>
/// Makes the pictures in docs from the real windows, with made-up speeds.
/// Only Spigot's own windows are drawn, never the desktop behind them.
/// </summary>
static class Shots
{
    [STAThread]
    static void Main(string[] args)
    {
        string folder = Directory.CreateDirectory(args.Length > 0 ? args[0] : "docs").FullName;
        var random = new Random(4);
        var minute = Enumerable.Range(0, SpeedMonitor.HistoryLength).Select(i =>
        {
            double download = i is > 14 and < 44 ? 36e6 * Math.Min(1, (i - 14) / 5.0) : 1.6e6;
            double upload = i > 34 ? 9e6 : 0.7e6;
            return new Speed(download * (0.88 + random.NextDouble() * 0.12) / 8, upload * (0.85 + random.NextDouble() * 0.15) / 8);
        }).ToArray();
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) =>
        {
            var monitor = new SpeedMonitor(minute);
            Taskbar(Path.Combine(folder, "taskbar.png"), monitor.Current);
            var panel = new Panel(monitor);
            TextOptions.SetTextFormattingMode(panel, TextFormattingMode.Ideal); // drawn at twice the size
            panel.Toggle(new Int32Rect(1200, 1032, 102, 48));
            await Task.Delay(1000);
            double w = panel.ActualWidth, h = panel.ActualHeight;
            var visual = new DrawingVisual();
            using (var d = visual.RenderOpen()) d.DrawRectangle(new VisualBrush((Visual)panel.Content) { Stretch = Stretch.None, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, w, h) }, null, new Rect(0, 0, w, h));
            Save(visual, w, h, Path.Combine(folder, "panel.png"));
            app.Shutdown();
        };
        app.Run();
    }

    static void Taskbar(string path, Speed speed)
    {
        // On the colors of a dark and a light taskbar.
        var visual = new DrawingVisual();
        using (var d = visual.RenderOpen())
        {
            d.DrawRoundedRectangle(Theme.Solid(0xFF1C1C1C), null, new Rect(0, 0, 130, 48), 6, 6);
            d.DrawImage(TaskbarReadout.Paint(204, 96, 2, false, speed, true, false, false), new Rect(14, 0, 102, 48));
            d.DrawRoundedRectangle(Theme.Solid(0xFFEEEEEE), null, new Rect(142, 0, 130, 48), 6, 6);
            d.DrawImage(TaskbarReadout.Paint(204, 96, 2, true, speed, true, false, false), new Rect(156, 0, 102, 48));
        }
        Save(visual, 272, 48, path);
    }

    static void Save(Visual visual, double w, double h, string path)
    {
        var bitmap = new RenderTargetBitmap((int)(w * 2), (int)(h * 2), 192, 192, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
        using var file = File.Create(path);
        png.Save(file);
    }
}
