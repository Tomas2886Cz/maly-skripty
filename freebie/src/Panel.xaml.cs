using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Freebie;

public partial class Panel : Window
{
    readonly Checker checker;
    readonly Dictionary<string, ImageSource> images = [];
    Int32Rect anchor;
    readonly Stopwatch hidden = new();

    public event Action? QuitRequested;

    public Panel(Checker checker)
    {
        this.checker = checker;
        InitializeComponent();
        Again.Click += (_, _) => _ = checker.Check();
        // Checked and Unchecked rather than Click, so screen readers can flip it too.
        Startup.Checked += (_, _) => SetStartup(true);
        Startup.Unchecked += (_, _) => SetStartup(false);
        Quit.Click += (_, _) => QuitRequested?.Invoke();
        Deactivated += (_, _) => Dismiss();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Dismiss(); };
        Closing += (_, e) => { e.Cancel = true; Dismiss(); };
        SizeChanged += (_, _) => Place();
    }

    static void SetStartup(bool on)
    {
        if (Settings.StartWithWindows != on) Settings.StartWithWindows = on;
    }

    void Dismiss()
    {
        if (!IsVisible) return;
        hidden.Restart();
        Hide();
    }

    /// <summary>Opens above the taskbar button, or closes when already open.</summary>
    public void Toggle(Int32Rect button)
    {
        // Pressing the button already closed the panel by taking focus away; do not reopen it.
        if (IsVisible || hidden.IsRunning && hidden.ElapsedMilliseconds < 300) { Dismiss(); return; }
        anchor = button;
        Startup.IsChecked = Settings.StartWithWindows;
        Root.Opacity = 0;
        Show();
        Refresh();
        UpdateLayout();
        Place();
        var handle = new WindowInteropHelper(this).Handle;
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

    void Place()
    {
        if (!IsVisible) return;
        var handle = new WindowInteropHelper(this).Handle;
        GetWindowRect(handle, out var r);
        int w = r.Right - r.Left, h = r.Bottom - r.Top;
        var info = new MONITOR { Size = Marshal.SizeOf<MONITOR>() };
        GetMonitorInfoW(MonitorFromRect(new RECT { Left = anchor.X, Top = anchor.Y, Right = anchor.X + anchor.Width, Bottom = anchor.Y + anchor.Height }, 2), ref info);
        // The window has a see-through margin for its shadow, which may hang over the edge of the free area.
        int margin = (int)(16 * VisualTreeHelper.GetDpi(this).DpiScaleX);
        bool top = anchor.Y < (info.Whole.Top + info.Whole.Bottom) / 2 && anchor.Width > anchor.Height;
        int x = anchor.X + anchor.Width / 2 - w / 2, y = top ? anchor.Y + anchor.Height - margin / 2 : anchor.Y - h + margin / 2;
        x = Math.Max(info.Free.Left - margin, Math.Min(x, info.Free.Right + margin - w));
        y = Math.Max(info.Free.Top - margin, y);
        SetWindowPos(handle, 0, x, y, 0, 0, 0x1 | 0x4 | 0x10);
    }

    public void Refresh()
    {
        if (!IsVisible) return;
        var now = checker.Current.ToList();
        var coming = checker.Coming.ToList();
        Games.ItemsSource = now.Select(g => new Row(g, this)).ToList();
        ComingGames.ItemsSource = coming.Select(g => new
        {
            Title = g.Title.StartsWith("Mystery Game", StringComparison.OrdinalIgnoreCase) ? "Mystery game on Epic" : $"{g.Title} on {g.Store}",
            When = Moment(g.Starts!.Value),
        }).ToList();
        ComingBlock.Visibility = coming.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        var failing = checker.Failing.ToList();
        var empty = new[] { "Epic", "Steam" }.Where(s => now.All(g => g.Store != s) && failing.All(f => f.Name != s)).ToList();
        Nothing.Text = checker.LastGood == null && failing.Count == 0 ? "Looking for games\u2026"
            : empty.Count > 0 ? $"No games to claim on {string.Join(" or ", empty)} right now." : "";
        Nothing.Visibility = Nothing.Text == "" ? Visibility.Collapsed : Visibility.Visible;

        Again.IsEnabled = !checker.Busy;
        Status.Foreground = failing.Count > 0 && !checker.Busy ? Theme.Warn : Theme.Soft;
        Status.Text = checker.Busy ? "Checking\u2026"
            : failing.Count > 0 ? $"Could not reach {string.Join(" or ", failing.Select(f => f.Name))}. Trying again in a few minutes."
            : Stores.LibraryUnread ? "Could not read your Steam library, so DLCs are not listed."
            : checker.LastGood is { } t ? $"Checked {Moment(t)}" : "";

        // Seeing the list is what turns the taskbar icon from green to white.
        bool added = false;
        foreach (var g in now) added |= Settings.Seen.Add(g.Key);
        if (added)
        {
            Settings.Save();
            Dispatcher.BeginInvoke(checker.Announce);
        }
    }

    void OpenGame(object sender, RoutedEventArgs e)
    {
        var g = ((Row)((FrameworkElement)sender).DataContext).Game;
        // The Steam app is already signed in, so claiming there takes one click.
        string target = g.Store == "Steam" && Settings.HasSteam ? "steam://openurl/" + g.Url
            : g.Store == "Epic" && Settings.EpicLauncher && Settings.HasEpicLauncher ? g.Url.Replace("https://store.epicgames.com/en-US/", "com.epicgames.launcher://store/")
            : g.Url;
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Win32Exception) { Status.Text = "Windows could not open the store page."; return; }
        Dismiss();
    }

    static string Moment(DateTimeOffset when)
    {
        var t = when.LocalDateTime;
        int days = (t.Date - DateTime.Today).Days;
        string day = days switch { 0 => "today", 1 => "tomorrow", -1 => "yesterday", _ => t.ToString("ddd d MMM", CultureInfo.InvariantCulture) };
        return $"{day} {t:t}";
    }

    sealed class Row : INotifyPropertyChanged
    {
        readonly Panel panel;
        public Giveaway Game { get; }
        public event PropertyChangedEventHandler? PropertyChanged;

        public Row(Giveaway game, Panel panel)
        {
            Game = game;
            this.panel = panel;
            if (game.Image != null && !panel.images.ContainsKey(game.Image)) _ = Load(game.Image);
        }

        public string Title => Game.Title;
        public string When => (Game.Parent == 0 ? Game.Store : $"Steam DLC for {Game.ParentTitle ?? "a game you own"}") + (Game.Ends is { } e ? $", until {Moment(e)}" : ", for a limited time");
        public string OpenLabel => $"Open {Title} on {Game.Store}";
        public string TickLabel => $"Got {Title}";
        public ImageSource? Image => Game.Image != null ? panel.images.TryGetValue(Game.Image, out var i) ? i : null : null;
        public double ImageOpacity => Claimed ? 0.45 : 1;
        public Brush Ink => Claimed ? Theme.Soft : Theme.Ink;

        public bool Claimed
        {
            get => Settings.Claimed.Contains(Game.Key);
            set
            {
                if (value ? !Settings.Claimed.Add(Game.Key) : !Settings.Claimed.Remove(Game.Key)) return;
                Settings.Save();
                PropertyChanged?.Invoke(this, new(null));
                panel.Dispatcher.BeginInvoke(panel.checker.Announce);
            }
        }

        async Task Load(string url)
        {
            try
            {
                var bytes = await Stores.Http.GetByteArrayAsync(url);
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = new MemoryStream(bytes);
                image.DecodePixelWidth = 360;
                image.EndInit();
                image.Freeze();
                panel.images[url] = image;
                PropertyChanged?.Invoke(this, new(nameof(Image)));
            }
            catch (Exception) { } // the title is enough without its picture
        }
    }

    struct RECT { public int Left, Top, Right, Bottom; }
    struct MONITOR { public int Size; public RECT Whole, Free; public int Flags; }
    [DllImport("user32")] static extern nint MonitorFromRect(in RECT r, int nearest);
    [DllImport("user32")] static extern bool GetMonitorInfoW(nint monitor, ref MONITOR info);
    [DllImport("user32")] static extern bool GetWindowRect(nint w, out RECT r);
    [DllImport("user32")] static extern bool SetWindowPos(nint w, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32")] static extern bool SetForegroundWindow(nint w);
}
