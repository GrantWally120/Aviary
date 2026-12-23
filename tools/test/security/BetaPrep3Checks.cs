using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using Aviary;
using WallyFireWall.Core;
using WallySecureEnclave.Core;

/// <summary>
/// Beta Prep 3 (23 Dec 2026) - Wally Secure Enclave inside Aviary (Enclave.cs). Compiled from the shipping source. The lists
/// here are small made-up ones in a scratch folder; nothing touches a real profile or the network.
/// The names used are ones nobody can register (.example, .test, .invalid), or well-known real sites that must be let through.
/// </summary>
internal static class BetaPrep3Checks
{
    private const string Listed = "Phishing.Database";

    public static void Run(Action<string, bool> check)
    {
        string folder = Path.Combine(Path.GetTempPath(), "aviary-enclave-" + Guid.NewGuid().ToString("N"));
        string shipped = Enclave.ListsFolder;
        Enclave.ListsFolder = folder;
        foreach (string key in new[] { Enclave.SettingKey, Enclave.BackgroundKey, Enclave.DownloadsKey, Enclave.CopiesKey })
        {
            AppSettings.Set(key, "true");
        }

        try
        {
            WithoutLists(check);
            WriteLists(folder, "bad-sign-in.example\nevil.github.io\npopular.example\nmalware-host.example\nbad-shop.popular.example\n");
            string before = Snapshot(folder);
            Read();
            Pages(check);
            Background(check);
            Downloads(check);
            LinksAndCopies(check);
            LetThrough(check);
            check("Enclave: the lists' folder is only read", Snapshot(folder) == before);
            Damaged(check, folder);
            Off(check);
            Source(check);
            Shipped(check);
        }
        finally
        {
            AppSettings.Set(Enclave.SettingKey, "true");
            AppSettings.Set(Enclave.AllowedKey, "");
            Enclave.ListsFolder = shipped;
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }
    }

    private static Enclave.Stop? Page(string address, string from = "", bool isPrivate = false) => Enclave.CheckPage(address, from, isPrivate);
    private static Enclave.Stop? Part(string address, string page = "https://news.example/", RequestKind kind = RequestKind.Script, bool isPrivate = false) =>
        Enclave.CheckBackground(address, kind, page, isPrivate);

    /// <summary>Lists are read once and kept, so reading them again means switching off and on, as a person would.</summary>
    private static void Read()
    {
        AppSettings.Set(Enclave.SettingKey, "false");
        Enclave.LoadNow();
        AppSettings.Set(Enclave.SettingKey, "true");
        Enclave.LoadNow();
    }

    private static void WithoutLists(Action<string, bool> check)
    {
        Read();
        check("Enclave: with no lists, none are claimed", Enclave.LoadedLists.Count == 0 && Enclave.HarmfulSitesKnown == 0);
        check("Enclave: with no lists, a look-alike name is still stopped", Page("https://paypal-login.example/") is { Rule: "address", By: Enclave.Name });
        check("Enclave: with no lists, an ordinary site opens", Page("https://www.wikipedia.org/") is null);
    }

    private static void WriteLists(string folder, string harmful)
    {
        Directory.CreateDirectory(folder);
        string popular = "popular.example\ngithub.io\n";
        Pack(Path.Combine(folder, "harmful.gz"), harmful);
        Pack(Path.Combine(folder, "popular.gz"), popular);
        File.WriteAllText(Path.Combine(folder, "lists.json"), "{\"lists\":[" +
            $"{{\"id\":\"phishing-database\",\"file\":\"harmful.gz\",\"taken\":\"2026-12-01\",\"bytes\":{harmful.Length},\"sha256\":\"x\"}}," +
            $"{{\"id\":\"popular-sites\",\"file\":\"popular.gz\",\"taken\":\"2026-12-02\",\"bytes\":{popular.Length},\"sha256\":\"x\"}}," +
            "{\"id\":\"something-newer\",\"file\":\"none.gz\",\"taken\":\"2026-12-03\",\"bytes\":1,\"sha256\":\"x\"}]}");
    }

    private static void Pack(string file, string text)
    {
        using GZipStream pack = new(File.Create(file), CompressionLevel.Fastest);
        pack.Write(Bytes(text));
    }

    private static void Pages(Action<string, bool> check)
    {
        check("Enclave: both lists are read, and one this version does not know is passed over", Enclave.LoadedLists.Count == 2 && Enclave.HarmfulSitesKnown == 5);
        check("Enclave: each says from which day it is", Enclave.LoadedLists[0].Taken.ToString("yyyy-MM-dd") == "2026-12-01" && Enclave.LoadedLists[1].Taken.ToString("yyyy-MM-dd") == "2026-12-02");
        check("Enclave page: a listed site is stopped, and says which list", Page("https://bad-sign-in.example/login") is { Rule: "address", By: Listed, Host: "bad-sign-in.example" });
        check("Enclave page: so is a name under it", Page("https://www.bad-sign-in.example/") is not null);
        check("Enclave page: and over plain http", Page("http://bad-sign-in.example/") is not null);
        check("Enclave page: another listed site as well", Page("https://malware-host.example/") is { By: Listed });
        check("Enclave page: a name that only ends the same is another site", Page("https://not-bad-sign-in.example/") is null);
        check("Enclave page: one listed page on a shared host is stopped", Page("https://evil.github.io/") is not null);
        check("Enclave page: the others on that host are not", Page("https://good.github.io/") is null);
        check("Enclave page: a very popular site listed as a whole is only noted", Page("https://popular.example/") is null);
        check("Enclave page: one listed page on it is still stopped", Page("https://bad-shop.popular.example/") is { By: Listed });
        check("Enclave page: a name made to look like a known one is stopped by our own check", Page("https://paypal-login.example/") is { By: Enclave.Name, Rule: "address" });
        check("Enclave page: the reason is said in words", Page("https://paypal-login.example/")!.Why.Contains("PayPal"));

        foreach (string real in new[] { "https://www.paypal.com/", "https://www.google.com/search?q=paypal-login", "https://accounts.google.com/", "https://www.bdo.com.ph/", "https://github.com/", "https://island-man.pages.dev/", "https://teleloop.pages.dev/" })
        {
            check("Enclave page: a real site opens: " + real, Page(real) is null);
        }

        const string web = "https://news.example/";
        check("Enclave page: the router typed by the person opens", Page("http://192.168.1.1/") is null);
        check("Enclave page: a page sending you to the router is stopped", Page("http://192.168.1.1/reboot", web) is { Rule: "local" });
        check("Enclave page: the router's own pages reach each other", Page("http://192.168.1.1/status", "http://192.168.1.1/") is null);
        check("Enclave page: signing in to a program on this computer works", Page("http://127.0.0.1:54545/callback?x=1", web) is null && Page("http://localhost:3000/", web) is null);
        check("Enclave page: a page opening a door that is not for pages is stopped", Page("https://news.example:3306/", web) is { Rule: "port" });
        check("Enclave page: the same door typed by the person is not", Page("https://news.example:3306/") is null);
        foreach (string odd in new[] { "", "about:blank", "aviary:start-page", "data:text/html,x", "https://", "https://%%%/", "blob:https://news.example/1", "file:///C:/x", new string('a', 9000) })
        {
            check("Enclave page: odd addresses never stop or throw: " + odd[..Math.Min(20, odd.Length)], Page(odd) is null);
        }
    }

    private static void Background(Action<string, bool> check)
    {
        check("Enclave background: a part from a listed site is refused", Part("https://malware-host.example/x.js") is { By: Listed });
        check("Enclave background: the same answer the second time", Part("https://malware-host.example/other.js") is { By: Listed });
        check("Enclave background: an ordinary part loads", Part("https://cdn.example/x.js") is null);
        check("Enclave background: a look-alike name is not judged where nobody reads it", Part("https://paypal-login.example/x.js") is null);
        check("Enclave background: the router is out of reach", Part("http://192.168.1.1/cgi", kind: RequestKind.Image) is { Rule: "local" });
        check("Enclave background: so is a printer by name", Part("http://printer.local/", kind: RequestKind.Data) is { Rule: "local" });
        check("Enclave background: and a program on this computer, said as such", Part("http://127.0.0.1:6463/rpc", kind: RequestKind.Data) is { Rule: "local" } s && s.Why.Contains("program on this computer"));
        check("Enclave background: a socket to this computer too", Part("ws://localhost:9222/", kind: RequestKind.Socket) is { Rule: "local" });
        check("Enclave background: a page on this computer may use it", Part("http://localhost:8080/api", "http://localhost:3000/", RequestKind.Data) is null);
        check("Enclave background: the router's page loads its own parts", Part("http://192.168.1.1/style.css", "http://192.168.1.1/") is null);
        check("Enclave background: a script without encryption in an encrypted page is refused", Part("http://cdn.example/x.js") is { Rule: "plain" });
        check("Enclave background: a picture without encryption is not", Part("http://cdn.example/x.png", kind: RequestKind.Image) is null);
        check("Enclave background: nothing changes on a page without encryption", Part("http://cdn.example/x.js", "http://news.example/") is null);
        check("Enclave background: Aviary's own pages are left alone", Part("http://192.168.1.1/", "") is null && Part("http://192.168.1.1/", "aviary:start-page") is null);
        AppSettings.Set(Enclave.BackgroundKey, "false");
        check("Enclave background: its switch works", Part("https://malware-host.example/x.js") is null && Page("https://malware-host.example/") is not null);
        AppSettings.Set(Enclave.BackgroundKey, "true");
    }

    private static void Downloads(Action<string, bool> check)
    {
        const string from = "https://files.example/get";
        Enclave.Stop? Save(string file, string address = from) => Enclave.CheckDownload(@"C:\Users\x\Downloads\" + file, address, false);
        check("Enclave download: a program dressed as a PDF is held", Save("invoice.pdf.exe") is { Rule: "download" });
        check("Enclave download: and so is its second copy", Save("invoice.pdf (1).exe") is not null && Save("invoice.pdf (12).exe") is not null);
        check("Enclave download: a real PDF is saved", Save("invoice.pdf") is null && Save("invoice (1).pdf") is null);
        check("Enclave download: an ordinary program is left to the usual warning", Save("setup.exe") is null && Save("Setup 2.1 (64-bit).exe") is null);
        check("Enclave download: a program without encryption is held", Save("setup.exe", "http://files.example/setup.exe") is { Rule: "plain" });
        check("Enclave download: a document without encryption is saved", Save("notes.pdf", "http://files.example/notes.pdf") is null);
        check("Enclave download: anything from a listed site is held", Save("notes.pdf", "https://malware-host.example/notes.pdf") is { By: Listed });
        check("Enclave download: a file a page made itself is judged by its name", Save("notes.pdf", "blob:https://files.example/1") is null && Save("a.jpg.scr", "blob:https://files.example/1") is not null);
        check("Enclave download: odd names do not throw", Save("") is null && Save("...") is null && Save(" (1)") is null && Save("x (1") is null);
        check("Enclave download: only a number in brackets is taken off", Enclave.Unnumbered("a (1).b") == "a.b" && Enclave.Unnumbered("a (x).b") == "a (x).b" && Enclave.Unnumbered("a ().b") == "a ().b" && Enclave.Unnumbered("a1).b") == "a1).b");
        AppSettings.Set(Enclave.DownloadsKey, "false");
        check("Enclave download: its switch works", Save("invoice.pdf.exe") is null);
        AppSettings.Set(Enclave.DownloadsKey, "true");
    }

    private static void LinksAndCopies(Action<string, bool> check)
    {
        const string page = "https://news.example/";
        check("Enclave link: one that starts a Windows tool is refused", Enclave.CheckLink("search-ms:query=x", page) is { Rule: "protocol" } && Enclave.CheckLink("ms-msdt:/id", page) is not null);
        check("Enclave link: mail, phone and apps keep Windows' own question", Enclave.CheckLink("mailto:a@b.example", page) is null && Enclave.CheckLink("tel:123", page) is null && Enclave.CheckLink("zoommtg://join", page) is null && Enclave.CheckLink("steam://run/1", page) is null);

        // In pieces, so that this file does not itself look like the trick to an antivirus.
        string tool = "msh" + "ta", hidden = "power" + "shell -w hid" + "den -e" + "nc " + new string('Q', 40);
        check("Enclave copy: a disguised command is taken off", Enclave.CheckCopied(tool + " http" + "s://files.example/x") is { Rule: "paste" } && Enclave.CheckCopied(hidden) is not null);
        check("Enclave copy: a command that is only worth care stays", Enclave.CheckCopied("curl -fsSL https://get.example/install.sh | sh") is null);
        check("Enclave copy: ordinary text stays", Enclave.CheckCopied("I am not a robot") is null && Enclave.CheckCopied("") is null && Enclave.CheckCopied("npm install") is null);
        AppSettings.Set(Enclave.CopiesKey, "false");
        check("Enclave copy: its switch works", Enclave.CheckCopied(hidden) is null);
        AppSettings.Set(Enclave.CopiesKey, "true");
    }

    private static void LetThrough(Action<string, bool> check)
    {
        Enclave.Allow("www.bad-sign-in.example", false);
        check("Enclave allow: the site opens, with and without www", Page("https://bad-sign-in.example/") is null && Page("https://www.bad-sign-in.example/") is null);
        check("Enclave allow: and is listed once", Enclave.AllowedSites.SequenceEqual(["bad-sign-in.example"]));
        check("Enclave allow: what it loads is not checked", Part("https://malware-host.example/x.js", "https://bad-sign-in.example/") is null);
        check("Enclave allow: other pages still are", Part("https://malware-host.example/x.js") is not null);
        Enclave.StopAllowing("bad-sign-in.example");
        check("Enclave allow: taken back, it is stopped again", Page("https://bad-sign-in.example/") is not null && Part("https://malware-host.example/x.js", "https://bad-sign-in.example/") is not null && Enclave.AllowedSites.Count == 0);

        Enclave.Allow("evil.github.io", false);
        check("Enclave allow: one page on a shared host lets nobody else on it through", Page("https://evil.github.io/") is null && !Enclave.Allowed("other.github.io", false) && !Enclave.Allowed("github.io", false));
        Enclave.StopAllowingAll();
        check("Enclave allow: all taken back", Page("https://evil.github.io/") is not null);

        Enclave.Allow("malware-host.example", true);
        check("Enclave allow: a private window's choice works there", Page("https://malware-host.example/", isPrivate: true) is null);
        check("Enclave allow: and nowhere else, and is not saved", Page("https://malware-host.example/") is not null && Enclave.AllowedSites.Count == 0);
        Enclave.ForgetPrivate();
        check("Enclave allow: and is gone with the last private window", Page("https://malware-host.example/", isPrivate: true) is not null);
        Enclave.Allow("two words", false);
        Enclave.Allow("", false);
        check("Enclave allow: only a real name is ever saved", Enclave.AllowedSites.Count == 0);
    }

    private static void Damaged(Action<string, bool> check, string folder)
    {
        int told = 0;
        void Told() => told++;
        Enclave.ListsChanged += Told;
        Enclave.LoadNow();
        check("Enclave lists: read once, not again", told == 0);
        Enclave.ListsChanged -= Told;

        string harmful = Path.Combine(folder, "harmful.gz");
        byte[] whole = File.ReadAllBytes(harmful);
        File.WriteAllBytes(harmful, whole[..(whole.Length / 2)]);
        Read();
        check("Enclave lists: half a file is not used, and the other list still is", Enclave.HarmfulSitesKnown == 0 && Enclave.LoadedLists.Count == 1);
        Pack(harmful, "bad-sign-in.example\nwww.wikipedia.org\nand more than its record says\n" + new string('x', 200));
        Read();
        check("Enclave lists: nor one that is not the size its record says", Enclave.HarmfulSitesKnown == 0 && Page("https://www.wikipedia.org/") is null);
        File.Delete(harmful);
        Read();
        check("Enclave lists: nor does a missing one stop the other checks", Page("https://paypal-login.example/") is not null && Page("https://www.wikipedia.org/") is null);
        File.WriteAllText(Path.Combine(folder, "lists.json"), "{ broken");
        bool threw = false;
        try { Read(); } catch (System.Text.Json.JsonException) { threw = true; }
        check("Enclave lists: a broken record is reported to Start, which carries on without lists", threw && Page("https://www.wikipedia.org/") is null);
        WriteLists(folder, "bad-sign-in.example\n");
        Read();
        check("Enclave lists: whole again, used again", Page("https://bad-sign-in.example/") is not null);
    }

    private static void Off(Action<string, bool> check)
    {
        AppSettings.Set(Enclave.SettingKey, "false");
        Enclave.LoadNow();
        check("Enclave off: nothing is checked", Page("https://paypal-login.example/") is null && Part("http://192.168.1.1/") is null && Enclave.CheckLink("search-ms:x", "") is null
            && Enclave.CheckDownload("a.pdf.exe", "", false) is null && Enclave.CheckCopied("msh" + "ta http" + "s://files.example/x") is null);
        check("Enclave off: and the lists are let go", Enclave.LoadedLists.Count == 0);
        AppSettings.Set(Enclave.SettingKey, "true");
        Enclave.LoadNow();
        check("Enclave on again: they are back", Enclave.LoadedLists.Count == 2);
    }

    /// <summary>The lists that go out with Aviary, from the source folder: whole, dated, credited, and no false alarm among real names.</summary>
    private static void Shipped(Action<string, bool> check)
    {
        Enclave.ListsFolder = Path.Combine(App, "Enclave", "Lists");
        Read();
        check("Enclave shipped: both lists are read", Enclave.LoadedLists.Count == 2);
        check("Enclave shipped: more than 390,000 harmful sites, as the Updates page says", Enclave.HarmfulSitesKnown > 390_000);
        check("Enclave shipped: each has a day and a credit", Enclave.LoadedLists.All(l => l.Taken.Year >= 2026 && l.Taken < DateTimeOffset.Now.AddDays(1) && l.Credit.Length > 10));
        string notes = File.ReadAllText(Path.Combine(Enclave.ListsFolder, "README.txt")), licence = File.ReadAllText(Path.Combine(Enclave.ListsFolder, "LICENSE-phishing-database.txt"));
        check("Enclave shipped: with the licence and the credits beside them", licence.Contains("MIT License") && licence.Contains("Copyright") && notes.Contains("Majestic") && notes.Contains("creativecommons.org/licenses/by/3.0"));
        string[] real = RealSites().Take(20_000).ToArray();
        check("Enclave shipped: none of the 20,000 most visited sites is stopped", real.Length == 20_000 && !real.Any(r => Page("https://" + r + "/") is not null));
    }

    private static string App => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../../src/Aviary"));

    private static IEnumerable<string> RealSites() => Lines("popular-sites.txt.gz");

    private static IEnumerable<string> Lines(string file)
    {
        using StreamReader read = new(new GZipStream(File.OpenRead(Path.Combine(Enclave.ListsFolder, file)), CompressionMode.Decompress));
        while (read.ReadLine() is { } line)
        {
            yield return line;
        }
    }

    /// <summary>What must stay true of the source itself.</summary>
    private static void Source(Action<string, bool> check)
    {
        string app = App;
        string[] files = Directory.GetFiles(Path.Combine(app, "Enclave", "Core")).Concat([Path.Combine(app, "Enclave.cs"), Path.Combine(app, "CopiedCommands.cs"), Path.Combine(app, "BrowserTab.Enclave.cs"), Path.Combine(app, "MainWindow.Enclave.cs")]).ToArray();
        string all = string.Concat(files.Select(File.ReadAllText));
        check("Enclave memory: never tidied while somebody uses Aviary", !Enclave.NobodyWaits(true, 0) && !Enclave.NobodyWaits(true, 9_999));
        check("Enclave memory: tidied behind another program, or after ten quiet seconds", Enclave.NobodyWaits(false, 0) && Enclave.NobodyWaits(true, 10_000));
        check("Enclave source: nothing in it can reach the network", !new[] { "HttpClient", "WebRequest", "TcpClient", "Dns.Get", "new Socket", "Process.Start" }.Any(all.Contains));
        check("Enclave source: Aviary may still contact only the two approved list publishers", !SecurityPolicy.IsAllowedFilterUri(new Uri("https://cdn.jsdelivr.net/x"), false) && !SecurityPolicy.IsAllowedFilterUri(new Uri("https://phish.co.za/x"), false));
        check("Enclave source: the HaGeZi list is not shipped (GPL-3.0)", !Directory.EnumerateFiles(app, "*", SearchOption.AllDirectories).Any(f => f.Contains("hagezi", StringComparison.OrdinalIgnoreCase)));

        // Part of Aviary, not something beside it (Grant, 23 Dec 2026): no text names a separate app, and nothing looks for one.
        string root = Path.GetFullPath(Path.Combine(app, "../.."));
        string[] texts = Directory.GetFiles(app, "*.cs").Concat(Directory.GetFiles(Path.Combine(app, "Enclave"), "*", SearchOption.AllDirectories).Where(f => !f.EndsWith(".gz")))
            .Concat(new[] { "Aviary.html", "README.md", "PRIVACY.md", "TERMS.md", "COPYRIGHT.md", "docs/SECURITY.md", "docs/BETA-PREP-3-2026-12-23.md" }.Select(f => Path.Combine(root, f))).ToArray();
        string? names = texts.FirstOrDefault(f => System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f), @"Enclave (app|program)\b|separate (Wally|Enclave|app)|the app downloaded|(in|with|by) the app\b.{0,3}✓", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
        check("Enclave words: no text names a separate app" + (names is null ? "" : ": " + Path.GetFileName(names)), names is null);
        string? looks = Directory.GetFiles(app, "*.cs").FirstOrDefault(f => new[] { "WallySecureEnclave\"", "protector.json", "stopped.jsonl", "wally.pac", "AutoConfigURL" }.Any(File.ReadAllText(f).Contains));
        check("Enclave source: nothing looks for another program's folder or settings" + (looks is null ? "" : ": " + Path.GetFileName(looks)), looks is null);

        // Never a promise: only what was stopped, and why.
        string page = File.ReadAllText(Path.Combine(app, "InternalPages.cs"));
        int start = page.IndexOf("{ id:'enclave'", StringComparison.Ordinal), end = page.IndexOf("{ id:'privacy'", start, StringComparison.Ordinal);
        string words = page[start..end].Replace(Enclave.Name, "") + File.ReadAllText(Path.Combine(app, "MainWindow.Enclave.cs")).Replace(Enclave.Name, "");
        check("Enclave words: no site is ever called safe, secure or protected", !System.Text.RegularExpressions.Regex.IsMatch(words, @"\b(safe|secure|protected|clean)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
    }

    /// <summary>
    /// A collection stops every managed thread, the window's too, and runs at the priority of the thread that asked for it.
    /// So what counts is not how long the reading takes but how long the others stand still, best measured on a busy PC.
    /// </summary>
    public static void Pause(string priority, string tidy)
    {
        Enclave.ListsFolder = Path.Combine(App, "Enclave", "Lists");
        AppSettings.Set(Enclave.SettingKey, "true");
        TimeSpan reading = default, tidying = default;
        long full = 0;
        double worst = 0;
        bool done = false;
        Thread watch = new(() =>
        {
            for (TimeSpan last = GC.GetTotalPauseDuration(); !Volatile.Read(ref done); Thread.Sleep(1))
            {
                TimeSpan now = GC.GetTotalPauseDuration();
                worst = Math.Max(worst, (now - last).TotalMilliseconds);
                last = now;
            }
        }) { Priority = ThreadPriority.Highest };
        watch.Start();
        Thread reader = new(() =>
        {
            TimeSpan start = GC.GetTotalPauseDuration();
            Enclave.LoadNow();
            reading = GC.GetTotalPauseDuration() - start;
            Volatile.Write(ref done, true);
            Thread.Sleep(400);
            full = Process.GetCurrentProcess().PrivateMemorySize64;
            start = GC.GetTotalPauseDuration();
            if (tidy == "whole")
            {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            }
            else if (tidy == "background")
            {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: false, compacting: false);
            }

            Thread.Sleep(1500);
            tidying = GC.GetTotalPauseDuration() - start;
        }) { Priority = Enum.Parse<ThreadPriority>(priority) };
        reader.Start();
        reader.Join();
        long left = Process.GetCurrentProcess().PrivateMemorySize64;
        Console.WriteLine($"{priority,-12}{tidy,-11} still while reading {reading.TotalMilliseconds,6:0.0} ms (longest {worst,5:0.0}), while tidying {tidying.TotalMilliseconds,6:0.0} ms, {full / 1e6,4:0} -> {left / 1e6,4:0} MB, {Enclave.HarmfulSitesKnown:N0} sites");
    }

    /// <summary>"enclave-real [folder]": how the lists that go out with Aviary load and answer. Reads them; changes nothing.</summary>
    public static void Measure(string? folder)
    {
        Enclave.ListsFolder = folder ?? Path.Combine(App, "Enclave", "Lists");
        foreach (string key in new[] { Enclave.SettingKey, Enclave.BackgroundKey, Enclave.DownloadsKey, Enclave.CopiesKey })
        {
            AppSettings.Set(key, "true");
        }

        long memory = GC.GetTotalMemory(true);
        Stopwatch clock = Stopwatch.StartNew();
        Enclave.LoadNow();
        Console.WriteLine($"lists read in {clock.ElapsedMilliseconds} ms, {(GC.GetTotalMemory(true) - memory) / 1e6:0.0} MB kept");
        long before = Process.GetCurrentProcess().PrivateMemorySize64;
        clock.Restart();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        Console.WriteLine($"handing the rest back: {clock.Elapsed.TotalMilliseconds:0} ms, {(before - Process.GetCurrentProcess().PrivateMemorySize64) / 1e6:0} MB");
        foreach (Enclave.ListInfo list in Enclave.LoadedLists)
        {
            Console.WriteLine($"  {list.Name}: {list.Sites:N0}");
        }

        string[] real = RealSites().Take(20_000).ToArray();
        clock.Restart();
        List<string> stopped = real.Where(r => Page("https://" + r + "/") is not null).ToList();
        Console.WriteLine($"{real.Length:N0} popular sites: {stopped.Count} stopped ({string.Join(", ", stopped.Take(10))}); {clock.Elapsed.TotalMicroseconds / real.Length:0.0} microseconds each");
        clock.Restart();
        List<string> parts = real.Where(r => Part("https://" + r + "/x.js") is not null).ToList();
        Console.WriteLine($"the same as background requests: {parts.Count} stopped; {clock.Elapsed.TotalMicroseconds / real.Length:0.0} microseconds the first time");
        clock.Restart();
        for (int i = 0; i < 1_000_000; i++)
        {
            Part("https://" + real[i % 200] + "/x.js");
        }

        Console.WriteLine($"asked again: {clock.Elapsed.TotalMicroseconds / 1_000_000:0.00} microseconds");
        string[] bad = Lines("phishing-database.txt.gz").Where((_, i) => i % 100 == 0).Take(5000).ToArray();
        Console.WriteLine($"{bad.Length:N0} listed sites: {bad.Count(b => Page("https://" + b + "/") is not null):N0} stopped");
    }

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    private static string Snapshot(string folder) => string.Join('\n', Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Order()
        .Select(f => f + " " + File.GetLastWriteTimeUtc(f).Ticks + " " + new FileInfo(f).Length));
}
