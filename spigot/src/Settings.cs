using System.Globalization;
using System.Reflection;
using Microsoft.Win32;

namespace Spigot;

public static class Settings
{
    // Named after the program, so the tools in this repository never touch the settings of an installed Spigot.
    static readonly string Program = Assembly.GetEntryAssembly()!.GetName().Name, Key = @"Software\" + Program;
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";

    static bool? megabytes;
    /// <summary>Show megabytes per second instead of megabits.</summary>
    public static bool Megabytes
    {
        get => megabytes ??= Read(nameof(Megabytes)) == 1;
        set { megabytes = value; Write(nameof(Megabytes), value ? 1 : 0); }
    }

    static bool? internetOnly;
    /// <summary>Leave home network traffic out of the speeds.</summary>
    public static bool InternetOnly
    {
        get => internetOnly ??= Read(nameof(InternetOnly)) == 1;
        set { internetOnly = value; Write(nameof(InternetOnly), value ? 1 : 0); }
    }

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
            if (value) k.SetValue(Program, $"\"{Assembly.GetEntryAssembly()!.Location}\"");
            else k.DeleteValue(Program, false);
        }
    }

    /// <summary>Keeps starting with Windows after the program was moved to another folder.</summary>
    public static void FixStartup()
    {
        if (StartWithWindows) StartWithWindows = true;
    }

    static int? Read(string name)
    {
        using var k = Registry.CurrentUser.OpenSubKey(Key);
        return k?.GetValue(name) as int?;
    }

    static void Write(string name, int value)
    {
        using var k = Registry.CurrentUser.CreateSubKey(Key);
        k.SetValue(name, value);
    }

    public static string Unit => Megabytes ? "MB/s" : "Mbps";
    public static double ToUnit(double bytesPerSecond) => Megabytes ? bytesPerSecond / 1e6 : bytesPerSecond * 8 / 1e6;

    public static string Number(double bytesPerSecond)
    {
        double v = ToUnit(bytesPerSecond);
        return v.ToString(v < 0.005 ? "0" : v < 9.95 ? "0.0" : "0", CultureInfo.CurrentCulture);
    }
}
