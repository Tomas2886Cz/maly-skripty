using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Point = System.Windows.Point;

namespace Freebie;

/// <summary>
/// Makes the pictures in docs from the real program: today's offers, a first-time user's settings, made-up account names.
/// Only Freebie's own windows are drawn, never the desktop behind them.
/// </summary>
static class Shots
{
    [STAThread]
    static void Main(string[] args)
    {
        string folder = Directory.CreateDirectory(args.Length > 0 ? args[0] : "docs").FullName;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        // The Steam offers are real; the pretend library holds the games they belong to.
        var checker = new Checker(null, async country => await Stores.SteamFor(country, [24010]));
        var panel = new Panel(checker);
        TextOptions.SetTextFormattingMode(panel, TextFormattingMode.Ideal); // drawn at twice the size
        app.Startup += async (_, _) =>
        {
            Console.WriteLine($"first start: account '{Settings.SteamAccount}', launcher {Settings.EpicLauncher}, startup {Settings.StartWithWindows}, claimed {Settings.Claimed.Count}");
            await checker.Check();
            Console.WriteLine($"{checker.Unclaimed.Count()} to claim, unseen: {checker.Unclaimed.Any(g => !Settings.Seen.Contains(g.Key))}");
            Icons(Path.Combine(folder, "taskbar.png"));
            panel.Toggle(new Int32Rect(1200, 1032, 50, 48));
            await Task.Delay(4000); // pictures load, the opening movement ends
            var root = (FrameworkElement)panel.Content;
            var visual = new DrawingVisual();
            double w = panel.ActualWidth, h = panel.ActualHeight;
            using (var d = visual.RenderOpen()) d.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.None, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, w, h) }, null, new Rect(0, 0, w, h));
            Save(visual, w, h, Path.Combine(folder, "list.png"));
            panel.Toggle(default);
            var menu = new Menu(panel, checker) { Accounts = () => [new(1, "Alex", 2), new(2, "Living room PC", 1)] };
            nint owner = new WindowInteropHelper(panel).EnsureHandle();
            foreach (var (name, downs) in new[] { ("steam", 3), ("epic", 4) })
            {
                var shot = Task.Run(() => Walk(owner, downs, Path.Combine(folder, $"menu-{name}.png")));
                menu.Open(default);
                await shot;
            }
            app.Shutdown();
        };
        app.Run();
    }

    static void Icons(string path)
    {
        // The three states at twice their size on a dark taskbar's color.
        var visual = new DrawingVisual();
        using (var d = visual.RenderOpen())
        {
            d.DrawRoundedRectangle(Theme.Solid(0xFF1C1C1C), null, new Rect(0, 0, 230, 48), 6, 6);
            int i = 0;
            foreach (var (count, fresh) in new[] { (2, true), (1, false), (0, false) })
                d.DrawImage(TaskbarButton.Paint(100, 96, 2, false, count, fresh, false, false), new Rect(20 + 70 * i++, 0, 50, 48));
        }
        Save(visual, 230, 48, path);
    }

    static void Save(Visual visual, double w, double h, string path)
    {
        var bitmap = new RenderTargetBitmap((int)(w * 2), (int)(h * 2), 192, 192, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
        using var file = File.Create(path);
        png.Save(file);
    }

    static void Walk(nint owner, int downs, string path)
    {
        void Key(int k) { PostMessageW(owner, 0x100, k, 0); Thread.Sleep(250); }
        Thread.Sleep(500);
        for (int i = 0; i < downs; i++) Key(0x28);
        Key(0x27);
        Thread.Sleep(400);
        var found = new List<(nint Window, Rectangle Place)>();
        EnumWindows((w, _) =>
        {
            var name = new StringBuilder(50);
            GetClassNameW(w, name, 50);
            GetWindowThreadProcessId(w, out int process);
            if (name.ToString() == "#32768" && IsWindowVisible(w) && process == GetCurrentProcessId() && GetWindowRect(w, out var r))
                found.Add((w, Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom)));
            return true;
        }, 0);
        if (found.Count > 0)
        {
            var all = found.Select(f => f.Place).Aggregate(Rectangle.Union);
            using var picture = new Bitmap(all.Width, all.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(picture))
                foreach (var (window, place) in found)
                {
                    using var one = new Bitmap(place.Width, place.Height);
                    using (var q = Graphics.FromImage(one)) { nint dc = q.GetHdc(); PrintWindow(window, dc, 2); q.ReleaseHdc(dc); }
                    g.DrawImage(one, place.X - all.X, place.Y - all.Y, place.Width, place.Height);
                }
            picture.Save(path, ImageFormat.Png);
        }
        Console.WriteLine($"{Path.GetFileName(path)}: {found.Count} menu windows");
        for (int i = 0; i < 3; i++) Key(0x1B);
    }

    struct RECT { public int Left, Top, Right, Bottom; }
    delegate bool Each(nint w, nint l);
    [DllImport("user32")] static extern bool EnumWindows(Each each, nint l);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassNameW(nint w, StringBuilder name, int size);
    [DllImport("user32")] static extern bool IsWindowVisible(nint w);
    [DllImport("user32")] static extern bool GetWindowRect(nint w, out RECT r);
    [DllImport("user32")] static extern int GetWindowThreadProcessId(nint w, out int process);
    [DllImport("kernel32")] static extern int GetCurrentProcessId();
    [DllImport("user32")] static extern bool PrintWindow(nint w, nint dc, int flags);
    [DllImport("user32")] static extern bool PostMessageW(nint w, int message, nint wp, nint lp);
}
