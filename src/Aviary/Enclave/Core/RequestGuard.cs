// A copy, made by tools/enclave/sync.mjs. Change the original, never this file.
// body-sha256: ef4d8096765a25b631edd364e86b5addebf38200c2df04080fa0a54c5b52d02c
using System.Net;
using System.Text.RegularExpressions;
using WallyFireWall.Core;

namespace WallySecureEnclave.Core;

/// <summary>Refuse on a page means "stop and say why"; the person can still go on. On anything a page loads by itself it means "do not load it".</summary>
public enum GuardAction { Allow, Note, Warn, Refuse }

public enum RequestKind { Page, Frame, Script, Data, Image, Socket }

/// <param name="Address">What is about to be opened or loaded.</param>
/// <param name="FromPage">The page that asked for it, or null when the person typed it or used a bookmark.</param>
/// <param name="Answers">The numbers the name points to, when the caller knows them. Without them the rebinding rule is skipped.</param>
public sealed record GuardRequest(string Address, RequestKind Kind = RequestKind.Page, string? FromPage = null, IReadOnlyList<IPAddress>? Answers = null);

/// <param name="Rule">address, local, rebind, plain, protocol, data, port, download or paste.</param>
/// <param name="Threat">The matching entry in the threat list.</param>
public sealed record GuardFinding(string Rule, GuardAction Action, string Text, string Threat);

public sealed record GuardResult(GuardAction Action, IReadOnlyList<GuardFinding> Findings)
{
    internal static GuardResult From(List<GuardFinding> found, bool watchOnly)
    {
        var list = watchOnly ? found.Select(f => f.Action == GuardAction.Refuse ? f with { Action = GuardAction.Warn } : f).ToList() : found;
        return new(list.Count == 0 ? GuardAction.Allow : list.Max(f => f.Action), list.OrderByDescending(f => f.Action).ToList());
    }
}

/// <summary>
/// The guard Aviary can ask before it opens, loads, saves or copies something. It never touches the network and never throws for bad input.
/// WatchOnly (the default) turns every refusal into a warning.
/// </summary>
public sealed partial class RequestGuard(Func<string, Decision>? checkAddress = null)
{
    public bool WatchOnly { get; set; } = true;

    /// <summary>Names that are meant to point at a home device, so the rebinding rule leaves them alone. Plex uses plex.direct for its own servers.</summary>
    public ISet<string> HomeNames { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "plex.direct" };

    // Kinds of link that start a Windows tool or a script and have been used in real attacks or shown to be open to them.
    private static readonly HashSet<string> RiskyLinks = new(StringComparer.OrdinalIgnoreCase)
        { "ms-msdt", "search-ms", "search", "ms-officecmd", "ms-appinstaller", "ms-cxh", "ms-cxh-full", "vbscript", "shell", "jnlp", "jnlps", "ms-its", "mk", "hcp" };
    private static readonly HashSet<string> PlainLinks = new(StringComparer.OrdinalIgnoreCase) { "mailto", "tel", "sms", "about", "blob", "javascript" };

    // Doors for mail, file sharing, remote control and databases. No web page needs them.
    private static readonly Dictionary<int, string> OtherDoors = new()
    {
        [21] = "file transfer", [22] = "remote control (SSH)", [23] = "Telnet", [25] = "mail", [110] = "mail", [111] = "file sharing", [135] = "Windows services", [137] = "Windows names",
        [139] = "file sharing", [143] = "mail", [389] = "directory", [445] = "file sharing", [465] = "mail", [514] = "logs", [587] = "mail", [1433] = "a database", [1521] = "a database",
        [2049] = "file sharing", [3306] = "a database", [3389] = "Remote Desktop", [5432] = "a database", [5900] = "remote control (VNC)", [6379] = "a database", [9100] = "a printer", [11211] = "a cache", [27017] = "a database",
    };

    public GuardResult Check(GuardRequest request)
    {
        var found = new List<GuardFinding>(); var address = (request.Address ?? "").Trim();
        if (address.StartsWith(@"\\", StringComparison.Ordinal)) address = "file:" + address.Replace('\\', '/');
        var scheme = SchemeOf().Match(address) is { Success: true } m && !IsHostAndPort(address) ? m.Groups[1].Value.ToLowerInvariant() : "https";
        if (address.Length > 0 && !SchemeOf().IsMatch(address) || IsHostAndPort(address)) address = "https://" + address;
        var fromWeb = request.FromPage is { Length: > 0 } from && (from.StartsWith("http", StringComparison.OrdinalIgnoreCase) || !from.Contains(':'));

        if (scheme is not ("http" or "https" or "ws" or "wss"))
        {
            Special(request, scheme, address, fromWeb, found);
            return GuardResult.From(found, WatchOnly);
        }
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || !HostName.TryParse(address, out var host)) return GuardResult.From(found, WatchOnly);

        var home = IsHome(host); var fromPublic = fromWeb && HostName.TryParse(request.FromPage, out var asker) && !IsHome(asker);
        if (fromPublic && home)
            found.Add(request.Kind == RequestKind.Page
                ? new("local", GuardAction.Warn, "A page on the internet wants to open something on your own network, such as your router.", "web-to-home")
                : new("local", GuardAction.Refuse, "A page on the internet is trying to talk to a device on your own network.", "web-to-home"));
        if (!home && host.Ip is null && request.Answers?.Any(IsHomeNumber) == true && !HomeNames.Any(n => host.Ascii.Equals(n, StringComparison.OrdinalIgnoreCase) || host.Ascii.EndsWith("." + n, StringComparison.OrdinalIgnoreCase)))
            found.Add(new("rebind", fromPublic ? GuardAction.Refuse : GuardAction.Warn, "This public name points at a device on your own network. Some work networks do this on purpose.", "dns-rebinding"));
        if (scheme is "http" or "ws" && !home)
            found.Add(request.Kind is RequestKind.Page || !(request.FromPage ?? "").StartsWith("https", StringComparison.OrdinalIgnoreCase) || request.Kind is RequestKind.Image
                ? new("plain", GuardAction.Note, "This is not encrypted, so others on the same network can read it.", "listening-in")
                : new("plain", GuardAction.Refuse, "An encrypted page is loading something that is not encrypted and could be changed on the way.", "listening-in"));
        if (OtherDoors.TryGetValue(uri.Port, out var use))
            found.Add(new("port", request.FromPage is null ? GuardAction.Warn : GuardAction.Refuse, $"Door {uri.Port} is meant for {use}, not for web pages.", "web-to-home"));
        if (checkAddress is not null && !home) Address(request, address, found);
        return GuardResult.From(found, WatchOnly);
    }

    private void Address(GuardRequest request, string address, List<GuardFinding> found)
    {
        Decision decision; try { decision = checkAddress!(address); } catch (Exception) { return; }   // a failed check never holds a page back
        foreach (var v in decision.Verdicts) foreach (var r in v.Reasons)
        {
            if (v.Kind is not (VerdictKind.Flagged or VerdictKind.LowConfidence)) continue;
            var listed = r.Code == Reasons.Listed; var action = v.Kind == VerdictKind.LowConfidence ? GuardAction.Note : listed ? GuardAction.Refuse : GuardAction.Warn;
            if (action == GuardAction.Note && request.Kind != RequestKind.Page) continue;
            found.Add(new("address", action, listed && v.LayerId != Layers.PhishingList ? $"This address is on the {r.Subject} list of suspected harmful sites." : Reasons.Text(r), listed ? "fake-sign-in" : "look-alike-names"));
        }
    }

    private static void Special(GuardRequest request, string scheme, string address, bool fromWeb, List<GuardFinding> found)
    {
        if (scheme == "file") { if (fromWeb) found.Add(new("protocol", GuardAction.Refuse, "A web page wants Windows to open a file. If the file is on a stranger's server, Windows sends along your sign-in in scrambled form.", "leaked-windows-sign-in")); }
        else if (scheme == "data")
        {
            if (request.Kind is RequestKind.Page && fromWeb && PageInside().IsMatch(address)) found.Add(new("data", GuardAction.Refuse, "This link holds a whole page inside itself, so there is no site behind it to check.", "hidden-page"));
        }
        else if (RiskyLinks.Contains(scheme)) found.Add(new("protocol", GuardAction.Refuse, $"This link ({scheme}:) starts a Windows tool instead of opening a page. That has been used in attacks.", "dangerous-links"));
        else if (!PlainLinks.Contains(scheme)) found.Add(new("protocol", GuardAction.Warn, $"This link ({scheme}:) opens another program on this computer.", "dangerous-links"));
    }

    // "localhost:8080" is a place, "tel:12345" is not.
    private static bool IsHostAndPort(string address) => HostAndPort().IsMatch(address) && !PlainLinks.Contains(address[..address.IndexOf(':')]);

    private static bool IsHome(NormalizedHost host) => host.Ip is { } ip ? IsHomeNumber(ip) : HostName.IsLocalName(host.Ascii);
    private static bool IsHomeNumber(IPAddress ip) => HostName.IsLocalAddress(ip) || (ip.IsIPv4MappedToIPv6 && HostName.IsLocalAddress(ip.MapToIPv4())) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any);

    // ---- downloads ------------------------------------------------------------------------------------------------

    private static readonly HashSet<string> Programs = new(StringComparer.OrdinalIgnoreCase)
        { "exe", "msi", "msix", "msixbundle", "appx", "appxbundle", "appinstaller", "bat", "cmd", "com", "scr", "pif", "ps1", "psm1", "vbs", "vbe", "js", "jse", "wsf", "wsh", "hta", "lnk", "url", "reg", "cpl", "dll", "jar", "msc", "iso", "img", "vhd", "vhdx", "chm", "apk", "dmg", "pkg", "library-ms", "search-ms" };
    private static readonly HashSet<string> Macros = new(StringComparer.OrdinalIgnoreCase) { "docm", "dotm", "xlsm", "xlam", "xltm", "xlsb", "pptm", "potm", "ppam", "ppsm", "one" };
    private static readonly HashSet<string> Papers = new(StringComparer.OrdinalIgnoreCase) { "pdf", "doc", "docx", "xls", "xlsx", "ppt", "pptx", "txt", "rtf", "csv", "jpg", "jpeg", "png", "gif", "webp", "mp3", "mp4", "mov", "avi", "mkv", "zip" };

    public GuardResult CheckDownload(string? fileName, string? address = null)
    {
        var found = new List<GuardFinding>(); var raw = (fileName ?? "").Trim();
        if (raw.Any(c => c is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069' or '\u200E' or '\u200F'))
            found.Add(new("download", GuardAction.Refuse, "The name holds hidden characters that turn it around, so it does not show what kind of file it is.", "disguised-file"));
        // Windows drops dots and spaces at the end of a name, so they cannot be used to hide the ending.
        var name = new string(raw.Where(c => !char.IsControl(c) && c is not (>= '\u200B' and <= '\u200F' or >= '\u202A' and <= '\u202E' or >= '\u2060' and <= '\u2069')).ToArray()).TrimEnd('.', ' ');
        var parts = name.Split('.'); var end = parts.Length > 1 ? parts[^1].Trim() : "";
        if (Programs.Contains(end))
        {
            if (parts.Length > 2 && Papers.Contains(parts[^2].Trim())) found.Add(new("download", GuardAction.Refuse, $"This says it is a .{parts[^2].Trim().ToLowerInvariant()} file, but it is really a program (.{end.ToLowerInvariant()}).", "disguised-file"));
            else if (LongGap().IsMatch(name)) found.Add(new("download", GuardAction.Refuse, "The real ending of this name is pushed out of sight with spaces. It is a program.", "disguised-file"));
            else found.Add(new("download", GuardAction.Warn, $"This is a program or can start one (.{end.ToLowerInvariant()}). Open it only if you went looking for it.", "fake-app"));
        }
        else if (Macros.Contains(end)) found.Add(new("download", GuardAction.Warn, $"This kind of document (.{end.ToLowerInvariant()}) can hold small programs.", "office-macro"));
        if (address is { Length: > 0 })
        {
            if (address.StartsWith("http:", StringComparison.OrdinalIgnoreCase) && HostName.TryParse(address, out var host) && !IsHome(host)) found.Add(new("plain", found.Count > 0 ? GuardAction.Refuse : GuardAction.Warn, "This file is not sent encrypted, so it could be swapped on the way.", "listening-in"));
            if (checkAddress is not null) Address(new(address, RequestKind.Frame), address, found);
        }
        return GuardResult.From(found, WatchOnly);
    }

    // ---- copied text ----------------------------------------------------------------------------------------------

    /// <summary>For text a web page put on the clipboard. Looks for commands that fetch and run something.</summary>
    public GuardResult CheckCopied(string? text)
    {
        var found = new List<GuardFinding>(); var t = (text ?? "").Trim(); if (t.Length > 20_000) t = t[..20_000];
        if (t.Length == 0) return GuardResult.From(found, WatchOnly);
        if (RemoteTool().IsMatch(t) || Hidden().IsMatch(t) && Shell().IsMatch(t))
            found.Add(new("paste", GuardAction.Refuse, "The page copied a disguised command that would run something on this computer. Do not paste it anywhere.", "paste-trick"));
        else if (Fetches().IsMatch(t) && Runs().IsMatch(t))
            found.Add(new("paste", GuardAction.Warn, "This command fetches something from the internet and runs it. Paste it only if you know exactly what it does.", "paste-trick"));
        return GuardResult.From(found, WatchOnly);
    }

    [GeneratedRegex(@"^([a-z][a-z0-9+.\-]*):", RegexOptions.IgnoreCase)] private static partial Regex SchemeOf();
    [GeneratedRegex(@"^[a-z0-9.\-]+:\d{1,5}(/|$)", RegexOptions.IgnoreCase)] private static partial Regex HostAndPort();
    [GeneratedRegex(@"^data:\s*(text/html|image/svg|application/xhtml|text/xml|application/xml|[,;])", RegexOptions.IgnoreCase)] private static partial Regex PageInside();
    [GeneratedRegex(@"\s{8,}")] private static partial Regex LongGap();
    [GeneratedRegex(@"\b(powershell|pwsh|cmd)\b", RegexOptions.IgnoreCase)] private static partial Regex Shell();
    [GeneratedRegex(@"https?:|\\\\[a-z0-9.\-]+[\\@]|\b(irm|iwr|curl|wget|invoke-webrequest|invoke-restmethod)(\.exe)?\s[^\r\n|;]{0,200}?[a-z0-9\-]+\.[a-z]{2,}", RegexOptions.IgnoreCase)] private static partial Regex Fetches();
    [GeneratedRegex(@"\biex\b|invoke-expression|\bstart-process\b|\bmsiexec\b|\|\s*(sudo\s+)?((ba|z|da)?sh|cmd|powershell|pwsh)\b|&&\s*start\b|-(outfile|o)\s+\S{1,200}\.(exe|msi|bat|cmd|ps1|vbs|scr|hta)\b|\bosascript\b", RegexOptions.IgnoreCase)] private static partial Regex Runs();
    [GeneratedRegex(@"\s-e(nc|ncodedcommand|c)?\s+[a-z0-9+/=]{24,}|frombase64string|\s-w(indowstyle)?\s+(h|hidden|1)\b", RegexOptions.IgnoreCase)] private static partial Regex Hidden();
    [GeneratedRegex(@"\b(mshta|rundll32|regsvr32|wscript|cscript)(\.exe)?\s[^\r\n]{0,400}?(https?:|\\\\[a-z0-9.\-]+[\\@]|vbscript:|javascript:)|\bcertutil(\.exe)?\s[^\r\n]{0,400}?urlcache", RegexOptions.IgnoreCase)] private static partial Regex RemoteTool();
}
