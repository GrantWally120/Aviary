using System.Globalization;
using System.Text.Json;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Web.WebView2.Core;

namespace Aviary;

/// <summary>
/// What the person sees of Wally Secure Enclave (Beta Prep 3): the panel in place of a site it stopped, its rows
/// in the shield's popover, the two questions it can ask, and its page in Settings.
/// </summary>
public sealed partial class MainWindow
{
    private static bool _enclaveWired;

    /// <summary>The window the person was last in: where a question about the clipboard belongs.</summary>
    private static MainWindow? _lastInFront;

    private void WireEnclave(BrowserTab tab)
    {
        tab.EnclaveStopped += OnEnclaveStopped;
        tab.AskAboutDownload = AskAboutDownloadAsync;

        if (_enclaveWired)
        {
            return;
        }

        _enclaveWired = true;
        Enclave.ListsChanged += () =>
        {
            // Raised off the UI thread. Any window will do: the lists belong to all of them.
            if (OpenWindows.FirstOrDefault() is { } window)
            {
                window.DispatcherQueue.TryEnqueue(OnEnclaveListsChanged);
            }
        };
        CopiedCommands.Ask = stop => (_lastInFront ?? OpenWindows.FirstOrDefault())?.AskAboutCopyAsync(stop)
            ?? Task.FromResult(false);
    }

    /// <summary>The first page can be up before the lists are read. If it is on them, it goes now.</summary>
    private static void OnEnclaveListsChanged()
    {
        foreach (MainWindow window in OpenWindows.ToList())
        {
            foreach (BrowserTab tab in window._tabs.ToList())
            {
                tab.EnclaveLookAgain();
            }

            window.PushEnclaveToSettings();
        }
    }

    // ── the panel ──────────────────────────────────────────────────────────

    private void OnEnclaveStopped(BrowserTab tab, string url, Enclave.Stop stop)
    {
        bool opensPage = stop.Rule is not "protocol";
        string site = stop.Host.Length > 0 ? stop.Host + "\n\n" : string.Empty;
        string found = stop.By.Length > 0 && stop.By != Enclave.Name && !stop.Why.Contains(stop.By, StringComparison.Ordinal) ? " Found by " + stop.By + "." : string.Empty;

        ShowNotice(tab, new TabNotice
        {
            Kind = "enclave-" + stop.Rule,
            Title = stop.Rule switch
            {
                "protocol" => "Wally Secure Enclave stopped this link",
                "local" => "Wally Secure Enclave stopped a page from reaching your home network",
                _ => "Wally Secure Enclave stopped this site",
            },
            Detail = site + stop.Why + found + "\n\n" + (
                !opensPage ? "The page you were on is still here."
                : "If you are sure about it, you can open it anyway: only in this tab, and only until you leave it."),
            Back = true,
            BackEnabled = true,
            Action = opensPage ? "Open Anyway" : null,
            BlockedUrl = url,
            Enclave = true,
        });
        PushEnclaveToSettings();
    }

    // ── the two questions ──────────────────────────────────────────────────

    private async Task<bool> AskAboutDownloadAsync(BrowserTab tab, string file, Enclave.Stop stop)
    {
        bool save = await EnclaveAskAsync("Aviary held back a download",
            file + (stop.Host.Length > 0 ? "\nfrom " + stop.Host : string.Empty) + "\n\n" + stop.Why + "\n\nNothing has been saved.",
            "Don't Save", "Save Anyway", "enclave-download");
        if (!save)
        {
            LeaveDownloadOnlyTab(tab);
        }

        return save;
    }

    private Task<bool> AskAboutCopyAsync(Enclave.Stop stop) => EnclaveAskAsync(
        "Aviary took a command off your clipboard",
        stop.Why + "\n\nA real “I am not a robot” check never asks you to paste something into Windows.",
        "Keep It Off", "Put It Back", "enclave-copy");

    /// <summary>The careful answer is the default, and Escape, or a question already on screen, means the careful answer.</summary>
    private async Task<bool> EnclaveAskAsync(string title, string body, string careful, string anyway, string diag)
    {
        if (_dialogOpen)
        {
            return false;
        }

        _dialogOpen = true;
        try
        {
            ContentDialog dialog = new()
            {
                XamlRoot = RootGrid.XamlRoot,
                RequestedTheme = RootGrid.ActualTheme,
                Title = title,
                Content = new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = careful,
                SecondaryButtonText = anyway,
                DefaultButton = ContentDialogButton.Primary,
            };
            bool go = await dialog.ShowAsync() == ContentDialogResult.Secondary;
            DiagUi(diag, new { anyway = go });
            return go;
        }
        catch (Exception ex)
        {
            Diagnostics.Swallowed(ex, "dialog: " + diag);
            return false;
        }
        finally
        {
            _dialogOpen = false;
            PushEnclaveToSettings();
        }
    }

    // ── the shield's popover ───────────────────────────────────────────────

    /// <summary>Null when it did nothing on this page and nothing was chosen for this site.</summary>
    private FrameworkElement? EnclaveRows(BrowserTab tab, Brush label, Brush secondary, Brush accent)
    {
        string host = tab.PageHost;
        bool letThrough = Enclave.On && Enclave.Allowed(host, _private);
        bool opened = tab.EnclaveOpenedAnyway;
        if (!letThrough && !opened && tab.EnclaveOnPage == 0)
        {
            return null;
        }

        StackPanel rows = new() { Spacing = 4 };
        rows.Children.Add(new TextBlock { Text = Enclave.Name, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = label });
        rows.Children.Add(new TextBlock
        {
            Text = letThrough ? "You let this site through, so it is not checked."
                : opened ? "You opened this site after a warning. It is not checked until you leave it."
                : tab.EnclaveOnPage.ToString("N0", CultureInfo.InvariantCulture) + (tab.EnclaveOnPage == 1 ? " request" : " requests") + " stopped on this page.",
            FontSize = 12,
            Foreground = secondary,
            TextWrapping = TextWrapping.Wrap,
        });

        if (!letThrough && !opened)
        {
            foreach (Enclave.Stop stop in tab.EnclaveStops.Take(3))
            {
                // A host name comes from the page: text, never markup.
                rows.Children.Add(new TextBlock { Text = stop.Host, FontSize = 12, Foreground = label, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 4, 0, 0) });
                rows.Children.Add(new TextBlock { Text = stop.Why, FontSize = 11, Foreground = secondary, TextWrapping = TextWrapping.Wrap });
            }
        }

        HyperlinkButton choose = new()
        {
            Content = letThrough ? "Check this site again" : opened ? "Always open this site" : "Let this site through",
            FontSize = 12,
            Foreground = accent,
            Margin = new Thickness(-10, 0, 0, -6),
        };
        choose.Click += (_, _) =>
        {
            DiagUi(letThrough ? "enclave-check-again" : "enclave-let-through");
            if (letThrough)
            {
                Enclave.StopAllowing(host);
            }
            else
            {
                Enclave.Allow(host, _private);
            }

            _shieldsFlyout?.Hide();
            AfterEnclaveChange();
            tab.View.Reload();
        };
        rows.Children.Add(choose);
        return rows;
    }

    private void AfterEnclaveChange()
    {
        AfterShieldsChange();
        PushEnclaveToSettings();
    }

    // ── Settings → Wally Secure Enclave ────────────────────────────────────

    private void PushEnclaveToSettings()
    {
        foreach (MainWindow w in OpenWindows)
        {
            foreach (BrowserTab t in w._tabs)
            {
                if (t.IsInternalPage && t.Title == "Settings" && t.View.CoreWebView2 is CoreWebView2 core)
                {
                    PushEnclave(core);
                }
            }
        }
    }

    private static void PushEnclave(CoreWebView2 page)
    {
        try
        {
            string json = JsonSerializer.Serialize(new
            {
                on = Enclave.On,
                lists = Enclave.LoadedLists.Select(l => new
                {
                    name = l.Name,
                    harmful = l.Harmful,
                    sites = l.Sites,
                    date = l.Taken.ToString("d MMMM yyyy", CultureInfo.InvariantCulture),
                    credit = l.Credit,
                }),
                allowed = Enclave.AllowedSites,
                counts = new
                {
                    site = Enclave.Counted("site"),
                    background = Enclave.Counted("background"),
                    download = Enclave.Counted("download"),
                    link = Enclave.Counted("link"),
                    copy = Enclave.Counted("copy"),
                },
            });
            _ = page.ExecuteScriptAsync("window.__aviaryEnclave && window.__aviaryEnclave(" + json + ")");
        }
        catch (Exception ex)
        {
            Diagnostics.Swallowed(ex, "settings: push enclave");
        }
    }
}
