// A copy, made by tools/enclave/sync.mjs. Change the original, never this file.
// body-sha256: 4b8a329e0dfdecf78377310562479acd7bb5772e07152f25c2d308922c484cb5
namespace WallyFireWall.Core;

/// <summary>
/// The registrable domain ("the site"), without the Public Suffix List as a data dependency: a hand-kept table of the
/// multi-label suffixes that come up, plus the common "second-level label + two-letter country" pattern. It fails in a
/// safe direction: an unknown suffix yields the last two labels. Same approach as Aviary's PublicSuffix.cs; adding the
/// real Public Suffix data file would need Grant's yes first.
/// </summary>
public static class PublicSuffixes
{
    private static readonly HashSet<string> Table = new(StringComparer.Ordinal)
    {
        "co.uk", "org.uk", "me.uk", "ac.uk", "gov.uk", "net.uk", "sch.uk", "nhs.uk", "police.uk",
        "com.au", "net.au", "org.au", "edu.au", "gov.au", "id.au", "co.nz", "net.nz", "org.nz", "govt.nz", "ac.nz",
        "co.za", "org.za", "web.za", "net.za", "com.br", "net.br", "org.br", "gov.br", "com.mx", "com.ar", "com.co", "com.pe", "com.ve",
        "co.jp", "ne.jp", "or.jp", "ac.jp", "go.jp", "co.kr", "or.kr", "ne.kr", "go.kr", "com.cn", "net.cn", "org.cn", "gov.cn", "edu.cn",
        "com.hk", "org.hk", "net.hk", "edu.hk", "com.tw", "org.tw", "net.tw", "com.sg", "com.my", "com.vn", "co.th", "co.id", "co.in", "net.in", "org.in",
        "co.il", "com.tr", "com.sa", "com.eg", "com.pk", "com.bd", "com.ph", "net.ph", "org.ph", "gov.ph", "edu.ph", "ngo.ph", "mil.ph",
        "com.es", "com.pl", "com.ua", "com.ru", "co.ke", "co.ng", "com.ng",
        // Shared hosting: every customer's site must count as its own site, or one listed customer would taint all.
        "github.io", "gitlab.io", "netlify.app", "vercel.app", "pages.dev", "workers.dev", "web.app", "firebaseapp.com", "azurewebsites.net",
        "herokuapp.com", "glitch.me", "repl.co", "replit.app", "surge.sh", "myshopify.com", "substack.com", "notion.site", "blogspot.com",
        "wordpress.com", "tumblr.com", "medium.com", "wixsite.com", "sharepoint.com", "amazonaws.com", "cloudfront.net", "fly.dev",
        "onrender.com", "readthedocs.io", "neocities.org", "itch.io", "weebly.com", "000webhostapp.com", "duckdns.org", "ngrok.io", "ngrok-free.app",
    };

    private static readonly HashSet<string> SecondLevel = new(StringComparer.Ordinal)
    { "com", "co", "net", "org", "gov", "edu", "ac", "or", "ne", "go", "gob", "gouv", "mil", "sch", "ltd", "plc" };

    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> TableLookup = Table.GetAlternateLookup<ReadOnlySpan<char>>();
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> SecondLevelLookup = SecondLevel.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>True for a top-level name ("com"), a known multi-label suffix ("co.uk", "github.io") or the "com.xx" pattern. Allocation-free.</summary>
    public static bool IsPublicSuffix(ReadOnlySpan<char> host)
    {
        if (host.Length == 0) return true;
        var dot = host.IndexOf('.');
        if (dot < 0) return true;
        if (host[(dot + 1)..].IndexOf('.') >= 0) return false;
        return TableLookup.Contains(host) || (SecondLevelLookup.Contains(host[..dot]) && host.Length - dot - 1 == 2);
    }

    public static string SuffixOf(string host)
    {
        var labels = host.Split('.');
        if (labels.Length >= 2 && IsPublicSuffix(labels[^2] + "." + labels[^1])) return labels[^2] + "." + labels[^1];
        return labels[^1];
    }

    /// <summary>"docs.google.com" gives "google.com"; "x.bbc.co.uk" gives "bbc.co.uk"; "grant.github.io" is its own site. Single labels and addresses come back unchanged.</summary>
    public static string RegistrableDomain(string host)
    {
        var labels = host.Split('.');
        if (labels.Length <= 1) return host;
        var suffixLabels = SuffixOf(host).Count(c => c == '.') + 1;
        return string.Join('.', labels.Skip(Math.Max(0, labels.Length - suffixLabels - 1)));
    }
}
