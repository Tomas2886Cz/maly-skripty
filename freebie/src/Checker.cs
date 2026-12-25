using System.Windows.Threading;

namespace Freebie;

/// <summary>Asks both stores every half hour, and right after a giveaway starts or ends. Lives on the UI thread.</summary>
public sealed class Checker
{
    static readonly TimeSpan Usual = TimeSpan.FromMinutes(30), Soon = TimeSpan.FromMinutes(3);

    sealed class Source(string name, Func<string, Task<List<Giveaway>>> fetch)
    {
        public readonly string Name = name;
        public readonly Func<string, Task<List<Giveaway>>> Fetch = fetch;
        public List<Giveaway> Games = [];
        public DateTimeOffset? Good;
        public bool Failed;
    }

    readonly Source[] sources;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(20) };
    DateTimeOffset last, next;
    string shown = "";
    bool again;

    public Checker(Func<string, Task<List<Giveaway>>>? epic = null, Func<string, Task<List<Giveaway>>>? steam = null) =>
        sources = [new("Epic", epic ?? Stores.Epic), new("Steam", steam ?? Stores.Steam)];

    public event Action? Changed;
    public bool Busy { get; private set; }

    public IEnumerable<Giveaway> Current => sources.SelectMany(s => s.Games).Where(g => g.IsOn(DateTimeOffset.UtcNow)).OrderBy(g => g.Ends ?? DateTimeOffset.MaxValue);
    public IEnumerable<Giveaway> Coming => sources.SelectMany(s => s.Games).Where(g => g.IsComing(DateTimeOffset.UtcNow)).OrderBy(g => g.Starts);
    public IEnumerable<Giveaway> Unclaimed => Current.Where(g => !Settings.Claimed.Contains(g.Key));

    /// <summary>Stores whose latest check failed, with the time of the last good one.</summary>
    public IEnumerable<(string Name, DateTimeOffset? Good)> Failing => sources.Where(s => s.Failed).Select(s => (s.Name, s.Good));
    public DateTimeOffset? LastGood => sources.All(s => s.Good != null) ? sources.Min(s => s.Good) : null;

    /// <summary>Tells the taskbar button and the panel to show the present state again.</summary>
    public void Announce() => Changed?.Invoke();

    public void Start()
    {
        timer.Tick += (_, _) => Tick();
        timer.Start();
        _ = Check();
    }

    void Tick()
    {
        var now = DateTimeOffset.UtcNow;
        if (now >= next || now < last) _ = Check(); // the second case is a clock set back
        // Giveaways also start and end between checks.
        string list = string.Join("|", Current.Concat(Coming).Select(g => g.Key + g.IsOn(now)));
        if (list != shown) { shown = list; Changed?.Invoke(); }
    }

    public async Task Check()
    {
        if (Busy) { again = true; return; } // a setting changed meanwhile
        Busy = true;
        Changed?.Invoke();
        string country = Settings.Country;
        await Task.WhenAll(sources.Select(async s =>
        {
            try
            {
                s.Games = await Task.Run(() => s.Fetch(country));
                s.Good = DateTimeOffset.UtcNow;
                s.Failed = false;
            }
            catch (Exception) { s.Failed = true; } // offline, or the store changed its data: keep the last list and say so
        }));
        Busy = false;
        if (again) { again = false; await Check(); return; }
        last = DateTimeOffset.UtcNow;
        next = Next(last, sources.SelectMany(s => s.Games), sources.Any(s => s.Failed));
        Changed?.Invoke();
    }

    public static DateTimeOffset Next(DateTimeOffset now, IEnumerable<Giveaway> games, bool failed)
    {
        var changes = games.SelectMany(g => new[] { g.Starts, g.Ends }).OfType<DateTimeOffset>().ToList();
        // Stores can take a few minutes to publish the next game, so look often around a change.
        if (failed || changes.Any(c => c <= now && now - c < TimeSpan.FromMinutes(15))) return now + Soon;
        var next = now + Usual;
        foreach (var c in changes)
            if (c > now && c.AddSeconds(30) < next) next = c.AddSeconds(30);
        return next;
    }
}
