using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Spigot;

/// <summary>The last minute of both speeds on one scale, with a reading under the pointer.</summary>
sealed class SpeedGraph : FrameworkElement
{
    const double Top = 20, Bottom = 18;
    Speed[] data = [];
    int? pointed; // seconds before now, so it stays put while the line moves

    public void Update(Speed[] history) { data = history; InvalidateVisual(); }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        double x = e.GetPosition(this).X;
        int back = (int)Math.Round((1 - x / ActualWidth) * (SpeedMonitor.HistoryLength - 1));
        pointed = Math.Max(0, Math.Min(back, SpeedMonitor.HistoryLength - 1));
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e) { pointed = null; InvalidateVisual(); }

    /// <summary>The next 1, 2 or 5 step, so the scale does not twitch with every sample.</summary>
    static double Ceiling(double v)
    {
        double step = Math.Pow(10, Math.Floor(Math.Log10(v)));
        foreach (int m in new[] { 1, 2, 5 }) if (v <= m * step * 1.0001) return m * step;
        return 10 * step;
    }

    protected override void OnRender(DrawingContext d)
    {
        double w = ActualWidth, bottom = ActualHeight - Bottom, plot = bottom - Top;
        d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight));
        double top = Ceiling(Math.Max(Settings.Megabytes ? 0.1 : 1, data.Select(s => Settings.ToUnit(Math.Max(s.Down, s.Up))).DefaultIfEmpty().Max()));
        Point At(int i, double bytes) => new(w - (data.Length - 1 - i) * w / (SpeedMonitor.HistoryLength - 1), bottom - Settings.ToUnit(bytes) / top * plot);

        var grid = new Pen(Theme.Line, 1);
        foreach (double part in new[] { 0, 0.5, 1 })
        {
            double y = Math.Round(bottom - part * plot) + 0.5;
            d.DrawLine(grid, new(0, y), new(w, y));
        }

        Series(false, Theme.Up);
        Series(true, Theme.Down);

        if (pointed is int ago && ago < data.Length)
        {
            int p = data.Length - 1 - ago;
            var s = data[p];
            double x = At(p, 0).X;
            d.DrawLine(new Pen(Theme.Soft, 1), new(x, Top), new(x, bottom));
            foreach (var (bytes, color) in new[] { (s.Up, Theme.UpBrush), (s.Down, Theme.DownBrush) })
                d.DrawEllipse(color, new Pen(Theme.Surface, 2), At(p, bytes), 5, 5);
            Label($"{(ago == 0 ? "Now" : $"{ago} s ago")}:  \u2193 {Settings.Number(s.Down)}   \u2191 {Settings.Number(s.Up)} {Settings.Unit}", 0, 0, Theme.Ink);
        }
        else Label($"{top.ToString("0.#", CultureInfo.CurrentCulture)} {Settings.Unit}", 0, 0, Theme.Soft);
        Label("60 s ago", 0, bottom + 3, Theme.Soft);
        Label("Now", w, bottom + 3, Theme.Soft, true);

        void Series(bool down, Color color)
        {
            if (data.Length < 2) return;
            var line = new StreamGeometry();
            using (var g = line.Open())
                for (int i = 0; i < data.Length; i++)
                {
                    var at = At(i, down ? data[i].Down : data[i].Up);
                    if (i == 0) g.BeginFigure(at, false, false);
                    else g.LineTo(at, true, true);
                }
            d.DrawGeometry(null, new Pen(new SolidColorBrush(color), 2) { LineJoin = PenLineJoin.Round }, line);
        }

        void Label(string text, double x, double y, Brush brush, bool right = false)
        {
            var t = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Theme.Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                11.5, brush, null, TextOptions.GetTextFormattingMode(this), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            d.DrawText(t, new(right ? x - t.Width : x, y));
        }
    }
}
