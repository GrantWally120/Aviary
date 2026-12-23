using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using WallySecureEnclave.Core;

namespace Aviary;

/// <summary>
/// One tab's side of Wally Secure Enclave (Beta Prep 3; Enclave.cs decides, this asks). A page is asked
/// about before it opens, after the privacy step has settled its address and before Shields moves this tab's
/// state to it, so a stopped page leaves the one on screen exactly as it was. What a page loads by itself is
/// asked about after Shields, and only what Shields let through.
/// </summary>
internal sealed partial class BrowserTab
{
    /// <summary>A site the person opened anyway: this tab, until it leaves that site.</summary>
    private string? _enclaveOpened;

    /// <summary>The page that started the navigation now under way, or empty when the person did.</summary>
    private string _enclaveFrom = string.Empty;

    /// <summary>The privacy step replaced the navigation with a cleaner one: the next one is still the same page's doing.</summary>
    private bool _enclaveReissued;

    /// <summary>The page that was stopped last (here, or by Shields on Strict), until another one starts.</summary>
    private string? _cancelledPage;

    private readonly List<Enclave.Stop> _enclaveStops = new();

    /// <summary>What Wally Secure Enclave stopped on this page, one line per site and reason, newest first. Memory only.</summary>
    public IReadOnlyList<Enclave.Stop> EnclaveStops => _enclaveStops;

    /// <summary>How many requests that was.</summary>
    public int EnclaveOnPage { get; private set; }

    /// <summary>The page on screen was opened anyway, after a warning.</summary>
    public bool EnclaveOpenedAnyway => _enclaveOpened is not null && string.Equals(_filterPage.Host, _enclaveOpened, StringComparison.OrdinalIgnoreCase);

    /// <summary>A page or a link was stopped: (tab, address, why). Raised on the UI thread.</summary>
    public event Action<BrowserTab, string, Enclave.Stop>? EnclaveStopped;

    /// <summary>Asks the person about a download that was held back. True = save it anyway.</summary>
    public Func<BrowserTab, string, Enclave.Stop, Task<bool>>? AskAboutDownload { get; set; }

    /// <summary>The very top of NavigationStarting, before the privacy step clears what Aviary itself asked for.</summary>
    private void EnclaveNoteWhoAsked(CoreWebView2NavigationStartingEventArgs args)
    {
        try
        {
            if (args.IsRedirected)
            {
                _enclaveFrom = _prevUriInNavigation;
            }
            else if (string.Equals(_hostNavigation, args.Uri, StringComparison.Ordinal) || KeepsHistoryEntry(args))
            {
                // The address bar, a bookmark, Back, Forward, Reload.
                _enclaveFrom = string.Empty;
            }
            else if (!_enclaveReissued)
            {
                _enclaveFrom = IsInternalPage ? string.Empty : Url;
            }

            _enclaveReissued = false;
        }
        catch (Exception ex)
        {
            _enclaveFrom = string.Empty;
            Diagnostics.Swallowed(ex, "tab: who asked for this page");
        }
    }

    /// <summary>True when the page was stopped.</summary>
    private bool EnclaveOnNavigationStarting(CoreWebView2NavigationStartingEventArgs args)
    {
        string uri = args.Uri;
        string host = IsWebAddress(uri) && Uri.TryCreate(uri, UriKind.Absolute, out Uri? target) ? target.IdnHost.ToLowerInvariant() : string.Empty;
        if (host.Length > 0 && !Shields.IsOwnHost(host) && !string.Equals(host, _enclaveOpened, StringComparison.Ordinal)
            && Enclave.CheckPage(uri, _enclaveFrom, IsPrivate) is { } stop)
        {
            args.Cancel = true;
            _cancelledPage = DocumentKey(uri);
            StopPage(uri, stop);
            return true;
        }

        _cancelledPage = null;

        if (_enclaveOpened is not null && !string.Equals(host, _enclaveOpened, StringComparison.Ordinal))
        {
            _enclaveOpened = null;
        }

        return false;
    }

    /// <summary>
    /// Cancelling a navigation is not enough: measured on 23 Dec 2026 (tools/test/enclave-test.ps1), the engine raises
    /// NavigationStarting, is told to cancel, and a few milliseconds later sends the page's request anyway. Nothing shows,
    /// but the site has been told somebody came. So the request for a page stopped a moment ago is answered here as well. Shields' own stop on Strict had the
    /// same gap (measured the same day on 0.5.2) and uses this too.
    /// </summary>
    private bool CancelledPage(string uri, CoreWebView2WebResourceContext context) =>
        _cancelledPage is not null && context == CoreWebView2WebResourceContext.Document
        && string.Equals(DocumentKey(uri), _cancelledPage, StringComparison.Ordinal);

    /// <summary>The page is really loading now: its own count starts at nothing.</summary>
    private void EnclaveOnPageStarting(CoreWebView2NavigationStartingEventArgs args)
    {
        if (!args.IsRedirected && EnclaveOnPage > 0)
        {
            EnclaveOnPage = 0;
            _enclaveStops.Clear();
            BlockedChanged?.Invoke(this);
        }
    }

    private void StopPage(string uri, Enclave.Stop stop)
    {
        Enclave.Count("site");
        if (Records)
        {
            Diagnostics.Blocked(Id, uri, stop.Rule, "Page", Url, stop.By);
        }

        EnclaveStopped?.Invoke(this, uri, stop);
    }

    /// <summary>The lists have only just been read, or were replaced: is the page already on screen one of the sites they name?</summary>
    public void EnclaveLookAgain()
    {
        if (_disposed || IsInternalPage || Notice is not null || !IsWebAddress(Url) || EnclaveOpenedAnyway
            || Shields.IsOwnHost(_filterPage.Host) || Enclave.CheckPage(Url, string.Empty, IsPrivate) is not { } stop)
        {
            return;
        }

        try
        {
            View.CoreWebView2?.Stop();
        }
        catch (Exception ex)
        {
            Diagnostics.Swallowed(ex, "tab: stop a page the lists name");
        }

        StopPage(Url, stop);
    }

    /// <summary>"Open Anyway": this tab, this site, until it leaves it.</summary>
    public void OpenStoppedSite(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
        {
            return;
        }

        _enclaveOpened = uri.IdnHost.ToLowerInvariant();
        Diagnostics.Shields("enclave-opened-anyway", IsPrivate ? null : new { site = Shields.SiteOf(_enclaveOpened) });
        Navigate(url);
    }

    /// <summary>What a page asks for by itself. Null = let it go.</summary>
    private Enclave.Stop? EnclaveVerdict(string uri, CoreWebView2WebResourceContext context)
    {
        if (_internalTitle is not null || _filterPage.Host.Length == 0 || Shields.IsOwnHost(_filterPage.Host) || EnclaveOpenedAnyway)
        {
            return null;
        }

        RequestKind kind = TypeOf(context, uri) switch
        {
            ReqType.Document => RequestKind.Page,
            ReqType.Subdocument => RequestKind.Frame,
            ReqType.Script or ReqType.Stylesheet => RequestKind.Script,
            ReqType.Image or ReqType.Media or ReqType.Font => RequestKind.Image,
            ReqType.WebSocket => RequestKind.Socket,
            _ => RequestKind.Data,
        };

        // The page itself was asked about before it started.
        return kind == RequestKind.Page ? null : Enclave.CheckBackground(uri, kind, _filterPageUrl, IsPrivate);
    }

    private void CountEnclaveOnPage(Enclave.Stop stop)
    {
        Enclave.Count("background");
        EnclaveOnPage++;
        if (!_enclaveStops.Contains(stop))
        {
            _enclaveStops.Insert(0, stop);
            if (_enclaveStops.Count > 20)
            {
                _enclaveStops.RemoveAt(20);
            }
        }

        BlockedChanged?.Invoke(this);
    }

    /// <summary>A page wants a window of its own on something at home. Asked here, where the page that wants it is still known.</summary>
    private bool EnclaveStopsNewWindow(string uri)
    {
        if (IsInternalPage || Enclave.CheckPage(uri, Url, IsPrivate) is not { Rule: "local" or "port" } stop)
        {
            return false;
        }

        StopPage(uri, stop);
        return true;
    }
}
