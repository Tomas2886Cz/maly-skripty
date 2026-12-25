using Freebie;

byte[] Z(string s) => [.. System.Text.Encoding.ASCII.GetBytes(s), 0];
int bad = 0;
void Check(string what, bool ok) { Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}"); if (!ok) bad++; }

// Steam: shapes copied from real answers of 2026-12-24.
string Item(int id, int type, string option) => $$"""{"id":{{id}},"appid":{{id}},"type":{{type}},"name":"Game {{id}}","is_free_temporarily":true,"assets":{"asset_url_format":"steam/apps/{{id}}/${FILENAME}?t=1","header":"abc/header.jpg"},"related_items":{"parent_appid":{{id * 10}}},"purchase_options":[{{option}}]}""";
string Keep = """{"packageid":77,"final_price_in_cents":"0","discount_pct":100,"is_free_to_keep":true,"free_to_keep_ends":1798221600}""";
string Sale = """{"packageid":78,"final_price_in_cents":"599","discount_pct":80}""";
var steam = Stores.ParseSteamItems("{\"response\":{\"store_items\":[" + string.Join(",", Item(1, 0, Sale + "," + Keep), Item(2, 4, Keep), Item(3, 0, Sale), Item(4, 0, ""), Item(5, 4, Keep), Item(6, 4, Keep), Item(7, 0, Keep)) + "]}}", [50, 60, 6, 7]);
Check("Steam keeps the free game and the add-on of an owned game, not owned games, other or owned add-ons, sales or free weekends", string.Join(",", steam.Select(g => g.Key)) == "steam:1:77,steam:5:77" && steam[1].Parent == 50);
Check("Steam end time", steam[0].Ends == DateTimeOffset.FromUnixTimeSeconds(1798221600));
Check("Steam image", steam[0].Image == "https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/1/abc/header.jpg?t=1");
Check("Steam search without results", Stores.ParseSteamSearch("""{"total_count":0,"results_html":"<p>none</p>"}""").Count == 0);
bool threw = false;
try { Stores.ParseSteamSearch("""{"total_count":5,"results_html":"<p>new layout</p>"}"""); } catch (FormatException) { threw = true; }
Check("Steam layout change is an error, not an empty list", threw);

byte[] packages = [0x28, 0x55, 0x56, 6, 1, 0, 0, 0, 9, 0, 0, 0, .. new byte[32], 0, .. Z("9"), 0, .. Z("appids"), 2, .. Z("0"), 50, 0, 0, 0, 8, 2, .. Z("status"), 7, 0, 0, 0, 8, 8, 255, 255, 255, 255];
var parsed = SteamLibrary.ParsePackages(packages);
Check("Steam package list", parsed.Count == 1 && parsed[9].SequenceEqual([50]));
var sequence = SteamLibrary.Scramble(new byte[1000], 1234);
Check("Steam license scrambling matches a separate implementation", sequence.Take(12).SequenceEqual(new byte[] { 71, 66, 119, 124, 102, 117, 74, 116, 87, 46, 41, 80 }) && sequence.Sum(b => b) == 79227);
// Package 300 is held, 9 has expired; then the checksum.
byte[] licenses = SteamLibrary.Scramble([8, 1, 0x12, 6, 8, 0xAC, 2, 0x38, 0x80, 4, 0x12, 4, 8, 9, 0x38, 8, 1, 2, 3, 4], 1234);
Check("Steam licenses leave out expired ones", SteamLibrary.ParseLicenses(licenses, 1234).SetEquals([300]));
threw = false;
try { SteamLibrary.ParseLicenses(licenses, 99); } catch (Exception) { threw = true; }
Check("another account's licenses are an error", threw);
var accounts = SteamLibrary.ParseAccounts("""
    "users"
    {
        "76561197960265729" { "AccountName" "one" "PersonaName" "Al \"{x}\" & Co" "Timestamp" "5" }
        "76561197960265730"
        {
            "AccountName"  "two"
            "PersonaName"  "Bo"
            "timestamp"    "9"
        }
    }
    """);
Check("Steam accounts", accounts.Count == 2 && accounts[0].Name == "Al \"{x}\" & Co" && accounts[0].Number == 1 && accounts[1].LastUsed == 9);

// Epic
string Offer(string title, string slug, string kind, string promotions) => $$"""{"id":"{{title}}","title":"{{title}}","offerType":"{{kind}}","productSlug":"{{slug}}","keyImages":[],"catalogNs":{"mappings":null},"offerMappings":[],"promotions":{{promotions}}}""";
string When(string list, int left) => $$"""{"{{list}}":[{"promotionalOffers":[{"startDate":"2026-12-23T16:00:00.000Z","endDate":"2026-12-24T16:00:00.000Z","discountSetting":{"discountPercentage":{{left}} } }]}]}""";
var epic = Stores.ParseEpic("{\"data\":{\"Catalog\":{\"searchStore\":{\"elements\":[" + string.Join(",", Offer("A", "a-1/home", "BASE_GAME", When("promotionalOffers", 0)), Offer("B", "b", "BASE_GAME", When("promotionalOffers", 50)),
    Offer("C", "[]", "OTHERS", When("upcomingPromotionalOffers", 0)), Offer("D", "d", "BASE_GAME", "null"), Offer("E", "e", "ADD_ON", When("promotionalOffers", 0)),
    Offer("F", "f", "BUNDLE", When("promotionalOffers", 0))) + "]}}}}");
Check("Epic skips sales, add-ons and games without an offer", string.Concat(epic.Select(g => g.Title)) == "ACF");
Check("Epic links", epic[0].Url.EndsWith("/p/a-1") && epic[1].Url.EndsWith("/free-games") && epic[2].Url.EndsWith("/bundles/f"));
var noon = DateTimeOffset.Parse("2026-12-24T12:00:00Z");
Check("Epic offer is on before its end and off at it", epic[0].IsOn(noon) && !epic[0].IsOn(epic[0].Ends!.Value));

// Timing
var end = epic[0].Ends!.Value;
Check("usual pause", Checker.Next(noon, epic, false) == noon.AddMinutes(30));
Check("checks right after a change", Checker.Next(end.AddMinutes(-10), epic, false) == end.AddSeconds(30));
Check("keeps looking just after a change", Checker.Next(end.AddMinutes(2), epic, false) == end.AddMinutes(5));
Check("retries soon after a failure", Checker.Next(noon, [], true) == noon.AddMinutes(3));

if (args.Contains("--live"))
{
    Console.WriteLine($"Steam library: {SteamLibrary.Owned()?.Count} apps, {SteamLibrary.Accounts().Count} account(s)");
    var epicNow = Stores.Epic(Settings.Country);
    foreach (var (name, list) in new[] { ("Epic", await epicNow), ("Steam", await Stores.Steam(Settings.Country)) })
    {
        Console.WriteLine($"{name}, {Settings.Country}: {list.Count}");
        foreach (var g in list) Console.WriteLine($"  {g}");
    }
}
return bad;
