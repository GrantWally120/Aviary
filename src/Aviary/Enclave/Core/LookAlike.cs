// A copy, made by tools/enclave/sync.mjs. Change the original, never this file.
// body-sha256: a5bfba349fec50da8500440854c4f170c1a66e0c75ff2e67b575bdcad2c8b6d7
using System.Globalization;
using System.Text;

namespace WallyFireWall.Core;

/// <summary>
/// A brand whose imitations are worth noticing. Every domain below was read from the brand's own official site (or, for
/// Landbank's online banking, from the bank's own notice) on 24 Oct 2026: see docs/WALLYFIREWALL-1.md. None was guessed.
/// KeywordHigh is false for ordinary words (apple, smart, globe): "smart-accounts.com" is far more likely a real business
/// than a fake, so a brand word plus "account" there is only noted, never warned about.
/// </summary>
public sealed record Brand(string Id, string Name, string[] Domains, bool KeywordHigh = true)
{
    public string Label => Domains[0][..Domains[0].IndexOf('.')];
    public string FullDomain => Domains[0];
    internal string StrongLabel { get; } = Skeleton.Strong(Domains[0][..Domains[0].IndexOf('.')], 'l');
    internal string LooseLabel { get; } = Skeleton.Loose(Domains[0][..Domains[0].IndexOf('.')]);
}

public static class Brands
{
    public static IReadOnlyList<Brand> Default { get; } =
    [
        new("google", "Google", ["google.com"]), new("microsoft", "Microsoft", ["microsoft.com"]), new("apple", "Apple", ["apple.com"], false),
        new("amazon", "Amazon", ["amazon.com"]), new("paypal", "PayPal", ["paypal.com"]), new("facebook", "Facebook", ["facebook.com"]),
        new("instagram", "Instagram", ["instagram.com"]), new("netflix", "Netflix", ["netflix.com"]), new("whatsapp", "WhatsApp", ["whatsapp.com"]),
        new("linkedin", "LinkedIn", ["linkedin.com"]), new("youtube", "YouTube", ["youtube.com"]), new("discord", "Discord", ["discord.com"]),
        new("steam", "Steam", ["steampowered.com"]), new("roblox", "Roblox", ["roblox.com"]), new("tiktok", "TikTok", ["tiktok.com"]),
        new("gcash", "GCash", ["gcash.com"]), new("maya", "Maya", ["maya.ph", "mayabank.ph", "paymaya.com"]), new("bdo", "BDO", ["bdo.com.ph"]),
        new("bpi", "BPI", ["bpi.com.ph"]), new("landbank", "Landbank", ["landbank.com", "lbpiaccess.com"]), new("metrobank", "Metrobank", ["metrobank.com.ph"]),
        new("globe", "Globe", ["globe.com.ph"], false), new("smart", "Smart", ["smart.com.ph"], false), new("shopee", "Shopee", ["shopee.ph"]),
        new("lazada", "Lazada", ["lazada.com.ph"]),
    ];
}

/// <summary>Answers "is this a very popular site?" so look-alike and list hits on it can be softened. Empty unless the optional popular-sites list is loaded.</summary>
public interface IPopularSites
{
    bool IsPopular(string registrableDomain);
}

public sealed record LookAlikeResult(Confidence Confidence, IReadOnlyList<Reason> Reasons)
{
    public static readonly LookAlikeResult None = new(Confidence.None, []);
}

/// <summary>
/// Graded look-alike checks with no network and no top-level-domain guesses. High confidence raises a warning; low
/// confidence is only logged. Follows the shape of Chromium's published policy (chromium.googlesource.com/chromium/src/+/main/docs/idn.md,
/// which applies UTS #39) with our own small, curated confusable table rather than the full Unicode data files.
/// </summary>
public sealed class LookAlikeAnalyzer(IReadOnlyList<Brand>? brands = null, IPopularSites? popular = null)
{
    private readonly IReadOnlyList<Brand> brands = brands ?? Brands.Default;
    private static readonly string[] Keywords = ["login", "logon", "signin", "secure", "security", "verify", "verification", "account", "update", "confirm", "auth", "billing", "recover", "unlock", "suspend", "support", "wallet"];

    public LookAlikeResult Analyze(NormalizedHost host)
    {
        var found = new List<(Confidence Confidence, Reason Reason)>();
        void Add(Confidence c, string code, string? subject = null) { if (!found.Any(f => f.Reason.Code == code && f.Reason.Subject == subject)) found.Add((c, new Reason(code, subject))); }

        CheckUserInfo(host, Add);
        if (host.IsIp)
        {
            if (!HostName.IsLocalAddress(host.Ip!)) Add(host.ObfuscatedNumeric ? Confidence.High : Confidence.Low, host.ObfuscatedNumeric ? Reasons.NumericObfuscated : Reasons.NumericHost);
            return Finish(found);
        }
        if (HostName.IsLocalName(host.Ascii)) return Finish(found);

        var registrable = PublicSuffixes.RegistrableDomain(host.Ascii);
        if (brands.Any(b => b.Domains.Contains(registrable))) return Finish(found);

        var ascii = host.Ascii.Split('.');
        // Judge the names as a person reads them: the international form when there is one.
        var labels = host.Unicode.Split('.') is { } unicode && unicode.Length == ascii.Length ? unicode : ascii;
        var subCount = ascii.Length - registrable.Split('.').Length;
        var name = labels[subCount];

        CheckScripts(labels, brands, Add);
        if (ascii.Any(l => l.StartsWith("xn--", StringComparison.Ordinal))) Add(Confidence.Low, Reasons.Punycode);
        if (subCount >= 4 || host.Ascii.Length > 100) Add(Confidence.Low, Reasons.LongChain);

        foreach (var b in brands)
        {
            if (!name.Equals(b.Label, StringComparison.Ordinal) && Matches(name, b)) Add(Confidence.High, Reasons.LookalikeBrand, b.Name);
            else if (!name.Equals(b.Label, StringComparison.Ordinal) && Contains(name, b)) Add(KeywordHigh(name, b), Reasons.BrandWords, b.Name);
            else if (NearMiss(name, b)) Add(KeywordHigh(name, b), Reasons.NearBrand, b.Name);

            var remaining = b.FullDomain[(b.FullDomain.IndexOf('.') + 1)..].Split('.');
            for (var i = 0; i < subCount; i++)
            {
                if (!labels[i].Equals(b.Label, StringComparison.Ordinal) && !Matches(labels[i], b)) continue;
                var impersonatesDomain = labels.Skip(i + 1).Take(remaining.Length).SequenceEqual(remaining);
                var others = labels.Where((_, index) => index != i);
                Add(impersonatesDomain || (b.KeywordHigh && others.Any(HasKeyword)) ? Confidence.High : Confidence.Low, Reasons.BrandSubdomain, b.Name);
            }
        }
        return Finish(found, registrable);
    }

    private static Confidence KeywordHigh(string label, Brand b) => b.KeywordHigh && HasKeyword(label) ? Confidence.High : Confidence.Low;

    private LookAlikeResult Finish(List<(Confidence Confidence, Reason Reason)> found, string? registrable = null)
    {
        if (found.Count == 0) return LookAlikeResult.None;
        var demote = registrable is not null && popular?.IsPopular(registrable) == true;
        var top = found.Max(f => f.Confidence);
        if (demote && top == Confidence.High) top = Confidence.Low;
        return new LookAlikeResult(top, found.OrderByDescending(f => f.Confidence).Select(f => f.Reason).ToArray());
    }

    private void CheckUserInfo(NormalizedHost host, Action<Confidence, string, string?> add)
    {
        if (string.IsNullOrEmpty(host.UserInfo)) return;
        var user = host.UserInfo.Split(':')[0].ToLowerInvariant();
        if (user.Length == 0) return;
        var imitates = user.Contains('.') || brands.Any(b => b.KeywordHigh && Skeleton.Loose(user).Contains(b.LooseLabel, StringComparison.Ordinal));
        add(imitates ? Confidence.High : Confidence.Low, imitates ? Reasons.UserInfo : Reasons.UserInfoPlain, null);
    }

    // Looks for credential-style words both as written and with digit tricks undone ("log1n", "sign-in").
    private static bool HasKeyword(string text) => Keywords.Any(k => text.Contains(k, StringComparison.Ordinal) || Skeleton.Strong(text, 'i').Contains(k, StringComparison.Ordinal));

    private static bool Matches(string label, Brand b) =>
        Skeleton.StrongVariants(label).Contains(b.StrongLabel) || (b.Label.Length >= 5 && Skeleton.Loose(label) == b.LooseLabel);

    // The brand's name inside a longer name: "paypal-login", "securegcash". Short or word-like brands only count as whole hyphen-separated words.
    private static bool Contains(string label, Brand b)
    {
        if (b.Label.Length >= 5 && b.KeywordHigh) return Skeleton.Loose(label).Contains(b.LooseLabel, StringComparison.Ordinal);
        var parts = label.Split('-');
        return parts.Length >= 2 && parts.Any(p => p == b.Label || Matches(p, b));
    }

    private static bool NearMiss(string label, Brand b)
    {
        if (b.Label.Length < 6 || label.Contains(b.Label, StringComparison.Ordinal)) return false;
        var allowed = b.Label.Length >= 9 ? 2 : 1;
        var distance = Skeleton.Distance(Skeleton.Loose(label), b.LooseLabel, allowed);
        return distance >= 1 && distance <= allowed;
    }

    private static void CheckScripts(string[] labels, IReadOnlyList<Brand> brands, Action<Confidence, string, string?> add)
    {
        foreach (var label in labels)
        {
            if (label.All(char.IsAscii)) continue;
            var scripts = new HashSet<Script>(); var latinOutsideAscii = false; var letters = 0; var confusableLetters = 0;
            foreach (var rune in label.EnumerateRunes())
            {
                var script = Scripts.Of(rune.Value);
                if (script == Script.Common) continue;
                scripts.Add(script);
                if (script == Script.Latin && rune.Value > 0x7F) latinOutsideAscii = true;
                letters++;
                if (script is Script.Cyrillic or Script.Greek && Skeleton.IsConfusable(rune.Value)) confusableLetters++;
            }
            if (scripts.Count > 1 && !Scripts.AllowedMix(scripts, latinOutsideAscii)) { add(Confidence.High, Reasons.MixedScript, null); continue; }
            if (scripts.Count == 1 && scripts.Single() is Script.Cyrillic or Script.Greek && letters > 0 && confusableLetters == letters)
            {
                var strong = Skeleton.Strong(label, 'l');
                var brand = brands.FirstOrDefault(b => strong == b.StrongLabel || Skeleton.Loose(label) == b.LooseLabel && b.Label.Length >= 5);
                if (brand is null) add(Confidence.Low, Reasons.WholeScript, null);
            }
        }
    }
}

internal enum Script { Common, Latin, Cyrillic, Greek, Han, Hiragana, Katakana, Hangul, Bopomofo, Arabic, Hebrew, Thai, Devanagari, Armenian, Georgian, Other }

internal static class Scripts
{
    public static Script Of(int cp) => cp switch
    {
        (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') => Script.Latin,
        >= '0' and <= '9' => Script.Common,
        '-' or '_' or '.' => Script.Common,
        >= 0x00C0 and <= 0x024F when cp != 0xD7 && cp != 0xF7 => Script.Latin,
        >= 0x0250 and <= 0x02AF => Script.Latin,
        >= 0x0300 and <= 0x036F => Script.Common,
        >= 0x1E00 and <= 0x1EFF => Script.Latin,
        >= 0x0370 and <= 0x03FF or >= 0x1F00 and <= 0x1FFF => Script.Greek,
        >= 0x0400 and <= 0x052F or >= 0x1C80 and <= 0x1C8F or >= 0x2DE0 and <= 0x2DFF or >= 0xA640 and <= 0xA69F => Script.Cyrillic,
        >= 0x0530 and <= 0x058F => Script.Armenian,
        >= 0x0590 and <= 0x05FF => Script.Hebrew,
        >= 0x0600 and <= 0x06FF or >= 0x0750 and <= 0x077F or >= 0x08A0 and <= 0x08FF or >= 0xFB50 and <= 0xFDFF or >= 0xFE70 and <= 0xFEFF => Script.Arabic,
        >= 0x0900 and <= 0x097F => Script.Devanagari,
        >= 0x0E00 and <= 0x0E7F => Script.Thai,
        >= 0x10A0 and <= 0x10FF => Script.Georgian,
        >= 0x1100 and <= 0x11FF or >= 0x3130 and <= 0x318F or >= 0xAC00 and <= 0xD7AF => Script.Hangul,
        >= 0x3040 and <= 0x309F => Script.Hiragana,
        >= 0x30A0 and <= 0x30FF or >= 0x31F0 and <= 0x31FF => Script.Katakana,
        >= 0x3100 and <= 0x312F => Script.Bopomofo,
        >= 0x3400 and <= 0x4DBF or >= 0x4E00 and <= 0x9FFF or >= 0xF900 and <= 0xFAFF or >= 0x20000 and <= 0x2FA1F or 0x3005 or 0x3007 => Script.Han,
        _ => Script.Other,
    };

    /// <summary>UTS #39 "highly restrictive": one script, or ASCII Latin with Han and Hiragana/Katakana, Hangul or Bopomofo. Latin, Cyrillic and Greek never mix.</summary>
    public static bool AllowedMix(HashSet<Script> scripts, bool latinOutsideAscii)
    {
        if (scripts.Contains(Script.Latin) && latinOutsideAscii) return false;
        return scripts.IsSubsetOf([Script.Latin, Script.Han, Script.Hiragana, Script.Katakana])
            || scripts.IsSubsetOf([Script.Latin, Script.Han, Script.Hangul]) || scripts.IsSubsetOf([Script.Latin, Script.Han, Script.Bopomofo]);
    }
}

internal static class Skeleton
{
    // A small, curated table of letters that are visually the same as a Latin letter in lower case. Not the full UTS #39 data.
    private static readonly Dictionary<int, char> Confusables = new()
    {
        [0x0430] = 'a', [0x0435] = 'e', [0x043E] = 'o', [0x0440] = 'p', [0x0441] = 'c', [0x0443] = 'y', [0x0445] = 'x', [0x0456] = 'i', [0x0458] = 'j',
        [0x0455] = 's', [0x0501] = 'd', [0x051B] = 'q', [0x051D] = 'w', [0x04BB] = 'h', [0x04CF] = 'l', [0x0261] = 'g', [0x03BF] = 'o', [0x03BD] = 'v',
        [0x03C1] = 'p', [0x03B9] = 'i', [0x03B1] = 'a', [0x03C5] = 'u', [0x03BA] = 'k', [0x03F2] = 'c', [0x0475] = 'v', [0x0461] = 'w', [0x0131] = 'i',
        [0x0251] = 'a', [0x0269] = 'i', [0x04C0] = 'l', [0x0491] = 'r',
    };

    public static bool IsConfusable(int codePoint) => Confusables.ContainsKey(codePoint);

    /// <summary>Diacritics removed, look-alike letters and digits mapped to Latin, hyphens dropped. "1" is ambiguous (l or i), so the caller picks.</summary>
    public static string Strong(string label, char one)
    {
        var sb = new StringBuilder(label.Length);
        foreach (var rune in label.Normalize(NormalizationForm.FormKD).EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) == UnicodeCategory.NonSpacingMark) continue;
            var c = Rune.ToLowerInvariant(rune);
            var mapped = Confusables.TryGetValue(c.Value, out var m) ? m : c.IsBmp ? (char)c.Value : '?';
            mapped = mapped switch { '0' => 'o', '1' => one, '3' => 'e', '4' => 'a', '5' => 's', '7' => 't', '8' => 'b', '9' => 'g', _ => mapped };
            if (mapped is '-' or '_') continue;
            sb.Append(mapped);
        }
        return sb.ToString();
    }

    public static IEnumerable<string> StrongVariants(string label) => label.Contains('1') ? [Strong(label, 'l'), Strong(label, 'i')] : [Strong(label, 'l')];

    /// <summary>Strong plus the look-alike pairs: rn for m, vv for w, cl for d, and i for l.</summary>
    public static string Loose(string label) => Strong(label, 'l').Replace("rn", "m").Replace("vv", "w").Replace("cl", "d").Replace('i', 'l');

    /// <summary>Edit distance with adjacent swaps, giving up (returning max + 1) once it passes max.</summary>
    public static int Distance(string a, string b, int max)
    {
        if (Math.Abs(a.Length - b.Length) > max) return max + 1;
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (var j = 0; j <= b.Length; j++) d[0, j] = j;
        for (var i = 1; i <= a.Length; i++)
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
            }
        return d[a.Length, b.Length];
    }
}
