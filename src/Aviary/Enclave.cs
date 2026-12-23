using System.Diagnostics;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
using WallyFireWall.Core;
using WallySecureEnclave.Core;

namespace Aviary;

/// <summary>
/// Beta Prep 3 (23 Dec 2026): Wally Secure Enclave, built into Aviary. Shields stops ads and trackers; this
/// stops sites and requests that are trying to do harm: fake sign-in pages, names made to look like a known
/// one, a page on the internet reaching for the router at home, a download in disguise, a link that starts a
/// Windows tool, a command a page hid on the clipboard.
///
/// <para><b>The rules</b> are in Enclave\Core, which nobody edits here (tools/enclave/sync.mjs). This class asks them,
/// and is the one place that says what Aviary does with the answer.</para>
///
/// <para><b>It contacts nobody.</b> The list of harmful sites ships with Aviary (Enclave\Lists, made by
/// tools/enclave/lists.mjs) and gets newer with each version. Fetching it here would be a new address for Aviary to
/// contact, which is Grant's to allow (SecurityPolicy).</para>
///
/// <para><b>It fails open.</b> A check that throws, runs long or has no list lets the page through: Aviary is
/// a browser first. And it never calls a site safe, only says what it stopped and why.</para>
/// </summary>
internal static class Enclave
{
    public const string Name = "Wally Secure Enclave";

    /// <summary>The main switch: sites, checked before they open.</summary>
    public const string SettingKey = "enclave";

    /// <summary>What pages load by themselves.</summary>
    public const string BackgroundKey = "enclaveBackground";
    public const string DownloadsKey = "enclaveDownloads";
    public const string CopiesKey = "enclaveCopies";

    /// <summary>The sites the person let through, separated by spaces.</summary>
    public const string AllowedKey = "enclaveAllowed";

    /// <param name="Host">The site it is about.</param>
    /// <param name="Why">One or two plain sentences.</param>
    /// <param name="By">Which check or list found it.</param>
    /// <param name="Rule">address, local, port, plain, download, protocol or paste.</param>
    internal sealed record Stop(string Host, string Why, string By, string Rule);

    /// <param name="Harmful">False for the list of popular sites, which stops nothing.</param>
    internal sealed record ListInfo(string Name, bool Harmful, int Sites, DateTimeOffset Taken, string Credit);

    /// <summary>The shipped files, by their name in Enclave\Lists\lists.json, and what each one is.</summary>
    private static readonly (string Id, DomainListProvider Provider)[] Shipped = 
    [
        ("phishing-database", Named(Providers.PhishingDatabase, "Phishing.Database")),
        ("popular-sites", Named(Providers.MajesticMillion, "Majestic Million")),
    ];

    /// <summary>The same list under the short name a person reads in a warning.</summary>
    private static DomainListProvider Named(DomainListProvider p, string name) => new()
    {
        Id = p.Id, Name = name, LayerId = p.LayerId, Publisher = p.Publisher, LicenceName = p.LicenceName, LicenceNotice = p.LicenceNotice, Credit = p.Credit,
        Files = p.Files, AllowedHosts = p.AllowedHosts,
    };

    // Set-up pages that routers answer themselves, and names that are meant to point at a device at home.
    private static readonly string[] HomeNames =
    [
        "ts.net", "fritz.box", "myfritz.box", "tplinkwifi.net", "tplinklogin.net", "tplinkrepeater.net", "tplinkmodem.net", "routerlogin.net", "routerlogin.com",
        "orbilogin.com", "orbilogin.net", "mywifiext.net", "asusrouter.com", "router.asus.com", "repeater.asus.com", "linksyssmartwifi.com", "miwifi.com", "speedport.ip",
        "easy.box", "tendawifi.com", "netisext.com", "ui.direct",
    ];

    // ── the checks, replaced whole when the lists change ───────────────────

    private sealed class Checks
    {
        private readonly FireWallEngine _engine;
        private readonly Dictionary<string, ListLayer> _lists = new();
        private readonly IDomainSet _popular;

        public RequestGuard Guard { get; }
        public IReadOnlyList<LoadedList> Loaded { get; }

        public Checks(IReadOnlyList<LoadedList> loaded)
        {
            Loaded = loaded;
            LoadedList? popular = loaded.FirstOrDefault(l => l.Provider.LayerId == Layers.PopularGuard);
            _popular = popular?.Parsed.Set ?? SortedDomainSet.Empty;
            PopularGuard guard = new();
            guard.Swap(popular);

            List<IFireWallLayer> layers = new();
            foreach (LoadedList list in loaded.Where(l => l.Provider.LayerId != Layers.PopularGuard))
            {
                ListLayer layer = new(list.Provider, guard);
                layer.Swap(list);
                _lists[layer.Id] = layer;
                layers.Add(layer);
            }

            layers.Add(new LookAlikeLayer(new LookAlikeAnalyzer(Brands.Default, guard)));
            _engine = new FireWallEngine(layers, _ => true);
            Guard = new RequestGuard(Decide) { WatchOnly = false };
            foreach (string name in HomeNames)
            {
                Guard.HomeNames.Add(name);
            }

            // The first run of any code is its slowest, and a layer that runs long is skipped. So the first run is not a real page.
            Guard.Check(new("https://example.com/"));
            Guard.CheckDownload("example.txt");
        }

        /// <summary>
        /// A very popular site that a list names as a whole is only noted, because such a
        /// listing is about pages on it. One page or shop on such a site, listed by its own name, is still stopped.
        /// </summary>
        public Decision Decide(string? address)
        {
            Decision d = _engine.Evaluate(address);
            if (!d.Warns || !HostName.TryParse(address, out NormalizedHost? host))
            {
                return d;
            }

            List<LayerVerdict> verdicts = d.Verdicts.Select(v =>
                v.Kind == VerdictKind.Flagged && _lists.TryGetValue(v.LayerId, out ListLayer? layer) && layer.Current is { } list
                && HostMatcher.Matches(list.Parsed.Set, host.Ascii, out string entry) && _popular.Contains(entry)
                    ? v with { Kind = VerdictKind.LowConfidence, Reasons = [new Reason(Reasons.PopularListed, list.Provider.Name)] }
                    : v).ToList();
            return new Decision(verdicts.Any(v => v.Kind == VerdictKind.Flagged) ? DecisionAction.Warn : DecisionAction.None, verdicts, d.Headline);
        }

        /// <summary>The list that names this address, or Aviary's own check.</summary>
        public string WhoFound(string address)
        {
            string? layer = Decide(address).Verdicts.FirstOrDefault(v => v.Kind == VerdictKind.Flagged)?.LayerId;
            return layer is not null && _lists.TryGetValue(layer, out ListLayer? list) ? list.Name : Name;
        }
    }

    private static readonly object Gate = new();
    private static volatile Checks _checks = new([]);
    private static int _loading;
    private static int _again;
    private static Checks? _tidied;

    /// <summary>Background answers by site: a page asks the same few servers for hundreds of things.</summary>
    private static readonly ConcurrentDictionary<string, Stop?> Answers = new(StringComparer.Ordinal);

    /// <summary>Raised on a background thread when the lists were read, or let go.</summary>
    public static event Action? ListsChanged;

    public static bool On => AppSettings.GetBool(SettingKey);

    /// <summary>Beside Aviary.exe, like the filter lists. Tests point it somewhere else, and only ever together with a scratch profile.</summary>
    internal static string ListsFolder { get; set; } = FindListsFolder();

    private static string FindListsFolder()
    {
        string? test = Environment.GetEnvironmentVariable("AVIARY_TEST_ENCLAVE_DIR");
        return AppPaths.IsScratchProfile && !string.IsNullOrWhiteSpace(test) && Path.IsPathFullyQualified(test)
            ? test
            : Path.Combine(AppContext.BaseDirectory, "Enclave", "Lists");
    }

    // ── the lists ──────────────────────────────────────────────────────────

    /// <summary>Reads the lists off this thread, below normal priority: a launch does not wait for them. Also after a switch changed.</summary>
    public static void Start()
    {
        if (Interlocked.Exchange(ref _loading, 1) == 1)
        {
            // Being read right now. A switch pressed meanwhile still counts: once more when that is done.
            Interlocked.Exchange(ref _again, 1);
            return;
        }

        new Thread(() =>
        {
            try
            {
                LoadNow();
            }
            catch (Exception ex)
            {
                // No list is better than no browser.
                Diagnostics.Swallowed(ex, "enclave: read the lists");
            }
            finally
            {
                Interlocked.Exchange(ref _loading, 0);
            }

            if (Interlocked.Exchange(ref _again, 0) == 1)
            {
                Start();
                return;
            }

            GiveBack();
        })
        { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Enclave lists" }.Start();
    }

    /// <summary>
    /// Reading the lists leaves four times what is kept behind, and .NET would hold on to it for as long as nothing else asks
    /// (measured: 55 MB, beside the 14 MB of lists). One full collection hands it back, but everything in Aviary stands still
    /// for it: 5 ms, and with lists twice this size 219 ms once on a PC with no processor to spare. So it waits for a moment
    /// when nobody is using Aviary. After ten minutes without one it is left to .NET.
    /// </summary>
    private static void GiveBack()
    {
        Checks read = _checks;
        if (ReferenceEquals(read, _tidied))
        {
            return;
        }

        for (int i = 1; i <= 120; i++)
        {
            Thread.Sleep(5000);
            if (!ReferenceEquals(read, _checks))
            {
                return;   // read again meanwhile, and that reading tidies up after itself
            }

            if (NobodyWaits(InFront(), IdleMs()))
            {
                _tidied = read;
                long start = Stopwatch.GetTimestamp();
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                Diagnostics.Perf("enclave-lists", new { sites = HarmfulSitesKnown, waitedS = i * 5, tidyMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds });
                return;
            }
        }
    }

    /// <summary>True when a short stop in Aviary goes unnoticed: another program is in front, or no key or mouse for ten seconds.</summary>
    internal static bool NobodyWaits(bool aviaryInFront, uint idleMs) => !aviaryInFront || idleMs >= 10_000;

    private static bool InFront()
    {
        _ = GetWindowThreadProcessId(GetForegroundWindow(), out uint owner);
        return owner == (uint)Environment.ProcessId;
    }

    private static uint IdleMs()
    {
        LastInput last = new() { Size = (uint)Marshal.SizeOf<LastInput>() };
        return GetLastInputInfo(ref last) ? unchecked((uint)Environment.TickCount - last.Tick) : 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInput
    {
        public uint Size;
        public uint Tick;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LastInput info);

    /// <summary>One load, on the calling thread. Switched off, the lists are let go instead.</summary>
    internal static void LoadNow()
    {
        if (On && _checks.Loaded.Count > 0)
        {
            return;   // they do not change while Aviary runs
        }

        _checks = new Checks(On ? ReadShipped() : []);
        Answers.Clear();
        ListsChanged?.Invoke();
    }

    private static List<LoadedList> ReadShipped()
    {
        List<LoadedList> loaded = new();
        string record = Path.Combine(ListsFolder, "lists.json");
        if (!File.Exists(record))
        {
            return loaded;
        }

        using JsonDocument saved = JsonDocument.Parse(File.ReadAllText(record));
        foreach (JsonElement list in saved.RootElement.GetProperty("lists").EnumerateArray())
        {
            string id = list.GetProperty("id").GetString() ?? string.Empty;
            try
            {
                if (Shipped.FirstOrDefault(s => s.Id == id).Provider is not { } provider)
                {
                    continue;
                }

                // GZip carries a checksum of its own, so a damaged file throws here instead of being half a list.
                byte[] data = new byte[Math.Clamp(list.GetProperty("bytes").GetInt32(), 0, 48_000_000)];
                using (GZipStream unpack = new(File.OpenRead(Path.Combine(ListsFolder, Path.GetFileName(list.GetProperty("file").GetString() ?? string.Empty))), CompressionMode.Decompress))
                {
                    unpack.ReadExactly(data);
                    if (unpack.ReadByte() >= 0)
                    {
                        throw new InvalidDataException("The list is longer than its record says.");
                    }
                }

                ParsedList parsed = ListParsing.ParseDomains(data, data.Length);
                DateTimeOffset taken = DateTimeOffset.ParseExact(list.GetProperty("taken").GetString() ?? string.Empty, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal);
                loaded.Add(new LoadedList(provider, parsed, new ListMeta(id, string.Empty, taken, list.GetProperty("sha256").GetString() ?? string.Empty,
                    data.Length, parsed.Entries, null, null, provider.LicenceName, provider.LicenceNotice, provider.Credit, 1, null)));
            }
            catch (Exception ex)
            {
                // One bad file does not cost the other.
                Diagnostics.Swallowed(ex, "enclave: read " + id);
            }
        }

        return loaded;
    }

    public static IReadOnlyList<ListInfo> LoadedLists => _checks.Loaded
        .Select(l => new ListInfo(l.Provider.Name, l.Provider.LayerId != Layers.PopularGuard, l.Parsed.Entries, l.Meta.FetchedUtc.ToLocalTime(), l.Provider.Credit)).ToList();

    /// <summary>Lists of harmful sites, not counting the one of popular sites that only softens them.</summary>
    public static int HarmfulSitesKnown => _checks.Loaded.Where(l => l.Provider.LayerId != Layers.PopularGuard).Sum(l => l.Parsed.Entries);

    // ── sites ──────────────────────────────────────────────────────────────

    /// <summary>
    /// A page about to open. Stopped when its name is on a list or made to look like a known one; and when a page on the
    /// internet, not the person, is what opens something at home or knocks on a door that is not for web pages.
    /// </summary>
    /// <param name="from">The page that opened it, or empty when the person did (typed, a bookmark, the Start Page).</param>
    public static Stop? CheckPage(string address, string from, bool isPrivate)
    {
        try
        {
            if (!On || !IsWeb(address) || !HostName.TryParse(address, out NormalizedHost? host) || Allowed(host.Ascii, isPrivate))
            {
                return null;
            }

            Checks checks = _checks;
            string? asker = IsWeb(from) ? from : null;
            foreach (GuardFinding f in checks.Guard.Check(new(address, RequestKind.Page, asker)).Findings)
            {
                bool stops = f.Rule switch
                {
                    "address" => f.Action >= GuardAction.Warn,
                    // Signing in to a program on this computer ends with the site sending you to 127.0.0.1 (RFC 8252). That is not an attack.
                    "local" => !IsThisComputer(host) && !AskerAllowed(asker, isPrivate),
                    "port" => asker is not null && !AskerAllowed(asker, isPrivate),
                    _ => false,
                };
                if (stops)
                {
                    return new Stop(host.Ascii, f.Text, f.Rule == "address" ? checks.WhoFound(address) : Name, f.Rule);
                }
            }

            return null;
        }
        catch (Exception ex)
        {
            Diagnostics.Swallowed(ex, "enclave: check a page");
            return null;
        }
    }

    /// <summary>
    /// Something a page loads by itself. Only what the checks refuse outright: a listed server, a device at home, a door
    /// that is not for web pages, an unencrypted part of an encrypted page. A name that merely looks like another is left
    /// alone here, because nobody reads the name of a server a page loads from.
    /// </summary>
    public static Stop? CheckBackground(string address, RequestKind kind, string page, bool isPrivate)
    {
        try
        {
            if (!On || !AppSettings.GetBool(BackgroundKey) || !(IsWeb(address) || IsSocket(address)) || !IsWeb(page))
            {
                return null;
            }

            string key = Origin(address) + "|" + kind + "|" + Origin(page) + (isPrivate ? "|p" : string.Empty);
            if (Answers.TryGetValue(key, out Stop? known))
            {
                return known;
            }

            Stop? answer = Background(address, kind, page, isPrivate);
            if (Answers.Count > 5000)
            {
                Answers.Clear();
            }

            Answers[key] = answer;
            return answer;
        }
        catch (Exception ex)
        {
            Diagnostics.Swallowed(ex, "enclave: check a request");
            return null;
        }
    }

    private static Stop? Background(string address, RequestKind kind, string page, bool isPrivate)
    {
        if (!HostName.TryParse(address, out NormalizedHost? host) || Allowed(host.Ascii, isPrivate) || AskerAllowed(page, isPrivate))
        {
            return null;
        }

        Checks checks = _checks;
        GuardFinding? f = checks.Guard.Check(new(address, kind, page)).Findings.FirstOrDefault(x => x.Action == GuardAction.Refuse);
        if (f is null)
        {
            return null;
        }

        string why = f.Rule == "local" && IsThisComputer(host) ? "A page on the internet is trying to talk to a program on this computer." : f.Text;
        return new Stop(host.Ascii, why, f.Rule == "address" ? checks.WhoFound(address) : Name, f.Rule);
    }

    // ── downloads, links and copied commands ───────────────────────────────

    /// <summary>
    /// A file about to be saved. Only what is refused outright: a program dressed as a document, a program sent without
    /// encryption, a file from a listed site. An ordinary program is left to "Warn before opening downloaded programs".
    /// </summary>
    public static Stop? CheckDownload(string path, string address, bool isPrivate)
    {
        try
        {
            if (!On || !AppSettings.GetBool(DownloadsKey))
            {
                return null;
            }

            string from = IsWeb(address) ? address : string.Empty;
            string host = HostName.TryParse(from, out NormalizedHost? site) ? site.Ascii : string.Empty;
            if (host.Length > 0 && Allowed(host, isPrivate))
            {
                return null;
            }

            Checks checks = _checks;
            string file = Unnumbered(Path.GetFileName(path));
            GuardFinding? f = checks.Guard.CheckDownload(file, from).Findings.FirstOrDefault(x => x.Action == GuardAction.Refuse);
            return f is null ? null : new Stop(host, f.Text, f.Rule == "address" ? checks.WhoFound(from) : Name, f.Rule);
        }
        catch (Exception ex)
        {
            Diagnostics.Swallowed(ex, "enclave: check a download");
            return null;
        }
    }

    /// <summary>A second copy of "invoice.pdf.exe" is saved as "invoice.pdf (1).exe", which would hide the trick from the check.</summary>
    internal static string Unnumbered(string file)
    {
        int dot = file.LastIndexOf('.');
        int open = dot < 0 ? -1 : file.LastIndexOf(" (", dot, StringComparison.Ordinal);
        return open > 0 && file[dot - 1] == ')' && dot - 1 > open + 2 && file[(open + 2)..(dot - 1)].All(char.IsAsciiDigit)
            ? file[..open] + file[dot..]
            : file;
    }

    /// <summary>A link to another program. Only the kinds that start a Windows tool or a script; the rest keep Windows' own question.</summary>
    public static Stop? CheckLink(string address, string page)
    {
        try
        {
            GuardFinding? f = On ? _checks.Guard.Check(new(address, RequestKind.Page, IsWeb(page) ? page : "https://example.com/")).Findings.FirstOrDefault(x => x.Action == GuardAction.Refuse) : null;
            return f is null ? null : new Stop(string.Empty, f.Text, Name, f.Rule);
        }
        catch (Exception ex)
        {
            Diagnostics.Swallowed(ex, "enclave: check a link");
            return null;
        }
    }

    /// <summary>Text a page put on the clipboard. Read here and forgotten: it is never kept, written or sent.</summary>
    public static Stop? CheckCopied(string text)
    {
        try
        {
            GuardFinding? f = On && AppSettings.GetBool(CopiesKey) ? _checks.Guard.CheckCopied(text).Findings.FirstOrDefault(x => x.Action == GuardAction.Refuse) : null;
            return f is null ? null : new Stop(string.Empty, f.Text, Name, f.Rule);
        }
        catch (Exception ex)
        {
            Diagnostics.Swallowed(ex, "enclave: check copied text");
            return null;
        }
    }

    // ── sites the person let through ───────────────────────────────────────

    /// <summary>Let through in a private window: until the last private window closes, never saved.</summary>
    private static readonly HashSet<string> PrivateAllowed = new(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<string> AllowedSites =>
        AppSettings.Get(AllowedKey).Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.OrdinalIgnoreCase).ToList();

    public static void Allow(string host, bool isPrivate)
    {
        string site = SiteKey(host);
        if (site.Length == 0)
        {
            return;
        }

        lock (Gate)
        {
            if (isPrivate)
            {
                PrivateAllowed.Add(site);
            }
            else if (!AllowedSites.Contains(site, StringComparer.OrdinalIgnoreCase))
            {
                AppSettings.Set(AllowedKey, string.Join(' ', AllowedSites.Append(site)));
            }
        }

        Answers.Clear();
    }

    public static void StopAllowing(string host)
    {
        string site = SiteKey(host);
        lock (Gate)
        {
            PrivateAllowed.Remove(site);
            AppSettings.Set(AllowedKey, string.Join(' ', AllowedSites.Where(s => !s.Equals(site, StringComparison.OrdinalIgnoreCase))));
        }

        Answers.Clear();
    }

    public static void StopAllowingAll()
    {
        lock (Gate)
        {
            PrivateAllowed.Clear();
            AppSettings.Set(AllowedKey, string.Empty);
        }

        Answers.Clear();
    }

    /// <summary>The last private window closed.</summary>
    public static void ForgetPrivate()
    {
        lock (Gate)
        {
            PrivateAllowed.Clear();
        }

        Answers.Clear();
    }

    /// <summary>
    /// Let through by the person. The name itself and what is under it, never its whole domain: letting through one
    /// page on a shared host must not let through everybody else's.
    /// </summary>
    public static bool Allowed(string host, bool isPrivate)
    {
        if (host.Length == 0)
        {
            return false;
        }

        lock (Gate)
        {
            return AllowedSites.Any(s => Under(host, s)) || (isPrivate && PrivateAllowed.Any(s => Under(host, s)));
        }
    }

    private static bool AskerAllowed(string? page, bool isPrivate) => page is not null && HostName.TryParse(page, out NormalizedHost? asker) && Allowed(asker.Ascii, isPrivate);

    private static bool Under(string host, string site) =>
        host.Equals(site, StringComparison.OrdinalIgnoreCase)
        || (host.Length > site.Length && host[^(site.Length + 1)] == '.' && host.EndsWith(site, StringComparison.OrdinalIgnoreCase));

    /// <summary>The name a choice is kept under. No spaces can be in it: the setting is a list separated by them.</summary>
    internal static string SiteKey(string host)
    {
        string name = HostName.TryParse(host.Trim(), out NormalizedHost? parsed) ? parsed.Ascii : string.Empty;
        name = name.StartsWith("www.", StringComparison.Ordinal) && name.Count(c => c == '.') > 1 ? name[4..] : name;
        return name.Contains(' ') ? string.Empty : name;
    }

    // ── since Aviary opened, in memory only ────────────────────────────────

    private static readonly ConcurrentDictionary<string, int> Counts = new();

    /// <param name="kind">site, background, download, link or copy.</param>
    public static void Count(string kind) => Counts.AddOrUpdate(kind, 1, (_, n) => n + 1);

    public static int Counted(string kind) => Counts.TryGetValue(kind, out int n) ? n : 0;

    // ── small parts ────────────────────────────────────────────────────────

    private static bool IsWeb(string? url) => url is not null
        && (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase));

    private static bool IsSocket(string url) =>
        url.StartsWith("wss://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("ws://", StringComparison.OrdinalIgnoreCase);

    /// <summary>Scheme, name and door: everything before the path. All a background answer depends on.</summary>
    private static string Origin(string url)
    {
        int start = url.IndexOf("://", StringComparison.Ordinal) + 3;
        int end = url.AsSpan(start).IndexOfAny('/', '?', '#');
        return end < 0 ? url : url[..(start + end)];
    }

    private static bool IsThisComputer(NormalizedHost host) => host.Ip is { } ip
        ? System.Net.IPAddress.IsLoopback(ip) || (ip.IsIPv4MappedToIPv6 && System.Net.IPAddress.IsLoopback(ip.MapToIPv4()))
        : host.Ascii is "localhost" || host.Ascii.EndsWith(".localhost", StringComparison.Ordinal);
}
