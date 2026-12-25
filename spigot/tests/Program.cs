using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Spigot;

if (args.Contains("--live")) return await Live();
int failed = 0;
foreach (var (name, run) in new (string, Func<string?>)[]
{
    ("Speeds are written in the chosen unit", Numbers),
    ("The filter names only this PC's side", FilterText),
    ("Home and internet traffic are told apart", Classify),
    ("The monitor finds the connection and its speed", Connection),
})
{
    string? problem;
    try { problem = run(); }
    catch (Exception e) { problem = e.ToString(); }
    Console.WriteLine(problem == null ? $"PASS  {name}" : problem.StartsWith("skipped") ? $"SKIP  {name}: {problem}" : $"FAIL  {name}: {problem}");
    if (problem != null && !problem.StartsWith("skipped")) failed++;
}
return failed;

static string? Numbers()
{
    System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
    foreach (var (bytes, text) in new[] { (0.0, "0"), (125_000, "1.0"), (1_243_000, "9.9"), (1_250_000, "10"), (125_000_000, "1000") })
        if (Settings.Number(bytes) != text) return $"{bytes} became {Settings.Number(bytes)}, not {text}";
    return null;
}

static string? FilterText()
{
    if (InternetMeter.Filter("aa:bb", [], true) != "ether src aa:bb") return "everything";
    string f = InternetMeter.Filter("aa:bb", [Prefix.Parse("192.168.1.77/24"), Prefix.Parse("2001:db8:1:2::5/64")], false);
    return f == "ether dst aa:bb and ((ip and not (src net 192.168.1.0/24)) or (ip6 and not (src net 2001:db8:1:2:0:0:0:0/64)))" ? null : f;
}

// Runs the real filters over made-up packets.
static string? Classify()
{
    if (!InternetMeter.Available) return "skipped, WinPcap or Npcap is not installed";
    var local = InternetMeter.Local.Append(Prefix.Parse("203.0.113.0/24")).ToArray();
    foreach (var (from, to, outgoing, internet) in new[]
    {
        ("10.0.0.13", "1.1.1.1", true, true), ("1.1.1.1", "10.0.0.13", false, true),
        ("10.0.0.13", "10.0.0.20", true, false), ("10.0.0.20", "10.0.0.13", false, false),
        ("192.168.1.5", "192.168.1.1", true, false), ("10.0.0.13", "239.255.255.250", true, false),
        ("0.0.0.0", "255.255.255.255", true, false), ("10.0.0.13", "172.32.0.1", true, true),
        ("10.0.0.13", "172.31.9.9", true, false), ("fe80::1", "fe80::2", true, false),
        ("2001:db8::5", "2606:4700::1111", true, true), ("10.0.0.13", "203.0.113.9", true, false),
    })
    {
        if (Pcap.Matches(InternetMeter.Filter("02:00:00:00:00:01", local, outgoing), Pcap.Frame(from, to, outgoing)) != internet) return $"{from} to {to}";
        if (Pcap.Matches(InternetMeter.Filter("02:00:00:00:00:01", local, !outgoing), Pcap.Frame(from, to, outgoing))) return $"{from} to {to} counted in the wrong direction";
    }
    return null;
}

static string? Connection()
{
    if (!NetworkInterface.GetIsNetworkAvailable()) return "skipped, no network";
    using var monitor = new SpeedMonitor();
    Thread.Sleep(3500);
    int samples = monitor.History().Length;
    return !monitor.Connected ? "not connected" : samples is < 3 or > 5 ? $"{samples} samples" : null;
}

// Compares the meter with the network card's own counters on real traffic.
static async Task<int> Live()
{
    var card = NetworkInterface.GetAllNetworkInterfaces().First(n => n.OperationalStatus == OperationalStatus.Up && n.GetIPProperties().GatewayAddresses.Count > 0);
    using InternetMeter all = new(card, true), internet = new(card);
    for (int i = 0; !all.Working || !internet.Working; i++)
    {
        if (i == 200) { Console.WriteLine($"FAIL  not counting: {all.Error ?? internet.Error}"); return 1; }
        await Task.Delay(50);
    }
    // Read on fresh ticks: both sides then cover the same stretch of time.
    async Task<(long, long, long, long)> Read()
    {
        long u = all.TotalUp;
        while (all.TotalUp == u) await Task.Delay(2);
        var s = card.GetIPStatistics();
        return (s.BytesReceived, s.BytesSent, all.TotalDown, all.TotalUp);
    }
    var a = await Read();
    long netDown = internet.TotalDown, netUp = internet.TotalUp;
    await Task.Delay(20000);
    var b = await Read();
    Console.WriteLine($"card      down {b.Item1 - a.Item1,12:N0}  up {b.Item2 - a.Item2,12:N0}");
    Console.WriteLine($"all       down {b.Item3 - a.Item3,12:N0}  up {b.Item4 - a.Item4,12:N0}");
    Console.WriteLine($"internet  down {internet.TotalDown - netDown,12:N0}  up {internet.TotalUp - netUp,12:N0}");
    return 0;
}

static unsafe class Pcap
{
    static readonly byte[] mine = [2, 0, 0, 0, 0, 1], other = [2, 0, 0, 0, 0, 2];

    public static byte[] Frame(string from, string to, bool outgoing)
    {
        var f = new byte[100];
        (outgoing ? other : mine).CopyTo(f, 0);
        (outgoing ? mine : other).CopyTo(f, 6);
        byte[] a = IPAddress.Parse(from).GetAddressBytes(), b = IPAddress.Parse(to).GetAddressBytes();
        if (a.Length == 4) { f[12] = 8; f[14] = 0x45; f[23] = 6; a.CopyTo(f, 26); b.CopyTo(f, 30); }
        else { f[12] = 0x86; f[13] = 0xDD; f[14] = 0x60; f[20] = 6; a.CopyTo(f, 22); b.CopyTo(f, 38); }
        return f;
    }

    public static bool Matches(string filter, byte[] frame)
    {
        nint h = pcap_open_dead(1, 100);
        Program program;
        if (pcap_compile(h, &program, filter, 1, uint.MaxValue) != 0) throw new Exception(Marshal.PtrToStringAnsi(pcap_geterr(h)));
        var header = new Header { Captured = 100, Length = 100 };
        bool match;
        fixed (byte* data = frame) match = pcap_offline_filter(&program, &header, data) != 0;
        pcap_freecode(&program);
        pcap_close(h);
        return match;
    }

    struct Program { public uint Count; public nint Code; }
    struct Header { public int Seconds, Micros; public uint Captured, Length; }
    [DllImport("wpcap")] static extern nint pcap_open_dead(int link, int snap);
    [DllImport("wpcap")] static extern int pcap_compile(nint h, Program* program, [MarshalAs(UnmanagedType.LPStr)] string filter, int optimize, uint mask);
    [DllImport("wpcap")] static extern int pcap_offline_filter(Program* program, Header* header, byte* data);
    [DllImport("wpcap")] static extern void pcap_freecode(Program* program);
    [DllImport("wpcap")] static extern nint pcap_geterr(nint h);
    [DllImport("wpcap")] static extern void pcap_close(nint h);
}
