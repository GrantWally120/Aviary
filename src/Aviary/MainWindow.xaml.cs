using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.Web.WebView2.Core;
using Windows.Foundation;
using Windows.Graphics;
using Windows.System;

namespace Aviary;

public sealed partial class MainWindow : Window
{
    private const double CaptionSpacerFallback = 141;
    // No maximum. Safari tabs always share the whole strip; capping them at a fixed
    // width is precisely what gives Chrome its silhouette.
    private const double TabMinWidth = 56;

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    private readonly List<BrowserTab> _tabs = new();
    private readonly Dictionary<BrowserTab, ToggleButton> _tabButtons = new();

    private AppWindow? _appWindow;
    private BrowserTab? _active;
    private bool _addressFocused;
    private bool _showFullUrl;
    private int _findMatches;
    private BrowserTab? _dragTab;
    private double _dragStartX;
    private bool _dragging;
    /// <summary>
    /// The chosen engine's results address; the words go on the end (SearchEngines.cs). Read
    /// from the store every time rather than cached per window: a cached copy was only updated in
    /// the window whose Settings tab changed it, so a private window kept searching the old engine.
    /// </summary>
    private static string SearchPrefix => SearchEngines.Current.SearchUrl;

    /// <param name="forLink">M5 stage 3: a window opened by Shift+click (or "Open Link in New Window")
    /// - it holds just that link's tab: no Start Page, no pinned tabs.</param>
    public MainWindow(bool isPrivate = false, bool forLink = false)
    {
        _private = isPrivate;
        _linkWindow = forLink;
        OpenWindows.Add(this);

        if (!isPrivate)
        {
            Diagnostics.Mark("window-constructing");
        }

        InitializeComponent();
        FullScreenHint.Unloaded += (_, _) => StopFade(FullScreenHint);
        Diagnostics.Mark("window-xaml");   // M7: finer launch marks, to see what each step costs

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(DragRegion);

        IntPtr hWnd = WinRT.Interop.WindowNative.GetWindowHandle(this);

        // M7 "Super Quik": the window has a handle now - Quik warms the engine with it while the rest of the
        // window is built, ~180 ms before the first tab (MainWindow.QuikEngine.cs).
        if (Quik.On && !isPrivate && !forLink && !_quikEngineWarmed)
        {
            _quikEngineWarmed = true;
            _ = QuikWarmEngineAsync(hWnd);
        }

        _appWindow = GetAppWindow(hWnd);
        WatchForSessionEnd(hWnd);
        WatchForManyTabsClose();
        ApplyFocusVisuals();
        ApplyAppIcon();
        ApplyMemorySaver();
        HookRehide();
        StartForgetting();
        WireDownloads();
        WireTabGroups();
        ConfigureTitleBar();
        InitialiseActivationDim();
        Diagnostics.Mark("window-wired");

        // AppWindow.Resize takes PHYSICAL pixels, so a fixed size opens small on a
        // scaled display. Scale by the window's DPI.
        double scale = GetScaleForWindow(hWnd);
        _appWindow?.Resize(new SizeInt32((int)(1280 * scale), (int)(860 * scale)));

        RootGrid.Loaded += RootGrid_Loaded;
        RootGrid.SizeChanged += (_, _) => UpdateCaptionSpacer();
        RootGrid.ActualThemeChanged += (_, _) => OnEffectiveThemeChanged();
        Closed += MainWindow_Closed;

        // M4.9: Bird News. Each window hears when the stories change and pushes them into its own
        // Start Pages; the schedule itself is started once, by whichever window comes first.
        BirdsNews.Changed += OnNewsChanged;
        BirdsNews.EnsureStarted();
        Diagnostics.Mark("window-news");

        AddAccelerator(VirtualKey.T, VirtualKeyModifiers.Control, (_, _) => OpenNewTab(null));
        AddAccelerator(VirtualKey.W, VirtualKeyModifiers.Control, (_, _) => { if (_active is not null) CloseTab(_active); });
        // FocusState.Keyboard, not Programmatic: Ctrl+L came from the keyboard, so the focus ring
        // should show - especially with "Show keyboard focus clearly" on (M4.5).
        AddAccelerator(VirtualKey.L, VirtualKeyModifiers.Control, (_, _) => AddressBox.Focus(FocusState.Keyboard));
        AddAccelerator(VirtualKey.Tab, VirtualKeyModifiers.Control, (_, _) => CycleTab(1));
        AddAccelerator(VirtualKey.F, VirtualKeyModifiers.Control, (_, _) => OpenFindBar());
        AddAccelerator(VirtualKey.Escape, VirtualKeyModifiers.None, (_, _) => CloseFindBar());
        AddAccelerator(VirtualKey.D, VirtualKeyModifiers.Control, (_, _) => AddBookmark());

        AddAccelerator(VirtualKey.Tab, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift,
            (_, _) => CycleTab(-1));
        AddAccelerator(VirtualKey.D, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift,
            (_, _) => AddToReadingList());
        AddAccelerator(VirtualKey.L, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift,
            (_, _) => ToggleSidebar(null));
        AddAccelerator(VirtualKey.H, VirtualKeyModifiers.Control, (_, _) => ShowHistory());
        AddAccelerator(VirtualKey.R, VirtualKeyModifiers.Control, (_, _) => ReloadOrStop());
        AddAccelerator(VirtualKey.R, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift,
            (_, _) => ToggleReader());
        // Downloads: Ctrl+J, which every Windows browser has trained, and Ctrl+Alt+L - Safari for
        // Windows’ own binding, and the transliteration of the Mac’s ⌘⌥L (M5).
        AddAccelerator(VirtualKey.J, VirtualKeyModifiers.Control, (_, _) => OpenDownloads());
        AddAccelerator(VirtualKey.L, VirtualKeyModifiers.Control | VirtualKeyModifiers.Menu, (_, _) => OpenDownloads());

        // Ctrl+1..8 select that tab; Ctrl+9 is the LAST one, which is what every browser
        // on this platform does and what the muscle memory expects.
        for (int i = 0; i < 8; i++)
        {
            int index = i;
            AddAccelerator((VirtualKey)((int)VirtualKey.Number1 + i), VirtualKeyModifiers.Control,
                (_, _) => SelectTabByIndex(index));
        }

        AddAccelerator(VirtualKey.Number9, VirtualKeyModifiers.Control,
            (_, _) => SelectTabByIndex(_tabs.Count - 1));

        AddAccelerator((VirtualKey)187, VirtualKeyModifiers.Control, (_, _) => Zoom(+1));   // '='
        AddAccelerator((VirtualKey)189, VirtualKeyModifiers.Control, (_, _) => Zoom(-1));   // '-'
        AddAccelerator(VirtualKey.Number0, VirtualKeyModifiers.Control, (_, _) => Zoom(0));
        AddAccelerator(VirtualKey.F11, VirtualKeyModifiers.None, (_, _) => ToggleFullScreen());
        AddAccelerator(VirtualKey.N, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, (_, _) => OpenPrivateWindow());
        // M4.9: search every open tab (Chrome's own shortcut for it).
        AddAccelerator(VirtualKey.A, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, (_, _) => OpenTabSearch());
        AddAccelerator((VirtualKey)188, VirtualKeyModifiers.Control, (_, _) => OpenSettingsTab());   // Ctrl+, — Safari's own

        // The everyday keys every Windows browser answers, which were missing with the engine's own
        // accelerators off (playtest review 23 Sep, bug 12). A page that has the keyboard gets the same
        // keys through ShortcutScript (BrowserTab.cs) and OnShortcut.
        AddAccelerator(VirtualKey.F5, VirtualKeyModifiers.None, (_, _) => ReloadPage());
        AddAccelerator(VirtualKey.F5, VirtualKeyModifiers.Control, (_, _) => ReloadPage());
        AddAccelerator(VirtualKey.Left, VirtualKeyModifiers.Menu, (_, _) => GoHistory(-1));
        AddAccelerator(VirtualKey.Right, VirtualKeyModifiers.Menu, (_, _) => GoHistory(+1));
        AddAccelerator(VirtualKey.F3, VirtualKeyModifiers.None, (_, _) => FindAgain(+1));
        AddAccelerator(VirtualKey.F3, VirtualKeyModifiers.Shift, (_, _) => FindAgain(-1));
        AddAccelerator(VirtualKey.G, VirtualKeyModifiers.Control, (_, _) => FindAgain(+1));
        AddAccelerator(VirtualKey.G, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, (_, _) => FindAgain(-1));
        AddAccelerator(VirtualKey.P, VirtualKeyModifiers.Control, (_, _) => PrintPage());
        AddAccelerator(VirtualKey.T, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, (_, _) => ReopenClosedTab());
        AddAccelerator(VirtualKey.N, VirtualKeyModifiers.Control, (_, _) => OpenNewWindow());
    }

    /// <summary>F5 and Ctrl+F5: always a reload, where Ctrl+R (like the toolbar button) stops a page that is still loading.</summary>
    private void ReloadPage()
    {
        if (_active is not { IsReady: true } tab)
        {
            return;
        }

        DiagUi("reload", new { tab = tab.Id, key = "F5" });
        tab.View.Reload();
    }

    /// <summary>Alt+Left and Alt+Right: the same as the toolbar's Back and Forward.</summary>
    private void GoHistory(int direction)
    {
        DiagUi(direction < 0 ? "back" : "forward");
        if (_active is not { } tab)
        {
            return;
        }

        if (direction < 0 && tab.CanGoBack)
        {
            tab.View.GoBack();
        }
        else if (direction > 0 && tab.CanGoForward)
        {
            tab.View.GoForward();
        }
    }

    /// <summary>F3, Shift+F3, Ctrl+G, Ctrl+Shift+G: the next or previous match, opening Find first when it is not showing.</summary>
    private void FindAgain(int direction)
    {
        if (FindBar.Visibility != Visibility.Visible || FindBox.Text.Length == 0)
        {
            OpenFindBar();
            return;
        }

        StepFind(direction);
    }

    /// <summary>Ctrl+P: the engine's own print dialog.</summary>
    private void PrintPage()
    {
        if (_active is not { IsReady: true } tab || tab.View.CoreWebView2 is not CoreWebView2 core)
        {
            return;
        }

        DiagUi("print", new { tab = tab.Id });
        try
        {
            core.ShowPrintUI(CoreWebView2PrintDialogKind.Browser);
        }
        catch (Exception ex)
        {
            Diagnostics.Swallowed(ex, "window: print");
        }
    }

    /// <summary>Ctrl+N: a normal window (Ctrl+Shift+N is the private one). Also what a second launch asks for when only private windows are open.</summary>
    private void OpenNewWindow()
    {
        DiagUi("new-window", new { windows = OpenWindows.Count + 1 });
        new MainWindow().Activate();
    }

    // ── reopen a closed tab (Ctrl+Shift+T) ────────────────────────────────────

    private const int ClosedPagesKept = 20;

    /// <summary>
    /// The addresses of tabs closed in this window, the latest last. In memory only - gone with the window - and
    /// never from a private window, for a page that is not a website, or for a site set to be forgotten: that
    /// promise is about leaving nothing behind, and a list of its pages would be something.
    /// </summary>
    private readonly List<string> _closedPages = new();

    private void RememberClosedPage(BrowserTab tab)
    {
        string host = BrowserTab.HostOf(tab.Url);
        if (_private || host.Length == 0
            || !tab.Url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        string forget = SiteSettings.Get(host, Forgetful.ModeKey);
        if (forget.Length > 0 && forget != Forgetful.KeepMode)
        {
            return;
        }

        _closedPages.Add(tab.Url);
        if (_closedPages.Count > ClosedPagesKept)
        {
            _closedPages.RemoveAt(0);
        }
    }

    private void ReopenClosedTab()
    {
        if (_closedPages.Count == 0)
        {
            return;
        }

        string url = _closedPages[^1];
        _closedPages.RemoveAt(_closedPages.Count - 1);
        DiagUi("tab-reopen", new { remaining = _closedPages.Count });
        OpenNewTab(url);
    }

    private void SelectTabByIndex(int index)
    {
        if (index >= 0 && index < _tabs.Count)
        {
            SelectTab(_tabs[index]);
        }
    }

    /// <summary>Ctrl+Shift+D. Safari's own shortcut for the Reading List.</summary>
    private void AddToReadingList()
    {
        if (_active is not { } tab || BrowserTab.HostOf(tab.Url).Length == 0)
        {
            return;
        }

        ReadingList.Add(tab.Title, tab.Url, record: !_private);

        if (_sidebarVisible && _pane == SidebarPane.ReadingList)
        {
            RefreshSidebar();
        }
    }

    private void ShowHistory()
    {
        ToggleSidebar(true);
        ShowPane(SidebarPane.History);
    }

    private void AddAccelerator(VirtualKey key, VirtualKeyModifiers mods, TypedEventHandler<KeyboardAccelerator, KeyboardAcceleratorInvokedEventArgs> handler)
    {
        KeyboardAccelerator a = new() { Key = key, Modifiers = mods };

        // "Ctrl+Shift+D", for diagnostics. Built once here rather than on every press.
        string combo = (mods.HasFlag(VirtualKeyModifiers.Control) ? "Ctrl+" : "")
                     + (mods.HasFlag(VirtualKeyModifiers.Shift) ? "Shift+" : "")
                     + (mods.HasFlag(VirtualKeyModifiers.Menu) ? "Alt+" : "")
                     + key;

        a.Invoked += (s, e) =>
        {
            e.Handled = true;
            DiagUi("shortcut", new { keys = combo, from = "window" });
            handler(s, e);
        };
        RootGrid.KeyboardAccelerators.Add(a);
    }

    private static AppWindow? GetAppWindow(IntPtr hWnd)
    {
        try
        {
            Microsoft.UI.WindowId id = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hWnd);
            return AppWindow.GetFromWindowId(id);
        }
        catch (Exception ex)
        {
            Diagnostics.Swallowed(ex, "window: get AppWindow");
            return null;
        }
    }

    private static double GetScaleForWindow(IntPtr hWnd)
    {
        try
        {
            uint dpi = GetDpiForWindow(hWnd);
            return dpi == 0 ? 1.0 : dpi / 96.0;
        }
        catch (Exception ex)
        {
            Diagnostics.Swallowed(ex, "window: get DPI");
            return 1.0;
        }
    }

    private void ConfigureTitleBar()
    {
        if (_appWindow is null)
        {
            return;
        }

        try
        {
            if (!AppWindowTitleBar.IsCustomizationSupported())
            {
                return;
            }

            // Without this the caption buttons render 46x32 top-aligned inside our 48px
            // toolbar, floating above their own row. Tall makes them 46x48.
            _appWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;

            // Safari has no window icon and no icon system menu. Hiding it is correct on
            // its own terms, and it also stops the system swallowing clicks in the
            // top-left corner, where the Back button sits.
            _appWindow.TitleBar.IconShowOptions = IconShowOptions.HideIconAndSystemMenu;
        }
        catch (Exception ex)
        {
            // Older Windows 10 builds fall back to the system title bar.
            Diagnostics.Swallowed(ex, "window: configure title bar");
        }
    }

    private async void RootGrid_Loaded(object sender, RoutedEventArgs e)
    {
        RootGrid.Loaded -= RootGrid_Loaded;
        Diagnostics.Mark("window-loaded");

        // Now that the chrome exists, the focus ring can reach the controls already in it
        // (the constructor's call only set the resources new controls read). M4.5.
        ApplyFocusVisuals();
        RootGrid.XamlRoot.Changed += OnXamlRootChangedForFocus;
        UpdateCaptionSpacer();
        WebViewEnvironment.EnsureUserDataFolder();

        // The watchdog and the minute sample need the UI thread; session.json needs a
        // description of the window. Both come from here — from the normal window only:
        // a private window is never described.
        if (!_private)
        {
            Diagnostics.AttachUi(DispatcherQueue, DescribeWindow);
        }

        // Whatever look was last chosen is the one Aviary opens with. Classic only wins
        // on a fresh install, because that is the default AppSettings falls back to.
        AppSettings.Load();

        // Fully qualified on purpose: this file already has `using Windows.System;` for
        // VirtualKey, so a bare DispatcherQueue resolves to Windows.System's and will not
        // accept a Microsoft.UI.Dispatching handler.
        Favicons.Initialise(DispatcherQueue);
        Favicons.Updated += OnFaviconUpdated;
        ApplyPrivateChrome();
        Diagnostics.Mark("favicons-ready");

        // Dragging the window to a monitor at a different scale invalidates every decoded
        // bitmap — 16 logical pixels stops being 16 physical ones.
        if (RootGrid.XamlRoot is not null)
        {
            RootGrid.XamlRoot.Changed += (_, _) =>
            {
                Favicons.InvalidateDecoded();
                RebuildTabStrip(fresh: true);
                RefreshBookmarksBar();

                // A new scale: the glass shadows are drawn in physical pixels.
                RefreshGlass();
            };
        }

        // Quik in Classic creates the unused glass capsules on the first switch to
        // Liquid Glass. Their setup measured 12–21 ms on the startup path.
        if (!Quik.On || Looks.GlassChosen)
        {
            InitialiseGlass();
        }
        Diagnostics.Mark("glass-ready");

        RestorePreferences();
        InitialiseSidebar();
        Diagnostics.Mark("sidebar-ready");

        // Never create the session's first WebView on a minimised window (bug 50).
        await WaitUntilNotMinimisedAsync();
        Diagnostics.Mark("window-shown");

        // Beta Prep 2: the Terms of Use are agreed to before this window makes a tab - on the first
        // launch, and again when they change (MainWindow.Terms.cs). Not agreeing closes the window.
        if (!await EnsureTermsAcceptedAsync())
        {
            if (_linkWindow)
            {
                _linkTab.TrySetResult(null);
            }

            Close();
            return;
        }

        // M5 stage 3: a window opened for a link holds that link's tab and nothing else. The tab is
        // handed back EMPTY: for a Shift+click the engine navigates it itself.
        if (_linkWindow)
        {
            BrowserTab? first = await CreateTabAsync(select: true, reason: "link opened a new window");
            if (first is not null)
            {
                first.AwaitingFirstPage = true;
            }

            _linkTab.TrySetResult(first);
            _ = ApplyPerfOverlayAsync();   // M6: its corner readout too, if that row is on
            return;
        }

        if (_private)
        {
            // Pinned tabs belong to the normal window; a private one starts with just the
            // Start Page, and there is no crash test to arm here.
            await OpenNewTabAsync(null, timed: false);
            QueueReadyTab();   // M7 Quik: a private window keeps a private one
            _ = ApplyPerfOverlayAsync();
            return;
        }

        Diagnostics.Mark("chrome-ready");

        // M7 "Super Quik": the first launch into Quik plays its loading screen - over the window, while the
        // tabs below are made as usual (MainWindow.QuikIntro.cs).
        ShowQuikIntroIfDue();

        // M6 stage 4: the last session ended without the forgetting "Forget everything when Aviary
        // closes" owed it - pinned tabs come back asleep, and nothing loads a site until it is done.
        // ONCE per launch, in its first ordinary window: a second window opened later would otherwise find
        // this session's own marker and forget everything mid-session.
        bool forgetOwed = !_forgetCheckedThisLaunch && ForgetEverything.PendingAtLaunch;
        _forgetCheckedThisLaunch = true;
        await RestorePinnedAsync(forceDormant: forgetOwed);
        Diagnostics.Mark("pinned-tabs-restored");
        await OpenNewTabAsync(null, timed: false);
        Diagnostics.Mark("first-tab-created");
        QuikWarmDone();
        QueueReadyTab();
        if (forgetOwed)
        {
            await ForgetOwedAtLaunchAsync();
        }

        ForgetEverything.MarkSession();

        // The engine's code is loaded now; make sure a native crash still reaches Aviary's recorder.
        NativeCrash.CheckStillInstalled();

        // M6: if this launch switched the experiments off after a problem, say so - once.
        _ = TellAboutExperimentsSwitchedOffAsync();

        // M6 stage 3: "Close tabs you have not looked at in a week" sweeps while its switch is on.
        ApplyCloseOldTabs();
        _ = ApplyPerfOverlayAsync();

        ArmCrashTest();
        ArmStallTest();
    }

    /// <summary>
    /// A window that is already minimised when it finishes loading makes its first tab once it
    /// is back on screen: nothing is gained by building a Start Page nobody can see.
    ///
    /// This was bug 50's first, partial answer (12 Sep), when minimising during start-up killed
    /// Aviary for no known reason. The reason turned out to be the new tab's keyboard focus
    /// landing in a minimised window — fixed in <see cref="FocusPage"/> (18 Sep).
    /// </summary>
    private Task WaitUntilNotMinimisedAsync()
    {
        if (_appWindow is not { } window
            || window.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Minimized })
        {
            return Task.CompletedTask;
        }

        TaskCompletionSource restored = new();

        void OnChanged(AppWindow sender, AppWindowChangedEventArgs args)
        {
            if (sender.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Minimized })
            {
                sender.Changed -= OnChanged;
                restored.TrySetResult();
            }
        }

        window.Changed += OnChanged;
        DiagUi("first-tab-deferred", new { reason = "window minimised during start-up" });
        return restored.Task;
    }

    /// <summary>
    /// Proves the crash recorder works — PHASE5-PLAN.md says "genuinely works" is a test, and a
    /// crash cannot be tested without causing one.
    ///
    /// Reachable ONLY through an environment variable on Aviary's own process, which nothing
    /// inside the browser — no page, setting, menu or message — can set:
    ///   AVIARY_CRASH_TEST=ui     a failure on the UI thread; Aviary survives it (as it did the
    ///                            M0 pin bug) and crashes/ gets a report.
    ///   AVIARY_CRASH_TEST=fatal  a failure on a background thread, which ends the process;
    ///                            the report must still be written first.
    ///   AVIARY_CRASH_TEST=native the C runtime's abort() on the UI thread — the way bug 50 ends
    ///                            Aviary; NativeCrash must write crash.log and crashes/ first.
    /// </summary>
    private void ArmCrashTest()
    {
        string? mode = Environment.GetEnvironmentVariable("AVIARY_CRASH_TEST");
        if (mode is not ("ui" or "fatal" or "native"))
        {
            return;
        }

        // A DispatcherTimer's Tick is an ordinary framework-raised handler, the same path a
        // menu click takes — which is how the real M0 crash arrived.
        DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(4) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();

            if (mode == "native")
            {
                NativeCrash.AbortForTest();
                return;
            }

            if (mode == "fatal")
            {
                new System.Threading.Thread(() =>
                    throw new InvalidOperationException("AVIARY_CRASH_TEST=fatal: a deliberate background-thread failure."))
                { IsBackground = true }.Start();
                return;
            }

            throw new InvalidOperationException("AVIARY_CRASH_TEST=ui: a deliberate UI-thread failure.");
        };
        timer.Start();
    }

    /// <summary>
    /// Proves the stall watchdog tells stalls apart (bug 67) — the same reasoning, and the same
    /// environment-only reach, as <see cref="ArmCrashTest"/>. Five seconds after start-up, and
    /// four seconds apart, the UI thread is held for 400 ms:
    ///   AVIARY_STALL_TEST=busy   by computing — issues.jsonl must say the window was busy working;
    ///   AVIARY_STALL_TEST=wait   by sleeping — it must say the window was waiting on something;
    ///   AVIARY_STALL_TEST=both   busy, then waiting.
    /// </summary>
    private void ArmStallTest()
    {
        string? mode = Environment.GetEnvironmentVariable("AVIARY_STALL_TEST");
        if (mode is not ("busy" or "wait" or "both"))
        {
            return;
        }

        int round = 0;
        DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(5) };
        timer.Tick += (_, _) =>
        {
            timer.Interval = TimeSpan.FromSeconds(4);
            bool busy = mode == "busy" || (mode == "both" && round == 0);
            if (busy)
            {
                System.Diagnostics.Stopwatch spin = System.Diagnostics.Stopwatch.StartNew();
                double sink = 0;
                while (spin.ElapsedMilliseconds < 400)
                {
                    sink += Math.Sqrt(spin.ElapsedTicks);
                }

                GC.KeepAlive(sink);
            }
            else
            {
                System.Threading.Thread.Sleep(400);
            }

            if (++round >= (mode == "both" ? 2 : 1))
            {
                timer.Stop();
            }
        };
        timer.Start();
    }

    /// <summary>
    /// The window, for diagnostics' session.json. Read on the UI thread by the minute sample;
    /// the result is plain values, so the writer can serialise it from any thread.
    /// </summary>
    private object? DescribeWindow()
    {
        string state = string.Empty;
        int width = 0, height = 0, x = 0, y = 0;

        if (_appWindow is not null)
        {
            width = _appWindow.Size.Width;
            height = _appWindow.Size.Height;
            x = _appWindow.Position.X;
            y = _appWindow.Position.Y;
            state = _appWindow.Presenter is OverlappedPresenter presenter ? presenter.State.ToString() : string.Empty;
        }

        return new
        {
            widthPx = width,
            heightPx = height,
            x,
            y,
            state,
            scale = RootGrid.XamlRoot?.RasterizationScale ?? 1.0,
            tabs = _tabs.Count,
            pinnedTabs = _pinned.Count,
            activeTab = _active is null ? -1 : _tabs.IndexOf(_active),
            look = AppSettings.Get("look"),
            theme = AppSettings.Get("theme"),
            shownTheme = RootGrid.ActualTheme.ToString(),
            tabLayout = AppSettings.Get("tabLayout"),
            sidebar = _sidebarVisible ? _pane.ToString() : "hidden",
        };
    }

    /// <summary>An icon finished downloading or decoding. The strip's cells listen for
    /// themselves; the favourites bar is rebuilt wholesale because it is small.</summary>
    private void OnFaviconUpdated(string key) => RefreshBookmarksBar();

    /// <param name="resubscribe">
    /// False when re-applying after a settings reset — the Bookmarks.Changed handler is
    /// already attached, and adding it a second time makes the favourites bar rebuild
    /// twice for every change.
    /// </param>
    private void RestorePreferences(bool resubscribe = true)
    {
        // After "Reset settings" this is what switches collection back off — its default.
        Diagnostics.SetEnabled(AppSettings.GetBool(Diagnostics.SettingKey));
        Diagnostics.ApplyFrameTiming();

        TrackerBlocker.Enabled = AppSettings.GetBool("blockTrackers");
        _showFullUrl = AppSettings.GetBool("fullUrl");

        // M5: after "Reset settings" the engine must stop saving to a folder the settings no longer
        // name - it keeps the last one it was given until it is told otherwise.
        ApplyDownloadFolderEverywhere();
        Downloads.PolicyChanged();
        HomeButton.Visibility = AppSettings.GetBool("homeButton") ? Visibility.Visible : Visibility.Collapsed;

        RootGrid.RequestedTheme = AppSettings.Get("theme") switch
        {
            "Light" => ElementTheme.Light,
            "Dark" => ElementTheme.Dark,
            _ => ElementTheme.Default
        };

        ApplyLook(AppSettings.Get("look"));

        if (resubscribe)
        {
            Bookmarks.Changed += RefreshBookmarksBar;
        }

        RefreshBookmarksBar();
    }

    // ══ FAVOURITES BAR ═════════════════════════════════════════════════════

    private void AddBookmark()
    {
        if (_active is not { } tab || BrowserTab.HostOf(tab.Url).Length == 0)
        {
            return;
        }

        Bookmarks.Add(tab.Title, tab.Url, record: !_private);

        // Adding one with the bar hidden would look like nothing happened.
        if (!AppSettings.GetBool("bookmarksBar"))
        {
            AppSettings.Set("bookmarksBar", "true");

            // …and if Settings is open in another tab, its switch has to follow, or it
            // sits there reading "off" while the bar it controls is plainly visible.
            PushToSettingsPage("bookmarksBar", true);
        }

        RefreshBookmarksBar();
    }

    private void RefreshBookmarksBar()
    {
        BookmarksStrip.Children.Clear();

        foreach (Bookmark bookmark in Bookmarks.Items)
        {
            FaviconView chip = new(16, RootGrid.Resources);
            chip.SetSource(bookmark.Url, bookmark.Monogram, internalPage: false);

            StackPanel content = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
            content.Children.Add(chip);
            content.Children.Add(new TextBlock
            {
                Text = bookmark.Title,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 160
            });

            Button item = new()
            {
                Style = (Style)RootGrid.Resources["AvBookmarkButton"],
                Content = content
            };
            ToolTipService.SetToolTip(item, bookmark.Url);

            Bookmark captured = bookmark;
            item.Click += (_, _) => { _active?.Navigate(captured.Url); UpdateChrome(); };

            item.RightTapped += (_, e) =>
            {
                e.Handled = true;
                MenuFlyout menu = new();
                Themed(menu, "favourites bar");
                MenuFlyoutItem remove = new() { Text = "Remove" };
                remove.Click += (_, _) => { Bookmarks.Remove(captured); RefreshBookmarksBar(); };
                menu.Items.Add(remove);
                menu.ShowAt(item);
            };

            BookmarksStrip.Children.Add(item);
        }

        // The bar follows its SWITCH, not its contents. Requiring at least one bookmark
        // meant turning the toggle on with an empty list did visibly nothing, which reads
        // as a broken switch rather than as an empty bar. Safari shows the empty strip.
        bool on = AppSettings.GetBool("bookmarksBar");
        BookmarksBar.Visibility = on && !_fullScreen ? Visibility.Visible : Visibility.Collapsed;
        BookmarksEmptyHint.Visibility = on && Bookmarks.Items.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void UpdateCaptionSpacer()
    {
        try
        {
            if (_appWindow is null)
            {
                CaptionSpacer.Width = CaptionSpacerFallback;
                return;
            }

            double scale = RootGrid.XamlRoot?.RasterizationScale ?? 1.0;
            if (scale <= 0)
            {
                scale = 1.0;
            }

            double width = _appWindow.TitleBar.RightInset / scale;
            CaptionSpacer.Width = width < 100 ? CaptionSpacerFallback : width;
        }
        catch (Exception ex)
        {
            CaptionSpacer.Width = CaptionSpacerFallback;
            Diagnostics.Swallowed(ex, "window: caption spacer");
        }
    }

    // ══ TABS ═══════════════════════════════════════════════════════════════

    private async void OpenNewTab(string? url) => await OpenNewTabAsync(url);

    /// <summary>
    /// Creates a tab, wires it, puts it in the tree and starts its engine — and does NOT
    /// navigate it.
    ///
    /// The three callers need three different things afterwards: a new tab loads the Start
    /// Page or a URL, a settings tab loads Settings, and a tab opened for target="_blank"
    /// loads nothing at all, because the engine navigates that one itself. Sharing the
    /// wiring matters beyond tidiness: this is the list of event subscriptions, and a tab
    /// created down one path that missed one would silently lose downloads or shortcuts.
    /// </summary>
    /// <summary>
    /// Every event a tab raises that the window listens to - ONE list, used by every way a tab is
    /// made (CreateTabAsync, and the dormant tabs of a tab group). A tab made down a path that
    /// missed one would silently lose its downloads or its shortcuts.
    /// </summary>
    private void WireTab(BrowserTab tab)
    {
        tab.Changed += OnTabChanged;
        tab.CloseRequested += t => CloseTab(t);
        tab.ShortcutPressed += OnShortcut;
        tab.DownloadStarted += operation => OnDownloadStarted(tab, operation);
        tab.NavigationFailed += OnNavigationFailed;
        tab.Navigated += OnTabNavigated;
        tab.FullScreenChanged += OnTabFullScreenChanged;
        tab.HttpsFallback += OnHttpsFallback;
        tab.NavigationStarted += ClearNotice;
        tab.PageGone += OnPageGone;
        WireShields(tab);
        WireEnclave(tab);
        tab.BlankTabRequested = OpenBlankTabAsync;
        tab.AskWhereToSave = AskWhereToSaveAsync;
    }

    /// <summary>
    /// Where a new tab in front goes. M4.6 - "New tab position": Safari opens a new tab right after the one you
    /// were on; "At the end" is Chrome's. A pinned tab is never displaced: the new one lands after the pins
    /// whichever way round it is. (M7: one place, for a made tab and Quik's ready one.)
    /// </summary>
    private int NewTabSlot()
    {
        int at = _tabs.Count;
        if (_active is { } from
            && AppSettings.Get("newTabPosition").StartsWith("After", StringComparison.OrdinalIgnoreCase))
        {
            int after = _tabs.IndexOf(from);
            if (after >= 0)
            {
                at = Math.Max(_pinned.Count, after + 1);
            }
        }

        return Math.Clamp(at, 0, _tabs.Count);
    }

    private async Task<BrowserTab?> CreateTabAsync(bool select, string reason = "new tab", int? slot = null, bool startPage = false)
    {
        // Beta Prep 2: no tab exists until the Terms of Use are agreed to (TermsGate) - whatever asked
        // for one: a shortcut pressed behind the "I agree" screen, a second window, a link.
        if (!TermsGate.Accepted)
        {
            return null;
        }

        long created = System.Diagnostics.Stopwatch.GetTimestamp();
        BrowserTab tab = new(_private);

        // M7 Quik: a tab that opens on the Start Page registers its Shields scripts once that page is up.
        tab.DeferShieldsScripts = startPage && Quik.On;
        WireTab(tab);

        int at = slot ?? (select ? NewTabSlot() : _tabs.Count);
        _tabs.Insert(Math.Clamp(at, 0, _tabs.Count), tab);

        // The colour Aviary's pages sit on, from the start. The tab itself stays invisible until
        // its first page has painted (BrowserTab.Background.cs, bug 61).
        tab.SetThemePageColour(ThemePageColour());

        // Added to the tree BEFORE initialising. A WebView2 created while collapsed and
        // shown later can come up rendering but not accepting the mouse; creating it in a
        // visible slot avoids that whole class of bug.
        ContentHost.Children.Add(tab.View);

        if (select)
        {
            SelectTab(tab);
        }

        RebuildTabStrip();

        try
        {
            await tab.InitialiseAsync();
            TrackFocusHandoff(tab);
        }
        catch (Exception ex)
        {
            // Category 11: a WebView that did not start. The user sees the message below;
            // diagnostics keeps the exception that explains it.
            Diagnostics.Anomaly("webview-start", ex.GetType().Name + " — " + ex.Message,
                new { reason, hresult = "0x" + ex.HResult.ToString("X8"), stack = ex.StackTrace });
            ShowNotice(tab, new TabNotice { Kind = "engine-start", Title = "Aviary can't start its browser engine", Detail = ex.Message });
            return null;
        }

        // M6: a tab opened BEHIND (Ctrl+click) never passes SelectTab, so it learns here that it is
        // in the background - now that its engine exists to be muted.
        tab.SetInBackground(!ReferenceEquals(tab, _active));

        double ms = Math.Round(System.Diagnostics.Stopwatch.GetElapsedTime(created).TotalMilliseconds, 1);
        DiagPerf("tab-create", new { tab = tab.Id, reason, ms, tabs = _tabs.Count });
        DiagTrackSlow("tab-create", ms, reason);
        DiagUi("tab-open", new { tab = tab.Id, reason, index = _tabs.IndexOf(tab), tabs = _tabs.Count });

        if (ReferenceEquals(tab, _active))
        {
            RenderNotice(tab);
        }
        HookContextMenu(tab);
        return tab;
    }

    /// <summary>
    /// A tab for the engine to hand a target="_blank" or window.open() page to. Selected
    /// straight away, because that is what clicking a link that opens a tab does — and
    /// deliberately not navigated here.
    /// </summary>
    private async Task<CoreWebView2?> OpenBlankTabAsync(string how)
    {
        // M5 stage 3: Ctrl/middle-click - a tab behind this one; Shift-click - a window of its own.
        DiagUi("link-open", new { how });
        if (how == "window")
        {
            return (await OpenLinkWindowAsync())?.View.CoreWebView2;
        }

        bool behind = how == "background";
        BrowserTab? tab = await CreateTabAsync(select: !behind,
            reason: behind ? "link opened a background tab" : "link opened a new tab",
            slot: behind ? BackgroundSlot() : null);
        if (tab is null)
        {
            return null;
        }

        // M5: if what the link opens turns out to be a download, this tab has nothing to show and
        // closes itself when the download starts (OnDownloadStarted) - Chrome’s behaviour.
        tab.AwaitingFirstPage = true;

        UpdateChrome();
        return tab.View.CoreWebView2;
    }

    /// <param name="focus">For a Start Page: a section to open it scrolled to (see BuildStartPageHtml).</param>
    /// <param name="timed">False for a window's first tab: its time is the window's start-up, and is recorded as that.</param>
    private async Task OpenNewTabAsync(string? url, string? focus = null, bool timed = true)
    {
        long requested = System.Diagnostics.Stopwatch.GetTimestamp();

        // M7 "Super Quik": the Start Page is built WHILE the engine starts the tab - the window's thread is only
        // waiting then - instead of after it (55 ms at a launch, measured). Only for a plain Start Page: anything
        // "New tab opens with" might carry is decided below, as before.
        bool startPageOnly = url is null && focus is null
                             && !AppSettings.Get("newTabShowsPage").StartsWith("The page", StringComparison.OrdinalIgnoreCase);

        // M7 Quik: a new tab kept ready - shown, not made (MainWindow.QuikTab.cs).
        if (startPageOnly && Quik.On && TakeReadyTab(requested))
        {
            return;
        }

        // Beta Prep 2: a page Aviary itself opens in a new tab takes the ready tab too.
        if (url is not null && focus is null && Quik.On && TakeReadyTabFor(url, requested))
        {
            return;
        }

        bool plainStartPage = Quik.On && startPageOnly;
        // Capture the current page before creating/selecting the new tab. Once creation
        // starts, _active is the empty destination, which has no address to copy.
        string? carry = url is null && focus is null
                        && AppSettings.Get("newTabShowsPage").StartsWith("The page", StringComparison.OrdinalIgnoreCase)
                        && _active is { IsInternalPage: false, Url.Length: > 0 } from
            ? from.Url
            : null;
        Task<BrowserTab?> creating = CreateTabAsync(select: true, reason: url is null ? "new tab" : "open in new tab", startPage: plainStartPage);
        string? built = plainStartPage ? BuildStartPageHtml() : null;

        BrowserTab? tab = await creating;
        if (tab is null)
        {
            return;
        }

        // Timed from the request to its page on screen (its first paint - BrowserTab.Background.cs): the same
        // measure as a ready tab's, so the two can be compared.
        if (startPageOnly && timed)
        {
            tab.OpenRequested = requested;
        }

        // M4.6 - "New tab opens with": the Start Page, or the page you are already on. Never for
        // one of Aviary's own pages, and never when a section of the Start Page was asked for.
        if (url is null && carry is null)
        {
            if (tab.View.CoreWebView2 is CoreWebView2 startCore)
            {
                startCore.WebMessageReceived += StartPage_WebMessageReceived;
            }

            tab.NavigateToHtml(built ?? BuildStartPageHtml(focus), "Start Page");
        }
        else if (url is null)
        {
            tab.Navigate(carry!);
        }
        else
        {
            tab.Navigate(url);
        }

        UpdateChrome();
        FocusNewTab(tab, plainNewTab: url is null && carry is null && focus is null && timed);
    }

    /// <summary>
    /// A new, empty tab made on request (Ctrl+T, the + button, the app menu) leaves the keyboard in the address bar,
    /// as in every other browser, so the next thing typed is the address - before, it went into a Start Page that
    /// has nowhere to type (playtest review 23 Sep, bug 4). A tab opened for a page, a window's own first tab and a
    /// tab carrying the page you were on keep the page's focus (<see cref="FocusPage"/>).
    /// </summary>
    private void FocusNewTab(BrowserTab tab, bool plainNewTab)
    {
        if (plainNewTab && WindowShowing)
        {
            // Beta Prep 2: with the Start Page search bar taking a new tab’s typing (Settings → Get
            // started), the keyboard goes into the page and the page puts it in the bar. The address
            // bar is one click, or Ctrl+L, away. A private window follows the same choice.
            if (StartSearchTakesTyping && tab.IsStartPage)
            {
                FocusPage(tab);
                FocusStartSearch(tab);
                return;
            }

            AddressBox.Focus(FocusState.Keyboard);
            return;
        }

        FocusPage(tab);
    }

    /// <summary>
    /// Keyboard focus into a tab's page — but never while the window is out of sight (bug 50).
    ///
    /// WinUI's WebView2 passes focus on to its engine (CoreWebView2Controller.MoveFocus, from its
    /// GotFocus handler, which WinUI raises later from its own queue). An engine that is not
    /// visible refuses with E_INVALIDARG, and WinUI lets that escape through code that may not
    /// throw: a native abort, Aviary gone, no .NET exception anywhere. Minimising the window while
    /// the first tab was being made was enough — the new tab's focus landed with the window
    /// already down. Proven 18 Sep with NativeCrash's report and an A/B: skipping this one Focus
    /// call, 3 of 3 minimised launches lived; skipping the page load instead, 0 of 3.
    ///
    /// So while the window is minimised or hidden the request is remembered (the latest wins),
    /// and given once the window is back — after WinUI has made the engine visible again, which
    /// it does in its own XamlRoot.Changed handler; hence the low-priority hop.
    /// </summary>
    private void FocusPage(BrowserTab? tab)
    {
        if (tab is null)
        {
            return;
        }

        if (!WindowShowing)
        {
            _focusPageOnReturn = tab;
            return;
        }

        tab.View.Focus(FocusState.Programmatic);
    }

    private BrowserTab? _focusPageOnReturn;

    /// <summary>
    /// The tab whose page has been given focus but whose WebView2 has not yet handed it to the
    /// engine. WinUI does that in three steps: GettingFocus (at once) marks the handoff pending,
    /// LosingFocus (at once) clears it, and GotFocus — raised LATER, from its queue — calls
    /// MoveFocus if it is still pending. A minimise that lands between the first and the last
    /// hides the engine first, and GotFocus then crashes Aviary exactly as above (1 launch in 18
    /// in the 18 Sep sweep, minimised 400 ms in: the focus was given 78 ms before the crash).
    /// </summary>
    private BrowserTab? _focusHandoff;

    /// <summary>Holds the keyboard for a moment while a page cannot (see OnXamlRootChangedForFocus).</summary>
    private ContentControl? _focusSink;

    /// <summary>Not minimised, and WinUI says the window's content can be seen.</summary>
    private bool WindowShowing =>
        _appWindow?.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Minimized }
        && RootGrid.XamlRoot?.IsHostVisible != false;

    /// <summary>From CreateTabAsync, once the engine exists: follow this tab's focus handoffs.</summary>
    private void TrackFocusHandoff(BrowserTab tab)
    {
        tab.View.GettingFocus += (_, _) => _focusHandoff = tab;
        tab.View.GotFocus += (_, _) => { if (ReferenceEquals(_focusHandoff, tab)) _focusHandoff = null; };
        tab.View.LosingFocus += (_, _) => { if (ReferenceEquals(_focusHandoff, tab)) _focusHandoff = null; };
    }

    private void OnXamlRootChangedForFocus(XamlRoot sender, XamlRootChangedEventArgs args)
    {
        // Going out of sight with a handoff still queued: take the keyboard back NOW. This runs in
        // the same XamlRoot.Changed as the one in which WinUI hides the engine, so always before
        // the queued GotFocus; LosingFocus clears the handoff and GotFocus then does nothing. The
        // page gets the focus again when the window is back.
        if (!sender.IsHostVisible && _focusHandoff is { } pending)
        {
            _focusHandoff = null;
            if (_focusSink is null)
            {
                _focusSink = new ContentControl
                {
                    Width = 1,
                    Height = 1,
                    Opacity = 0,
                    IsHitTestVisible = false,
                    UseSystemFocusVisuals = false,
                    IsTabStop = false,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                };
                RootGrid.Children.Add(_focusSink);
            }

            // A Control takes focus only while it is a tab stop; it stays out of Tab's way after.
            _focusSink.IsTabStop = true;
            _focusSink.Focus(FocusState.Programmatic);
            _focusSink.IsTabStop = false;
            _focusPageOnReturn = pending;
            return;
        }

        if (_focusPageOnReturn is not { } tab || !WindowShowing)
        {
            return;
        }

        _focusPageOnReturn = null;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (ReferenceEquals(tab, _active) && _tabs.Contains(tab))
            {
                FocusPage(tab);
            }
        });
    }

    /// <param name="section">
    /// Which pane to land on. The app menu's "About Aviary" used to open Settings and
    /// leave you looking at Get started, which is not what the menu item said.
    /// </param>
    private void OpenSettingsTab(string? section = null)
    {
        _ = OpenSettingsTabAsync(section);
    }

    private async Task OpenSettingsTabAsync(string? section)
    {
        BrowserTab? tab = await CreateTabAsync(select: true, reason: "settings");
        if (tab is null)
        {
            return;
        }

        if (tab.View.CoreWebView2 is CoreWebView2 core)
        {
            // Settings is the one internal page allowed to talk back to the host. It is
            // trusted only because we navigate to it ourselves and never from the network.
            core.WebMessageReceived += Settings_WebMessageReceived;
        }

        tab.NavigateToHtml(BuildSettingsHtml(section), "Settings");
        UpdateChrome();
    }

    /// <summary>
    /// Settings is a static document, so the saved values are injected into it as a JSON
    /// blob just before it is navigated to. Without this the page would render its own
    /// hardcoded defaults and silently disagree with what the browser is actually doing.
    ///
    /// It used to inject a hand-written list of thirteen keys while the message handler
    /// persisted every key the page could send — so nine controls wrote to disk and then
    /// came back showing their default, which reads exactly like a broken switch. The list
    /// is gone. <see cref="AppSettings.Snapshot"/> is everything the store knows, and the
    /// page registers its own keys on load through the schema handshake, so there is no
    /// second place to remember.
    /// </summary>
    private static string BuildSettingsHtml(string? section = null)
    {
        string values = JsonSerializer.Serialize(AppSettings.Snapshot());
        string folder = DownloadFolder();

        // The policy and nonce go into the template first, before any data is written into it.
        return PageCsp.Apply(InternalPages.Settings, PageCsp.Page.Settings)
            .Replace("/*__AVIARY_SETTINGS__*/", "window.__aviarySettings = " + values + ";"
                   + " window.__aviaryToken = " + JsonSerializer.Serialize(PageToken) + ";"
                   + " window.__aviaryLaunch = " + JsonSerializer.Serialize(WebViewEnvironment.LaunchedWith) + ";"
                   + " window.__aviaryLaunchText = " + JsonSerializer.Serialize(WebViewEnvironment.LaunchedText) + ";"
                   // M7: whether THIS launch runs Quik - its options are locked until it does.
                   + " window.__aviaryQuik = " + JsonSerializer.Serialize(new { on = Quik.On }) + ";"
                   + " window.__aviaryMotion = " + JsonSerializer.Serialize(Motion.PageToken) + ";"
                   + " window.__aviarySpeed = " + JsonSerializer.Serialize(Motion.PageSpeed) + ";"
                   + " window.__aviaryFocusRing = " + (AppSettings.GetBool("focusRing") ? "true" : "false") + ";"
                   // M4.9 (bug 80): the page redacts exactly the keys the host does, from ONE list.
                   + " window.__aviaryPrivateKeys = " + JsonSerializer.Serialize(AppSettings.PrivateKeys) + ";"
                   + " window.__aviaryPrivacyPolicy = " + JsonSerializer.Serialize(PrivacyPolicy.Describe()) + ";"
                   // Beta Prep 2: the Terms of Use, the Copyright notice, and what this profile agreed to.
                   + " window.__aviaryLegal = " + JsonSerializer.Serialize(LegalTexts.Describe()) + ";"
                   // M4.9: Forgetful sites, for Privacy.
                   + " window.__aviaryForget = " + JsonSerializer.Serialize(ForgetList()) + ";"
                   // M4.9: Bird News' "Right now" row.
                   + " window.__aviaryNews = " + JsonSerializer.Serialize(BirdsNews.Snapshot()) + ";")
            // The engine version is known by now: this page is loading in a tab that has started.
            .Replace("/*__AVIARY_BUILD__*/", "window.__aviaryBuild = " + BuildInfo.Json(Diagnostics.EngineVersion) + ";")
            .Replace("/*__AVIARY_SECTION__*/", section is null
                ? string.Empty
                : "window.__aviarySection = " + JsonSerializer.Serialize(section) + ";")
            .Replace("__AV_CHANNEL__", BuildInfo.Channel)
            // Serialised as JSON, never pasted into the page's markup. A Windows path is
            // full of backslashes, and the settings row that shows it is built inside a
            // JavaScript string literal — where C:\Users\... quietly becomes C:Users....
            .Replace("/*__AVIARY_PATHS__*/",
                "window.__aviaryPaths = " + JsonSerializer.Serialize(new { downloads = folder }) + ";")
            // The collection row's status, its folder, and the 16 categories — from the same
            // list manifest.json and summary.md are written from, so the three cannot drift.
            // JSON for the same reason as the paths above: the folder is full of backslashes.
            .Replace("/*__AVIARY_DIAG__*/",
                "window.__aviaryDiag = " + JsonSerializer.Serialize(Diagnostics.DescribeForSettings()) + ";")
            // The filter lists' versions and counts, and the last check (Shields, M3).
            .Replace("/*__AVIARY_LISTS__*/",
                "window.__aviaryLists = " + JsonSerializer.Serialize(FilterLists.Describe()) + ";")
            // The search engines, and which of them can suggest (M4) — the same table the
            // address bar searches with, so the list cannot offer an engine it does not know.
            .Replace("/*__AVIARY_ENGINES__*/",
                "window.__aviaryEngines = " + JsonSerializer.Serialize(SearchEngines.Describe()) + ";")
            .Replace("__AV_ICONCACHE__", DescribeIconCache())
            .Replace("__AV_BLOCKCOUNT__",
                TrackerBlocker.BlockedCount == 0
                    ? "Nothing blocked yet this session."
                    : TrackerBlocker.BlockedCount + " request" + (TrackerBlocker.BlockedCount == 1 ? "" : "s") +
                      " blocked so far this session.");
    }

    private static string DescribeIconCache()
    {
        (int count, long bytes) = Favicons.Stats();
        if (count == 0)
        {
            return "No site icons stored yet.";
        }

        string size = bytes >= 1024 * 1024
            ? (bytes / 1024d / 1024d).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " MB"
            : Math.Max(1, bytes / 1024) + " KB";

        return count + (count == 1 ? " site" : " sites") + " · " + size + ", kept on this machine only.";
    }

    /// <summary>
    /// Safari's real Start Page, with everything it shows injected as one JSON blob.
    ///
    /// The theme block is generated from the LIVE dictionary rather than hardcoded in the
    /// HTML, so this surface follows Classic/Liquid Glass and light/dark exactly as the
    /// XAML does. An HTML page cannot read a XAML ResourceDictionary, and duplicating the
    /// palette in CSS is how the two quietly drift apart.
    /// </summary>
    /// <param name="focus">
    /// A section to show and scroll to on this one page, whatever Customise says — the Shields
    /// popover's "Privacy Report" lands on the report even when its card is switched off.
    /// </param>
    private string BuildStartPageHtml(string? focus = null)
    {
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        string html = BuildStartPageHtmlCore(focus);

        // A baseline for M7, which lists Start Page build cost as something to optimise.
        double ms = Math.Round(System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds, 2);
        DiagPerf("start-page-build", new { ms, bytes = html.Length });
        DiagTrackSlow("start-page-build", ms, html.Length + " characters");
        return html;
    }

    private string BuildStartPageHtmlCore(string? focus)
    {
        List<object> favourites = new();
        HashSet<string> favouriteHosts = new(StringComparer.OrdinalIgnoreCase);

        foreach (Bookmark bookmark in Bookmarks.Items)
        {
            string key = Favicons.KeyFor(bookmark.Url);
            favouriteHosts.Add(BrowserTab.HostOf(bookmark.Url));
            favourites.Add(new
            {
                url = bookmark.Url,
                title = bookmark.Title,
                key,
                hasIcon = Favicons.HasAnyMaster(key),
                mono = bookmark.Monogram,
                hue = PublicSuffix.AccentIndex(BrowserTab.HostOf(bookmark.Url)),
            });
        }

        // Never repeats a site already in Favourites - Safari's own rule, and without it
        // the two rows are mostly the same eight sites twice over.
        List<object> frequent = History.TopSites(10, favouriteHosts)
            .Select(e => (object)new
            {
                url = e.Url,
                title = string.IsNullOrWhiteSpace(e.Title) ? e.Host : e.Title,
                key = e.IconKey,
                hasIcon = Favicons.HasAnyMaster(e.IconKey),
                mono = PublicSuffix.Monogram(e.Host),
                hue = PublicSuffix.AccentIndex(e.Host),
            })
            .ToList();

        List<object> reading = ReadingList.Items.Take(12)
            .Select(r => (object)new
            {
                url = r.Url,
                title = r.Title,
                host = BrowserTab.HostOf(r.Url),
                key = r.IconKey,
                hasIcon = Favicons.HasAnyMaster(r.IconKey),
                age = r.Age,
                unread = r.Unread,
            })
            .ToList();

        // The Collection row: the exhibits catalog.json marks featured (Library.cs). Null when this
        // build carries no library, which also takes the row out of the Customise popover. Its
        // field and settings key keep the name it was built under (menagerie) so saved choices
        // survive the rename.
        object? menagerie = null;
        if (Library.Available)
        {
            (IReadOnlyList<Library.Featured> items, int count) = Library.FeaturedExhibits();
            if (items.Count > 0)
            {
                menagerie = new
                {
                    home = Library.Home,
                    count,
                    items = items.Select(f => new { title = f.Title, url = f.Url, thumb = f.Thumb, accent = f.Accent, note = f.Note, mono = f.Mono }),
                };
            }
        }

        var payload = new
        {
            token = PageToken,
            // How it moves: "flight", "fluid" or "off" (Motion.cs, M4.5) — its CSS keys off it.
            motion = Motion.PageToken,
            speed = Motion.PageSpeed,
            focusRing = AppSettings.GetBool("focusRing"),
            isPrivate = _private,
            iconBase = Favicons.IconBase,
            // M4.9: what is behind the page, and the address of the person's own picture when
            // that is what they chose. Empty when there is none - the page falls back to the dome.
            background = StartBackground.Current,
            backgroundUrl = StartBackground.Current == StartBackground.OwnPicture ? StartBackground.Url : string.Empty,
            backgroundProblem = TakeBackgroundProblem(),
            now = DateTimeOffset.Now.ToUnixTimeMilliseconds(),
            sections = new
            {
                // Beta Prep 2: the search bar in the middle of the page (MainWindow.StartSearch.cs).
                search = StartSearchShown,
                favourites = AppSettings.Get("startFavourites") != "false",
                news = BirdsNews.On,
                menagerie = AppSettings.Get("startMenagerie") != "false",
                frequent = AppSettings.Get("startFrequent") != "false",
                reading = AppSettings.Get("startReading") != "false",
                privacy = AppSettings.Get("startPrivacy") != "false",
            },
            favourites,
            menagerie,
            frequent,
            reading,
            privacy = BuildPrivacyPayload(),
            // M4.9: whatever Bird News is holding right now. The page never waits for a fetch.
            news = NewsSnapshot(),
            focus,
            // Beta Prep 2: the search bar’s engine and what typing in it sends; and the one-time note
            // after "I agree" or a change to the legal pages (never in a private window).
            search = StartSearchPayload(),
            legalNote = _private ? string.Empty : TermsGate.NoteDue(),
            policyRevision = PrivacyPolicy.Revision,
            termsRevision = LegalTexts.TermsRevision,
        };

        // Fetch if what is held has gone stale - never from a private window.
        BirdsNews.StartPageOpened(_private);

        return PageCsp.Apply(StartPage.Html, PageCsp.Page.Start)
            .Replace("/*__AVIARY_START__*/",
                "window.__aviaryStart = " + JsonSerializer.Serialize(payload) + ";")
            .Replace("/*__AVIARY_THEME__*/", BuildThemeCss());
    }

    /// <summary>
    /// The Privacy Report card's data: the seven-day chart always, and the three figures for
    /// whichever range is chosen (Settings → Privacy, or the switch on the card itself).
    /// </summary>
    private static object BuildPrivacyPayload()
    {
        bool allTime = AppSettings.Get("privacyRange") == "All time";
        (long blocked, long bytes, double seconds, string since) = PrivacyReport.Stats(allTime);

        return new
        {
            total = PrivacyReport.WeekTotal(),
            days = PrivacyReport.LastWeek(),
            top = PrivacyReport.TopTracker(),
            range = allTime ? "all" : "week",
            blocked,
            bytes,
            seconds,
            since,
        };
    }

    /// <summary>
    /// Bridges the XAML palette into CSS custom properties, read from whichever look is
    /// merged right now so the page cannot disagree with the chrome around it.
    /// </summary>
    private string BuildThemeCss()
    {
        // Resolved against the theme Aviary is SHOWING. Application.Current.Resources
        // resolves against Windows' theme instead, which rendered the whole Start Page dark
        // inside light chrome whenever Aviary was pinned Light on a dark machine.
        string Hex(string key, string fallback)
        {
            try
            {
                if (ThemeBrush(key) is SolidColorBrush brush && brush.Color.A > 0)
                {
                    Windows.UI.Color c = brush.Color;
                    string a = (c.A / 255.0).ToString("0.###",
                        System.Globalization.CultureInfo.InvariantCulture);
                    return "rgba(" + c.R + "," + c.G + "," + c.B + "," + a + ")";
                }
            }
            catch (Exception ex)
            {
                Diagnostics.Swallowed(ex, "start page: theme colour " + key);
            }

            return fallback;
        }

        return ":root{"
             + "--bg:" + Hex("AvPageBrush", "#FFFFFF") + ";"
             + "--ink:" + Hex("AvLabelBrush", "rgba(0,0,0,.85)") + ";"
             + "--ink-2:" + Hex("AvLabelSecondaryBrush", "rgba(0,0,0,.5)") + ";"
             + "--ink-3:" + Hex("AvLabelTertiaryBrush", "rgba(0,0,0,.32)") + ";"
             + "--well:" + Hex("AvFieldBrush", "rgba(0,0,0,.045)") + ";"
             + "--well-hover:" + Hex("AvHoverBrush", "rgba(0,0,0,.075)") + ";"
             + "--line:" + Hex("AvHairlineBrush", "rgba(0,0,0,.1)") + ";"
             + "--accent:" + Hex("AvAccentBrush", "#007AFF") + ";"
             + "--card:" + Hex("AvChromeBrush", "rgba(255,255,255,.72)") + ";"
             + "--rib:" + Hex("AvSidebarBorderBrush", "rgba(0,0,0,.07)") + ";"
             + "--sky:" + Hex("AvSelectedBrush", "rgba(0,122,255,.05)") + ";"
             + "--tile-radius:"
             + (Looks.GlassChosen ? "18px" : "14px") + ";"
             + "}";
    }

    // ══ THE TWO LOOKS ══════════════════════════════════════════════════════

    /// <summary>
    /// Swaps which theme dictionary is merged, then forces the tree to re-resolve against
    /// it.
    ///
    /// Two things make this less simple than it looks. ThemeResource references only
    /// re-evaluate when the element's theme changes, so the theme is nudged and put back.
    /// And StaticResource references — which is what geometry uses — resolve exactly once
    /// at load and never again, so every value that differs between the looks has to be
    /// re-applied by hand afterwards.
    /// </summary>
    private void ApplyLook(string look)
    {
        long started = System.Diagnostics.Stopwatch.GetTimestamp();

        try
        {
            _applyingLook = true;
            bool glass = Looks.IsGlass(look);
            var merged = Application.Current.Resources.MergedDictionaries;

            if (merged.Count > 0)
            {
                merged.RemoveAt(merged.Count - 1);
            }

            merged.Add(new ResourceDictionary
            {
                Source = new Uri(glass
                    ? "ms-appx:///Themes/LiquidGlass.xaml"
                    : "ms-appx:///Themes/Classic.xaml")
            });

            ElementTheme restore = RootGrid.RequestedTheme;
            RootGrid.RequestedTheme = restore == ElementTheme.Dark ? ElementTheme.Light : ElementTheme.Dark;
            RootGrid.RequestedTheme = restore;

            ApplyLookGeometry(glass);
            _applyingLook = false;
            OnEffectiveThemeChanged();

            // Geometry is restamped on the existing buttons; changing looks keeps their identity.
            RebuildTabStrip();

            double ms = Math.Round(System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds, 1);
            DiagPerf("look-swap", new { look, ms, tabs = _tabs.Count });
            DiagTrackSlow("look-swap", ms, look);
        }
        catch (Exception ex)
        {
            // A failed look swap should leave the browser usable in whatever it is wearing.
            Diagnostics.Swallowed(ex, "window: apply look " + look);
        }
        finally { _applyingLook = false; }
    }

    /// <summary>
    /// Where Liquid Glass puts its bar, and what that does about Windows' three buttons (M4.6).
    ///
    /// Windows draws the caption buttons itself, 46x48 at the very top right - the Tall option, the
    /// only one that matches a 48px bar (ConfigureTitleBar). Their vertical place is Windows' to
    /// decide: an app can hide them or leave them, and M4.5 proved it cannot draw its own without
    /// losing Snap Layouts (HANDOFF section 8). So the bar moves to them instead:
    ///
    ///  - <b>Floating</b> - the bar sits 8px down, and the buttons ride 8px above its centre line.
    ///  - <b>Buttons on the glass</b> - the bar runs up and right to the window's corner, so the
    ///    buttons sit ON the glass. They are still Windows' buttons, so Snap Layouts still work.
    ///  - <b>Bar aligned</b> - the bar keeps its side gaps and loses the top one, so its centre
    ///    line matches theirs.
    ///
    /// Classic never asks: its bar is welded to the top already, and the buttons line up there.
    /// </summary>
    private string WindowButtons => AppSettings.Get("windowButtons") is { Length: > 0 } choice ? choice : "Floating";

    private void ApplyLookGeometry(bool glass)
    {
        // Liquid Glass floats: nothing touches the window edge, and the visible gap is
        // where Mica finally shows through. Classic is welded to the top at y=0.
        bool onGlass = glass && WindowButtons.StartsWith("Buttons", StringComparison.OrdinalIgnoreCase);
        bool aligned = glass && WindowButtons.StartsWith("Bar", StringComparison.OrdinalIgnoreCase);
        double top = onGlass || aligned ? 0 : 8;

        Thickness toolbarMargin = glass ? new Thickness(12, top, onGlass ? 0 : 12, 0) : new Thickness(0);
        Thickness stripMargin = glass ? new Thickness(12, 8, 12, 0) : new Thickness(0);

        ToolbarRow.Margin = toolbarMargin;

        // Square where it meets the window's own top-right corner; rounded everywhere it floats.
        ToolbarRow.CornerRadius = !glass ? new CornerRadius(0)
            : onGlass ? new CornerRadius(24, 0, 24, 24)
            : new CornerRadius(24);
        ToolbarRow.Height = 48;

        TabStripRow.Margin = stripMargin;
        TabStripRow.CornerRadius = new CornerRadius(glass ? 20 : 0);
        TabStripRow.BorderThickness = new Thickness(0, 0, 0, glass ? 0 : 1);

        // The content sheet is inset and rounded under Liquid Glass, flush under Classic.
        // The content sheet's inset depends on whether the sidebar is beside it, so it is
        // owned by ApplyContentInsets rather than set here.
        ApplyContentInsets();
        ContentHost.CornerRadius = new CornerRadius(glass ? 12 : 0);

        // Every live identity cell, for the same reason the rows above are re-applied:
        // AvMonogramRadius is a StaticResource and will not re-resolve on a look swap.
        FaviconView.ApplyLookGeometryToAll(glass);
        foreach (ToggleButton button in _tabButtons.Values)
        {
            if (button.Tag is TabChrome chrome)
            {
                button.CornerRadius = chrome.Vertical
                    ? Res<CornerRadius>("AvSidebarRowRadius", new CornerRadius(6))
                    : Res<CornerRadius>("AvTabCornerRadius", new CornerRadius(8));
            }
        }
        ApplySidebarGeometry(glass);
        RestampSegments();

        // Sheen, rim, edges, shadow and the press spring — Liquid Glass only (GlassCapsule.cs).
        ApplyGlass(glass);
    }

    private void SelectTab(BrowserTab tab)
    {
        if (!_tabs.Contains(tab))
        {
            return;
        }

        // Show the incoming tab BEFORE hiding the outgoing one, or the window flashes
        // empty for a frame between them.
        tab.View.Visibility = Visibility.Visible;

        // M5 stage 4: a tab group's tab that has not been looked at yet starts its engine now.
        if (tab.Dormant)
        {
            _ = RouseAsync(tab);
        }

        foreach (BrowserTab other in _tabs)
        {
            if (!ReferenceEquals(other, tab))
            {
                other.View.Visibility = Visibility.Collapsed;
            }
        }

        // A page's own full screen belongs to that page; switching away ends it.
        if (_fullScreenByPage && !ReferenceEquals(_active, tab))
        {
            SetFullScreen(false, byPage: true);
        }

        if (!ReferenceEquals(_active, tab))
        {
            DiagUi("tab-switch", new { tab = tab.Id, index = _tabs.IndexOf(tab), tabs = _tabs.Count });
        }

        BrowserTab? leaving = ReferenceEquals(_active, tab) ? null : _active;
        if (leaving is not null)
        {
            // Bug 94: a tab was last looked at when it LEFT the front, not when it came to it.
            // Stamped only on arrival, a page you had read for twenty minutes counted as idle for
            // twenty the moment you left it, and Memory saver slept it at its next check (measured:
            // 1.8 s after leaving with an 8 s idle time; 8.5 s for a tab in front for 1 s, the control).
            leaving.LastActiveUtc = DateTime.UtcNow;
        }

        _active = tab;
        tab.LastActiveUtc = DateTime.UtcNow;
        tab.SleepRetried = false;   // bug 97: a new stay behind starts when it leaves again
        Diagnostics.TabActive(tab.Id);

        // Gentle memory saving: only the tab you are looking at keeps normal priority.
        foreach (BrowserTab other in _tabs)
        {
            other.SetBackgrounded(!ReferenceEquals(other, tab));

            // M6: "Mute tabs in the background" - nothing is sent while it is off.
            other.SetInBackground(!ReferenceEquals(other, tab));
        }

        foreach (KeyValuePair<BrowserTab, ToggleButton> pair in _tabButtons)
        {
            pair.Value.IsChecked = ReferenceEquals(pair.Key, tab);
        }

        // The chip travels to it (MainWindow.TabMotion.cs).
        QueuePill(animate: true);

        // This tab's panel, if it has one — never the last tab's (bug 65).
        RenderNotice(tab);

        UpdateChrome();

        // Bug 93: the Aa menu describes the tab now in front - and a page that loaded behind with
        // Reader due (per site, or M6's "Use Reader on every article") opens in Reader as it is seen.
        UpdatePageButton();
        if (tab.ReaderDue)
        {
            tab.ReaderDue = false;
            if (tab.ReaderAvailable && !tab.ReaderShown)
            {
                ToggleReader();
            }
        }

        // M6 stage 3: the experiments that act as tabs change places (MainWindow.TabsExperiments.cs).
        OnTabSwitchedForExperiments(leaving, tab);
    }

    private void CloseTab(BrowserTab tab)
    {
        int index = _tabs.IndexOf(tab);
        if (index < 0)
        {
            return;
        }

        DiagUi("tab-close", new { tab = tab.Id, index, url = tab.Url, pinned = _pinned.Contains(tab), tabs = _tabs.Count });
        RememberClosedPage(tab);

        // M6 stage 3: its preview picture goes with it.
        _previews.Remove(tab);

        // Closing the last tab closes the window, the way every browser behaves - unless the
        // person asked for the window to stay with a fresh Start Page (M4.5).
        if (_tabs.Count == 1)
        {
            if (KeepWindowAfterLastTab())
            {
                OpenNewTab(null);

                // The new tab is now in the list and selected; this one can go the ordinary way.
                _tabs.Remove(tab);
                _pinned.Remove(tab);
                DisposeOrPark(tab);
                RebuildTabStrip();
                return;
            }

            // Bug 96: through the close questions and the forgetting, as the title bar's × is.
            RequestClose();
            return;
        }

        _tabs.RemoveAt(index);
        _pinned.Remove(tab);
        DisposeOrPark(tab);

        if (ReferenceEquals(_active, tab))
        {
            SelectTab(_tabs[Math.Min(index, _tabs.Count - 1)]);
        }

        RebuildTabStrip();

        // M4.9: a forgetful site whose last tab this was starts its clock now.
        _ = ForgetSweepAsync();
    }

    private void CycleTab(int delta)
    {
        if (_active is null || _tabs.Count < 2)
        {
            return;
        }

        int i = (_tabs.IndexOf(_active) + delta + _tabs.Count) % _tabs.Count;
        SelectTab(_tabs[i]);
    }

    /// <summary>Shortcuts forwarded up from a page that had keyboard focus.</summary>
    private void OnShortcut(string action)
    {
        DiagUi("shortcut", new { action, from = "page" });

        switch (action)
        {
            case "newtab": OpenNewTab(null); break;
            case "closetab": if (_active is not null) { CloseTab(_active); } break;
            case "address": AddressBox.Focus(FocusState.Keyboard); break;
            case "nexttab": CycleTab(1); break;
            case "find": OpenFindBar(); break;
            case "bookmark": AddBookmark(); break;
            case "prevtab": CycleTab(-1); break;
            case "readinglist": AddToReadingList(); break;
            case "history": ShowHistory(); break;
            case "sidebar": ToggleSidebar(null); break;
            case "reload": ReloadOrStop(); break;
            case "reloadnow": ReloadPage(); break;
            case "back": GoHistory(-1); break;
            case "forward": GoHistory(+1); break;
            case "findnext": FindAgain(+1); break;
            case "findprev": FindAgain(-1); break;
            case "print": PrintPage(); break;
            case "reopentab": ReopenClosedTab(); break;
            case "newwindow": OpenNewWindow(); break;
            case "reader": ToggleReader(); break;
            case "downloads": OpenDownloads(); break;
            case "zoomin": Zoom(+1); break;
            case "zoomout": Zoom(-1); break;
            case "zoomreset": Zoom(0); break;
            case "tablast": SelectTabByIndex(_tabs.Count - 1); break;
            case "fullscreen": ToggleFullScreen(); break;
            case "privatewindow": OpenPrivateWindow(); break;
            case "searchtabs": OpenTabSearch(); break;
            case "settings": OpenSettingsTab(); break;
            default:
                if (action.StartsWith("tab", StringComparison.Ordinal)
                    && int.TryParse(action.AsSpan(3), out int n))
                {
                    SelectTabByIndex(n - 1);
                }

                break;
        }
    }

    // ══ FIND IN PAGE ═══════════════════════════════════════════════════════

    private void OpenFindBar()
    {
        DiagUi("find-open");
        FindBar.Visibility = Visibility.Visible;
        FindBox.Focus(FocusState.Programmatic);
        FindBox.SelectAll();

        if (FindBox.Text.Length > 0)
        {
            _ = RunFindAsync(FindBox.Text);
        }
    }

    private async void CloseFindBar()
    {
        if (FindBar.Visibility != Visibility.Visible)
        {
            return;
        }

        // The term is logged when Find closes (and on every step), not per keystroke: what was
        // looked for, and whether it was there, is the useful part.
        DiagUi("find-close", new { term = FindBox.Text, matches = _findMatches });

        FindBar.Visibility = Visibility.Collapsed;
        FindCount.Text = string.Empty;
        await FindInPage.StopAsync(_active);
        FocusPage(_active);
    }

    private async System.Threading.Tasks.Task RunFindAsync(string term)
    {
        _findMatches = await FindInPage.StartAsync(_active, term);
        FindCount.Text = term.Length == 0 ? string.Empty
                       : _findMatches == 0 ? "Not found"
                       : "1 of " + _findMatches;

        FindPrev.IsEnabled = _findMatches > 0;
        FindNext.IsEnabled = _findMatches > 0;
    }

    private async void StepFind(int direction)
    {
        if (_findMatches == 0)
        {
            return;
        }

        int index = await FindInPage.StepAsync(_active, direction);
        FindCount.Text = index + " of " + _findMatches;
        DiagUi("find-step", new { term = FindBox.Text, direction, index, matches = _findMatches });
    }

    private void FindBox_TextChanged(object sender, TextChangedEventArgs e) => _ = RunFindAsync(FindBox.Text);

    private void FindBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            bool back = (Microsoft.UI.Input.InputKeyboardSource
                .GetKeyStateForCurrentThread(VirtualKey.Shift) & Windows.UI.Core.CoreVirtualKeyStates.Down)
                == Windows.UI.Core.CoreVirtualKeyStates.Down;
            StepFind(back ? -1 : 1);
        }
        else if (e.Key == VirtualKey.Escape)
        {
            e.Handled = true;
            CloseFindBar();
        }
    }

    private void FindNext_Click(object sender, RoutedEventArgs e) => StepFind(1);

    private void FindPrev_Click(object sender, RoutedEventArgs e) => StepFind(-1);

    private void FindClose_Click(object sender, RoutedEventArgs e) => CloseFindBar();

    // ══ DOWNLOADS ══════════════════════════════════════════════════════════

    /// <summary>
    /// After every navigation: ask whether the page has an article, and honour a per-site
    /// "always use Reader here" preference once we know one exists.
    /// </summary>
    private async void OnTabNavigated(BrowserTab tab)
    {
        // M6 stage 3, "Tint the toolbar to match the page": the new page's colour.
        _ = ReadTintAsync(tab);

        // Bug 93: the answer is THIS tab's, whichever tab is in front.
        await ProbeReaderAsync(tab);

        if (!tab.ReaderAvailable || tab.ReaderShown)
        {
            return;
        }

        // Per site (the Aa menu), or every site (M6 stage 3, "Use Reader on every article").
        string host = BrowserTab.HostOf(tab.Url);
        if (host.Length == 0 || !(SiteSettings.GetBool(host, "autoReader") || AppSettings.GetBool("exp.autoReader")))
        {
            return;
        }

        if (ReferenceEquals(tab, _active))
        {
            ToggleReader();
        }
        else
        {
            // Loaded behind (a Ctrl+click): it opens in Reader the first time it comes to the front,
            // where it used to open without it (SelectTab).
            tab.ReaderDue = true;
        }
    }

    private void OnNavigationFailed(BrowserTab tab, CoreWebView2WebErrorStatus status)
    {
        string detail = DescribeError(status);
        if (detail.Length == 0)
        {
            return;
        }

        // Also for a tab in the background: switching to it must not show Chromium's page (bug 65).
        ShowNotice(tab, new TabNotice { Kind = "failed", Title = "This page didn't load", Detail = detail });
    }

    private void OnTabChanged(BrowserTab tab)
    {
        ApplyStartPageTheme(tab);
        // M5 stage 4: a page loaded or retitled in the group in front.
        QueueGroupSave();

        if (_tabButtons.TryGetValue(tab, out ToggleButton? button)
            && button.Tag is TabChrome chrome)
        {
            chrome.Title.Text = ShownTitle(tab);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, TabAccessibleName(tab));
            chrome.Icon.SetSource(tab.Url, tab.Monogram, tab.IsInternalPage);
            RefreshTabActivity(chrome);

            // The name - or, with M6's tab previews on, the picture above it (MainWindow.TabsExperiments.cs).
            SetTabTip(button, tab);
        }

        // M6 stage 3: a page that changed address without loading (a web app) may have changed colour.
        _ = ReadTintAsync(tab);

        if (ReferenceEquals(tab, _active))
        {
            UpdateChrome();
        }
    }

    /// <summary>
    /// What a tab button's visuals are, held in its Tag.
    ///
    /// OnTabChanged used to reach in as content.Children[1] is TextBlock title. Inserting
    /// any layer breaks that with NO exception — the title simply stops updating. Naming
    /// the parts makes the reach-through impossible.
    /// </summary>
    private sealed class TabChrome
    {
        public required BrowserTab Tab { get; init; }
        public required FaviconView Icon { get; init; }
        public required TextBlock Title { get; init; }
        public required Grid ClosePad { get; init; }
        public bool Vertical { get; init; }
        public Button? Audio { get; init; }
        public bool AudioOverIcon { get; init; }
    }

    /// <param name="vertical">
    /// True for a sidebar row: left-aligned title, 30px tall, and the vertical drag
    /// handlers. The content graph is otherwise identical, which is the whole reason the
    /// sidebar can reuse this rather than growing a second tab renderer to keep in step.
    /// </param>
    private ToggleButton BuildTabButton(BrowserTab tab, bool vertical = false)
    {
        // The favicon slot. Favicon and close occupy the SAME 16px cell and cross-fade
        // through each other on hover — Safari puts close at the tab's leading edge, in
        // the favicon's own box, and that swap is its most-copied micro-interaction.
        FaviconView icon = new(16, RootGrid.Resources);
        icon.SetSource(tab.Url, tab.Monogram, tab.IsInternalPage);

        // A Path's stroke is hit-testable only where the ink is, so a click landing between
        // the arms of the X would fall through and SELECT the tab instead of closing it.
        // The transparent background gives it a solid hit area — a null background is not
        // hit-testable, Transparent is.
        Microsoft.UI.Xaml.Shapes.Path closeGlyph = new()
        {
            Data = (Geometry)Microsoft.UI.Xaml.Markup.XamlBindingHelper.ConvertValue(
                typeof(Geometry), "M4.4,4.4 L11.6,11.6 M11.6,4.4 L4.4,11.6"),
            Width = 16,
            Height = 16,
        };

        if (RootGrid.Resources.TryGetValue("AvTabGlyphStyle", out object? glyphStyle)
            && glyphStyle is Style gs)
        {
            closeGlyph.Style = gs;
        }

        Grid close = new()
        {
            Width = 16,
            Height = 16,
            Opacity = 0,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
        };
        close.Children.Add(closeGlyph);

        Grid slot = new() { Width = 16, Height = 16 };
        slot.Children.Add(icon);

        // Topmost, and the icon below is IsHitTestVisible=false — an Opacity-0 element is
        // still hit-testable in WinUI, so otherwise the icon would steal the press.
        slot.Children.Add(close);

        TextBlock title = new()
        {
            Text = ShownTitle(tab),
            FontSize = 12,
            FontWeight = Microsoft.UI.Text.FontWeights.Medium,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            TextAlignment = vertical ? TextAlignment.Left : TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0)
        };

        Grid content = new();
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(slot, 0);
        Grid.SetColumn(title, 2);
        content.Children.Add(slot);
        content.Children.Add(title);
        Button audio = BuildTabAudioButton(tab);
        // Put the action before the shrinking title so it remains reachable in a crowded strip.
        audio.Margin = new Thickness(4, 0, 0, 0);
        Grid.SetColumn(audio, 1);
        content.Children.Add(audio);

        ToggleButton button = new()
        {
            Style = (Style)RootGrid.Resources["AvTabButton"],
            Content = content
        };

        if (vertical)
        {
            button.Height = 30;
            button.CornerRadius = Res<CornerRadius>("AvSidebarRowRadius", new CornerRadius(6));
        }
        ToolTipService.SetToolTip(button, tab.Title);
        WireTabAccess(button, tab);

        // M4.6 - "Tab close button": Always keeps the cross there, Never leaves only the icon
        // (Ctrl+W, the middle button and the tab's own menu still close it), On hover is Safari's
        // own trick of the icon turning into the cross when you point at it.
        button.PointerEntered += (_, _) =>
        {
            if (TabCloseShows == "Never") { return; }
            FadeTo(icon, 0, 150);
            FadeTo(close, 1, 150);
        };
        button.PointerExited += (_, _) =>
        {
            if (TabCloseShows == "Never") { return; }
            bool always = TabCloseShows == "Always";
            FadeTo(icon, always ? 0 : 1, 120);
            FadeTo(close, always ? 1 : 0, 120);
        };

        button.Click += (_, e) =>
        {
            // Nested audio controls have their own action and must not select the tab.
            if (button.Tag is TabChrome parts && IsTabAudioTarget(e.OriginalSource, parts)) { return; }
            // A ToggleButton would otherwise let you un-check the active tab.
            button.IsChecked = true;
            if (!ReferenceEquals(tab, _active))
            {
                SelectTab(tab);
            }
        };

        // Drag to reorder.
        //
        // These MUST be AddHandler with handledEventsToo:true. ButtonBase marks pointer
        // events as handled while driving its own press visuals, so an ordinary +=
        // subscription never sees them and the drag silently does nothing — which is
        // exactly what happened the first time.
        //
        // The buttons are MOVED between grid columns rather than the strip being rebuilt,
        // because rebuilding destroys the element holding the pointer capture and the drag
        // would die on its first swap.
        TabChrome chrome = new() { Tab = tab, Icon = icon, Title = title, ClosePad = close, Vertical = vertical, Audio = audio };
        button.Tag = chrome;
        RefreshTabActivity(chrome);
        button.CornerRadius = vertical
            ? Res<CornerRadius>("AvSidebarRowRadius", new CornerRadius(6))
            : Res<CornerRadius>("AvTabCornerRadius", new CornerRadius(8));
        icon.Unloaded += (_, _) => StopFade(icon);
        close.Unloaded += (_, _) => StopFade(close);

        PointerEventHandler pressed = vertical ? VTab_PointerPressed : Tab_PointerPressed;
        PointerEventHandler moved = vertical ? VTab_PointerMoved : Tab_PointerMoved;
        PointerEventHandler released = vertical ? VTab_PointerReleased : Tab_PointerReleased;

        button.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(pressed), true);
        button.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler(moved), true);
        button.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(released), true);
        button.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler(released), true);

        // M5 stage 4: ContextRequested, not RightTapped - the same menu from a right-click, a long
        // press AND the keyboard (the menu key, Shift+F10). RightTapped alone left a tab's menu - and
        // with it "Move to Tab Group" - out of reach of anyone not using a mouse.
        button.ContextRequested += (_, e) =>
        {
            e.Handled = true;
            ShowTabMenu(tab, button);
        };

        // Clicking the close pad closes rather than selects.
        close.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            CloseTab(tab);
        };

        // M4.6 - the middle button closes a tab, the way every browser on this platform does.
        button.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, e) =>
        {
            if (!AppSettings.GetBool("middleClickCloses")
                || !e.GetCurrentPoint(button).Properties.IsMiddleButtonPressed)
            {
                return;
            }

            e.Handled = true;
            DiagUi("tab-close-middle", new { tab = tab.Id });
            CloseTab(tab);
        }), true);

        return button;
    }

    private void Tab_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (sender is not ToggleButton button || button.Tag is not TabChrome chrome)
        {
            return;
        }

        BrowserTab tab = chrome.Tab;
        if (!_tabs.Contains(tab) || IsTabAudioTarget(e.OriginalSource, chrome)) { return; }
        _dragTab = tab;
        _dragFrom = _tabs.IndexOf(tab);
        _dragStartX = e.GetCurrentPoint(TabStrip).Position.X;
        _dragging = false;
        button.CapturePointer(e.Pointer);
    }

    /// <summary>Where a dragged tab started, so diagnostics can record from → to.</summary>
    private int _dragFrom = -1;

    private void Tab_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (sender is not ToggleButton button
            || button.Tag is not TabChrome chrome
            || !ReferenceEquals(_dragTab, chrome.Tab))
        {
            return;
        }

        BrowserTab tab = chrome.Tab;

        Microsoft.UI.Input.PointerPoint point = e.GetCurrentPoint(TabStrip);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        double x = point.Position.X;

        // A few pixels of slop, so a click with a shaky hand is still a click.
        if (!_dragging && Math.Abs(x - _dragStartX) < 6)
        {
            return;
        }

        _dragging = true;
        button.Opacity = 0.75;
        ReorderDuringDrag(tab, x);
    }

    private void Tab_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (sender is ToggleButton button)
        {
            button.ReleasePointerCapture(e.Pointer);
            button.Opacity = 1;
        }

        BrowserTab? dragged = _dragTab;
        _dragTab = null;

        if (_dragging)
        {
            _dragging = false;

            if (dragged is not null)
            {
                DiagUi("tab-reorder", new { tab = dragged.Id, from = _dragFrom, to = _tabs.IndexOf(dragged), strip = "top" });
            }

            RebuildTabStrip();
        }
    }

    private void ReorderDuringDrag(BrowserTab tab, double x)
    {
        if (_tabs.Count < 2 || TabStrip.ActualWidth <= 0)
        {
            return;
        }

        // Pinned cells are a fixed width, so a uniform slot would drift by exactly the
        // difference on every pinned tab present.
        int pinned = PinnedCount();
        double pinnedWidth = pinned * PinnedTabWidth;
        int loose = _tabs.Count - pinned;
        double slot = loose > 0 ? Math.Max(1, (TabStrip.ActualWidth - pinnedWidth) / loose) : 1;

        int target = _pinned.Contains(tab)
            ? Math.Clamp((int)(x / Math.Max(1, PinnedTabWidth)), 0, Math.Max(0, pinned - 1))
            : Math.Clamp(pinned + (int)((x - pinnedWidth) / slot), pinned, _tabs.Count - 1);

        int current = _tabs.IndexOf(tab);

        if (current < 0 || target == current)
        {
            return;
        }

        _tabs.RemoveAt(current);
        _tabs.Insert(target, tab);

        // The tabs it passes glide aside; the dragged one follows the pointer as it always has.
        Motion.GlideNextLayout(_tabButtons.Where(p => !ReferenceEquals(p.Key, tab)).Select(p => (UIElement)p.Value).ToList());

        for (int i = 0; i < _tabs.Count; i++)
        {
            if (_tabButtons.TryGetValue(_tabs[i], out ToggleButton? b))
            {
                Grid.SetColumn(b, i);
            }
        }

        QueuePill(animate: true);
    }

    /// <summary>
    /// One storyboard per element, stopped before it is reused.
    ///
    /// A WinUI Storyboard animating Opacity HOLDS its final value, and a later plain
    /// assignment to Opacity is then silently ignored. The previous helper created a fresh,
    /// unowned storyboard on every hover and never stopped the last one, so a fast
    /// in-out-in left two of them fighting and an icon could stick at zero.
    /// </summary>
    private static readonly Dictionary<UIElement, Storyboard> Fades = new();
    internal static int ActiveTabFadeCount => Fades.Count;

    private static void StopFade(UIElement element)
    {
        if (Fades.Remove(element, out Storyboard? running))
        {
            try { running.Stop(); } catch (Exception ex) { Diagnostics.Swallowed(ex, "window: stop fade"); }
        }
    }

    private static void FadeTo(UIElement element, double to, int milliseconds)
    {
        StopFade(element);

        DoubleAnimation animation = new()
        {
            To = to,
            Duration = new Duration(TimeSpan.FromMilliseconds(milliseconds)),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Storyboard.SetTarget(animation, element);
        Storyboard.SetTargetProperty(animation, "Opacity");

        Storyboard storyboard = new();
        storyboard.Children.Add(animation);
        Fades[element] = storyboard;
        storyboard.Completed += (_, _) =>
        {
            if (Fades.TryGetValue(element, out Storyboard? current) && ReferenceEquals(current, storyboard))
            {
                StopFade(element);
                element.Opacity = to;
            }
        };
        storyboard.Begin();
    }

    // ══ CHROME ═════════════════════════════════════════════════════════════

    private void UpdateChrome()
    {
        BrowserTab? tab = _active;

        BackButton.IsEnabled = tab?.CanGoBack ?? false;
        ForwardButton.IsEnabled = tab?.CanGoForward ?? false;
        ReloadButton.IsEnabled = tab?.IsReady ?? false;

        bool loading = tab?.IsLoading ?? false;
        ReloadGlyph.Data = (Geometry)Microsoft.UI.Xaml.Markup.XamlBindingHelper.ConvertValue(
            typeof(Geometry), loading ? StopGeometry : ReloadGeometry);
        ToolTipService.SetToolTip(ReloadButton, loading ? "Stop (Esc)" : "Reload (Ctrl+R)");
        NoteReloadGlyph(loading);
        UpdateLoadLine(tab);
        LockGlyph.Visibility = (tab?.IsSecure ?? false) ? Visibility.Visible : Visibility.Collapsed;
        UpdateShieldsButton();

        if (!_addressFocused)
        {
            ShowIdleAddress();
        }

        string app = _private ? "Aviary Private" : "Aviary";
        string shown = tab is null ? string.Empty : ShownTitle(tab);
        Title = string.IsNullOrWhiteSpace(shown) || shown == "Aviary"
            ? app
            : shown + " — " + app;
    }

    /// <summary>
    /// The title a tab goes by: its panel's while Aviary is showing one, not the page's — which,
    /// behind the panel, is Chromium's error page ("Privacy error") or a page that is gone
    /// (HANDOFF §8, bug 9's class).
    /// </summary>
    private static string ShownTitle(BrowserTab tab) => tab.Notice?.Title ?? tab.Title;

    /// <summary>
    /// Hands every tab the theme's page colour: what Aviary's own pages, and a tab that has shown
    /// nothing yet, sit on. Websites sit on white whatever the theme, as in Chrome and Safari —
    /// each tab decides which of the two applies, and when (BrowserTab.Background.cs, bug 61).
    /// </summary>
    private void ApplyWebViewBackground()
    {
        Windows.UI.Color page = ThemePageColour();
        foreach (BrowserTab tab in TabsAndReady())
        {
            tab.SetThemePageColour(page);
        }
    }

    /// <summary>
    /// The shown theme's page colour, not Windows' — resolved against Windows', a pinned-Light
    /// window flashed dark (bug 25).
    /// </summary>
    private Windows.UI.Color ThemePageColour()
    {
        try
        {
            if (ThemeBrush("AvPageBrush") is SolidColorBrush brush)
            {
                return brush.Color;
            }
        }
        catch (Exception ex)
        {
            // A wrong colour under a page is survivable; a crash is not.
            Diagnostics.Swallowed(ex, "window: WebView background colour");
        }

        return Microsoft.UI.Colors.White;
    }

    private void ShowIdleAddress()
    {
        AddressBox.TextAlignment = TextAlignment.Center;
        string url = _active?.Url ?? string.Empty;
        AddressBox.Text = _showFullUrl ? url : BrowserTab.HostOf(url);
    }

    private void AddressBox_GotFocus(object sender, RoutedEventArgs e)
    {
        _addressFocused = true;
        Motion.Reveal(FieldFocus, true);
        AddressBox.TextAlignment = TextAlignment.Left;

        string url = _active?.Url ?? string.Empty;
        AddressBox.Text = BrowserTab.HostOf(url).Length == 0 ? string.Empty : url;

        // Deferred: a click delivers focus and then places the caret, which would collapse
        // a selection made synchronously here.
        AddressBox.DispatcherQueue?.TryEnqueue(() =>
        {
            if (_addressFocused)
            {
                AddressBox.SelectAll();
            }
        });
    }

    private void AddressBox_LostFocus(object sender, RoutedEventArgs e)
    {
        _addressFocused = false;
        Motion.Reveal(FieldFocus, false);
        HideSuggestions();
        AddressBox.Select(0, 0);
        ShowIdleAddress();
    }

    private void AddressBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        // The suggestion list gets first refusal on Down, Up, Escape and — only when a row
        // is actually highlighted — Enter.
        if (HandleSuggestionKey(e.Key))
        {
            e.Handled = true;
            return;
        }

        // The suggestions had the first Escape (above). This one puts the address back as it was, what was typed
        // gone; the next leaves the box for the page - as in every other browser (playtest review 23 Sep, bug 5).
        if (e.Key == VirtualKey.Escape)
        {
            e.Handled = true;
            string url = _active?.Url ?? string.Empty;
            string shown = BrowserTab.HostOf(url).Length == 0 ? string.Empty : url;
            if (!string.Equals(AddressBox.Text, shown, StringComparison.Ordinal))
            {
                AddressBox.Text = shown;
                AddressBox.SelectAll();

                // Putting text back is a text change like any other, and would list suggestions for it.
                AddressBox.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, HideSuggestions);
            }
            else
            {
                FocusPage(_active);
            }

            return;
        }

        if (e.Key != VirtualKey.Enter)
        {
            return;
        }

        e.Handled = true;
        HideSuggestions();

        if (Navigate(AddressBox.Text))
        {
            FocusPage(_active);
        }
    }

    private bool Navigate(string input, string via = "address bar")
    {
        if (_active is not { IsReady: true } tab)
        {
            return false;
        }

        string text = (input ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return false;
        }

        string target;
        bool search = false;

        if (Uri.TryCreate(text, UriKind.Absolute, out Uri? absolute)
            && (absolute.Scheme == Uri.UriSchemeHttp || absolute.Scheme == Uri.UriSchemeHttps))
        {
            target = absolute.ToString();
        }
        else if (!text.Contains(' ') && (text.Contains('.') || LooksLocal(text)))
        {
            // https by default, but NOT for localhost and friends: a local dev server is
            // almost never running TLS, and forcing https there means the address bar
            // simply cannot reach it. Chrome makes the same exception.
            target = (LooksLocal(text) ? "http://" : "https://") + text;
        }
        else
        {
            target = SearchPrefix + Uri.EscapeDataString(text);
            search = true;
        }

        // Category 2. Only what was submitted — never the keystrokes on the way there.
        if (search)
        {
            DiagBrowse("search", "search: " + text, new
            {
                tab = tab.Id,
                query = text,
                engine = AppSettings.Get("searchEngine"),
                target,
                via,
            });
        }
        else
        {
            DiagBrowse("typed", text, new { tab = tab.Id, typed = text, target, via });
        }

        // M6 stage 3, "Switch to a tab that is already open": an address another tab of this window
        // already shows is a trip to that tab, not a second copy of the page.
        if (!search && FindOpenTab(target, except: tab) is { } open)
        {
            DiagUi("switch-to-open-tab", new { from = tab.Id, to = open.Id });
            SelectTab(open);

            // A new, empty tab it was typed into has nothing to keep.
            if (tab.IsStartPage && !tab.CanGoBack && _tabs.Contains(tab))
            {
                CloseTab(tab);
            }

            return true;
        }

        ClearNotice(tab);
        tab.Navigate(target);
        return true;
    }

    private void BackButton_Click(object sender, RoutedEventArgs e) => GoHistory(-1);

    private void ForwardButton_Click(object sender, RoutedEventArgs e) => GoHistory(+1);

    private void ReloadButton_Click(object sender, RoutedEventArgs e) => ReloadOrStop();

    /// <summary>
    /// One button, two jobs — which is what Safari's is.
    ///
    /// A reload glyph that stays a reload glyph while the page is loading gives you no way
    /// to abandon a slow page except closing the tab.
    /// </summary>
    private void ReloadOrStop()
    {
        if (_active is not { IsReady: true } tab)
        {
            return;
        }

        if (tab.IsLoading)
        {
            DiagUi("stop", new { tab = tab.Id });
            tab.View.CoreWebView2?.Stop();
        }
        else
        {
            DiagUi("reload", new { tab = tab.Id });
            tab.View.Reload();
        }
    }

    // The circular-arrow reload glyph, and the ✕ it becomes mid-load.
    private const string ReloadGeometry = "M11.9,6.5 A4.4,4.4 0 1 1 10.5,3.3 M11.6,1.4 V4.6 H8.4";
    private const string StopGeometry = "M3.8,3.8 L9.2,9.2 M9.2,3.8 L3.8,9.2";

    private static readonly double[] ZoomLevels = { 50, 67, 75, 80, 90, 100, 110, 125, 150, 175, 200 };

    /// <summary>Ctrl+plus, Ctrl+minus, Ctrl+0. Direction 0 resets to 100%.</summary>
    private void Zoom(int direction)
    {
        // M6 stage 3, "Remember each website's zoom": only the site in front changes (SiteZoom.cs),
        // and every tab showing that site follows it - in every window of the same kind.
        if (SiteZoom.On && _active is { IsInternalPage: false } front
            && BrowserTab.HostOf(front.Url) is { Length: > 0 } host)
        {
            double was = ZoomPercent(SiteZoom.For(front.Url, _private));
            double to = NextZoom(was, direction);
            string zoom = to.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "%";
            DiagUi("zoom", new { from = was, to, site = host });
            SiteZoom.Set(host, _private, zoom);
            foreach (MainWindow w in OpenWindows.ToList())
            {
                foreach (BrowserTab t in w._tabs)
                {
                    if (t.IsPrivate == _private && string.Equals(BrowserTab.HostOf(t.Url), host, StringComparison.OrdinalIgnoreCase))
                    {
                        t.ApplyZoom();
                    }
                }
            }

            return;
        }

        double current = ZoomPercent(AppSettings.Get("zoom"));
        double next = NextZoom(current, direction);

        string text = next.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "%";
        DiagUi("zoom", new { from = current, to = next });
        AppSettings.Set("zoom", text);
        PushToSettingsPage("zoom", text);

        foreach (BrowserTab t in _tabs)
        {
            t.ApplyZoom();
        }
    }

    private static double ZoomPercent(string zoom)
    {
        double current = 100;
        _ = double.TryParse(zoom.TrimEnd('%'), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out current);
        return current;
    }

    /// <summary>The next of <see cref="ZoomLevels"/> in that direction; 0 is Actual Size, 100%.</summary>
    private static double NextZoom(double current, int direction)
    {
        if (direction == 0)
        {
            return 100;
        }

        int index = Array.FindIndex(ZoomLevels, z => Math.Abs(z - current) < 0.5);
        if (index < 0)
        {
            index = Array.FindIndex(ZoomLevels, z => z >= current);
            if (index < 0) { index = ZoomLevels.Length - 1; }
        }

        return ZoomLevels[Math.Clamp(index + direction, 0, ZoomLevels.Length - 1)];
    }

    /// <summary>The zoom the page in front is shown at - its site's own, or the default.</summary>
    private string ZoomInFront() =>
        _active is { IsInternalPage: false } front ? SiteZoom.For(front.Url, _private) : AppSettings.Get("zoom");

    private void HomeButton_Click(object sender, RoutedEventArgs e)
    {
        DiagUi("home");
        if (_active?.View.CoreWebView2 is CoreWebView2 core)
        {
            // -= first: Home can be pressed repeatedly, and a second subscription would
            // act on every message twice.
            core.WebMessageReceived -= StartPage_WebMessageReceived;
            core.WebMessageReceived += StartPage_WebMessageReceived;
        }

        _active?.NavigateToHtml(BuildStartPageHtml(), "Start Page");
        UpdateChrome();
    }

    /// <summary>
    /// A per-launch secret that Aviary writes into its own pages (Settings and the Start Page)
    /// and that every message from them carries back.
    ///
    /// The Settings and Start Page handlers stay attached to their tab's engine for the life of
    /// the tab, so once the tab moves on to a website, that website's postMessage calls arrive
    /// at them too. Until M1's review, any site loaded in a tab that had shown Settings could
    /// post {type:'setting'} and change any preference — switch the blocker off, plant pinned
    /// tabs, switch diagnostics collection on — and every new tab carried the Start Page
    /// handler. A website cannot learn this token: Aviary's pages have an opaque origin, so no
    /// site's script can read them. (The first attempt checked for a data: source and broke
    /// Settings outright — NavigateToString documents report about:blank, which a hostile page
    /// can also end up as. Found by running it.)
    /// </summary>
    internal static readonly string PageToken =
        Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    private static bool FromAviaryPage(JsonElement root, CoreWebView2 sender, string source) =>
        root.ValueKind == JsonValueKind.Object
        && SecurityPolicy.IsInternalMessageSource(source, sender.Source)
        && root.TryGetProperty("token", out JsonElement token)
        && token.ValueKind == JsonValueKind.String
        && string.Equals(token.GetString(), PageToken, StringComparison.Ordinal);

    /// <summary>A website posted one of an internal page's own message types. Refused, and recorded.</summary>
    private void RefuseMessage(string handler, string type, CoreWebView2WebMessageReceivedEventArgs args)
    {
        string source;
        try { source = args.Source; }
        catch (Exception ex) { source = string.Empty; Diagnostics.Swallowed(ex, "refused message: source"); }

        // Recorded even from a private window — it is an attack on Aviary, not browsing — but
        // without the address it came from.
        Diagnostics.Anomaly("untrusted-message", "a website posted a " + handler + " message (" + type + ")",
            new { handler, type, source = _private ? null : source });
    }

    /// <summary>The Start Page's own messages: navigation, section toggles, tile menus.</summary>
    private void StartPage_WebMessageReceived(CoreWebView2 sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        try
        {
            int limit = SecurityPolicy.IsInternalMessageSource(args.Source, sender.Source)
                ? SecurityPolicy.MaxInternalMessageChars : SecurityPolicy.MaxWebMessageChars;
            using JsonDocument? doc = SecurityPolicy.ParseMessage(args.TryGetWebMessageAsString(), limit);
            if (doc is null) { return; }
            JsonElement root = doc.RootElement;
            string type = root.TryGetProperty("type", out JsonElement t) ? t.GetString() ?? "" : "";
            bool trusted = FromAviaryPage(root, sender, args.Source);

            // Every page's own injected scripts (shortcuts, icons, page errors) post on this
            // same event; only the Start Page's own types are refused, and only those recorded.
            if (!trusted)
            {
                if (type is "navigate" or "startSection" or "tileMenu" or "privacyRange" or "newsAll"
                    or "startBackground" or "startSearch" or "startSearchType" or "startSearchEngine" or "legalNote"
                    or "newsCheck" or "newsSave")
                {
                    RefuseMessage("Start Page", type, args);
                }

                return;
            }

            switch (type)
            {
                case "navigate":
                    if (root.TryGetProperty("url", out JsonElement u)
                        && u.GetString() is { Length: > 0 } target)
                    {
                        DiagFeature("start-page-open", new { url = target });
                        _active?.Navigate(target);
                        UpdateChrome();
                    }

                    break;

                case "startSection":
                {
                    if (!root.TryGetProperty("key", out JsonElement k))
                    {
                        return;
                    }

                    string name = k.GetString() ?? string.Empty;
                    if (name.Length == 0)
                    {
                        return;
                    }

                    bool on = root.TryGetProperty("value", out JsonElement v)
                              && v.ValueKind == JsonValueKind.True;

                    AppSettings.Set(
                        "start" + char.ToUpperInvariant(name[0]) + name.Substring(1),
                        on ? "true" : "false");

                    // M4.9: the Start Page switch IS Bird News' master switch - off stops fetching.
                    if (name == "news")
                    {
                        BirdsNews.SettingsChanged();
                        PushToSettingsPage(BirdsNews.ShowKey, on ? "true" : "false");
                    }

                    break;
                }

                // M4.9: what is behind the Start Page. "Your picture…" opens a file picker, which
                // only the host can do, so the page asks rather than deciding.
                case "startBackground":
                    if (root.TryGetProperty("value", out JsonElement bg)
                        && bg.GetString() is { Length: > 0 } chosen)
                    {
                        _ = ChooseStartBackgroundAsync(chosen, "start page");
                    }

                    break;

                // Beta Prep 2: the search bar in the middle of the page (MainWindow.StartSearch.cs).
                case "startSearchType":
                    if (root.TryGetProperty("q", out JsonElement typedWords) && typedWords.ValueKind == JsonValueKind.String)
                    {
                        StartSearchTyped(sender, typedWords.GetString() ?? string.Empty);
                    }

                    break;

                case "startSearch":
                    StartSearchCommit(sender, root);
                    break;

                case "startSearchEngine":
                    DiagUi("start-search-engine");
                    OpenSettingsTab("search");
                    break;

                // Beta Prep 2: the one-time legal note was answered - "OK", or "Open Legal".
                case "legalNote":
                {
                    TermsGate.NoteSeen();
                    bool open = root.TryGetProperty("action", out JsonElement act) && act.GetString() == "open";
                    DiagUi("legal-note", new { open });
                    if (open)
                    {
                        OpenSettingsTab("legal");
                    }

                    break;
                }

                // Beta Prep 2: the Bird News page's own "Check now" - the same request as Settings', with
                // the same thirty-second floor (BirdsNews.ManualGap), so pressing it cannot hammer a site.
                case "newsCheck":
                    if (!_private)
                    {
                        DiagFeature("birds-news-check", new { from = "bird news page" });
                        _ = BirdsNews.CheckNowAsync();
                    }

                    break;

                // Beta Prep 2: a story's "+" - onto the Reading List, or off it again. Only an address
                // Bird News is really holding, with the publisher's own headline as its title.
                case "newsSave":
                    if (root.TryGetProperty("url", out JsonElement saveUrl) && saveUrl.GetString() is { Length: > 0 } story
                        && BirdsNews.Holds(story, out string headline))
                    {
                        if (ReadingList.Contains(story))
                        {
                            ReadingList.Remove(story);
                        }
                        else
                        {
                            ReadingList.Add(headline, story);
                        }
                    }

                    break;

                // M4.9: "All the stories in Bird News" - this page, opened on the news alone.
                case "newsAll":
                    DiagFeature("birds-news-all", new { from = "start page" });
                    _active?.NavigateToHtml(BuildStartPageHtml("news"), "Bird News");
                    UpdateChrome();
                    break;

                case "privacyRange":
                {
                    string range = root.TryGetProperty("value", out JsonElement rv) && rv.GetString() == "all"
                        ? "All time"
                        : "Last 7 days";

                    DiagFeature("privacy-report-range", new { range, from = "start page" });
                    AppSettings.Set("privacyRange", range);
                    PushToSettingsPage("privacyRange", range);
                    RefreshStartPages();
                    break;
                }

                case "tileMenu":
                {
                    if (!root.TryGetProperty("url", out JsonElement mu)
                        || mu.GetString() is not { Length: > 0 } tile)
                    {
                        return;
                    }

                    MenuFlyout menu = new();
                    Themed(menu, "start page tile");
                    MenuFlyoutItem open = new() { Text = "Open in New Tab" };
                    open.Click += (_, _) => OpenNewTab(tile);
                    menu.Items.Add(open);

                    if (Bookmarks.Contains(tile))
                    {
                        menu.Items.Add(new MenuFlyoutSeparator());
                        MenuFlyoutItem remove = new() { Text = "Remove from Favourites" };
                        remove.Click += (_, _) =>
                        {
                            Bookmark? found = Bookmarks.Items.Find(
                                b => string.Equals(b.Url, tile, StringComparison.OrdinalIgnoreCase));
                            if (found is not null)
                            {
                                Bookmarks.Remove(found);
                                RefreshStartPages();
                            }
                        };
                        menu.Items.Add(remove);
                    }

                    menu.ShowAt(ContentHost);
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            // A malformed message from our own page is a bug to find in testing.
            Diagnostics.Swallowed(ex, "start page: message");
        }
    }

    /// <summary>Re-renders any open Start Page after its data changed underneath it.</summary>
    private static async Task RevokePermissionGrantsAsync(CoreWebView2Profile profile, CoreWebView2PermissionKind kind)
    {
        try
        {
            int revoked = await SitePermissions.RevokeAsync(profile, kind);
            Diagnostics.Feature("site-permission-blocked", new { kind = kind.ToString(), revoked });
        }
        catch (Exception ex)
        {
            Diagnostics.Swallowed(ex, "site permissions: take back grants");
        }
    }

    /// <summary>Every window’s Start Pages, for a setting they all show (Beta Prep 2).</summary>
    private static void RefreshEveryStartPage()
    {
        foreach (MainWindow window in OpenWindows)
        {
            window.RefreshStartPages();
        }
    }

    private void RefreshStartPages()
    {
        foreach (BrowserTab tab in TabsAndReady())
        {
            if (tab.IsInternalPage && tab.Title == "Start Page")
            {
                tab.NavigateToHtml(BuildStartPageHtml(), "Start Page");
            }
            else if (tab.IsInternalPage && tab.Title == "Bird News")
            {
                tab.NavigateToHtml(BuildStartPageHtml("news"), "Bird News");
            }
        }
    }

    /// <summary>
    /// Bird News has new stories, or a feed's status changed (M4.9). Raised on a worker thread.
    /// Pushed IN to every Start Page, the Bird News page and Settings rather than redrawing them,
    /// so a page someone is reading does not jump every fifteen minutes. Only Aviary's own pages
    /// hear it — the rule since bug 62: a host push must never reach a website.
    /// </summary>
    private void OnNewsChanged() => DispatcherQueue.TryEnqueue(() =>
    {
        try
        {
            string json = JsonSerializer.Serialize(NewsSnapshot());
            string status = JsonSerializer.Serialize(BirdsNews.Snapshot());
            foreach (BrowserTab tab in TabsAndReady())
            {
                if (!tab.IsInternalPage || tab.View.CoreWebView2 is not CoreWebView2 core)
                {
                    continue;
                }

                if (tab.Title is "Start Page" or "Bird News")
                {
                    _ = core.ExecuteScriptAsync("window.__aviaryNews && window.__aviaryNews(" + json + ")");
                }
                else if (tab.Title == "Settings")
                {
                    _ = core.ExecuteScriptAsync("window.__aviaryNewsStatus && window.__aviaryNewsStatus(" + status + ")");
                }
            }
        }
        catch (Exception ex)
        {
            Diagnostics.Swallowed(ex, "birds news: push to pages");
        }
    });

    /// <summary>
    /// Bird News as this window's pages draw it (Beta Prep 2): each story also says whether it has
    /// been opened before (history) and whether it is on the Reading List. A private window is told
    /// neither - its pages show nothing about the normal window's browsing.
    /// </summary>
    private object NewsSnapshot() => _private
        ? BirdsNews.Snapshot()
        : BirdsNews.Snapshot(History.Visited, ReadingList.Contains);

    private void NewTabButton_Click(object sender, RoutedEventArgs e)
    {
        DiagUi("new-tab-button");
        OpenNewTab(null);
    }

    // ══ THE APP MENU ═══════════════════════════════════════════════════════

    private void MenuButton_Click(object sender, RoutedEventArgs e)
    {
        MenuFlyout menu = new() { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        Themed(menu, "app");

        MenuFlyoutItem newTab = new() { Text = "New Tab" };
        newTab.KeyboardAcceleratorTextOverride = "Ctrl+T";
        newTab.Click += (_, _) => OpenNewTab(null);
        menu.Items.Add(newTab);

        MenuFlyoutItem newWindow = new() { Text = "New Window", KeyboardAcceleratorTextOverride = "Ctrl+N" };
        newWindow.Click += (_, _) => OpenNewWindow();
        menu.Items.Add(newWindow);

        MenuFlyoutItem privateWindow = new() { Text = "New Private Window" };
        privateWindow.KeyboardAcceleratorTextOverride = "Ctrl+Shift+N";
        privateWindow.Click += (_, _) => OpenPrivateWindow();
        menu.Items.Add(privateWindow);

        // M4.9: Search your open tabs - in the menu too, so it can be found without knowing the keys.
        MenuFlyoutItem searchTabs = new() { Text = "Search Tabs…" };
        searchTabs.KeyboardAcceleratorTextOverride = "Ctrl+Shift+A";
        searchTabs.Click += (_, _) => OpenTabSearch();
        menu.Items.Add(searchTabs);

        MenuFlyoutItem closeTab = new() { Text = "Close Tab" };
        closeTab.KeyboardAcceleratorTextOverride = "Ctrl+W";
        closeTab.Click += (_, _) => { if (_active is not null) CloseTab(_active); };
        menu.Items.Add(closeTab);

        menu.Items.Add(new MenuFlyoutSeparator());

        MenuFlyoutItem find = new() { Text = "Find in Page…" };
        find.KeyboardAcceleratorTextOverride = "Ctrl+F";
        find.Click += (_, _) => OpenFindBar();
        menu.Items.Add(find);

        MenuFlyoutItem bookmark = new() { Text = "Add Bookmark" };
        bookmark.KeyboardAcceleratorTextOverride = "Ctrl+D";
        bookmark.Click += (_, _) => AddBookmark();
        menu.Items.Add(bookmark);

        MenuFlyoutItem fullScreen = new() { Text = _fullScreen ? "Exit Full Screen" : "Enter Full Screen" };
        fullScreen.KeyboardAcceleratorTextOverride = "F11";
        fullScreen.Click += (_, _) => ToggleFullScreen();
        menu.Items.Add(fullScreen);

        // M5 stage 4: Safari's File menu has New Tab Group; Aviary's app menu is where File's things are.
        if (!_private)
        {
            MenuFlyoutItem newGroup = new() { Text = "New Tab Group" };
            newGroup.Click += (_, _) => _ = NewEmptyTabGroupAsync();
            menu.Items.Add(newGroup);
        }

        MenuFlyoutItem downloads = new() { Text = "Downloads", KeyboardAcceleratorTextOverride = "Ctrl+J" };
        downloads.Click += (_, _) => OpenDownloads();
        menu.Items.Add(downloads);

        // Grant's own projects, bundled and offline (Library.cs). Absent from a build without them.
        if (Library.Available)
        {
            MenuFlyoutItem collection = new() { Text = Library.Name };
            collection.Click += (_, _) =>
            {
                DiagUi("collection-open", new { from = "app menu" });
                OpenNewTab(Library.Home);
            };
            menu.Items.Add(collection);
        }

        menu.Items.Add(new MenuFlyoutSeparator());

        MenuFlyoutSubItem help = new() { Text = "Help" };
        MenuFlyoutItem whatsNew = new() { Text = "What’s New in Aviary" };
        whatsNew.Click += (_, _) => OpenSettingsTab("updates");
        help.Items.Add(whatsNew);
        MenuFlyoutItem about = new() { Text = "About Aviary" };
        about.Click += (_, _) => OpenSettingsTab("about");
        help.Items.Add(about);
        menu.Items.Add(help);

        MenuFlyoutItem settings = new() { Text = "Settings" };
        settings.KeyboardAcceleratorTextOverride = "Ctrl+,";
        settings.Click += (_, _) => OpenSettingsTab();
        menu.Items.Add(settings);

        menu.Items.Add(new MenuFlyoutSeparator());

        MenuFlyoutItem exit = new() { Text = "Exit" };
        exit.Click += (_, _) => RequestClose();   // bug 96: asks what the × asks
        menu.Items.Add(exit);

        menu.ShowAt(MenuButton);
    }

    /// <summary>
    /// Settings talks back as {type, …}. Dispatch is on TYPE, not on whether a "key"
    /// happens to be present — that was how a button ended up being persisted as if it
    /// were a preference, writing a junk reset:true key that nothing ever read.
    ///
    /// Anything unrecognised is ignored rather than trusted — and so is anything, recognised
    /// or not, that did not come from the Settings page itself (see <see cref="FromAviaryPage"/>:
    /// the handler outlives the page when the tab is navigated to a website).
    /// </summary>
    private void Settings_WebMessageReceived(CoreWebView2 sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        try
        {
            int limit = SecurityPolicy.IsInternalMessageSource(args.Source, sender.Source)
                ? SecurityPolicy.MaxInternalMessageChars : SecurityPolicy.MaxWebMessageChars;
            using JsonDocument? doc = SecurityPolicy.ParseMessage(args.TryGetWebMessageAsString(), limit);
            if (doc is null) { return; }
            JsonElement root = doc.RootElement;
            string type = root.TryGetProperty("type", out JsonElement t) ? t.GetString() ?? "" : "";
            bool trusted = FromAviaryPage(root, sender, args.Source);

            if (!trusted)
            {
                if (type is "setting" or "command" or "schema" or "rendered")
                {
                    RefuseMessage("Settings", type, args);
                }

                return;
            }

            switch (type)
            {
                case "schema":
                {
                    // The page's own literal defaults for every keyed control it drew.
                    // After this the store knows every key the page can render, which is
                    // what makes "saves but comes back as the default" impossible.
                    if (!root.TryGetProperty("values", out JsonElement seedElement))
                    {
                        return;
                    }

                    Dictionary<string, string> seed = new(StringComparer.OrdinalIgnoreCase);
                    foreach (JsonProperty p in seedElement.EnumerateObject())
                    {
                        seed[p.Name] = AsString(p.Value);
                    }

                    AppSettings.SeedDefaults(seed);
                    return;
                }

                case "rendered":
                {
                    // What each control actually DREW, for the round-trip check. Only read
                    // while collecting; the page sends it regardless because it cannot know.
                    if (!Diagnostics.On || !root.TryGetProperty("values", out JsonElement drawn))
                    {
                        return;
                    }

                    Dictionary<string, string> rendered = new(StringComparer.OrdinalIgnoreCase);
                    foreach (JsonProperty p in drawn.EnumerateObject())
                    {
                        rendered[p.Name] = AsString(p.Value);
                    }

                    Diagnostics.SettingsRendered(rendered);
                    return;
                }

                case "setting":
                {
                    if (!root.TryGetProperty("key", out JsonElement k))
                    {
                        return;
                    }

                    string settingKey = k.GetString() ?? string.Empty;
                    JsonElement settingValue = root.TryGetProperty("value", out JsonElement sv) ? sv : default;
                    if (Experiments.Find(settingKey) is { QuikOnly: true } && !Quik.On)
                    {
                        PushToSettingsPage(settingKey, AppSettings.GetBool(settingKey));
                        return;
                    }

                    // M4.9: "Your picture" is not a value that can simply be saved - it means "open
                    // a picker", and the setting must only change if a picture is really adopted.
                    // Saving first here would leave the row claiming a picture that does not exist.
                    if (settingKey == "startBackground")
                    {
                        _ = ChooseStartBackgroundAsync(AsString(settingValue), "settings");
                        return;
                    }

                    // Persist first, so a setting survives even if applying it throws.
                    AppSettings.Set(settingKey, AsString(settingValue));
                    if (Experiments.IsExperiment(settingKey))
                    {
                        // M6: the crash protection watches the next runs after any change.
                        SafetyMarker.ExperimentChanged();
                    }

                    ApplySetting(settingKey, settingValue);
                    return;
                }

                case "command":
                {
                    string name = root.TryGetProperty("name", out JsonElement n) ? n.GetString() ?? "" : "";
                    string? arg = root.TryGetProperty("arg", out JsonElement a) && a.ValueKind == JsonValueKind.String
                        ? a.GetString()
                        : null;
                    DiagUi("settings-command", new { command = name });
                    _ = RunSettingsCommandAsync(name, sender, arg);
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            // A malformed message from our own page is a bug to find in testing, not a
            // reason to take the browser down.
            Diagnostics.Swallowed(ex, "settings page: message");
        }

        static string AsString(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.String => value.GetString() ?? string.Empty,
            _ => value.ToString()
        };
    }

    /// <summary>Makes a saved setting take effect on the running browser.</summary>
    private void ApplySetting(string key, JsonElement value)
    {
        try
        {
            switch (key)
            {
                case "look":
                    ApplyLook(value.GetString() ?? "Classic");
                    PushMotionToPages();
                    break;

                // How Aviary moves (Motion.cs): the chrome reads it at each animation; Aviary's own
                // pages are told, so Settings and the Start Page change style at once.
                case "animationStyle":
                case "reduceMotion":
                    PushMotionToPages();
                    foreach (ToggleButton button in _tabButtons.Values)
                    {
                        if (button.Tag is TabChrome chrome) { RefreshTabActivity(chrome); }
                    }
                    break;

                // M6: at once, in every open tab of every window - no restart.
                case "exp.darkWebsites":
                case "exp.muteBackground":
                // M6 stage 3 - tabs and looks.
                case "exp.tintToolbar":
                case "exp.thinScrollbars":
                case "exp.siteZoom":
                case "exp.autoReader":
                case "exp.tabPreview":
                case "exp.switchToTab":
                case "exp.videoPopOut":
                case "exp.closeOldTabs":
                case "exp.dblClickNewTab":
                // M6 stage 4 - privacy.
                case "exp.forgetOnClose":
                case "exp.moreLinkCleaning":
                case "exp.thirdPartyScripts":
                case "exp.fingerprint":
                case "exp.noPings":
                    ApplyExperimentsToOpenTabs();
                    break;

                case "exp.perfOverlay":
                    _ = ApplyPerfOverlayAsync();
                    break;

                // Settings -> Performance's rate: a running sampler (the page, the corner readout, or
                // both) takes it at once, so what the page says is what it does.
                case "perfInterval":
                    LiveStats.Retime();
                    break;

                // M4.9: every open Start Page redraws with the background just chosen.
                case "startBackground":
                    RefreshStartPages();
                    break;

                // M5: "Remove download list items" - whatever the new rule means, it means now.
                case Downloads.PolicyKey:
                    Downloads.PolicyChanged();
                    break;

                case "blockTrackers":
                    TrackerBlocker.Enabled = value.ValueKind == JsonValueKind.True;
                    Diagnostics.Shields(TrackerBlocker.Enabled ? "blocking-on" : "blocking-off", new { scope = "everywhere" });

                    // Element hiding follows the switch too: every tab's page script goes (or
                    // comes back) for the pages it loads next.
                    Shields.Refresh();
                    UpdateShieldsButton();
                    break;

                case Enclave.SettingKey:
                    // Off lets go of the lists; on reads them again.
                    Diagnostics.Shields("enclave", new { on = value.ValueKind == JsonValueKind.True });
                    Enclave.Start();
                    break;

                case "blockMode":
                    Diagnostics.Shields("mode", new { mode = value.GetString() });
                    UpdateShieldsButton();
                    break;

                case "listAds":
                case "listTrackers":
                case "listCookies":
                case "listSocial":
                    // A list on or off: the engine is rebuilt from the lists that are on, off this
                    // thread, and reaches every tab by itself (FilterLists.EngineChanged).
                    Diagnostics.Shields("list", new
                    {
                        list = FilterLists.Lists.FirstOrDefault(l => l.SettingKey == key)?.Name ?? key,
                        on = value.ValueKind == JsonValueKind.True,
                    });
                    _ = ReloadListsAsync();
                    break;

                case "customFilters":
                    // Rules written by hand: the engine is rebuilt with them, and the page is
                    // told which lines it could not use.
                    Diagnostics.Shields("my-filters", new { lines = FilterLists.Mine.Split('\n').Length });
                    _ = ReloadListsAsync();
                    break;

                // M4.5: hiding the spaces ads leave, and the count on the shield.
                case "cosmeticHiding":
                    Diagnostics.Shields("element-hiding", new { on = value.ValueKind == JsonValueKind.True });
                    Shields.Refresh();
                    break;

                case "shieldBadge":
                    UpdateShieldsButton();
                    break;

                case Diagnostics.SettingKey:
                    Diagnostics.SetEnabled(value.ValueKind == JsonValueKind.True);

                    // M4.9: frame timing only ever runs while collection does.
                    Diagnostics.ApplyFrameTiming();
                    _ = PushDiagnosticsStatusAsync();
                    break;

                case Diagnostics.FramesKey:
                    Diagnostics.ApplyFrameTiming();
                    break;

                // M4.9: Bird News - its master switch, how often it checks, and which feeds.
                // Beta Prep 2: how the stories are drawn - nothing is fetched, the pages redraw.
                case "newsSummaries":
                case "newsDimRead":
                    OnNewsChanged();
                    break;

                case BirdsNews.TechKey:
                case BirdsNews.ScienceKey:
                case BirdsNews.SportKey:
                case BirdsNews.ShowKey:
                case BirdsNews.RefreshKey:
                case BirdsNews.CustomKey:
                case "newsBbc":
                case "newsAljazeera":
                case "newsGuardian":
                case "newsInquirer":
                case "newsRappler":
                case "newsGma":
                    BirdsNews.SettingsChanged();
                    if (key == BirdsNews.ShowKey)
                    {
                        RefreshStartPages();
                    }

                    break;

                case "bookmarksBar":
                    RefreshBookmarksBar();
                    break;

                // M4.5 accessibility. Each of these does its work now, in every open tab and
                // window; only "Reduce motion" has a half that waits for a restart (the engine
                // switch that tells websites), and its row says so.
                case "pageTextSize":
                    foreach (BrowserTab t in _tabs)
                    {
                        if (t.IsInternalPage)
                        {
                            t.ApplyZoom();
                        }
                    }

                    break;

                case "underlineLinks":
                    foreach (BrowserTab t in _tabs)
                    {
                        _ = t.RefreshAidsAsync();
                    }

                    break;

                case "appIcon":
                    foreach (MainWindow w in OpenWindows)
                    {
                        w.ApplyAppIcon();
                    }

                    break;

                case "tabCloseButton":
                    ApplyTabCloseButtons();
                    break;

                case "windowButtons":
                    ApplyLookGeometry(Looks.GlassChosen);
                    UpdateCaptionSpacer();
                    break;

                case "animationSpeed":
                    PushMotionToPages();
                    break;

                // M7 "Super Quik": takes effect at the next launch (Quik.cs) - the Settings note says so.
                case "quik":
                    Quik.Switched(AppSettings.GetBool(Quik.Key));
                    break;

                // M7 Quik, "Keep a new tab ready" - at once, in every window (MainWindow.QuikTab.cs).
                case QuikReadyTabKey:
                case QuikTwoReadyKey:
                    foreach (MainWindow w in OpenWindows)
                    {
                        w.ReconcileReadyTabs();
                    }

                    break;

                case "focusRing":
                    ApplyFocusVisuals();
                    RefreshStartPages();
                    PushFocusRingToPages();
                    break;

                case "memorySaver":
                    // M4.9: one row decides both halves — the priority hint on every tab, and
                    // each window's idle-sleep timer.
                    foreach (MainWindow w in OpenWindows)
                    {
                        foreach (BrowserTab t in w._tabs)
                        {
                            t.SetBackgrounded(!ReferenceEquals(t, w._active));
                        }

                        w.ApplyMemorySaver();
                    }

                    break;

                case "theme":
                    RootGrid.RequestedTheme = (value.GetString() ?? "System") switch
                    {
                        "Light" => ElementTheme.Light,
                        "Dark" => ElementTheme.Dark,
                        _ => ElementTheme.Default
                    };
                    ApplyWebViewBackground();
                    foreach (BrowserTab t2 in _tabs)
                    {
                        t2.ApplyColorScheme();
                    }
                    break;

                case "searchEngine":
                    SearchEngineChanged(value.GetString());
                    // Beta Prep 2: the Start Page search bar names the engine and says what typing sends.
                    RefreshEveryStartPage();
                    break;

                case "suggest":
                    // Either way, nothing the engine said before is shown again; off also stops
                    // whatever was about to be sent (MainWindow.SearchSuggest.cs).
                    foreach (MainWindow window in OpenWindows)
                    {
                        window.ForgetEngineSuggestions();
                    }
                    RefreshEveryStartPage();
                    break;

                // Beta Prep 2: the Start Page search bar, and where a new tab’s typing goes.
                case StartSearchKey:
                case NewTabTypingKey:
                    RefreshEveryStartPage();
                    break;

                // Beta Prep 2, Content → "What websites may ask for": a kind just set to Block also
                // takes back the grants sites were given earlier, which the engine would otherwise
                // go on honouring without asking Aviary (SitePermissions.cs).
                case "permLocation":
                case "permCamera":
                case "permMicrophone":
                case "permNotifications":
                    if (SitePermissions.IsBlock(value.GetString() ?? string.Empty)
                        && SitePermissions.Kinds.TryGetValue(key, out CoreWebView2PermissionKind kind)
                        && _active?.View.CoreWebView2 is CoreWebView2 engine)
                    {
                        _ = RevokePermissionGrantsAsync(engine.Profile, kind);
                    }

                    break;

                case "homeButton":
                    HomeButton.Visibility = value.ValueKind == JsonValueKind.True
                        ? Visibility.Visible
                        : Visibility.Collapsed;
                    break;

                case "tabLayout":
                    // The sidebar's panes follow the layout: a Tabs pane only while the tabs are
                    // down the side (bug 68).
                    SyncSidebarToLayout();

                    // Choosing Sidebar has to OPEN the sidebar, or the tabs vanish.
                    if (value.GetString() == "Sidebar")
                    {
                        ToggleSidebar(true);
                    }

                    ApplyTabLayout();
                    break;

                case "zoom":
                    // Every window: with M6's per-site zoom, this is the zoom of every site that has
                    // none of its own, wherever it is open.
                    foreach (MainWindow zw in OpenWindows.ToList())
                    {
                        foreach (BrowserTab zt in zw._tabs)
                        {
                            zt.ApplyZoom();
                        }
                    }

                    break;

                case "siteIcons":
                    // Turning it off has to be visible immediately, or it reads as inert.
                    Favicons.InvalidateDecoded();
                    RebuildTabStrip(fresh: true);
                    RefreshBookmarksBar();
                    break;

                case "privacyRange":
                    RefreshStartPages();
                    break;

                case "safariUa":
                    foreach (BrowserTab ut in _tabs)
                    {
                        _ = ut.ApplyUserAgentAsync();
                    }

                    break;

                case "savePasswords":
                case "formAutofill":
                    foreach (BrowserTab at in _tabs)
                    {
                        at.ApplyAutofill();
                    }

                    break;

                case "trimReferrer":
                    foreach (BrowserTab rt in _tabs)
                    {
                        _ = rt.ApplyReferrerScriptAsync();
                    }

                    break;

                case "fullUrl":
                    _showFullUrl = value.ValueKind == JsonValueKind.True;
                    if (!_addressFocused)
                    {
                        ShowIdleAddress();
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            // Applying a setting must never take the browser down; it is already saved.
            Diagnostics.Swallowed(ex, "settings: apply " + key);
        }
    }

    /// <summary>
    /// Refreshes the "Collected data" line in any open Settings page. The switch has already
    /// moved by itself; the words under it have to follow or they describe the past.
    /// </summary>
    private async Task PushDiagnosticsStatusAsync()
    {
        // The folder is created on the writer thread; wait for it (off this thread) so the
        // line says "3 KB in 5 files" rather than "starting".
        await Task.Run(() => Diagnostics.Flush(2000));

        string payload = JsonSerializer.Serialize(Diagnostics.DescribeForSettings());

        foreach (BrowserTab tab in _tabs)
        {
            if (tab.View.CoreWebView2 is not CoreWebView2 core || tab.Title != "Settings" || !tab.IsInternalPage)
            {
                continue;
            }

            try
            {
                _ = core.ExecuteScriptAsync("window.__aviaryDiagStatus && window.__aviaryDiagStatus(" + payload + ")");
            }
            catch (Exception ex)
            {
                Diagnostics.Swallowed(ex, "settings: push collection status");
            }
        }
    }

    // ══ SETTINGS COMMANDS ══════════════════════════════════════════════════
    //
    // A command is a thing the page ASKS the host to do. It is not a preference, has no
    // value, and is never written to settings.json.

    private async Task RunSettingsCommandAsync(string name, CoreWebView2 page, string? arg = null)
    {
        try
        {
            switch (name)
            {
                case "reset":
                {
                    if (!await ConfirmAsync(
                            "Reset all settings?",
                            "Every preference on this page goes back to its default. Your history, "
                          + "bookmarks and downloaded files are not touched.",
                            "Reset"))
                    {
                        return;
                    }

                    AppSettings.Reset();
                    RestorePreferences(resubscribe: false);

                    foreach (BrowserTab t in _tabs)
                    {
                        t.ApplyColorScheme();
                    }

                    // Re-rendered through NavigateToHtml, never CoreWebView2.NavigateToString:
                    // the latter skips _internalTitle and the base64 data: URI lands in the
                    // window title again — bug 5 in the handoff, straight back.
                    TabFor(page)?.NavigateToHtml(BuildSettingsHtml(), "Settings");
                    break;
                }

                case "clearData":
                {
                    // Diagnostics keeps its own copy of every address visited, so clearing
                    // history while leaving that would clear the list and keep the trail.
                    // Offered, not forced: it is also the record of what went wrong.
                    string? alsoOffer = null;
                    if (Diagnostics.HasData)
                    {
                        (int _, long bytes) = Diagnostics.Stats();
                        alsoOffer = "Also delete the improvement data Aviary has collected ("
                                  + Math.Max(1, bytes / 1024) + " KB)";
                    }

                    (bool clear, bool alsoDiagnostics) = await ConfirmWithOptionAsync(
                            "Clear browsing data?",
                            "History, cookies, cached files and site data for this profile are "
                          + "removed. Your choices for single sites go back to normal too: Shields "
                          + "comes back on where you had turned it off, Reader stops opening by "
                          + "itself, and sites you let use an insecure connection are asked again. "
                          + "Your bookmarks, reading list and downloaded files are not touched.",
                            "Clear",
                            alsoOffer);

                    if (!clear)
                    {
                        return;
                    }

                    if (alsoDiagnostics)
                    {
                        await Task.Run(Diagnostics.DeleteAll);
                    }

                    // After the delete, so that if collection is on, the fresh folder's first
                    // line says what just happened to the old one.
                    DiagUi("clear-browsing-data", new { alsoDiagnostics });

                    History.Clear();
                    PrivacyReport.Clear();
                    SiteSettings.Clear();

                    // Site settings include Shields: every site is back to Shields up.
                    Shields.Refresh();

                    // The engine's own store — cookies, cache, local storage, service
                    // workers. Without this, "cleared" would mean the list only.
                    try
                    {
                        if (_active?.View.CoreWebView2?.Profile is { } profile)
                        {
                            await profile.ClearBrowsingDataAsync();
                        }
                    }
                    catch (Exception ex)
                    {
                        // An older runtime may not expose it; the local stores are still gone.
                        Diagnostics.Swallowed(ex, "clear browsing data: engine store");
                    }

                    RefreshSidebar();
                    RefreshStartPages();
                    TabFor(page)?.NavigateToHtml(BuildSettingsHtml("privacy"), "Settings");
                    break;
                }

                // ── Downloads (M5) ──
                case "downloadDir":
                    await ChooseDownloadFolderAsync(page);
                    break;

                case "clearDownloads":
                {
                    int removed = Downloads.Clear(_private);
                    DiagFeature("downloads-clear", new { removed, from = "settings" });
                    break;
                }

                case "privateWindow":
                    OpenPrivateWindow();
                    break;

                // M6: Settings → Experimental.
                case "experimentsOff":
                    TurnEveryExperimentOff();
                    break;

                // M6: under any switch that only applies at launch, once it has been changed.
                case "restart":
                    await RestartAviaryAsync();
                    break;

                case "siteData":
                    await PushSiteDataAsync(page);
                    break;

                case "siteDataRemove":
                    await RemoveSiteDataAsync(page, arg ?? string.Empty);
                    break;

                // ── Performance (M4.5): the page says when its pane is on screen; Sleep / Close a tab ──
                case "perfWatch":
                    await PerfWatchAsync(page, arg == "on");
                    break;

                case "perfTab":
                    await PerfTabAsync(arg ?? string.Empty);
                    break;

                // ── Forgetful browsing (M4.9): "Stop forgetting" ──
                case "forgetStop":
                    if (!string.IsNullOrWhiteSpace(arg))
                    {
                        Forgetful.Set(arg, string.Empty);
                        DiagFeature("forget-set", new { site = arg, mode = "never", from = "settings" });
                        PushForgetToSettings();
                    }

                    break;

                // ── Safety Check (M4.9) ──
                case "safetyCheck":
                    PushSafety(page);
                    break;

                case "safetyFix":
                    // Only the settings SafetyCheck names, and only to their safer value: the page
                    // says WHICH, never what to set it to.
                    if (arg is not null && SafetyCheck.Fixable.TryGetValue(arg, out string? safer))
                    {
                        DiagFeature("safety-fix", new { key = arg });
                        AppSettings.Set(arg, safer);
                        using (JsonDocument doc = JsonDocument.Parse(safer is "true" or "false" ? safer : JsonSerializer.Serialize(safer)))
                        {
                            ApplySetting(arg, doc.RootElement.Clone());
                        }

                        // The same switch elsewhere in Settings shows the change at once.
                        PushToSettingsPage(arg, safer == "true" ? true : safer == "false" ? false : safer);
                    }

                    PushSafety(page);
                    break;

                // Beta Prep 2: Settings → Quik's own numbers, measured on this computer (QuikStats.cs).
                case "quikStats":
                    _ = page.ExecuteScriptAsync("window.__aviaryQuikStats && window.__aviaryQuikStats("
                        + JsonSerializer.Serialize(QuikStats.Describe(ReadyTabsWaiting)) + ")");
                    break;

                // Beta Prep 2: "Fix everything" - every finding that could be safer and has a fix, each
                // to its safer value and nothing else (the same list one fix may use).
                case "safetyFixAll":
                {
                    List<string> fixedKeys = new();
                    foreach (SafetyCheck.Finding finding in SafetyCheck.Run())
                    {
                        if (finding.Level != "warn" || finding.FixKey is not { } key
                            || !SafetyCheck.Fixable.TryGetValue(key, out string? value))
                        {
                            continue;
                        }

                        AppSettings.Set(key, value);
                        using (JsonDocument doc = JsonDocument.Parse(value is "true" or "false" ? value : JsonSerializer.Serialize(value)))
                        {
                            ApplySetting(key, doc.RootElement.Clone());
                        }

                        PushToSettingsPage(key, value == "true" ? true : value == "false" ? false : value);
                        fixedKeys.Add(key);
                    }

                    DiagFeature("safety-fix-all", new { keys = fixedKeys });
                    PushSafety(page);
                    break;
                }

                // Beta Prep 2: Safety Check's "Forget them" - the sites allowed to load without a
                // secure connection. Aviary asks again the next time one has no secure version.
                case "httpForget":
                {
                    List<string> sites = SiteSettings.SitesWith("httpAllowed");
                    foreach (string site in sites)
                    {
                        SiteSettings.Remove(site, "httpAllowed");
                    }

                    DiagFeature("http-exceptions-forgotten", new { count = sites.Count });
                    PushSafety(page);
                    break;
                }

                // Beta Prep 2: Content's "Forget every site's answers" - every saved Allow and Block a
                // site was given for location, camera, microphone, notifications and the rest.
                case "permissionsReset":
                {
                    int revoked = 0;
                    try
                    {
                        if (_active?.View.CoreWebView2 is CoreWebView2 any)
                        {
                            revoked = await SitePermissions.RevokeAsync(any.Profile, null);
                        }
                    }
                    catch (Exception ex)
                    {
                        Diagnostics.Swallowed(ex, "site permissions: forget every answer");
                    }

                    DiagFeature("site-permissions-forgotten", new { count = revoked });
                    await InformAsync("Site answers forgotten",
                        revoked == 0 ? "No website had a saved answer."
                        : revoked == 1 ? "1 saved answer was forgotten. That site will ask again."
                        : revoked + " saved answers were forgotten. Those sites will ask again.");
                    break;
                }

                // ── Bird News (M4.9): "Check now" ──
                case "newsCheck":
                    DiagFeature("birds-news-check", new { from = "settings" });
                    // Bug 82: never a full round per press - see BirdsNews.ManualGap.
                    await BirdsNews.CheckNowAsync();
                    break;

                // ── Storage Usage (M4.5) ──
                case "storageMeasure":
                    await StorageMeasureAsync(page);
                    break;

                // M4.6 - the graphics caches, promised to (or taken back from) the next launch.
                case "storageClearGpu":
                {
                    bool want = string.Equals(arg, "on", StringComparison.OrdinalIgnoreCase);
                    AppSettings.Set("clearGpuCaches", want ? "true" : "false");
                    Diagnostics.Perf("gpu-caches-asked", new { want });
                    await StorageMeasureAsync(page);
                    break;
                }

                case "storageClearCache":
                    await StorageClearCacheAsync(page);
                    break;

                // ── Shields (M3) ──
                case "listsUpdate":
                {
                    // A new engine reaches every tab by itself (FilterLists.EngineChanged); the
                    // page only needs to hear how it went.
                    await PushListsAsync(page, updating: true);
                    await FilterLists.UpdateAsync("manual");
                    await PushListsAsync(page, updating: false);
                    break;
                }

                case "shieldsSites":
                    await PushShieldsSitesAsync(page);
                    break;

                // Beta Prep 3 - Settings → Wally Secure Enclave.
                case "enclaveStatus":
                    PushEnclave(page);
                    break;

                case "enclaveStopAllowing":
                    if (!string.IsNullOrWhiteSpace(arg))
                    {
                        Enclave.StopAllowing(arg);
                        AfterEnclaveChange();
                    }

                    break;

                case "enclaveStopAllowingAll":
                    if (Enclave.AllowedSites.Count > 0
                        && await ConfirmAsync("Check every site again?",
                            "Sites you let through go back to being checked like any other. Nothing else is cleared.", "Check them"))
                    {
                        Enclave.StopAllowingAll();
                        AfterEnclaveChange();
                    }

                    break;

                case "shieldsSiteUp":
                    if (!string.IsNullOrWhiteSpace(arg))
                    {
                        Shields.Set(arg, down: false, isPrivate: _private);
                        AfterShieldsChange();
                    }

                    await PushShieldsSitesAsync(page);
                    break;

                // M4.5 — a site's own Standard/Strict/Off, from the list in Settings. The
                // argument is "site|Mode"; anything else is ignored rather than guessed at.
                case "shieldsSiteMode":
                {
                    string[] parts = (arg ?? string.Empty).Split('|');
                    if (parts.Length == 2 && parts[0].Length > 0)
                    {
                        Shields.Mode mode = parts[1].ToLowerInvariant() switch
                        {
                            "off" => Shields.Mode.Off,
                            "strict" => Shields.Mode.Strict,
                            _ => Shields.Mode.Standard,
                        };
                        Shields.SetMode(parts[0], mode, _private);
                        AfterShieldsChange();
                    }

                    await PushShieldsSitesAsync(page);
                    break;
                }

                case "shieldsSiteReset":
                    if (!string.IsNullOrWhiteSpace(arg))
                    {
                        Shields.ResetSite(arg, _private);
                        AfterShieldsChange();
                    }

                    await PushShieldsSitesAsync(page);
                    break;

                case "shieldsSitesReset":
                {
                    if (Shields.OwnSites().Count > 0
                        && await ConfirmAsync(
                            "Forget every site's own Shields?",
                            "Every site goes back to the setting on this page. Nothing else is cleared.",
                            "Forget"))
                    {
                        Shields.ResetAllSites();
                        AfterShieldsChange();
                    }

                    await PushShieldsSitesAsync(page);
                    break;
                }

                case "shieldsStats":
                    await PushShieldStatsAsync(page);
                    break;

                case "shieldsStatsReset":
                {
                    if (await ConfirmAsync(
                            "Start the count again?",
                            "The figures on this page, and the Privacy Report on the Start Page, go back to zero. "
                          + "Nothing about your browsing is stored in them beyond these counts.",
                            "Start again"))
                    {
                        PrivacyReport.Clear();
                        Diagnostics.Shields("stats-reset", new { });
                        RefreshStartPages();
                    }

                    await PushShieldStatsAsync(page);
                    break;
                }

                // "Go back to the lists Aviary shipped with": the downloaded copies go, and the
                // engine is rebuilt from the ones beside Aviary.exe.
                case "filtersRestore":
                {
                    if (await ConfirmAsync(
                            "Go back to the lists Aviary shipped with?",
                            "The copies downloaded since are deleted, and Aviary reads the ones it was built with "
                          + "until the next update.",
                            "Go back"))
                    {
                        await PushListsAsync(page, updating: true);
                        await Task.Run(FilterLists.RestoreBundled);
                        await PushListsAsync(page, updating: false);
                    }

                    break;
                }

                case "clearPasswords":
                {
                    if (!await ConfirmAsync(
                            "Remove saved passwords?",
                            "Every password Aviary has saved in this profile is deleted. Sites will ask you to "
                          + "sign in again the next time you visit.",
                            "Remove"))
                    {
                        return;
                    }

                    try
                    {
                        if (_active?.View.CoreWebView2?.Profile is { } profile)
                        {
                            await profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.PasswordAutosave);
                        }
                    }
                    catch (Exception ex)
                    {
                        Diagnostics.Swallowed(ex, "settings: clear saved passwords");
                    }

                    break;
                }

                case "clearFormData":
                {
                    try
                    {
                        if (_active?.View.CoreWebView2?.Profile is { } profile)
                        {
                            await profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.GeneralAutofill);
                        }
                    }
                    catch (Exception ex)
                    {
                        Diagnostics.Swallowed(ex, "settings: clear form entries");
                    }

                    break;
                }

                case "clearFavicons":
                {
                    Favicons.ClearAll();
                    RebuildTabStrip(fresh: true);
                    RefreshBookmarksBar();

                    // Re-rendered so the "N sites · M KB" line is not left claiming icons
                    // that were just deleted.
                    TabFor(page)?.NavigateToHtml(BuildSettingsHtml("privacy"), "Settings");
                    break;
                }

                case "diagOpen":
                {
                    if (Diagnostics.HasData)
                    {
                        Diagnostics.OpenFolder();
                    }
                    else
                    {
                        // Never a button that silently does nothing.
                        await InformAsync("Nothing collected yet",
                            "The folder is created the moment \"Allow data collection for improvements\" is "
                          + "switched on, and fills as you use Aviary.");
                    }

                    break;
                }

                case "diagDelete":
                {
                    if (!Diagnostics.HasData)
                    {
                        await InformAsync("Nothing to delete", "Aviary has not collected anything.");
                        break;
                    }

                    if (!await ConfirmAsync(
                            "Delete the collected data?",
                            "Everything in the improvement data folder is deleted — every recorded address, "
                          + "search, error and crash report. "
                          + (Diagnostics.On ? "Collection stays on and starts again from nothing." : ""),
                            "Delete"))
                    {
                        return;
                    }

                    await Task.Run(Diagnostics.DeleteAll);
                    await PushDiagnosticsStatusAsync();
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            // A failed command leaves the browser exactly as it was.
            Diagnostics.Swallowed(ex, "settings: command " + name);
        }
    }

    /// <summary>
    /// The tab a CoreWebView2 belongs to. By reference first — and then by the id of its main
    /// frame, because the reference test alone never matched the CoreWebView2 an event hands over
    /// (bug 70, found 19 Sep building M4.5's Performance page): WinRT gives the event its own
    /// wrapper for the same WebView, so every "TabFor(page)?.…" silently did nothing — after Reset
    /// settings, Clear browsing data and Clear site icons the Settings page was never redrawn and
    /// went on showing the old values.
    /// </summary>
    private BrowserTab? TabFor(CoreWebView2 core)
    {
        BrowserTab? same = _tabs.Find(t => ReferenceEquals(t.View.CoreWebView2, core));
        if (same is not null)
        {
            return same;
        }

        uint frame;
        try
        {
            frame = core.FrameId;
        }
        catch (Exception ex) when (IsClosingWebView(ex))
        {
            // M4.9 (bug 79, from Grant's own diagnostics): asking a WebView that is being torn
            // down for its FrameId answers ERROR_INVALID_STATE. There is no tab to find — the tab
            // is going — so null is the right answer and always was. What was wrong is that it was
            // reported as a hidden error, which put "tab for a webview — COMException" under
            // *Needs attention* in his summary every time a tab closed during a busy moment.
            // A tab closing is not a fault. Anything OTHER than this state is still reported.
            return null;
        }
        catch (Exception ex)
        {
            Diagnostics.Swallowed(ex, "window: tab for a webview");
            return null;
        }

        return _tabs.Find(t =>
        {
            try
            {
                return t.View.CoreWebView2 is CoreWebView2 own && own.FrameId == frame;
            }
            catch (Exception)
            {
                return false;
            }
        });
    }

    /// <summary>
    /// Is this the engine saying "that WebView is going away" rather than something wrong? (M4.9,
    /// bug 79.) WebView2 answers ERROR_INVALID_STATE (0x8007139F) for a CoreWebView2 whose host is
    /// being torn down. Matched on the HRESULT and nothing else, so a real failure still reports.
    /// </summary>
    private static bool IsClosingWebView(Exception ex) => BrowserTab.IsClosingWebView(ex);

    /// <summary>
    /// ContentDialog in WinUI 3 desktop throws a COMException without an explicit XamlRoot,
    /// and throws again if a second one opens while the first is up.
    /// </summary>
    private bool _dialogOpen;

    private async Task<bool> ConfirmAsync(string title, string body, string verb)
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
                PrimaryButtonText = "Cancel",
                SecondaryButtonText = verb,
                // The destructive verb is deliberately NOT the default button, so Enter
                // cancels rather than wipes.
                DefaultButton = ContentDialogButton.Primary
            };

            return await dialog.ShowAsync() == ContentDialogResult.Secondary;
        }
        catch (Exception ex)
        {
            Diagnostics.Swallowed(ex, "dialog: confirm");
            return false;
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    /// <summary>
    /// <see cref="ConfirmAsync"/> with an optional, unticked checkbox under the message. With
    /// no <paramref name="option"/> it is exactly the plain confirmation.
    /// </summary>
    private async Task<(bool Confirmed, bool Option)> ConfirmWithOptionAsync(string title, string body, string verb, string? option)
    {
        if (option is null)
        {
            return (await ConfirmAsync(title, body, verb), false);
        }

        if (_dialogOpen)
        {
            return (false, false);
        }

        _dialogOpen = true;
        try
        {
            CheckBox box = new() { Content = option, IsChecked = false, Margin = new Thickness(0, 14, 0, 0) };
            StackPanel content = new();
            content.Children.Add(new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap });
            content.Children.Add(box);

            ContentDialog dialog = new()
            {
                XamlRoot = RootGrid.XamlRoot,
                RequestedTheme = RootGrid.ActualTheme,
                Title = title,
                Content = content,
                PrimaryButtonText = "Cancel",
                SecondaryButtonText = verb,
                DefaultButton = ContentDialogButton.Primary
            };

            bool confirmed = await dialog.ShowAsync() == ContentDialogResult.Secondary;
            return (confirmed, confirmed && box.IsChecked == true);
        }
        catch (Exception ex)
        {
            Diagnostics.Swallowed(ex, "dialog: confirm with option");
            return (false, false);
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    /// <summary>A one-button message, for a command that has nothing to act on.</summary>
    private async Task InformAsync(string title, string body)
    {
        if (_dialogOpen)
        {
            return;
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
                CloseButtonText = "OK",
                DefaultButton = ContentDialogButton.Close
            };

            await dialog.ShowAsync();
        }
        catch (Exception ex)
        {
            Diagnostics.Swallowed(ex, "dialog: inform");
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    /// <summary>
    /// Pushes a host-side change into an open Settings page. Deliberately one-way: the
    /// page's handler sends nothing back, or Ctrl+D flipping the favourites bar on would
    /// ping-pong between the two forever.
    ///
    /// Only into Settings tabs, like the lists and collection pushes. It used to run in EVERY
    /// tab, so any website that defined window.__aviaryApply was told each change (found in
    /// M4's review: search suggestions going off was about to be one of them).
    /// </summary>
    private static readonly JsonSerializerOptions CamelCase = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>Every forgetful site, what it is set to, and when a closed one is due (M4.9).</summary>
    private static object ForgetList() => SiteSettings.SitesWithAny(Forgetful.ModeKey)
        .Where(p => Forgetful.Delay(p.Value) is not null)
        .Select(p => new
        {
            site = p.Site,
            label = Forgetful.Label(p.Value),
            due = long.TryParse(SiteSettings.Get(p.Site, Forgetful.DueKey), out long d) ? d : (long?)null,
            done = SiteSettings.Get(p.Site, Forgetful.DoneKey).Length > 0,
        })
        .ToList();

    /// <summary>Every open Settings page shows the list as it is now. Only Aviary's own page hears it.</summary>
    private void PushForgetToSettings()
    {
        string json = JsonSerializer.Serialize(ForgetList());
        foreach (MainWindow w in OpenWindows)
        {
            foreach (BrowserTab t in w._tabs)
            {
                if (t.IsInternalPage && t.Title == "Settings" && t.View.CoreWebView2 is CoreWebView2 core)
                {
                    _ = core.ExecuteScriptAsync("window.__aviaryForgetList && window.__aviaryForgetList(" + json + ")");
                }
            }
        }
    }

    /// <summary>Safety Check's findings, to the Settings page that asked (M4.9).</summary>
    private void PushSafety(CoreWebView2 page)
    {
        try
        {
            List<SafetyCheck.Finding> found = SafetyCheck.Run();
            DiagFeature("safety-check", new
            {
                warnings = found.Count(f => f.Level == "warn"),
                notes = found.Count(f => f.Level == "info"),
                warned = found.Where(f => f.Level == "warn").Select(f => f.Id),
            });
            _ = page.ExecuteScriptAsync("window.__aviarySafety && window.__aviarySafety(" + JsonSerializer.Serialize(found, CamelCase) + ")");
        }
        catch (Exception ex)
        {
            Diagnostics.Swallowed(ex, "safety check");
        }
    }

    private void PushToSettingsPage(string key, object value)
    {
        string payload = JsonSerializer.Serialize(key) + "," + JsonSerializer.Serialize(value);

        foreach (BrowserTab tab in _tabs)
        {
            if (tab.View.CoreWebView2 is not CoreWebView2 core || !tab.IsInternalPage || tab.Title != "Settings")
            {
                continue;
            }

            try
            {
                _ = core.ExecuteScriptAsync(
                    "window.__aviaryApply && window.__aviaryApply(" + payload + ")");
            }
            catch (Exception ex)
            {
                // A tab that is mid-teardown simply does not get told.
                Diagnostics.Swallowed(ex, "settings: push value to page");
            }
        }
    }

    // ══ ERRORS ═════════════════════════════════════════════════════════════

    /// <summary>
    /// localhost, 127.0.0.1, 0.0.0.0, ::1 and *.localhost — with or without a port.
    /// </summary>
    private static bool LooksLocal(string text)
    {
        string host = text.Split('/')[0];
        int colon = host.LastIndexOf(':');
        if (colon > 0 && !host.Contains(']'))
        {
            host = host.Substring(0, colon);
        }

        host = host.Trim('[', ']');

        return host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
            || host.StartsWith("127.", StringComparison.Ordinal)
            || host == "0.0.0.0"
            || host == "::1";
    }

    /// <summary>
    /// HTTPS-Only asked the site for a secure connection and did not get one. Safari has no
    /// equivalent to copy; this follows Chrome's HTTPS-First wording: say what failed, say
    /// what the risk is in plain words, make going back the easy choice. A tab in the
    /// background gets its panel too, shown when it is switched to (bug 65).
    /// </summary>
    private void OnHttpsFallback(BrowserTab tab, string httpUrl)
    {
        string host = Uri.TryCreate(httpUrl, UriKind.Absolute, out Uri? uri) ? uri.Host : httpUrl;
        ShowNotice(tab, new TabNotice
        {
            Kind = "https-fallback",
            Title = "This site doesn't offer a secure connection",
            Detail = "Aviary tried a secure (HTTPS) connection to " + host + " and the site didn't answer securely. "
                   + "On an insecure connection, anyone on your network can see and change the pages you "
                   + "load and anything you send.",
            Back = true,
            BackEnabled = tab.CanGoBack,
            Action = "Continue to Site",
            FallbackUrl = httpUrl,
        });
    }

    /// <summary>Turns a WebView2 error status into something a person can act on.</summary>
    private static string DescribeError(CoreWebView2WebErrorStatus status) => status switch
    {
        CoreWebView2WebErrorStatus.HostNameNotResolved => "That address doesn't seem to exist. Check the spelling.",
        CoreWebView2WebErrorStatus.CannotConnect => "Nothing answered at that address. The site may be down, or you may be offline.",
        CoreWebView2WebErrorStatus.Timeout => "The site took too long to answer.",
        CoreWebView2WebErrorStatus.Disconnected => "The connection dropped.",
        CoreWebView2WebErrorStatus.ConnectionAborted => "The connection was cut short.",
        CoreWebView2WebErrorStatus.ConnectionReset => "The site closed the connection.",
        CoreWebView2WebErrorStatus.ServerUnreachable => "That server can't be reached.",
        CoreWebView2WebErrorStatus.ErrorHttpInvalidServerResponse => "That address answered with something Aviary couldn't read. If it is a local server, try http:// instead of https://.",
        CoreWebView2WebErrorStatus.CertificateCommonNameIsIncorrect => "That site's security certificate doesn't match its address.",
        CoreWebView2WebErrorStatus.CertificateExpired => "That site's security certificate has expired.",
        CoreWebView2WebErrorStatus.CertificateIsInvalid => "That site's security certificate isn't valid.",
        CoreWebView2WebErrorStatus.OperationCanceled => "",
        _ => "The page couldn't be loaded (" + status + ")."
    };

    // ══ SHUTDOWN ═══════════════════════════════════════════════════════════

    private void MainWindow_Closed(object sender, WindowEventArgs args)
    {
        _quikClosing = true;
        // Stop this window's Settings listener before its tabs and dispatcher go away.
        // A WebView pagehide message is not guaranteed during native window shutdown.
        StopPerf();
        QuikWarmDone();
        // M7 Quik: the ready tab was never a tab - it goes before anything counts tabs.
        _readyTabTimer?.Stop();
        DropReadyTab();
        StopRehide();   // bug 97: nothing more to put out of sight

        // M4.9: before this window leaves OpenWindows, while its tabs still count as open.
        if (!_private && OpenWindows.Count(w => !w._private) == 1)
        {
            MarkForgetfulOnExit();
        }

        Favicons.Updated -= OnFaviconUpdated;
        BirdsNews.Changed -= OnNewsChanged;
        Bookmarks.Changed -= RefreshBookmarksBar;
        UnwireDownloads();
        UnwireTabGroups();
        OpenWindows.Remove(this);

        // M5: a private window’s download list lives exactly as long as the private windows do.
        if (_private && !OpenWindows.Exists(w => w._private))
        {
            Downloads.ForgetPrivate();

            // M6 stage 3: and so do the zooms set in private windows.
            SiteZoom.ForgetPrivate();
            Shields.ForgetPrivate();
            Enclave.ForgetPrivate();
            BrowserTab.ForgetPrivatePrivacyChoices();
        }

        // M6 stage 3: the week-old sweep belongs to this window.
        _oldTabsTimer?.Stop();
        _oldTabsTimer = null;

        if (OpenWindows.Count > 0)
        {
            // Another window is still open (a private one, or the normal one behind a private
            // one). Only this window's tabs go; the shared stores and diagnostics carry on.
            foreach (BrowserTab t in _tabs)
            {
                t.Dispose();
            }

            // M5: and the tabs kept only for their downloads - the close was asked about first.
            foreach (BrowserTab t in _parked)
            {
                t.Dispose();
            }

            _tabs.Clear();
            _parked.Clear();
            _tabButtons.Clear();
            return;
        }

        // The last window: a launch arriving from here on waits until everything below is
        // written, then gets a new Aviary (Program.cs, bug 51).
        Program.BeginClosing();

        // Before the tabs go: the index write is debounced and the accumulated
        // last-used timestamps are only in memory.
        try { Favicons.FlushAsync().GetAwaiter().GetResult(); } catch (Exception ex) { Diagnostics.Swallowed(ex, "close: favicon flush"); }

        // Every debounced store gets a final synchronous write. A debounce that is still
        // pending when the process ends is data that was never saved.
        try { PrivacyReport.Save(); } catch (Exception ex) { Diagnostics.Swallowed(ex, "close: privacy report"); }
        try { History.Save(); } catch (Exception ex) { Diagnostics.Swallowed(ex, "close: history"); }
        try { AppSettings.SaveIfUnsaved(); } catch (Exception ex) { Diagnostics.Swallowed(ex, "close: settings"); }

        // M5: "Remove download list items: When Aviary quits", and the list’s last write.
        Downloads.OnQuit();

        foreach (BrowserTab tab in _tabs)
        {
            tab.Dispose();
        }

        foreach (BrowserTab tab in _parked)
        {
            tab.Dispose();
        }

        _tabs.Clear();
        _parked.Clear();
        _tabButtons.Clear();

        // M6: a normal close, for the experiments' crash protection - whether or not diagnostics is on.
        SafetyMarker.CleanEnd();

        // M6: the overlay’s sampler goes with the last window.
        if (_overlayRunning)
        {
            StopPerfOverlay();
        }

        // Last: the final summary.md and a session.json that says this session ended
        // cleanly. Bounded, so a stuck disk cannot hold the window open.
        Diagnostics.Shutdown();

        // Only now, with nothing left to write, may another Aviary have the profile.
        Program.Release();
    }
}
