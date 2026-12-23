// A copy, made by tools/enclave/sync.mjs. Change the original, never this file.
// body-sha256: d7dca5aa710e4d082652b93a4a18c8e7eb68d7705abeec43a5e3e1c2b4b981a0
namespace WallyFireWall.Core;

/// <summary>One real website that a list wrongly names, with why it is on this short list and what was checked.</summary>
/// <param name="Domain">The whole registrable domain exactly as it appears on a list.</param>
/// <param name="Evidence">What was looked at, by hand, to be sure the site belongs to its owner.</param>
public sealed record KnownSite(string Domain, string Owner, string Reason, string Evidence, string Checked);

/// <summary>
/// A short, hand-checked list of real websites that the Phishing.Database list names (found with the real list on 24 Oct 2026). When a
/// list hit is exactly one of these domains, or a subdomain of it that the list does not name by itself, the result is only a note, never
/// a warning. Rules for adding one: it must be an organisation's own site, checked by hand; it must not let outsiders host pages
/// (no link shorteners, free hosts, paste sites, file hosts or builders, whatever their popularity); and the reason and evidence are
/// written down. The cost is stated plainly in docs/WALLYFIREWALL-1.md: if one of these sites were itself compromised, the list's
/// warning about it would not be shown. A listed subdomain that is not itself on this list (evil.example.com) still warns.
/// </summary>
public static class KnownRealSites
{
    private const string Day = "24 Oct 2026";

    public static IReadOnlyList<KnownSite> All { get; } =
    [
        new("nflxvideo.net", "Netflix", "Netflix's own video servers. A person never types it, but a link to it may be followed.",
            "fast.com, Netflix's own speed test, hands out server names ending in .nflxvideo.net. Registry record: registered since 2011, MarkMonitor as registrar, Amazon Route 53 name servers.", Day),
        new("amazon.ie", "Amazon", "Amazon's store for Ireland, opened 18 March 2025.",
            "Its own storefront is titled Amazon.ie; Irish press (for example Silicon Republic) reported the launch. Weaker than the other entries: Amazon's own corporate site did not list it when checked.", Day),
        new("microsoft.design", "Microsoft", "Microsoft Design's own site.",
            "Microsoft's own site, microsoft.com/design, redirects to microsoft.design; the page is titled Microsoft Design.", Day),
        new("lifeatspotify.com", "Spotify", "Spotify's careers site.",
            "Spotify's own contact page (spotify.com/us/about-us/contact) links to lifeatspotify.com.", Day),
        new("mercadolibre.com.ar", "Mercado Libre", "Mercado Libre's store for Argentina.",
            "Mercado Libre's own site, mercadolibre.com, lists it as a country site.", Day),
        new("mercadolibre.cl", "Mercado Libre", "Mercado Libre's store for Chile.",
            "Mercado Libre's own site, mercadolibre.com, lists it as a country site.", Day),
        new("asurion.com", "Asurion", "The device-protection company's own site (Nashville, USA).",
            "The site names itself Asurion; Wikipedia's entry for Asurion gives www.asurion.com as its official website.", Day),
        new("ardupilot.org", "ArduPilot project", "The open-source ArduPilot autopilot project's own site.",
            "The project's GitHub repository (ArduPilot/ardupilot) links to ardupilot.org as its site; the page is titled ArduPilot.", Day),
    ];

    private static readonly Dictionary<string, KnownSite> ByDomain = All.ToDictionary(s => s.Domain, StringComparer.Ordinal);

    /// <summary>The entry whose domain is exactly this one, or null.</summary>
    public static KnownSite? Find(string domain) => ByDomain.GetValueOrDefault(domain);
}
