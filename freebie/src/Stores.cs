using System.Net.Http;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Freebie;

/// <summary>A game that costs nothing between two moments and stays yours once claimed.</summary>
public sealed record Giveaway(string Key, string Store, string Title, string? Image, string Url, DateTimeOffset? Starts, DateTimeOffset? Ends, int Parent = 0)
{
    /// <summary>For an add-on, the game it belongs to.</summary>
    public string? ParentTitle { get; init; }

    public bool IsOn(DateTimeOffset now) => (Starts == null || Starts <= now) && (Ends == null || now < Ends);
    public bool IsComing(DateTimeOffset now) => Starts > now;
}

/// <summary>Both stores' own public data. No account and no key is involved.</summary>
public static class Stores
{
    public static readonly HttpClient Http = Client();

    static HttpClient Client()
    {
        ServicePointManager.DefaultConnectionLimit = 8;
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 Freebie/1.0");
        return c;
    }

    public static async Task<List<Giveaway>> Epic(string country) => ParseEpic(await Http.GetStringAsync(
        $"https://store-site-backend-static.ak.epicgames.com/freeGamesPromotions?locale=en-US&country={country}&allowCountries={country}"));

    public static Task<List<Giveaway>> Steam(string country)
    {
        HashSet<int> owned = [];
        LibraryUnread = false;
        try { owned = SteamLibrary.Owned() ?? []; }
        catch (Exception) { LibraryUnread = true; } // full games still work without it
        return SteamFor(country, owned);
    }

    /// <summary>Free games not in this library, and free add-ons for the games that are.</summary>
    public static async Task<List<Giveaway>> SteamFor(string country, HashSet<int> owned)
    {
        // The search finds everything with a limited-time price of zero, plus free weekends and other noise.
        // The item details then say which of those are really free to keep.
        var ids = ParseSteamSearch(await Http.GetStringAsync(
            $"https://store.steampowered.com/search/results/?query&start=0&count=100&maxprice=free&specials=1&infinite=1&cc={country}&l=english"));
        if (ids.Count == 0) return [];
        var found = ParseSteamItems(await SteamItems(ids, country), owned);
        var parents = found.Where(g => g.Parent != 0).Select(g => g.Parent).Distinct().ToList();
        if (parents.Count == 0) return found;
        var names = SteamNames(await SteamItems(parents, country));
        return found.Select(g => g.Parent == 0 ? g : g with { ParentTitle = names.TryGetValue(g.Parent, out var name) ? name : null }).ToList();
    }

    /// <summary>Whether the last check could not tell which games are owned, so it left all add-ons out.</summary>
    public static volatile bool LibraryUnread;

    static Task<string> SteamItems(List<int> ids, string country)
    {
        string input = new JavaScriptSerializer().Serialize(new
        {
            ids = ids.Select(appid => new { appid }),
            context = new { language = "english", country_code = country },
            data_request = new { include_assets = true, include_all_purchase_options = true },
        });
        return Http.GetStringAsync(
            "https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?input_json=" + Uri.EscapeDataString(input));
    }

    static Dictionary<int, string> SteamNames(string json)
    {
        var root = Parse(json);
        var names = new Dictionary<int, string>();
        foreach (var i in List(Get(root, "response"), "store_items"))
            if (Number(i, "appid") is { } id && Text(i, "name") is { } name) names[(int)id] = name;
        return names;
    }

    public static List<Giveaway> ParseEpic(string json)
    {
        var root = Parse(json);
        var found = new List<Giveaway>();
        if (Get(Get(Get(Get(root, "data"), "Catalog"), "searchStore"), "elements") is not object[] elements) throw new FormatException("Epic feed not recognized");
        foreach (var e in elements)
        {
            string kind = Text(e, "offerType") ?? "";
            if (kind is "DLC" or "ADD_ON" || Get(e, "promotions") is not { } promotions) continue;
            foreach (string list in new[] { "promotionalOffers", "upcomingPromotionalOffers" })
                foreach (var group in List(promotions, list))
                    foreach (var p in List(group, "promotionalOffers"))
                    {
                        // The same feed lists ordinary sales. Here the percentage is what is left to pay, so zero means free.
                        if (Number(Get(p, "discountSetting"), "discountPercentage") != 0) continue;
                        if (Date(p, "startDate") is not { } start) continue;
                        found.Add(new($"epic:{Text(e, "id")}:{start:yyyyMMddHHmm}", "Epic", Text(e, "title") ?? "Untitled game",
                            EpicImage(e), EpicUrl(e, kind), start, Date(p, "endDate")));
                    }
        }
        return found.GroupBy(g => g.Key).Select(g => g.First()).ToList();
    }

    static string? EpicImage(object e)
    {
        var images = List(e, "keyImages").ToList();
        foreach (string type in new[] { "OfferImageWide", "DieselStoreFrontWide", "Thumbnail" })
            foreach (var i in images)
                if (Text(i, "type") == type && Text(i, "url") is { } url) return url + "?w=360&h=203&resize=1";
        return null;
    }

    static string EpicUrl(object e, string kind)
    {
        string? slug = List(Get(e, "catalogNs"), "mappings").Select(m => Text(m, "pageSlug")).FirstOrDefault(Usable);
        slug = List(e, "offerMappings").Select(m => Text(m, "pageSlug")).FirstOrDefault(Usable) ?? slug;
        if (slug == null && Text(e, "productSlug") is { } product && Usable(product)) slug = product;
        if (slug == null) return "https://store.epicgames.com/en-US/free-games";
        if (slug.EndsWith("/home")) slug = slug.Substring(0, slug.Length - 5);
        return $"https://store.epicgames.com/en-US/{(kind == "BUNDLE" ? "bundles" : "p")}/{slug}";
    }

    // Games not announced yet carry "[]" as their slug.
    static bool Usable(string? slug) => slug != null && Regex.IsMatch(slug, @"^[\w\-]+(/home)?$");

    public static List<int> ParseSteamSearch(string json)
    {
        var root = Parse(json);
        string html = Text(root, "results_html") ?? throw new FormatException("Steam search not recognized");
        // A page without rows and without the "no results" note means Steam changed something.
        var ids = Regex.Matches(html, "data-ds-appid=\"(\\d+)").Cast<Match>().Select(m => int.Parse(m.Groups[1].Value)).Distinct().Take(100).ToList();
        if (ids.Count == 0 && Number(root, "total_count") > 0)
            throw new FormatException("Steam search rows not recognized");
        return ids;
    }

    public static List<Giveaway> ParseSteamItems(string json, HashSet<int> owned)
    {
        var root = Parse(json);
        var found = new List<Giveaway>();
        foreach (var i in List(Get(root, "response"), "store_items"))
        {
            if (Number(i, "type") is not { } type || type is not (0 or 4) || Number(i, "appid") is not { } id) continue; // 0 is a game, 4 is an add-on
            int app = (int)id, parent = 0;
            if (owned.Contains(app)) continue;
            if (type == 4)
            {
                // Add-ons only for games in the library.
                if (Number(Get(i, "related_items"), "parent_appid") is not { } of) continue;
                parent = (int)of;
                if (!owned.Contains(parent)) continue;
            }
            foreach (var o in List(i, "purchase_options"))
            {
                if (Get(o, "is_free_to_keep") is not true) continue;
                DateTimeOffset? ends = Number(o, "free_to_keep_ends") is { } t ? DateTimeOffset.FromUnixTimeSeconds((long)t) : null;
                string? image = null;
                if (Get(i, "assets") is { } a && Text(a, "asset_url_format") is { } format && Text(a, "header") is { } header)
                    image = "https://shared.fastly.steamstatic.com/store_item_assets/" + format.Replace("${FILENAME}", header);
                // The promotion has a package of its own, so a later giveaway of the same game counts as new.
                string package = (Number(o, "packageid") ?? ends?.ToUnixTimeSeconds())?.ToString(CultureInfo.InvariantCulture) ?? "";
                found.Add(new($"steam:{app}:{package}", "Steam", Text(i, "name") ?? "Untitled game", image, $"https://store.steampowered.com/app/{app}/", null, ends, parent));
                break;
            }
        }
        return found;
    }

    static object? Parse(string json) => new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(json);
    static object? Get(object? o, string name) => o is Dictionary<string, object> d && d.TryGetValue(name, out var v) ? v : null;
    static string? Text(object? o, string name) => Get(o, name) as string;
    static IEnumerable<object> List(object? o, string name) => Get(o, name) as object[] ?? [];
    static double? Number(object? o, string name) => Get(o, name) is { } v and (int or long or decimal or double) ? Convert.ToDouble(v) : null;
    static DateTimeOffset? Date(object? o, string name) =>
        DateTimeOffset.TryParse(Text(o, name), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d : null;
}
