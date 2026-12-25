using System.Windows;
using System.Windows.Media;

namespace Freebie;

static class Theme
{
    public static readonly FontFamily Font = new("Segoe UI Variable Text, Segoe UI");

    public static SolidColorBrush Solid(uint argb)
    {
        var b = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        b.Freeze();
        return b;
    }

    public static readonly SolidColorBrush Surface = Solid(0xFF1B1C1F), Edge = Solid(0xFF35373C), Raised = Solid(0xFF26282C),
        Ink = Solid(0xFFF3F4F6), Soft = Solid(0xFFA9ADB5), Line = Solid(0xFF2C2E33), Accent = Solid(0xFF3FA66B), Warn = Solid(0xFFE0A04A);

    public static readonly Color AccentOnDark = Color.FromRgb(0x62, 0xD3, 0x94), AccentOnLight = Color.FromRgb(0x1E, 0x7F, 0x4B);

    /// <summary>An 18-unit wrapped present, outlined, with its middle at a point.</summary>
    public static void Gift(DrawingContext d, Point c, Color color, double opacity)
    {
        var brush = new SolidColorBrush(color) { Opacity = opacity };
        var pen = new Pen(brush, 1.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        d.PushTransform(new TranslateTransform(c.X, c.Y));
        d.DrawRoundedRectangle(null, pen, new Rect(-8, -3.5, 16, 4), 1, 1);
        d.DrawGeometry(null, pen, Geometry.Parse("M-6.5,0.5 V7 A1,1 0 0 0 -5.5,8 H5.5 A1,1 0 0 0 6.5,7 V0.5 M0,-3.5 V8 M0,-3.5 C-1,-7 -3,-8.5 -4.6,-7.6 C-6.4,-6.5 -5,-3.5 -3,-3.5 M0,-3.5 C1,-7 3,-8.5 4.6,-7.6 C6.4,-6.5 5,-3.5 3,-3.5"));
        d.Pop();
    }
}
