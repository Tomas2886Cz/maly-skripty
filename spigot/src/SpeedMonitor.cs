using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace Spigot;

/// <summary>Bytes per second, averaged over the last second or so.</summary>
public readonly record struct Speed(double Down, double Up);

/// <summary>Reads the byte counters of whichever connection leads to the internet, once a second.</summary>
public sealed class SpeedMonitor : IDisposable
{
    public const int HistoryLength = 60;

    readonly Timer? timer;
    readonly object gate = new();
    readonly Speed[] history = new Speed[HistoryLength];
    NetworkInterface? card;
    InternetMeter? internet;
    bool internetOnly = Settings.InternetOnly && InternetMeter.Available;
    long lastDown, lastUp, lastTime;
    int sinceLookup;
    long measuringSince;

    /// <summary>
    /// True when "Internet only" is on but this connection cannot be told apart, such as inside some VPNs
    /// or when Npcap only lets administrators in. Everything is counted then.
    /// </summary>
    public bool CountingAll { get; private set; }

    public Speed Current { get; private set; }
    public bool Connected { get; private set; }
    public event Action? Updated;

    public SpeedMonitor()
    {
        NetworkChange.NetworkAddressChanged += OnNetworkChanged;
        timer = new Timer(_ => Sample(), null, 0, 1000);
    }

    /// <summary>A made-up minute, for pictures.</summary>
    public SpeedMonitor(Speed[] minute)
    {
        minute.CopyTo(history, 0);
        samples = HistoryLength;
        Current = minute[HistoryLength - 1];
        internetOnly = true;
        Connected = true;
    }

    int samples;

    /// <summary>Up to the last minute, oldest first.</summary>
    public Speed[] History()
    {
        lock (gate) return history.Skip(HistoryLength - samples).ToArray();
    }

    /// <summary>Switches between all traffic and internet traffic. The graph starts over, since the two do not compare.</summary>
    public bool InternetOnly
    {
        get => internetOnly;
        set
        {
            lock (gate)
            {
                if (internetOnly == value) return;
                internetOnly = value;
                samples = 0;
                lastTime = 0;
                Measure();
            }
        }
    }

    void Measure()
    {
        internet?.Dispose();
        internet = internetOnly && card != null ? new InternetMeter(card) : null;
        CountingAll = false;
        measuringSince = Stopwatch.GetTimestamp();
    }

    void OnNetworkChanged(object? sender, EventArgs e) => Interlocked.Exchange(ref sinceLookup, 0);

    void Sample()
    {
        if (!Monitor.TryEnter(gate)) return;
        try
        {
            if (Interlocked.Decrement(ref sinceLookup) < 0)
            {
                Interlocked.Exchange(ref sinceLookup, 15);
                var found = FindCard();
                bool changed = found?.Id != card?.Id;
                card = found;
                if (changed)
                {
                    lastTime = 0;
                    Measure();
                }
            }
            var speed = default(Speed);
            Connected = card != null;
            if (internet != null)
            {
                bool all = !internet.Working && (CountingAll || Seconds(measuringSince) > 6);
                if (all != CountingAll) { CountingAll = all; samples = 0; lastTime = 0; }
            }
            if (internet != null && !CountingAll)
            {
                Connected = internet.Working;
                if (Connected) speed = new(internet.Down, internet.Up);
            }
            else if (card != null)
            {
                var s = card.GetIPStatistics();
                long now = Stopwatch.GetTimestamp(), down = s.BytesReceived, up = s.BytesSent;
                double seconds = Seconds(lastTime, now);
                // Counters restart when a card is reset, and a long gap means the PC slept.
                if (lastTime != 0 && down >= lastDown && up >= lastUp && seconds is > 0.2 and < 10)
                    speed = new((down - lastDown) / seconds, (up - lastUp) / seconds);
                (lastDown, lastUp, lastTime) = (down, up, now);
            }
            Current = speed;
            if (internet != null && !Connected) return; // still starting, nothing to plot
            Array.Copy(history, 1, history, 0, HistoryLength - 1);
            history[HistoryLength - 1] = speed;
            samples = Math.Min(samples + 1, HistoryLength);
        }
        catch (NetworkInformationException)
        {
            card = null;
            Measure();
            Interlocked.Exchange(ref sinceLookup, 0);
        }
        finally
        {
            Monitor.Exit(gate);
            Updated?.Invoke();
        }
    }

    static double Seconds(long since, long? now = null) => ((now ?? Stopwatch.GetTimestamp()) - since) / (double)Stopwatch.Frequency;

    static NetworkInterface? FindCard()
    {
        // Asks Windows which card it would use to reach the internet. Nothing is sent.
        uint address = BitConverter.ToUInt32(IPAddress.Parse("1.1.1.1").GetAddressBytes(), 0);
        if (GetBestInterface(address, out int index) != 0) return null;
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (n.OperationalStatus != OperationalStatus.Up || !n.Supports(NetworkInterfaceComponent.IPv4)) continue;
            try { if (n.GetIPProperties().GetIPv4Properties()?.Index == index) return n; }
            catch (NetworkInformationException) { }
        }
        return null;
    }

    public void Dispose()
    {
        NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
        timer?.Dispose();
        internet?.Dispose();
    }

    [DllImport("iphlpapi")] static extern int GetBestInterface(uint address, out int index);
}
