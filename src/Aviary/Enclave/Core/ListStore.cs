// A copy, made by tools/enclave/sync.mjs. Change the original, never this file.
// body-sha256: 48ddab8ba431241201491c952b02bf552622d3fe534ee411452470ecaa15c763
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WallyFireWall.Core;

/// <summary>What was recorded when a list was stored. The list itself is kept byte for byte as published.</summary>
public sealed record ListMeta(
    string Id, string SourceUrl, DateTimeOffset FetchedUtc, string Sha256, long Bytes, int Entries, string? ETag, string? LastModified,
    string LicenceName, string LicenceNotice, string Credit, int ParserVersion, string? LicenceSha256, string? Slice = null)
{
    /// <summary>A short date token, safe to put in the learning log.</summary>
    public string Version => FetchedUtc.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
}

/// <summary>Update scheduling for one list, kept so back-off survives a restart.</summary>
public sealed record ListState(DateTimeOffset? LastAttemptUtc, DateTimeOffset? LastCheckedUtc, int Failures, DateTimeOffset? NextAllowedUtc, string? LastError);

public sealed record LoadedList(IListProvider Provider, ParsedList Parsed, ListMeta Meta);

/// <summary>
/// Lists on disk under .../WallyFireWall/lists/&lt;id&gt;/. A new copy is checked (hash recorded, parsed) before it replaces anything,
/// the file swap is atomic, and the previous copy stays beside it. A corrupt stored copy falls back to the previous one.
/// </summary>
public sealed class ListStore(string root)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private static readonly Regex SafeId = new("^[a-z0-9][a-z0-9-]{0,39}$", RegexOptions.Compiled);
    public string Root => root;

    private string Dir(string id) => SafeId.IsMatch(id) ? Path.Combine(root, "lists", id) : throw new ArgumentException("Invalid list id.");
    private static string Previous(string file) => Path.GetFileNameWithoutExtension(file) + ".previous" + Path.GetExtension(file);

    public static string Sha256Of(ReadOnlySpan<byte> data) => Convert.ToHexString(SHA256.HashData(data));

    /// <summary>Reads the stored copy. Returns null with no error when nothing is stored, or null with an error when what is stored cannot be used.</summary>
    public LoadedList? Load(IListProvider provider, out string? error)
    {
        error = null;
        var dir = Dir(provider.Id); var file = provider.Files[0].FileName;
        foreach (var (listName, metaName) in new[] { (file, "meta.json"), (Previous(file), "meta.previous.json") })
        {
            var listPath = Path.Combine(dir, listName);
            if (!File.Exists(listPath)) continue;
            try
            {
                var data = File.ReadAllBytes(listPath);
                var meta = JsonSerializer.Deserialize<ListMeta>(File.ReadAllText(Path.Combine(dir, metaName))) ?? throw new InvalidDataException("The record for this list is empty.");
                if (!string.Equals(Sha256Of(data), meta.Sha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("The stored list does not match its recorded hash.");
                return new LoadedList(provider, provider.Parse(data), meta);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException)
            {
                error ??= "The stored list could not be read (" + e.GetType().Name + ").";
            }
        }
        return null;
    }

    /// <summary>Checks the new copy first. If it cannot be parsed this throws and nothing on disk changes.</summary>
    public LoadedList Save(IListProvider provider, byte[] data, DateTimeOffset now, string? eTag, string? lastModified, byte[]? licence, string? slice = null)
    {
        var parsed = provider.Parse(data);
        var dir = Dir(provider.Id); Directory.CreateDirectory(dir);
        var file = provider.Files[0];
        var meta = new ListMeta(provider.Id, file.Url.ToString(), now, Sha256Of(data), data.LongLength, parsed.Entries, eTag, lastModified,
            provider.LicenceName, provider.LicenceNotice, provider.Credit, 1, licence is null ? null : Sha256Of(licence), slice);
        Replace(Path.Combine(dir, file.FileName), data, Path.Combine(dir, Previous(file.FileName)));
        if (licence is not null && provider.Files.FirstOrDefault(f => f.IsLicence) is { } licenceFile)
            Replace(Path.Combine(dir, licenceFile.FileName), licence, Path.Combine(dir, Previous(licenceFile.FileName)));
        Replace(Path.Combine(dir, "meta.json"), JsonSerializer.SerializeToUtf8Bytes(meta, Json), Path.Combine(dir, "meta.previous.json"));
        return new LoadedList(provider, parsed, meta);
    }

    public bool HasLicenceFile(IListProvider provider) => provider.Files.FirstOrDefault(f => f.IsLicence) is { } f && File.Exists(Path.Combine(Dir(provider.Id), f.FileName));

    public ListState ReadState(string id)
    {
        try { return JsonSerializer.Deserialize<ListState>(File.ReadAllText(Path.Combine(Dir(id), "state.json"))) ?? Empty; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return Empty; }
    }

    public void WriteState(string id, ListState state)
    {
        var dir = Dir(id); Directory.CreateDirectory(dir);
        Replace(Path.Combine(dir, "state.json"), JsonSerializer.SerializeToUtf8Bytes(state, Json), null);
    }

    public static readonly ListState Empty = new(null, null, 0, null, null);

    private static void Replace(string path, byte[] bytes, string? previousPath)
    {
        var temporary = path + ".new";
        File.WriteAllBytes(temporary, bytes);
        if (File.Exists(path)) { if (previousPath is null) File.Move(temporary, path, true); else File.Replace(temporary, path, previousPath, true); }
        else File.Move(temporary, path);
    }
}
