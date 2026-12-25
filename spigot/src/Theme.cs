using System.Windows;
using System.Windows.Media;

namespace Spigot;

static class Theme
{
    public static readonly FontFamily Font = new("Segoe UI Variable Text, Segoe UI");
    public static readonly FontFamily Display = new("Segoe UI Variable Display, Segoe UI");
    // Checked for contrast and color-blind separation against the panel surface.
    public static readonly Color Down = Color.FromRgb(0x2E, 0x93, 0xD6), Up = Color.FromRgb(0xC9, 0x77, 0x2E);

    // Brighter steps of the same two hues, for the small arrows on a dark taskbar.
    public static readonly Color DownOnBar = Color.FromRgb(0x5C, 0xB8, 0xF2), UpOnBar = Color.FromRgb(0xF0, 0x9A, 0x4E);

    public static SolidColorBrush Solid(uint argb)
    {
        var b = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        b.Freeze();
        return b;
    }

    public static readonly SolidColorBrush Surface = Solid(0xFF1B1C1F), Edge = Solid(0xFF35373C), Raised = Solid(0xFF26282C),
        Lifted = Solid(0xFF3A3D43), Ink = Solid(0xFFF3F4F6), Soft = Solid(0xFFA9ADB5), Line = Solid(0xFF2C2E33);
    public static readonly SolidColorBrush DownBrush = Solid(0xFF2E93D6), UpBrush = Solid(0xFFC9772E);

    /// <summary>A 9-unit arrow centered on a point.</summary>
    public static void Arrow(DrawingContext d, Point c, bool down, Color color, double thickness)
    {
        var pen = new Pen(new SolidColorBrush(color), thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        double s = down ? 1 : -1;
        var g = new StreamGeometry();
        using (var x = g.Open())
        {
            x.BeginFigure(new(c.X, c.Y - 4.5 * s), false, false);
            x.LineTo(new(c.X, c.Y + 4.5 * s), true, false);
            x.BeginFigure(new(c.X - 3.5, c.Y + 1 * s), false, false);
            x.LineTo(new(c.X, c.Y + 4.5 * s), true, true);
            x.LineTo(new(c.X + 3.5, c.Y + 1 * s), true, true);
        }
        d.DrawGeometry(null, pen, g);
    }
}

sealed class ArrowIcon : FrameworkElement
{
    public bool Down { get; init; }
    public ArrowIcon() { Width = 12; Height = 14; }
    protected override void OnRender(DrawingContext d) => Theme.Arrow(d, new(6, 7), Down, Down ? Theme.Down : Theme.Up, 1.8);
}
