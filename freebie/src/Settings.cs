using System.Globalization;
using System.Reflection;
using Microsoft.Win32;

namespace Freebie;

public static class Settings
{
    // Named after the program, so the tools in this repository never touch the settings of an installed Freebie.
    static readonly string Program = Assembly.GetEntryAssembly()!.GetName().Name, Key = @"Software\" + Program;
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>Giveaways that were listed when the panel was last open.</summary>
    public static readonly HashSet<string> Seen = Read(nameof(Seen));
    /// <summary>Giveaways ticked off as claimed.</summary>
    public static readonly HashSet<string> Claimed = Read(nameof(Claimed));

    public static void Save()
    {
        using var k = Registry.CurrentUser.CreateSubKey(Key);
        k.SetValue(nameof(Seen), Seen.ToArray(), RegistryValueKind.MultiString);
        k.SetValue(nameof(Claimed), Claimed.ToArray(), RegistryValueKind.MultiString);
    }

    static HashSet<string> Read(string name)
    {
        using var k = Registry.CurrentUser.OpenSubKey(Key);
        return k?.GetValue(name) is string[] all ? [.. all] : [];
    }

    public const string NoSteamAccount = "none";

    /// <summary>The 64-bit id of the Steam account whose library counts, empty for whichever is signed in, or NoSteamAccount.</summary>
    public static string SteamAccount { get => Text(nameof(SteamAccount)); set => Text(nameof(SteamAccount), value); }

    /// <summary>Open Epic pages in the Epic Games Launcher instead of the browser.</summary>
    public static bool EpicLauncher { get => Text(nameof(EpicLauncher)) == "1"; set => Text(nameof(EpicLauncher), value ? "1" : ""); }

    static string Text(string name)
    {
        using var k = Registry.CurrentUser.OpenSubKey(Key);
        return k?.GetValue(name) as string ?? "";
    }

    static void Text(string name, string value)
    {
        using var k = Registry.CurrentUser.CreateSubKey(Key);
        k.SetValue(name, value);
    }

    static string Command => $"\"{Assembly.GetEntryAssembly()!.Location}\"";

    public static bool StartWithWindows
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(Run);
            return k?.GetValue(Program) is string;
        }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(Run);
            if (value) k.SetValue(Program, Command);
            else k.DeleteValue(Program, false);
        }
    }

    /// <summary>Keeps starting with Windows after the program was moved to another folder.</summary>
    public static void FixStartup()
    {
        if (StartWithWindows) StartWithWindows = true;
    }

    /// <summary>The Windows region, such as CZ. Offers differ by country, and the display language says nothing about it.</summary>
    public static string Country =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\International\Geo", "Name", null) is string { Length: 2 } name ? name
            : RegionInfo.CurrentRegion.TwoLetterISORegionName is { Length: 2 } region ? region : "US";

    public static bool HasSteam => Opens("steam");
    public static bool HasEpicLauncher => Opens("com.epicgames.launcher");

    static bool Opens(string scheme)
    {
        using var k = Registry.ClassesRoot.OpenSubKey(scheme + @"\Shell\Open\Command");
        return k != null;
    }
}
