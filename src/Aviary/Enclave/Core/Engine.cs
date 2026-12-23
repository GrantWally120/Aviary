// A copy, made by tools/enclave/sync.mjs. Change the original, never this file.
// body-sha256: 58c16704906143a3ea1417da68d3a2575ac0b108cb3c18279132ad8f5ddd7d70
using System.Collections.Concurrent;
using System.Diagnostics;

namespace WallyFireWall.Core;

/// <summary>One independent check. A layer decides nothing alone: it returns a verdict and the engine combines them.</summary>
public interface IFireWallLayer
{
    string Id { get; }
    string Name { get; }
    TimeSpan Timeout { get; }
    LayerVerdict Check(NormalizedHost host, CancellationToken cancel);
}

public sealed class LookAlikeLayer(LookAlikeAnalyzer analyzer) : IFireWallLayer
{
    public string Id => Layers.LookAlike;
    public string Name => "Look-alike address check";
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMilliseconds(50);
    public LayerVerdict Check(NormalizedHost host, CancellationToken cancel)
    {
        var result = analyzer.Analyze(host);
        var kind = result.Confidence switch { Confidence.High => VerdictKind.Flagged, Confidence.Low => VerdictKind.LowConfidence, _ => VerdictKind.NoMatch };
        return new LayerVerdict(Id, kind, result.Reasons, TimeSpan.Zero);
    }
}

/// <summary>
/// A downloaded list of suspected phishing domains. The list is held in one reference that is replaced whole, so a lookup
/// in progress sees the old list or the new one and never half of either.
/// </summary>
public sealed class ListLayer(IListProvider provider, IPopularSites? guard = null) : IFireWallLayer
{
    private volatile LoadedList? current;
    public string Id => provider.LayerId;
    public string Name => provider.Name;
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMilliseconds(50);
    public LoadedList? Current => current;
    public void Swap(LoadedList? list) => current = list;

    public LayerVerdict Check(NormalizedHost host, CancellationToken cancel)
    {
        var list = current;
        if (list is null) return LayerVerdict.Of(Id, VerdictKind.NotChecked, TimeSpan.Zero, new Reason(Reasons.ListMissing));
        var entry = "";
        // An address is matched exactly and never by a parent; a name matches itself and its subdomains.
        var hit = host.IsIp ? host.Ascii[0] != '[' && list.Parsed.Set.Contains(host.Ascii) : HostMatcher.Matches(list.Parsed.Set, host.Ascii, out entry);
        if (!hit) return LayerVerdict.Of(Id, VerdictKind.NoMatch, TimeSpan.Zero);
        // A real site that was checked by hand and whose whole domain is the listed entry is only noted. Not the same as the popular-sites
        // guard: no popularity is involved, and it applies whether or not the guard is on.
        if (!host.IsIp && KnownRealSites.Find(entry) is { } known) return LayerVerdict.Of(Id, VerdictKind.LowConfidence, TimeSpan.Zero, new Reason(Reasons.KnownRealListed, known.Owner));
        // Only a popular site's whole domain being on the list is softened. A listed subdomain of a popular site is a
        // page someone hosts there, which is exactly the abuse the list exists to catch, so it still warns.
        if (!host.IsIp && entry == PublicSuffixes.RegistrableDomain(entry) && guard?.IsPopular(entry) == true) return LayerVerdict.Of(Id, VerdictKind.LowConfidence, TimeSpan.Zero, new Reason(Reasons.PopularListed, provider.Name));
        return LayerVerdict.Of(Id, VerdictKind.Flagged, TimeSpan.Zero, new Reason(Reasons.Listed, provider.Name));
    }
}

/// <summary>The optional popular-sites list. Not a layer: it only softens hits on very well-known sites, and only while its switch is on.</summary>
public sealed class PopularGuard(Func<bool>? enabled = null) : IPopularSites
{
    private volatile LoadedList? current;
    public LoadedList? Current => current;
    public void Swap(LoadedList? list) => current = list;
    public bool IsPopular(string registrableDomain) => (enabled?.Invoke() ?? true) && current?.Parsed.Set.Contains(registrableDomain) == true;
}

/// <summary>
/// Runs each layer on its own, with its own time limit and its own error handling, and combines the verdicts. A layer that
/// fails or runs long reports Error or Timeout and the others carry on: the page is never held back by a fault here.
/// </summary>
public sealed class FireWallEngine(IReadOnlyList<IFireWallLayer> layers, Func<string, bool> isEnabled)
{
    private readonly ConcurrentDictionary<string, VerdictKind> lastKinds = new();
    public IReadOnlyList<IFireWallLayer> Layers => layers;

    /// <summary>The most recent verdict kind each layer gave, so the page can show a layer that has been failing.</summary>
    public IReadOnlyDictionary<string, VerdictKind> LastKinds => lastKinds;

    /// <summary>For the navigation path: layers run in turn on the calling thread, no network, and a layer that overruns is discarded.</summary>
    public Decision Evaluate(string? address)
    {
        if (!HostName.TryParse(address, out var host)) return NotAnAddress();
        var verdicts = new List<LayerVerdict>(layers.Count);
        foreach (var layer in layers)
        {
            if (!isEnabled(layer.Id)) { verdicts.Add(Off(layer)); continue; }
            var clock = Stopwatch.StartNew();
            LayerVerdict verdict;
            try
            {
                verdict = layer.Check(host, CancellationToken.None);
                if (clock.Elapsed > layer.Timeout) verdict = LayerVerdict.Of(layer.Id, VerdictKind.Timeout, clock.Elapsed, new Reason(Reasons.Timeout));
            }
            catch (Exception) { verdict = LayerVerdict.Of(layer.Id, VerdictKind.Error, clock.Elapsed, new Reason(Reasons.Error)); }
            verdicts.Add(verdict with { Elapsed = clock.Elapsed });
        }
        return Compose(verdicts);
    }

    /// <summary>For the test bench and any slow future layer: all layers start together and each is cut off at its own time limit.</summary>
    public async Task<Decision> EvaluateAsync(string? address, CancellationToken cancel = default)
    {
        if (!HostName.TryParse(address, out var host)) return NotAnAddress();
        var verdicts = await Task.WhenAll(layers.Select(layer => RunAsync(layer, host, cancel))).ConfigureAwait(false);
        return Compose(verdicts);
    }

    private async Task<LayerVerdict> RunAsync(IFireWallLayer layer, NormalizedHost host, CancellationToken cancel)
    {
        if (!isEnabled(layer.Id)) return Off(layer);
        var clock = Stopwatch.StartNew();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        try
        {
            var verdict = await Task.Run(() => layer.Check(host, stop.Token), CancellationToken.None).WaitAsync(layer.Timeout, cancel).ConfigureAwait(false);
            return verdict with { Elapsed = clock.Elapsed };
        }
        catch (TimeoutException) { stop.Cancel(); return LayerVerdict.Of(layer.Id, VerdictKind.Timeout, clock.Elapsed, new Reason(Reasons.Timeout)); }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { throw; }
        catch (Exception) { return LayerVerdict.Of(layer.Id, VerdictKind.Error, clock.Elapsed, new Reason(Reasons.Error)); }
    }

    private static LayerVerdict Off(IFireWallLayer layer) => LayerVerdict.Of(layer.Id, VerdictKind.NotChecked, TimeSpan.Zero, new Reason(Reasons.LayerOff));
    private static Decision NotAnAddress() => new(DecisionAction.None, [], Reasons.Text(new Reason(Reasons.NoAddress)));

    private Decision Compose(IReadOnlyList<LayerVerdict> verdicts)
    {
        foreach (var v in verdicts) lastKinds[v.LayerId] = v.Kind;
        var flagged = verdicts.FirstOrDefault(v => v.Kind == VerdictKind.Flagged);
        return flagged is null
            ? new Decision(DecisionAction.None, verdicts, "")
            : new Decision(DecisionAction.Warn, verdicts, Reasons.Text(flagged.Reasons[0]));
    }
}
