// A copy, made by tools/enclave/sync.mjs. Change the original, never this file.
// body-sha256: 75b3eb1fb4c75479cad9351a8a89df184dd3b405a6ead6ff43757219bbf3711f
namespace WallyFireWall.Core;

/// <summary>Layer and overall status. Never "safe" or "protected": only whether a check is running, and how fully.</summary>
public enum FireWallState { Off, On, Partial, Unavailable }

/// <summary>What one layer concluded. NoMatch means "this check found nothing", never "the site is fine".</summary>
public enum VerdictKind { NotChecked, NoMatch, Flagged, LowConfidence, Error, Timeout }

public enum Confidence { None, Low, High }

public enum DecisionAction { None, Warn }

/// <summary>A short code plus an optional subject taken from our own tables (a brand or list name), never from list contents.</summary>
public sealed record Reason(string Code, string? Subject = null);

public sealed record LayerVerdict(string LayerId, VerdictKind Kind, IReadOnlyList<Reason> Reasons, TimeSpan Elapsed)
{
    public static LayerVerdict Of(string layerId, VerdictKind kind, TimeSpan elapsed, params Reason[] reasons) => new(layerId, kind, reasons, elapsed);
}

public sealed record Decision(DecisionAction Action, IReadOnlyList<LayerVerdict> Verdicts, string Headline)
{
    public bool Warns => Action == DecisionAction.Warn;
}

/// <summary>One layer's current standing, for the status header and cards.</summary>
public sealed record LayerStatus(string Id, string Name, bool Enabled, FireWallState State, string Reason, string Source, int Entries, DateTimeOffset? LastUpdate, DateTimeOffset? NextUpdate, string? LastError, bool Downloadable = true);

public sealed record FireWallStatus(FireWallState State, string Reason, IReadOnlyList<LayerStatus> Layers);

/// <summary>Everything the Scanner page needs, copied out so the page never touches live state.</summary>
public sealed record FireWallSnapshot(
    FireWallStatus Status, bool MasterOn, IReadOnlyList<ListStatus> Lists, bool LogEnabled, int LogEvents, long ListMemoryBytes);

public sealed record ListStatus(
    string Id, string Name, string LayerId, string SourceUrl, string Publisher, string Licence, string Credit, bool Approved,
    int Entries, long Bytes, DateTimeOffset? FetchedUtc, string? Sha256, DateTimeOffset? NextAllowedUtc, string? LastError, bool Loaded, bool CanDownload = true, string? Slice = null);

public static class Reasons
{
    public const string Listed = "LISTED", LookalikeBrand = "LOOKALIKE_BRAND", BrandSubdomain = "LOOKALIKE_BRAND_SUBDOMAIN", BrandWords = "LOOKALIKE_BRAND_WORDS",
        MixedScript = "LOOKALIKE_MIXED_SCRIPT", UserInfo = "LOOKALIKE_USERINFO", NumericObfuscated = "NUMERIC_HOST_OBFUSCATED",
        NearBrand = "NEAR_BRAND", Punycode = "PUNYCODE_NAME", LongChain = "LONG_SUBDOMAIN_CHAIN", NumericHost = "NUMERIC_HOST", UserInfoPlain = "USERINFO_PRESENT",
        WholeScript = "WHOLE_SCRIPT_LOOKALIKE", PopularListed = "LISTED_BUT_POPULAR", KnownRealListed = "LISTED_BUT_KNOWN_REAL",
        LayerOff = "LAYER_OFF", ListMissing = "LIST_MISSING", ListStale = "LIST_STALE", Timeout = "LAYER_TIMEOUT", Error = "LAYER_ERROR", NoAddress = "NOT_A_WEB_ADDRESS";

    /// <summary>Plain sentences built from the code alone. Warnings say "suspected" or "may be", and nothing is ever called safe.</summary>
    public static string Text(Reason r) => r.Code switch
    {
        Listed => $"This address appears on the {r.Subject ?? "phishing"} list of suspected phishing sites.",
        LookalikeBrand => $"This address looks like it may be pretending to be {r.Subject} (suspected look-alike).",
        BrandSubdomain => $"This address puts the name {r.Subject} in front of a different website (suspected look-alike).",
        BrandWords => $"This address adds extra words to the name {r.Subject}, a pattern used to imitate it (suspected look-alike).",
        MixedScript => "This address mixes letters from different alphabets in one name, which can be used to imitate another site (suspected look-alike).",
        UserInfo => "This address has a hidden 'name@' part before the real site name, a trick that can make a link look like another site (suspected).",
        NumericObfuscated => "This address is written as a disguised number instead of a normal name or numbered address (suspected).",
        NearBrand => $"This name is a letter or two away from {r.Subject}. That is often a typing slip, so it is only noted.",
        Punycode => "This name uses the encoded international form (xn--). Many real sites do; it is only noted.",
        LongChain => "This address has an unusually long chain of sub-names, which is only noted.",
        NumericHost => "This address is a plain number rather than a name, which is only noted.",
        UserInfoPlain => "This address has a 'name@' part before the site name, which is only noted.",
        WholeScript => "This name uses only letters from another alphabet that resemble Latin letters, which is only noted.",
        PopularListed => $"This address is on the {r.Subject ?? "phishing"} list but is also a very popular site, so it is only noted.",
        KnownRealListed => $"This address is on a list of suspected phishing sites, but it is the real website of {r.Subject}, checked by hand, so it is only noted.",
        LayerOff => "This check is switched off.",
        ListMissing => "The list for this check has not been downloaded yet.",
        ListStale => "The list for this check is more than 7 days old.",
        Timeout => "This check took too long, so it was skipped. The page is not held back.",
        Error => "This check hit an error and was skipped. The page is not held back.",
        NoAddress => "That is not a web address this check can read.",
        _ => "No detail available.",
    };
}
