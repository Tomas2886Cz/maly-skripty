using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Freebie;

/// <summary>The right-click menu, a plain Windows one.</summary>
public sealed class Menu(Panel panel, Checker checker)
{
    const int Grayed = 1, Checked = 8, Sub = 0x10, Line = 0x800;

    readonly List<Action> actions = [];
    bool open;

    /// <summary>Replaced when making screenshots, so they show nobody's real account.</summary>
    public Func<List<SteamAccount>> Accounts = SteamLibrary.Accounts;

    public void Open(Int32Rect button)
    {
        if (open) return;
        open = true;
        nint menu = CreatePopupMenu();
        try
        {
            actions.Clear();
            Item(menu, "Show free games", () => panel.Toggle(button));
            SetMenuDefaultItem(menu, 0, 1);
            Item(menu, "Check now", () => _ = checker.Check());
            AppendMenuW(menu, Line, 0, null);
            AppendMenuW(menu, Sub, Steam(), "Steam account");
            AppendMenuW(menu, Sub, Epic(), "Epic account");
            AppendMenuW(menu, Line, 0, null);
            bool startup = Settings.StartWithWindows;
            Item(menu, "Start with Windows", () => Settings.StartWithWindows = !startup, startup);
            Item(menu, "Quit Freebie", () => Application.Current.Shutdown());

            nint owner = new WindowInteropHelper(panel).EnsureHandle();
            try { SetPreferredAppMode(1); FlushMenuThemes(); } // follow the dark app theme, where Windows can
            catch (EntryPointNotFoundException) { }
            SetForegroundWindow(owner); // without this the menu stays open when clicking elsewhere
            GetCursorPos(out var at);
            int chosen = TrackPopupMenuEx(menu, 0x100 | 0x20 | 0x2, at.X, at.Y, owner, 0); // return the choice, above the pointer, either button
            if (chosen > 0) actions[chosen - 1]();
        }
        finally
        {
            DestroyMenu(menu); // takes the submenus with it
            open = false;
        }
    }

    nint Steam()
    {
        nint menu = CreatePopupMenu();
        var accounts = new List<SteamAccount>();
        try { accounts = Accounts(); } catch (Exception) { } // shown as none found
        string set = Settings.SteamAccount;
        if (accounts.Count == 0) AppendMenuW(menu, Grayed, 0, "No Steam account found on this PC");
        else
        {
            AppendMenuW(menu, Grayed, 0, "Use the library of:");
            Item(menu, $"Whoever is signed in (now {accounts[0].Name})", () => SetSteam(""), set == "");
            foreach (var a in accounts) Item(menu, a.Name, () => SetSteam(a.Id.ToString()), set == a.Id.ToString());
        }
        AppendMenuW(menu, Line, 0, null);
        Item(menu, "No account (hides DLCs)", () => SetSteam(Settings.NoSteamAccount), set == Settings.NoSteamAccount);
        return menu;
    }

    void SetSteam(string account)
    {
        Settings.SteamAccount = account;
        _ = checker.Check();
    }

    nint Epic()
    {
        nint menu = CreatePopupMenu();
        bool launcher = Settings.EpicLauncher && Settings.HasEpicLauncher;
        AppendMenuW(menu, Grayed, 0, "Claim with the account signed in to:");
        Item(menu, "Your browser", () => Settings.EpicLauncher = false, !launcher);
        if (Settings.HasEpicLauncher) Item(menu, "Epic Games Launcher", () => Settings.EpicLauncher = true, launcher);
        return menu;
    }

    void Item(nint menu, string text, Action action, bool on = false)
    {
        actions.Add(action);
        AppendMenuW(menu, on ? Checked : 0, actions.Count, text.Replace("&", "&&"));
    }

    struct POINT { public int X, Y; }
    [DllImport("user32")] static extern nint CreatePopupMenu();
    [DllImport("user32")] static extern bool DestroyMenu(nint menu);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool AppendMenuW(nint menu, int flags, nint id, string? text);
    [DllImport("user32")] static extern bool SetMenuDefaultItem(nint menu, int item, int byPosition);
    [DllImport("user32")] static extern int TrackPopupMenuEx(nint menu, int flags, int x, int y, nint owner, nint area);
    [DllImport("user32")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32")] static extern bool SetForegroundWindow(nint w);
    [DllImport("uxtheme", EntryPoint = "#135")] static extern int SetPreferredAppMode(int mode);
    [DllImport("uxtheme", EntryPoint = "#136")] static extern void FlushMenuThemes();
}
