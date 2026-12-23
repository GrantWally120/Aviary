using Microsoft.Web.WebView2.Core;

namespace Aviary;

internal sealed partial class BrowserTab
{
    private CoreWebView2WebErrorStatus? _certificateFailureStatus;

    /// <summary>
    /// Beta Prep 3: when a link last turned out to be for another program (mail, an app, a Windows tool). The engine ends that
    /// navigation as a broken page, opened or refused, and "This page didn't load" then covered the reason it was refused.
    /// </summary>
    private long _linkForAnotherProgramAt;

    /// <summary>Also at the start of the navigation: a page that tries to start a program without a click is refused by the engine itself, which then raises nothing else.</summary>
    private void NoteLinkForAnotherProgram(string uri)
    {
        int colon = uri.IndexOf(':');
        if (colon > 0 && uri[..colon].ToLowerInvariant() is not ("http" or "https" or "file" or "ftp" or "about" or "data" or "blob" or "filesystem" or "javascript"
            or "view-source" or "edge" or "chrome" or "chrome-error" or "devtools" or "extension" or "chrome-extension"))
        {
            _linkForAnotherProgramAt = System.Diagnostics.Stopwatch.GetTimestamp();
        }
    }
    private void AttachSecurity(CoreWebView2 core)
    {
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.IsReputationCheckingRequired = true;
        core.PermissionRequested += OnPermissionRequested;
        core.ServerCertificateErrorDetected += OnServerCertificateError;
        core.LaunchingExternalUriScheme += OnLaunchingExternalUriScheme;
    }

    private void DetachSecurity(CoreWebView2 core)
    {
        core.PermissionRequested -= OnPermissionRequested;
        core.ServerCertificateErrorDetected -= OnServerCertificateError;
        core.LaunchingExternalUriScheme -= OnLaunchingExternalUriScheme;
    }

    private void OnPermissionRequested(CoreWebView2 sender, CoreWebView2PermissionRequestedEventArgs args)
    {
        // Keep the engine's permission prompt for secure websites. In private browsing a
        // decision cannot become a saved grant. Insecure origins never receive a grant.
        if (IsPrivate) args.SavesInProfile = false;
        if (!SecurityPolicy.IsSecurePermissionOrigin(args.Uri))
        {
            args.State = CoreWebView2PermissionState.Deny;
            return;
        }

        // Beta Prep 2 (Settings → Content → "What websites may ask for"): a kind set to Block is
        // refused for every site without a question, and the refusal is never saved as a site's own
        // answer, so switching back to Ask really does ask again.
        if (SitePermissions.Blocked(args.PermissionKind))
        {
            args.State = CoreWebView2PermissionState.Deny;
            args.SavesInProfile = false;
            if (Records)
            {
                Diagnostics.Browse("permission-blocked", args.PermissionKind.ToString(), new { tab = Id, kind = args.PermissionKind.ToString(), site = HostOf(args.Uri) });
            }
        }
    }

    private void OnServerCertificateError(CoreWebView2 sender, CoreWebView2ServerCertificateErrorDetectedEventArgs args)
    {
        // Some runtimes report a cancelled certificate as ConnectionAborted at completion.
        // Preserve the security cause so it cannot turn into an HTTP fallback or download.
        _certificateFailureStatus = args.ErrorStatus;
        args.Action = CoreWebView2ServerCertificateErrorAction.Cancel;
        if (Records) Diagnostics.Browse("certificate-rejected", args.ErrorStatus.ToString(), new { tab = Id, url = args.RequestUri });
    }

    private void OnLaunchingExternalUriScheme(CoreWebView2 sender, CoreWebView2LaunchingExternalUriSchemeEventArgs args)
    {
        _linkForAnotherProgramAt = System.Diagnostics.Stopwatch.GetTimestamp();

        // Clicking an app link retains the OS prompt; scripts cannot launch an external app.
        if (!args.IsUserInitiated)
        {
            args.Cancel = true;
            return;
        }

        // Beta Prep 3: a few kinds of link start a Windows tool or a script instead of an app, and exist on the web only
        // to attack. Those are refused even when clicked, and the person is told; the OS prompt would not say what they are.
        if (Enclave.CheckLink(args.Uri, Url) is { } stop)
        {
            args.Cancel = true;
            Enclave.Count("link");
            if (Records)
            {
                Diagnostics.Browse("link-stopped", args.Uri.Split(':')[0], new { tab = Id, scheme = args.Uri.Split(':')[0], page = Url });
            }

            EnclaveStopped?.Invoke(this, args.Uri, stop);
        }
    }
}
