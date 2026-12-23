// A copy, made by tools/enclave/sync.mjs. Change the original, never this file.
// body-sha256: 25269d28ed4001f59178e5ce28bba6cae48d616a23b586cf18e4cbca8fbecfa1
using System.Text;

namespace WallyFireWall.Core;

public sealed record ParsedList(IDomainSet Set, int Lines, int Entries, int IgnoredSuffixes, int Skipped);

/// <summary>
/// One file to fetch for a source: the list itself, or its licence notice. A TopRows above zero means a ranked file of which only the
/// header and that many rows are wanted; MaxBytes then caps the bytes read rather than the size of the whole file.
/// </summary>
public sealed record ListFile(Uri Url, string FileName, long MaxBytes, bool IsLicence = false, int TopRows = 0);

/// <summary>
/// A swappable data source. Every list sits behind this so it can be replaced or switched off without touching the engine.
/// </summary>
public interface IListProvider
{
    string Id { get; }
    string Name { get; }
    string LayerId { get; }
    string Publisher { get; }
    string LicenceName { get; }
    /// <summary>Copyright and licence wording stored beside the list and shown under Sources and credits.</summary>
    string LicenceNotice { get; }
    string Credit { get; }
    IReadOnlyList<ListFile> Files { get; }
    IReadOnlySet<string> AllowedHosts { get; }
    TimeSpan MinInterval { get; }
    TimeSpan StaleAfter { get; }
    /// <summary>False when this version has no safe way to fetch the source yet; it is never downloaded.</summary>
    bool CanDownload { get; }
    bool AcceptsContentType(string? mediaType);
    ParsedList Parse(ReadOnlySpan<byte> data);
}

public enum ListFormat { DomainPerLine, MajesticCsv }

/// <summary>A domain list as published. Parsing never edits what is stored; it only reads it.</summary>
public sealed class DomainListProvider : IListProvider
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string LayerId { get; init; }
    public required string Publisher { get; init; }
    public required string LicenceName { get; init; }
    public required string LicenceNotice { get; init; }
    public required string Credit { get; init; }
    public required IReadOnlyList<ListFile> Files { get; init; }
    public required IReadOnlySet<string> AllowedHosts { get; init; }
    public TimeSpan MinInterval { get; init; } = TimeSpan.FromHours(24);
    public TimeSpan StaleAfter { get; init; } = TimeSpan.FromDays(7);
    public bool CanDownload { get; init; } = true;
    public ListFormat Format { get; init; } = ListFormat.DomainPerLine;
    /// <summary>For ranked lists: keep only this many top rows.</summary>
    public int TopRows { get; init; } = 100_000;
    public bool AcceptsContentType(string? mediaType) =>
        mediaType is null || ListParsing.IsPlainTextType(mediaType);
    public ParsedList Parse(ReadOnlySpan<byte> data) =>
        Format == ListFormat.MajesticCsv ? ListParsing.ParseMajestic(data, Files[0].MaxBytes, TopRows) : ListParsing.ParseDomains(data, Files[0].MaxBytes);
}

public static class Providers
{
    /// <summary>
    /// Phishing.Database, active domains only. The README (read 24 Oct 2026) points to phish.co.za for the file; the LICENSE
    /// lives in the project's GitHub repository. The first real download needs Grant's yes.
    /// </summary>
    public static DomainListProvider PhishingDatabase { get; } = new()
    {
        Id = "phishing-database", Name = "Phishing.Database (active domains)", LayerId = Layers.PhishingList, Publisher = "Phishing.Database project",
        LicenceName = "MIT License",
        LicenceNotice = "Copyright (c) 2018-2025 Mitchell Krog - github.com/mitchellkrogza; Copyright (c) 2018-2025 Nissar Chababy - github.com/funilrys; Copyright (c) 2018-2025 Phishing.Database Contributors - github.com/Phishing-Database. MIT License: the notice above and the full licence text (stored beside the list as LICENSE.txt) must stay with copies of the list.",
        Credit = "Phishing.Database by Mitchell Krog, Nissar Chababy and contributors (MIT License).",
        Files = [new(new("https://phish.co.za/latest/phishing-domains-ACTIVE.txt"), "list.txt", 48_000_000), new(new("https://raw.githubusercontent.com/Phishing-Database/Phishing.Database/master/LICENSE"), "LICENSE.txt", 65_536, true)],
        AllowedHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "phish.co.za", "raw.githubusercontent.com" },
        MinInterval = TimeSpan.FromHours(24),
    };

    /// <summary>
    /// Majestic Million, as a popular-sites guard (Milestone 1.5, built on Grant's yes of 24 Oct 2026). The CSV is about 80 MB, so only
    /// its top 100,000 rows are read (about 10 MB; the connection is then dropped), at most once a week, and only after the guard is
    /// switched on and the first download is approved in the app. Off by default. Nothing has been downloaded from Majestic yet.
    /// </summary>
    public static DomainListProvider MajesticMillion { get; } = new()
    {
        Id = "majestic-million", Name = "Majestic Million (popular sites)", LayerId = Layers.PopularGuard, Publisher = "Majestic",
        LicenceName = "Creative Commons Attribution 3.0 Unported",
        LicenceNotice = "The Majestic Million is licensed under a Creative Commons Attribution 3.0 Unported License (creativecommons.org/licenses/by/3.0). Credit: Majestic.",
        Credit = "Popular-sites data from Majestic (majestic.com), CC BY 3.0.",
        Files = [new(new("https://downloads.majestic.com/majestic_million.csv"), "list.csv", 24_000_000, TopRows: 100_000)],
        AllowedHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "downloads.majestic.com" },
        MinInterval = TimeSpan.FromDays(7), StaleAfter = TimeSpan.FromDays(28), Format = ListFormat.MajesticCsv, TopRows = 100_000,
    };

    public static IReadOnlyList<DomainListProvider> All { get; } = [PhishingDatabase, MajesticMillion];
}

public static class Layers
{
    public const string LookAlike = "lookalike", PhishingList = "phishing-list", PopularGuard = "popular-guard";
}

public static class ListParsing
{
    private static readonly byte[] Bom = [0xEF, 0xBB, 0xBF];

    public static bool IsPlainTextType(string mediaType) =>
        mediaType.StartsWith("text/", StringComparison.OrdinalIgnoreCase) && !mediaType.Contains("html", StringComparison.OrdinalIgnoreCase)
        || mediaType.Equals("application/octet-stream", StringComparison.OrdinalIgnoreCase)
        || mediaType.Equals("application/csv", StringComparison.OrdinalIgnoreCase);

    private static ReadOnlySpan<byte> Prepare(ReadOnlySpan<byte> data, long maxBytes)
    {
        if (data.Length > maxBytes) throw new InvalidDataException("The list is larger than the allowed size.");
        if (data.StartsWith(Bom)) data = data[3..];
        if (data.IndexOf((byte)0) >= 0) throw new InvalidDataException("The file is not plain text.");
        var head = Encoding.ASCII.GetString(data[..Math.Min(data.Length, 600)]);
        if (head.Contains("<html", StringComparison.OrdinalIgnoreCase) || head.Contains("<!doctype", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("The file is a web page, not a list.");
        return data;
    }

    /// <summary>One domain per line. Comments, blank lines, CRLF, a hosts-file prefix and stray junk are tolerated; junk is counted and skipped.</summary>
    public static ParsedList ParseDomains(ReadOnlySpan<byte> data, long maxBytes)
    {
        data = Prepare(data, maxBytes);
        var builder = new DomainSetBuilder();
        int lines = 0, ignored = 0, skipped = 0;
        Span<char> scratch = stackalloc char[256];
        while (!data.IsEmpty)
        {
            var newline = data.IndexOf((byte)'\n');
            var raw = newline < 0 ? data : data[..newline];
            data = newline < 0 ? default : data[(newline + 1)..];
            lines++;
            var line = Trim(raw);
            if (line.IsEmpty || line[0] is (byte)'#' or (byte)'!' or (byte)';') continue;
            if (IsPlainDomain(line))
            {
                var chars = scratch[..line.Length];
                for (var i = 0; i < line.Length; i++) chars[i] = (char)line[i];
                if (PublicSuffixes.IsPublicSuffix(chars)) ignored++; else builder.Add(line);
                continue;
            }
            if (!TryEntry(line, out var domain)) { skipped++; continue; }
            if (PublicSuffixes.IsPublicSuffix(domain)) ignored++; else builder.Add(domain);
        }
        if (builder.Count == 0 && lines > 0 && (skipped > 0 || ignored > 0)) throw new InvalidDataException("The list holds no usable entries.");
        var set = builder.Build();
        return new ParsedList(set, lines, set.Count, ignored, skipped);
    }

    private static ReadOnlySpan<byte> Trim(ReadOnlySpan<byte> line)
    {
        while (!line.IsEmpty && line[^1] is (byte)'\r' or (byte)' ' or (byte)'\t') line = line[..^1];
        while (!line.IsEmpty && line[0] is (byte)' ' or (byte)'\t') line = line[1..];
        return line;
    }

    private static bool TryEntry(ReadOnlySpan<byte> line, out string domain)
    {
        domain = "";
        var text = Encoding.UTF8.GetString(line);
        var hash = text.IndexOf(" #", StringComparison.Ordinal);
        if (hash >= 0) text = text[..hash];
        var tokens = text.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        var hostsLine = tokens.Length > 1 && tokens[0] is "0.0.0.0" or "127.0.0.1";
        if (tokens.Length == 0 || (tokens.Length > 1 && !hostsLine)) return false;
        var token = hostsLine ? tokens[1] : tokens[0];
        if (token.StartsWith("*.", StringComparison.Ordinal)) token = token[2..];
        if (!HostName.TryParse(token, out var host)) return false;
        // A public IPv4 address written plainly is a real entry (the Phishing.Database list holds several thousand). Disguised, IPv6 and
        // private addresses are not kept: nothing a person types on their own network should ever match a list.
        if (host.IsIp && (host.Ip!.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || host.ObfuscatedNumeric || HostName.IsLocalAddress(host.Ip))) return false;
        domain = host.Ascii;
        return true;
    }

    // The overwhelmingly common line: already a lower-case ASCII name. Checked without allocating.
    private static bool IsPlainDomain(ReadOnlySpan<byte> line)
    {
        if (line.Length is < 3 or > 253 || line[0] is (byte)'.' or (byte)'-' || line[^1] is (byte)'.' or (byte)'-') return false;
        var dot = false; byte previous = 0; var labelLength = 0;
        foreach (var b in line)
        {
            var ok = b is >= (byte)'a' and <= (byte)'z' or >= (byte)'0' and <= (byte)'9' or (byte)'-' or (byte)'_';
            if (b == '.') { if (previous == '.' || labelLength == 0) return false; dot = true; labelLength = 0; }
            else if (!ok || ++labelLength > 63) return false;
            previous = b;
        }
        return dot && !IsAllNumeric(line);
    }

    private static bool IsAllNumeric(ReadOnlySpan<byte> line)
    {
        foreach (var b in line) if (!(b is >= (byte)'0' and <= (byte)'9' or (byte)'.')) return false;
        return true;
    }

    /// <summary>The Majestic Million CSV: ranked, so the top slice is simply the first rows. The Domain column is found from the header, with column 3 as fallback.</summary>
    public static ParsedList ParseMajestic(ReadOnlySpan<byte> data, long maxBytes, int topRows)
    {
        data = Prepare(data, maxBytes);
        var entries = new List<string>(Math.Min(topRows, 200_000));
        int lines = 0, skipped = 0, ignored = 0, column = 2;
        var first = true;
        while (!data.IsEmpty && entries.Count < topRows)
        {
            var newline = data.IndexOf((byte)'\n');
            var line = Trim(newline < 0 ? data : data[..newline]);
            data = newline < 0 ? default : data[(newline + 1)..];
            lines++;
            if (line.IsEmpty) continue;
            var fields = Encoding.UTF8.GetString(line).Split(',');
            if (first)
            {
                first = false;
                var header = Array.FindIndex(fields, f => f.Equals("Domain", StringComparison.OrdinalIgnoreCase));
                if (header >= 0) { column = header; continue; }
            }
            if (column >= fields.Length || !HostName.TryParse(fields[column], out var host) || host.IsIp) { skipped++; continue; }
            if (PublicSuffixes.IsPublicSuffix(host.Ascii)) { ignored++; continue; }
            entries.Add(host.Ascii);
        }
        if (entries.Count == 0) throw new InvalidDataException("The file holds no usable rows.");
        var set = SortedDomainSet.Build(entries);
        return new ParsedList(set, lines, set.Count, ignored, skipped);
    }
}
