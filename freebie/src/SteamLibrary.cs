using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Freebie;

public sealed record SteamAccount(ulong Id, string Name, long LastUsed)
{
    /// <summary>The short form of the id, which Steam uses for folder names.</summary>
    public uint Number => (uint)Id;
}

/// <summary>
/// What a Steam account owns, installed or not, from files Steam keeps on this PC.
/// Read only. No password, no key, and nothing leaves the PC.
/// </summary>
public static class SteamLibrary
{
    const string SteamKey = @"HKEY_CURRENT_USER\Software\Valve\Steam";

    static string? Folder => Registry.GetValue(SteamKey, "SteamPath", null) as string;

    /// <summary>Accounts that have signed in to Steam on this PC, the one in use first.</summary>
    public static List<SteamAccount> Accounts()
    {
        if (Folder is not { } folder || Path.Combine(folder, "config", "loginusers.vdf") is var file && !File.Exists(file)) return [];
        uint active = Registry.GetValue(SteamKey + @"\ActiveProcess", "ActiveUser", 0) is int n ? (uint)n : 0;
        return ParseAccounts(Encoding.UTF8.GetString(ReadShared(file))).OrderByDescending(a => a.Number == active).ThenByDescending(a => a.LastUsed).ToList();
    }

    public static List<SteamAccount> ParseAccounts(string text) =>
        Regex.Matches(text, "\"(7656\\d{13})\"\\s*\\{((?:\\s*\"(?:[^\"\\\\]|\\\\.)*\")*)\\s*\\}").Cast<Match>().Select(m =>
        {
            string Value(string name) => Regex.Match(m.Groups[2].Value, $"\"{name}\"\\s*\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase).Groups[1].Value;
            string shown = Regex.Replace(Value("PersonaName"), @"\\(.)", "$1");
            return new SteamAccount(ulong.Parse(m.Groups[1].Value), shown == "" ? m.Groups[1].Value : shown, long.TryParse(Value("Timestamp"), out long t) ? t : 0);
        }).ToList();

    /// <summary>The apps owned by the account set in the menu, or null when there is no account to go by.</summary>
    public static HashSet<int>? Owned()
    {
        if (Settings.SteamAccount == Settings.NoSteamAccount) return null;
        var accounts = Accounts();
        if (accounts.Count == 0 && Settings.SteamAccount == "") return null;
        var account = Settings.SteamAccount == "" ? accounts[0] : accounts.FirstOrDefault(a => a.Id.ToString() == Settings.SteamAccount)
            ?? throw new InvalidDataException("That account is no longer on this PC");
        var packages = ParsePackages(ReadShared(Path.Combine(Folder!, "appcache", "packageinfo.vdf")));
        var licenses = ParseLicenses(ReadShared(Path.Combine(Folder!, "userdata", account.Number.ToString(), "config", "licensecache")), account.Number);
        return [.. licenses.Where(packages.ContainsKey).SelectMany(l => packages[l])];
    }

    static byte[] ReadShared(string path)
    {
        // Steam may be writing the file, so let it.
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var copy = new MemoryStream();
        file.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>The packages an account holds. Steam scrambles this file with a number sequence that starts from the account number.</summary>
    public static HashSet<int> ParseLicenses(byte[] data, uint account)
    {
        data = Scramble(data, account);
        var found = new HashSet<int>();
        // A list of messages in Google's protobuf format, followed by a four-byte checksum.
        int at = 0, end = data.Length - 4;
        while (at < end)
        {
            var (field, value, start, length) = Field(data, ref at);
            if (field == 1 && value != 1) throw new InvalidDataException("Steam's license list is not readable");
            if (field != 2) continue;
            int package = 0, inner = start;
            long flags = 0;
            while (inner < start + length)
            {
                var (f, v, _, _) = Field(data, ref inner);
                if (f == 1) package = (int)v;
                if (f == 7) flags = v;
            }
            const int gone = 4 | 8 | 16 | 32 | 1024; // pending, expired (such as a free weekend), or canceled
            if ((flags & gone) == 0) found.Add(package);
        }
        if (found.Count == 0) throw new InvalidDataException("Steam's license list is empty");
        return found;
    }

    static (int Field, long Value, int Start, int Length) Field(byte[] d, ref int at)
    {
        long tag = Number(d, ref at);
        int field = (int)(tag >> 3), start = at, length;
        switch (tag & 7)
        {
            case 0: return (field, Number(d, ref at), start, 0);
            case 1: length = 8; break;
            case 5: length = 4; break;
            case 2: length = checked((int)Number(d, ref at)); start = at; break;
            default: throw new InvalidDataException("Steam's license list is not readable");
        }
        if (length < 0 || length > d.Length - start) throw new InvalidDataException("Steam's license list is not readable");
        at = start + length;
        return (field, 0, start, length);
    }

    static long Number(byte[] d, ref int at)
    {
        long value = 0;
        for (int shift = 0; shift < 64; shift += 7)
        {
            byte b = d[at++];
            value |= (long)(b & 127) << shift;
            if (b < 128) return value;
        }
        throw new InvalidDataException("Steam's license list is not readable");
    }

    /// <summary>The same step scrambles and unscrambles. The sequence is the Source engine's random number generator.</summary>
    public static byte[] Scramble(byte[] data, uint account)
    {
        const int size = 32;
        const long max = 2147483647;
        var table = new long[size];
        long seed = Math.Max(1, Math.Abs((long)(int)account));
        long Step() => seed = (16807 * (seed % 127773) - 2836 * (seed / 127773)) is var s && s < 0 ? s + max : s;
        for (int j = size + 7; j >= 0; j--) { Step(); if (j < size) table[j] = seed; }
        long last = table[0];
        var result = new byte[data.Length];
        const int low = 32, range = 126 - low + 1;
        const long usable = max - (max + 1) % range;
        for (int i = 0; i < data.Length; i++)
        {
            do
            {
                Step();
                int j = (int)(last / (1 + (max - 1) / size));
                last = table[j];
                table[j] = seed;
            } while (last > usable);
            result[i] = (byte)(data[i] ^ (low + last % range));
        }
        return result;
    }

    /// <summary>The apps in each package: a fixed header, then nested keys whose "appids" group holds them.</summary>
    public static Dictionary<int, List<int>> ParsePackages(byte[] data)
    {
        using var r = new BinaryReader(new MemoryStream(data));
        int header = r.ReadUInt32() switch
        {
            0x06565528 => 20 + 4 + 8, // hash, change number, token
            0x06565527 => 20 + 4,
            var other => throw new InvalidDataException($"Unknown Steam package list {other:X}"),
        };
        r.ReadUInt32();
        var packages = new Dictionary<int, List<int>>();
        for (uint id; (id = r.ReadUInt32()) != uint.MaxValue;)
        {
            r.BaseStream.Seek(header, SeekOrigin.Current);
            Group(r, false, packages[(int)id] = []);
        }
        return packages;
    }

    static void Group(BinaryReader r, bool appids, List<int> apps)
    {
        while (true)
        {
            byte type = r.ReadByte();
            if (type == 8) return;
            string key = Text(r);
            switch (type)
            {
                case 0: Group(r, key == "appids", apps); break;
                case 1: Text(r); break;
                case 2: int value = r.ReadInt32(); if (appids) apps.Add(value); break;
                case 3 or 4 or 6: r.ReadInt32(); break;
                case 7 or 10: r.ReadInt64(); break;
                default: throw new InvalidDataException($"Unknown value type {type}");
            }
        }
    }

    static string Text(BinaryReader r)
    {
        var bytes = new List<byte>();
        for (byte b; (b = r.ReadByte()) != 0;) bytes.Add(b);
        return Encoding.UTF8.GetString([.. bytes]);
    }
}
