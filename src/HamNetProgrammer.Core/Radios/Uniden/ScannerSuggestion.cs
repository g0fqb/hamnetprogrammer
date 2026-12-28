using System.Globalization;
using System.Text.RegularExpressions;
using HamNetProgrammer.Core.Radios.Ferrite;

namespace HamNetProgrammer.Core.Radios.Uniden;

/// <summary>
/// Picks which library frequencies are worth a place on the scanner, and arranges them in banks. Airfield channels are
/// chosen by distance. Aircraft talking to each other or to area control are kept wherever they are, because at
/// altitude they carry well over 100 miles. Anything marked as heard is always kept.
/// </summary>
public static class ScannerSuggestion
{
    /// <param name="OwnGroups">Groups to include whatever their distance.</param>
    /// <param name="Banks">Banks to fill, counting from bank 1.</param>
    public sealed record Options(double Latitude, double Longitude, double AirfieldMiles, IReadOnlySet<string> OwnGroups, int Banks = Bc125Banks.BankCount, bool Business = true);

    /// <summary>One sort of traffic, nearest first where that is known. For radios that have named zones rather than banks.</summary>
    public sealed record Section(string Name, IReadOnlyList<Bc125LibraryChannel> Channels);

    public sealed record Bank(int Number, string Contents, int Count);

    /// <param name="TooFar">Airfields and ranges beyond the distance, and controllers abroad.</param>
    /// <param name="NoPlace">Imported rows that don't say where they are.</param>
    /// <param name="Business">How many of the channels are local businesses. They only fill places nothing else wants.</param>
    /// <param name="Airborne">How many of the channels are airborne traffic.</param>
    /// <param name="NoRoom">Worth having, but the banks were full.</param>
    public sealed record Plan(IReadOnlyList<Bc125Channel> Channels, IReadOnlyList<Bank> Banks, int TooFar, int NoPlace, int NoRoom, int Airborne, int Business);

    private enum Kind { Airfield, Airborne, Own, Business, TooFar, NoPlace, NotWanted }

    private sealed record Item(Bc125LibraryChannel Channel, Kind Kind, int Order, string Section, double Miles);

    private const double KmPerMile = 1.609344;

    // In bank order, so that switching a bank off drops one sort of traffic. Matched at the start of UKAFG's full name.
    private static readonly (string Section, Regex Match)[] Airborne =
    [
        ("Common and NATO", new(@"^(Common |NATO )", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Swanwick Mil", new(@"^Swanwick", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Air defence", new(@"^(Air Defence|Exercise) ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Refuelling", new(@"^(RAF|USAF|Royal Air Force)\b.*(Refuel|\bAAR)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Air to air", new(@"^(RAF|USAF|Royal Navy)\b.*(Air to Air|Ship to Air|\bA-A\b|Tactical)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
        ("Visiting air forces", new(@"(Air to Air|Air Refuelling)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
    ];

    private static readonly Regex AreaControlAbroad = new(@"\b(UAC|ATCC|ACC|Dutch Mil|French Military)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex AirfieldCode = new(@"\(([A-Z]{4})\)", RegexOptions.CultureInvariant);

    public const string BusinessSection = "Local business";

    /// <summary>What a UBC125XLT can tune.</summary>
    public static bool ScannerCovers(long hz) => hz is (>= 25_000_000 and <= 88_000_000) or (>= 108_000_000 and <= 174_000_000) or (>= 225_000_000 and <= 512_000_000);

    /// <summary>The airfield, airborne and local business traffic worth having, without the user's own groups.</summary>
    public static List<Section> Sections(IEnumerable<Bc125LibraryChannel> library, Options options)
    {
        var chosen = library.Select(c => Classify(c, options)).Where(i => i.Kind is Kind.Airfield or Kind.Airborne or Kind.Business)
            .GroupBy(i => i.Channel.FrequencyHz)
            .Select(g => g.OrderByDescending(i => i.Channel.Heard).ThenBy(i => i.Kind).ThenBy(i => i.Miles).ThenBy(i => i.Order).First());
        return chosen.GroupBy(i => (i.Kind, i.Order, Name: i.Kind == Kind.Airfield ? "Airfields" : i.Section))
            .OrderBy(g => g.Key.Kind).ThenBy(g => g.Key.Order)
            .Select(g => new Section(g.Key.Name, g.OrderBy(i => i.Miles).ThenBy(i => i.Channel.FrequencyHz).Select(i => i.Channel).ToList()))
            .ToList();
    }

    public static Plan Build(IEnumerable<Bc125LibraryChannel> library, Options options, IReadOnlyList<Bc125Channel> current)
    {
        var items = library.Where(c => ScannerCovers(c.FrequencyHz)).Select(c => Classify(c, options)).ToList();

        // Where two of the user's groups share a frequency, the shorter list is the more deliberate choice of name.
        var groupSizes = items.Where(i => i.Kind == Kind.Own).GroupBy(i => i.Section).ToDictionary(g => g.Key, g => g.Count());

        // One channel per frequency: a second name for it would only waste a place.
        var chosen = items.Where(i => i.Kind is Kind.Airfield or Kind.Airborne or Kind.Own or Kind.Business)
            .GroupBy(i => i.Channel.FrequencyHz)
            .Select(g => g.OrderByDescending(i => i.Channel.Heard).ThenBy(i => i.Kind == Kind.Own ? groupSizes[i.Section] : int.MaxValue).ThenBy(i => i.Kind).ThenBy(i => i.Miles).ThenBy(i => i.Order).First())
            .ToList();
        var kept = chosen.Select(i => i.Channel.FrequencyHz).ToHashSet();
        var tooFar = items.Where(i => i.Kind == Kind.TooFar && !kept.Contains(i.Channel.FrequencyHz)).Select(i => i.Channel.FrequencyHz).Distinct().Count();
        var noPlace = items.Where(i => i.Kind == Kind.NoPlace && !kept.Contains(i.Channel.FrequencyHz)).Select(i => i.Channel.FrequencyHz).Distinct().Count();

        List<Item> Of(Kind kind) => chosen.Where(i => i.Kind == kind)
            .OrderBy(i => i.Order).ThenBy(i => i.Section, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Miles).ThenBy(i => i.Channel.FrequencyHz).ToList();
        static int BanksFor(int count) => (count + Bc125Banks.ChannelsPerBank - 1) / Bc125Banks.ChannelsPerBank;

        // Airfields and the user's own get whole banks first; what flies fills the ones between.
        var own = Of(Kind.Own);
        var airfields = Of(Kind.Airfield);
        var airborne = Of(Kind.Airborne);
        var business = Of(Kind.Business);
        var ownBanks = Math.Min(Math.Max(BanksFor(own.Count), business.Count > 0 ? 1 : 0), options.Banks);
        var airfieldBanks = Math.Min(BanksFor(airfields.Count), options.Banks - ownBanks);
        var airborneBanks = Math.Min(BanksFor(airborne.Count), options.Banks - ownBanks - airfieldBanks);

        // Local businesses fill what the user's own leave, nearest first, and any banks still spare.
        ownBanks += Math.Min(options.Banks - ownBanks - airfieldBanks - airborneBanks, Math.Max(0, BanksFor(own.Count + business.Count) - ownBanks));
        var businessFits = business.OrderByDescending(i => i.Channel.Heard).Take(Math.Max(0, ownBanks * Bc125Banks.ChannelsPerBank - own.Count)).ToHashSet();
        own.AddRange(business.Where(businessFits.Contains));

        var channels = new List<Bc125Channel>();
        var banks = new List<Bank>();
        var noRoom = 0;
        var nextBank = 1;
        foreach (var (list, count) in new[] { (airfields, airfieldBanks), (airborne, airborneBanks), (own, ownBanks) })
        {
            var room = count * Bc125Banks.ChannelsPerBank;
            noRoom += Math.Max(0, list.Count - room);
            // If it won't all fit, what has been heard is kept ahead of what hasn't.
            var keep = list.OrderByDescending(i => i.Channel.Heard).Take(room).ToHashSet();
            foreach (var group in list.Where(keep.Contains).Chunk(Bc125Banks.ChannelsPerBank))
            {
                var first = Bc125Banks.GetChannelRange(nextBank).First;
                channels.AddRange(group.Select((item, i) => ToScannerChannel(item.Channel, first + i, current)));
                banks.Add(new Bank(nextBank, Describe(group), group.Length));
                nextBank++;
            }
        }
        return new Plan(channels, banks, tooFar, noPlace, noRoom, Math.Min(airborne.Count, airborneBanks * Bc125Banks.ChannelsPerBank), businessFits.Count);
    }

    private static string Describe(IReadOnlyList<Item> items) => items[0].Kind == Kind.Airfield
        ? $"Airfields, {Math.Floor(items.Min(i => i.Miles)):0} to {Math.Ceiling(items.Max(i => i.Miles)):0} miles"
        : string.Join(", ", items.Select(i => i.Section).Distinct());

    private static Bc125Channel ToScannerChannel(Bc125LibraryChannel c, int index, IReadOnlyList<Bc125Channel> current)
    {
        // Keep the tone, delay, lockout and priority already set for it on the scanner.
        var existing = current.FirstOrDefault(x => x.FrequencyHz == c.FrequencyHz);
        return existing is not null
            ? existing with { Index = index, Name = c.Name, Modulation = c.Modulation }
            : new Bc125Channel { Index = index, Name = c.Name, FrequencyHz = c.FrequencyHz, Modulation = c.Modulation, ToneCode = Bc125ToneCodes.None, DelaySeconds = 2 };
    }

    private static Item Classify(Bc125LibraryChannel c, Options o)
    {
        if (c.Latitude is { } latitude && c.Longitude is { } longitude && !c.Mine && !(c.Group.Length > 0 && o.OwnGroups.Contains(c.Group)))
        {
            var away = FrequencyListReader.DistanceKm(o.Latitude, o.Longitude, latitude, longitude) / KmPerMile;
            return new Item(c, o.Business || c.Heard ? Kind.Business : Kind.NotWanted, 0, BusinessSection, away);
        }

        // An imported frequency in a group that isn't wanted is still judged on where it is.
        var wanted = (c.Mine || c.Group.Length > 0) && o.OwnGroups.Contains(c.Group) || c.Mine && c.Heard;
        if (c.Mine || wanted)
        {
            return new Item(c, wanted ? Kind.Own : Kind.NotWanted, 0, c.Group.Length > 0 ? c.Group : "Your own", 0);
        }

        // A shared frequency lists each user, separated by semicolons. The best of them decides.
        Item? best = null;
        foreach (var part in Visible(c.Notes).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var item = ClassifyPart(c, part, o);
            if (best is null || item.Kind < best.Kind || (item.Kind == best.Kind && item.Miles < best.Miles)) best = item;
        }
        best ??= new Item(c, Kind.NoPlace, 0, "", 0);
        // Heard is proof enough, wherever it is.
        if (!c.Heard || best.Kind is not (Kind.TooFar or Kind.NoPlace)) return best;
        return best.Miles > 0 ? best with { Kind = Kind.Airfield } : best with { Kind = Kind.Airborne, Order = -1, Section = "Heard" };
    }

    private static Item ClassifyPart(Bc125LibraryChannel c, string part, Options o)
    {
        for (var i = 0; i < Airborne.Length; i++)
            if (Airborne[i].Match.IsMatch(part) && !AreaControlAbroad.IsMatch(part))
                return new Item(c, Kind.Airborne, i, Airborne[i].Section, 0);

        if (FindPlace(part) is { } place)
        {
            var miles = FrequencyListReader.DistanceKm(o.Latitude, o.Longitude, place.Lat, place.Lon) / KmPerMile;
            return new Item(c, miles <= o.AirfieldMiles ? Kind.Airfield : Kind.TooFar, 0, "", miles);
        }
        return new Item(c, AreaControlAbroad.IsMatch(part) || AirfieldCode.IsMatch(part) ? Kind.TooFar : Kind.NoPlace, 0, "", 0);
    }

    /// <summary>Where an airfield or range named in a UKAFG description is, or null if it isn't one this knows.</summary>
    public static (double Lat, double Lon)? FindPlace(string description)
    {
        foreach (Match m in AirfieldCode.Matches(description))
            if (Airfields.Value.TryGetValue(m.Groups[1].Value, out var at)) return at;
        foreach (var (name, lat, lon) in Ranges)
            if (description.Contains(name, StringComparison.OrdinalIgnoreCase)) return (lat, lon);
        return null;
    }

    // UKAFG's names have invisible characters part-way through, which would stop them matching.
    private static string Visible(string text) => string.Concat(text.Where(ch => char.GetUnicodeCategory(ch) != UnicodeCategory.Format));

    // Places UKAFG lists without an airfield code. Approximate, which is enough to judge what is in range.
    private static readonly (string Name, double Lat, double Lon)[] Ranges =
    [
        ("Donna Nook", 53.47, 0.15), ("Holbeach", 52.87, 0.15), ("Stanta", 52.50, 0.75), ("Sculthorpe", 52.85, 0.77),
        ("Weston-on-the-Green", 51.88, -1.22), ("Salisbury Plain", 51.22, -1.95), ("Porton Down", 51.13, -1.70),
        ("Donnington", 52.71, -2.43), ("MOD Stafford", 52.84, -2.10), ("Chivenor", 51.09, -4.15), ("St Mawgan", 50.44, -5.00),
        ("Plymouth Mil", 50.35, -4.12), ("Castlemartin", 51.64, -5.02), ("Manorbier", 51.64, -4.80), ("Pembrey", 51.71, -4.33),
        ("West Freugh", 54.85, -4.95), ("Luce Bay", 54.83, -4.90), ("Eskmeals", 54.32, -3.40), ("Tain", 57.82, -3.97),
        ("Cape Wrath", 58.60, -4.90), ("Hebrides", 57.36, -7.38), ("Butec", 57.45, -5.85),
    ];

    // ICAO code, latitude, longitude, from OurAirports (public domain).
    private static readonly Lazy<Dictionary<string, (double Lat, double Lon)>> Airfields = new(() => AirfieldTable
        .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(e => e.Split(' '))
        .ToDictionary(e => e[0], e => (double.Parse(e[1], CultureInfo.InvariantCulture), double.Parse(e[2], CultureInfo.InvariantCulture))));

    private const string AirfieldTable = """
        EGAA 54.66 -6.22; EGAB 54.40 -7.65; EGAC 54.62 -5.87; EGAD 54.58 -5.69; EGAE 55.04 -7.16; EGAH -75.57 -25.52; EGAR -67.57 -68.13; EGAT -74.85 -71.57;
        EGBB 52.45 -1.75; EGBC 51.93 -2.05; EGBD 52.86 -1.62; EGBE 52.37 -1.48; EGBF 52.23 -0.46; EGBG 52.61 -1.03; EGBJ 51.89 -2.17; EGBK 52.31 -0.79;
        EGBM 52.81 -1.77; EGBN 52.92 -1.08; EGBO 52.52 -2.26; EGBP 51.67 -2.06; EGBS 52.24 -2.88; EGBT 52.04 -1.10; EGBV 52.07 -1.01; EGBW 52.19 -1.61;
        EGCA 53.30 -1.43; EGCB 53.47 -2.39; EGCC 53.35 -2.28; EGCF 53.56 -0.86; EGCG 53.31 0.17; EGCH 53.30 -4.62; EGCJ 53.79 -1.22; EGCK 53.10 -4.34;
        EGCL 52.74 -0.03; EGCM 53.83 -1.19; EGCR 53.16 -2.57; EGCS 53.38 -0.68; EGCT 52.93 -2.65; EGCV 52.83 -2.77; EGCW 52.63 -3.15; EGCY 51.69 -1.92;
        EGDC 51.09 -4.15; EGDI 50.96 -2.94; EGDJ 51.29 -1.78; EGDK 51.31 -2.11; EGDM 51.15 -1.75; EGDN 51.25 -1.75; EGDO 50.00 -5.23; EGDP 50.57 -2.45;
        EGDR 50.09 -5.26; EGDW 50.96 -2.94; EGDX 51.41 -3.43; EGDY 51.01 -2.64; EGEA 57.12 -2.32; EGEC 55.44 -5.69; EGED 59.19 -2.77; EGEF 59.53 -1.63;
        EGEG 55.86 -4.30; EGEH 60.38 -0.93; EGEI 57.25 -5.83; EGEJ 55.66 -5.76; EGEL 56.60 -6.62; EGEN 59.37 -2.43; EGEO 56.46 -5.40; EGEP 59.35 -2.90;
        EGER 59.16 -2.64; EGES 59.25 -2.58; EGET 60.19 -1.24; EGEW 59.35 -2.95; EGEY 56.06 -6.24; EGEZ 52.76 -2.93; EGFA 52.12 -4.56; EGFC 51.47 -3.14;
        EGFD 52.81 -4.12; EGFE 51.83 -4.96; EGFF 51.40 -3.34; EGFH 51.60 -4.07; EGFP 51.71 -4.31; EGGD 51.38 -2.72; EGGP 53.33 -2.85; EGGW 51.87 -0.37;
        EGHA 50.97 -2.15; EGHC 50.10 -5.67; EGHE 49.91 -6.29; EGHF 50.81 -1.20; EGHG 50.94 -2.66; EGHH 50.78 -1.84; EGHI 50.95 -1.36; EGHJ 50.68 -1.11;
        EGHK 50.13 -5.51; EGHL 51.19 -1.03; EGHN 50.65 -1.18; EGHO 51.21 -1.60; EGHP 51.19 -1.23; EGHQ 50.44 -5.00; EGHR 50.86 -0.76; EGHS 50.99 -2.36;
        EGHT 49.95 -6.33; EGHU 50.93 -3.99; EGHY 50.28 -5.14; EGJA 49.71 -2.21; EGJB 49.44 -2.60; EGJJ 49.21 -2.20; EGKA 50.84 -0.30; EGKB 51.33 0.03;
        EGKC 50.80 -0.66; EGKE 51.21 0.83; EGKG 50.90 -0.74; EGKH 51.16 0.64; EGKK 51.15 -0.19; EGKL 50.88 0.15; EGKN 51.31 -0.10; EGKR 51.21 -0.14;
        EGKT 55.88 -3.40; EGLA 50.50 -4.67; EGLB 51.35 -0.47; EGLC 51.51 0.06; EGLD 51.59 -0.51; EGLF 51.28 -0.78; EGLJ 51.68 -1.08; EGLK 51.32 -0.85;
        EGLL 51.47 -0.46; EGLM 51.50 -0.77; EGLP 51.38 -1.17; EGLS 51.10 -1.78; EGLT 51.42 -0.66; EGLW 51.47 -0.18; EGMA 52.08 0.06; EGMC 51.57 0.69;
        EGMD 50.96 0.94; EGMF 51.33 0.60; EGMJ 52.17 -0.15; EGML 51.53 0.24; EGMT 51.54 0.37; EGNC 54.94 -2.81; EGNE 53.28 -0.95; EGNF 53.32 -1.20;
        EGNG 54.21 -1.29; EGNH 53.77 -3.03; EGNI 53.17 0.33; EGNJ 53.58 -0.35; EGNL 54.13 -3.27; EGNM 53.87 -1.66; EGNO 53.75 -2.88; EGNP 53.88 -1.66;
        EGNR 53.18 -2.98; EGNS 54.08 -4.62; EGNT 55.04 -1.69; EGNU 53.98 -0.86; EGNV 54.51 -1.43; EGNW 53.32 -0.35; EGNX 52.83 -1.33; EGNY 53.90 -0.36;
        EGOE 52.87 -2.53; EGOM 55.05 -2.55; EGOQ 53.26 -4.37; EGOS 52.80 -2.67; EGOV 53.25 -4.54; EGOW 53.58 -3.06; EGPA 58.96 -2.91; EGPB 59.88 -1.30;
        EGPC 58.46 -3.09; EGPD 57.20 -2.20; EGPE 57.54 -4.05; EGPF 55.87 -4.43; EGPG 55.97 -3.98; EGPH 55.95 -3.37; EGPI 55.68 -6.26; EGPJ 56.18 -3.22;
        EGPK 55.50 -4.58; EGPL 57.48 -7.36; EGPN 56.45 -3.03; EGPO 58.22 -6.33; EGPR 57.02 -7.44; EGPS 57.52 -1.86; EGPT 56.44 -3.37; EGPU 56.50 -6.87;
        EGPW 60.75 -0.85; EGQK 57.65 -3.56; EGQL 56.37 -2.87; EGQM 55.42 -1.60; EGQS 57.71 -3.34; EGSA 52.63 0.93; EGSC 52.21 0.17; EGSD 52.64 1.72;
        EGSF 52.47 -0.25; EGSG 51.65 0.16; EGSH 52.68 1.28; EGSI 52.64 0.29; EGSJ 52.51 1.42; EGSL 51.90 0.45; EGSM 52.44 1.62; EGSO 52.17 1.11;
        EGSP 52.56 -0.39; EGSQ 51.78 1.13; EGSR 51.91 0.68; EGSS 51.88 0.23; EGST 52.08 0.98; EGSU 52.09 0.13; EGSV 52.50 1.05; EGSW 52.24 0.35;
        EGSX 51.72 0.15; EGSY 51.41 -3.43; EGTB 51.61 -0.81; EGTC 52.07 -0.62; EGTD 51.12 -0.54; EGTE 50.73 -3.41; EGTF 51.35 -0.56; EGTH 52.08 -0.32;
        EGTK 51.84 -1.32; EGTN 51.93 -1.43; EGTO 51.35 0.50; EGTP 50.33 -5.18; EGTR 51.66 -0.33; EGTU 50.86 -3.23; EGTW 51.63 -2.01; EGUB 51.61 -1.10;
        EGUC 52.12 -4.56; EGUD 51.69 -1.32; EGUH 51.68 -0.80; EGUL 52.41 0.56; EGUN 52.36 0.49; EGUW 52.13 0.96; EGUY 52.36 -0.11; EGVA 51.68 -1.79;
        EGVF 50.83 -1.17; EGVH 52.08 -2.80; EGVI 52.81 -2.40; EGVL 51.87 -1.69; EGVN 51.75 -1.58; EGVO 51.23 -0.94; EGVP 51.14 -1.57; EGWA 51.21 -1.53;
        EGWC 52.64 -2.31; EGWE 52.02 -0.30; EGWN 51.79 -0.74; EGWU 51.55 -0.42; EGXC 53.09 -0.17; EGXE 54.30 -1.54; EGXG 53.83 -1.19; EGXH 52.34 0.77;
        EGXT 52.61 -0.48; EGXW 53.17 -0.52; EGXY 53.02 -0.91; EGXZ 54.20 -1.38; EGYD 53.03 -0.49; EGYE 52.96 -0.56; EGYI 53.31 0.17; EGYJ 53.95 -1.19;
        EGYM 52.65 0.55; EGYO 53.50 0.06; EGYP -51.82 -58.45; EGZL 57.10 -3.89; EIAB 53.59 -7.64; EIAC 53.42 -7.95; EIAH 53.44 -6.26; EIBA 53.51 -6.24;
        EIBB 53.51 -6.24; EIBF 53.16 -7.27; EIBN 51.68 -9.49; EIBR 53.07 -7.90; EIBT 54.22 -10.03; EICA 53.23 -9.47; EICD 53.54 -7.06; EICK 51.84 -8.49;
        EICL 53.25 -7.12; EICM 53.30 -8.94; EICN 52.67 -8.68; EIDG 53.42 -6.55; EIDL 55.04 -8.34; EIDW 53.43 -6.26; EIER 52.81 -8.28; EIFR 54.49 -8.24;
        EIGM 53.65 -6.23; EIGN 53.18 -6.64; EIHH 53.70 -6.65; EIHN 52.85 -6.55; EIIF 52.30 -6.68; EIIH 52.89 -7.26; EIIM 53.11 -9.65; EIIR 53.06 -9.51;
        EIKH 53.06 -6.86; EIKK 52.65 -7.30; EIKN 53.91 -8.82; EIKY 52.18 -9.52; EILT 54.95 -7.67; EIME 53.30 -6.45; EIMH 53.64 -6.88; EIMN 53.09 -9.57;
        EIMP 53.45 -7.24; EIMS 52.93 -8.42; EINC 53.07 -6.05; EINN 52.70 -8.92; EIRE 52.40 -9.34; EIRT 52.11 -8.98; EISB 53.63 -7.01; EISG 54.28 -8.60;
        EISP 52.85 -9.41; EISS 53.56 -6.09; EITB 53.88 -8.49; EITM 53.57 -6.74; EIWF 52.19 -7.09; EIWT 53.35 -6.49;
        """;
}
