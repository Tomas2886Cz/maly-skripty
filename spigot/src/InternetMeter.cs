using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Spigot;

public readonly record struct Prefix(byte[] Address, int Length)
{
    public bool IsV4 => Address.Length == 4;
    public static Prefix Parse(string cidr)
    {
        var parts = cidr.Split('/');
        return new(IPAddress.Parse(parts[0]).GetAddressBytes(), int.Parse(parts[1]));
    }
}

/// <summary>
/// Measures internet traffic on one network card, without the home network's share, using WinPcap or Npcap
/// in counting mode. The driver only reports totals; no packet contents reach this process and no admin rights are needed.
/// </summary>
public sealed unsafe class InternetMeter : IDisposable
{
    // The driver adds the preamble and checksum of each frame, which the card's own counters leave out.
    const int WireOverhead = 12;

    static readonly object compiling = new();
    /// <summary>Home network, loopback, link-local, multicast and broadcast ranges.</summary>
    public static readonly Prefix[] Local = new[]
    {
        "0.0.0.0/8", "10.0.0.0/8", "127.0.0.0/8", "169.254.0.0/16", "172.16.0.0/12", "192.168.0.0/16",
        "224.0.0.0/4", "255.255.255.255/32", "::/127", "fc00::/7", "fe80::/10", "ff00::/8",
    }.Select(Prefix.Parse).ToArray();

    static nint library;
    /// <summary>Whether WinPcap or Npcap is installed. Looks again each time, so installing it needs no restart.</summary>
    public static bool Available => library != 0 || (library = Load()) != 0;

    /// <summary>What WinPcap said when it last refused to start.</summary>
    public string? Error { get; private set; }

    readonly Counter down, up;
    volatile bool stopping;

    /// <summary>Bytes per second over the last second.</summary>
    public double Down => down.Rate;
    public double Up => up.Rate;
    public long TotalDown => Interlocked.Read(ref down.Total);
    public long TotalUp => Interlocked.Read(ref up.Total);
    /// <summary>False until both directions report, and again when either stops.</summary>
    public bool Working => down.Fresh && up.Fresh;

    public InternetMeter(NetworkInterface card, bool includeLocal = false)
    {
        string mac = string.Join(":", card.GetPhysicalAddress().GetAddressBytes().Select(b => b.ToString("x2")));
        var near = card.GetIPProperties().UnicastAddresses
            .Where(a => a.Address.AddressFamily is AddressFamily.InterNetwork or AddressFamily.InterNetworkV6 && a.PrefixLength > 8)
            .Select(a => new Prefix(a.Address.GetAddressBytes(), a.PrefixLength));
        var local = includeLocal ? [] : Local.Concat(near).ToArray();
        string device = @"\Device\NPF_" + card.Id;
        down = new(this, device, Filter(mac, local, false));
        up = new(this, device, Filter(mac, local, true));
    }

    /// <summary>A capture filter matching this PC's traffic in one direction whose far end is not local.</summary>
    public static string Filter(string mac, Prefix[] local, bool outgoing)
    {
        string own = $"ether {(outgoing ? "src" : "dst")} {mac}", far = outgoing ? "dst" : "src";
        if (local.Length == 0) return own;
        string Except(bool v4) => string.Join(" or ", local.Where(p => p.IsV4 == v4).Select(Masked).Distinct().Select(n => $"{far} net {n}"));
        return $"{own} and ((ip and not ({Except(true)})) or (ip6 and not ({Except(false)})))";

        static string Masked(Prefix p)
        {
            var a = (byte[])p.Address.Clone();
            for (int i = 0; i < a.Length; i++) a[i] &= (byte)(0xFF << (8 - Math.Max(0, Math.Min(p.Length - i * 8, 8))));
            // Old filter compilers do not understand the short "::" spelling, so IPv6 is written out.
            string text = p.IsV4 ? new IPAddress(a).ToString()
                : string.Join(":", Enumerable.Range(0, 8).Select(i => (a[i * 2] << 8 | a[i * 2 + 1]).ToString("x")));
            return $"{text}/{p.Length}";
        }
    }

    public void Dispose() => stopping = true;

    sealed class Counter
    {
        readonly InternetMeter owner;
        readonly string device, filter;
        double rate;
        long heard;
        public long Total;
        public double Rate => Volatile.Read(ref rate);
        public bool Fresh => heard != 0 && GetTickCount64() - Interlocked.Read(ref heard) < 4000;

        public Counter(InternetMeter owner, string device, string filter)
        {
            (this.owner, this.device, this.filter) = (owner, device, filter);
            new Thread(Run) { IsBackground = true, Name = "Internet meter" }.Start();
        }

        void Run()
        {
            while (!owner.stopping)
            {
                nint h = Open();
                if (h != 0)
                {
                    Listen(h);
                    pcap_close(h);
                }
                for (int i = 0; i < 20 && !owner.stopping; i++) Thread.Sleep(100);
            }
        }

        nint Open()
        {
            byte* error = stackalloc byte[256];
            nint h = pcap_open_live(device, 96, 0, 1000, error);
            if (h == 0) return 0;
            lock (compiling) // WinPcap's filter compiler is not thread safe
            {
                Program program;
                if (pcap_compile(h, &program, filter, 1, uint.MaxValue) == 0)
                {
                    bool ok = pcap_setfilter(h, &program) == 0 && pcap_setmode(h, 1) == 0;
                    pcap_freecode(&program);
                    if (ok) return h;
                }
                owner.Error = Marshal.PtrToStringAnsi(pcap_geterr(h));
            }
            pcap_close(h);
            return 0;
        }

        void Listen(nint h)
        {
            double last = 0;
            while (!owner.stopping)
            {
                Header* header;
                long* counts;
                int got = pcap_next_ex(h, &header, &counts);
                if (got < 0) return;
                if (got == 0) continue;
                double at = header->Seconds + header->Micros / 1e6;
                long bytes = Math.Max(0, counts[1] - counts[0] * WireOverhead);
                Interlocked.Add(ref Total, bytes);
                if (last != 0 && at > last)
                {
                    Volatile.Write(ref rate, bytes / (at - last));
                    Interlocked.Exchange(ref heard, GetTickCount64());
                }
                last = at;
            }
        }
    }

    static nint Load()
    {
        // Once loaded by its full path, the imports below find it by name. Npcap keeps its files in a folder of their own.
        foreach (var path in new[] { @"Npcap\wpcap.dll", "wpcap.dll" })
        {
            nint found = LoadLibraryExW(Path.Combine(Environment.SystemDirectory, path), 0, 8); // its neighbors come from its own folder
            if (found != 0) return found;
        }
        return 0;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern nint LoadLibraryExW(string path, nint file, int flags);
    [DllImport("kernel32")] static extern long GetTickCount64();
    #pragma warning disable CS0649 // filled in by WinPcap
    struct Program { public uint Count; public nint Code; }
    struct Header { public int Seconds, Micros; public uint Captured, Length; }
    [DllImport("wpcap")] static extern nint pcap_open_live([MarshalAs(UnmanagedType.LPStr)] string device, int snap, int promiscuous, int timeout, byte* error);
    [DllImport("wpcap")] static extern int pcap_compile(nint h, Program* program, [MarshalAs(UnmanagedType.LPStr)] string filter, int optimize, uint mask);
    [DllImport("wpcap")] static extern void pcap_freecode(Program* program);
    [DllImport("wpcap")] static extern int pcap_setfilter(nint h, Program* program);
    [DllImport("wpcap")] static extern int pcap_setmode(nint h, int mode);
    [DllImport("wpcap")] static extern int pcap_next_ex(nint h, Header** header, long** data);
    [DllImport("wpcap")] static extern nint pcap_geterr(nint h);
    [DllImport("wpcap")] static extern void pcap_close(nint h);
}
